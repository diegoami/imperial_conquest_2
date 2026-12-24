using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using IC2.Engine.Battle;
using IC2.Engine.Core;
using IC2.Host.Events;
using IC2.Host.Observation;
using IC2.Host.Orders;

namespace IC2.Host.Campaigns;

public sealed partial class CampaignHost
{
    public const int EventLogCapacity = 512;
    public const int NewsLines = 20;
    private const int EventTextLimit = 400;

    private static readonly ConcurrentDictionary<Type, (string Name, PropertyInfo Property)[]> EventProperties = new();

    public CampaignStatusView Status(string nationId) => ReadViews.Status(Snapshot, nationId);

    public MapView Map(int x, int y, int width, int height) => ReadViews.Map(Snapshot, x, y, width, height);

    public MapView Terrain() => ReadViews.Terrain(Snapshot);

    public IReadOnlyList<NationRow> Nations(string viewerNationId) => ReadViews.Nations(Snapshot, viewerNationId);

    public IReadOnlyList<ArmyRow> Armies(string? nationId) => ReadViews.Armies(Snapshot, nationId);

    public IReadOnlyList<FleetRow> Fleets(string? nationId) => ReadViews.Fleets(Snapshot, nationId);

    public IReadOnlyList<CityRow> Cities(string? nationId) => ReadViews.Cities(Snapshot, nationId);

    public NationView? Nation(string nationId) => ReadViews.Nation(Snapshot, nationId);

    public CityTable CityTable(string viewerNationId, CityQuery query)
    {
        _gate.Wait();
        try
        {
            return ReadViews.Cities(Snapshot, viewerNationId, query, id => _cityChanges.TryGetValue(id, out var change) ? change.Seq : Seq);
        }
        finally
        {
            _gate.Release();
        }
    }

    public CityView? City(string cityId, string viewerNationId) => ReadViews.City(Snapshot, cityId, viewerNationId);

    public ForceView? Force(string unitId) => ReadViews.Force(Snapshot, unitId);

    public RulesView Rules(string? topic) => RulesViews.Rules(Snapshot, _session.Scenario, topic);

    public EventsView Events(string nationId, int sinceSeq, bool includeNews = true)
    {
        (int Seq, IReadOnlyList<DomainEvent> Events, IReadOnlyDictionary<string, IReadOnlySet<string>> Watched, IReadOnlyList<string> News)[]
            log;
        CampaignSnapshot snapshot;
        int heldAfter;
        _gate.Wait();
        try
        {
            log = _eventLog.ToArray();
            snapshot = Snapshot;
            heldAfter = _eventsHeldAfterSeq;
        }
        finally
        {
            _gate.Release();
        }

        var events = log
            .Where(entry => entry.Seq > sinceSeq)
            .SelectMany(entry => SeatEvents(entry, nationId)
                .Concat(entry.News.Select(text => new EventView(entry.Seq, "news", NewsText(text)))))
            .ToArray();
        return new EventsView(
            sinceSeq,
            snapshot.Seq,
            events,
            includeNews ? snapshot.State.NewsLog.Slots.Select(slot => slot.Text).TakeLast(NewsLines).ToArray() : [],
            heldAfter);
    }

    private static IEnumerable<EventView> SeatEvents(
        (int Seq, IReadOnlyList<DomainEvent> Events, IReadOnlyDictionary<string, IReadOnlySet<string>> Watched, IReadOnlyList<string> News) entry,
        string nationId) =>
        entry.Watched.TryGetValue(nationId, out var ids)
            ? entry.Events
                .Where(domainEvent => SeatInvolvement.Involves(domainEvent, ids))
                .Select(domainEvent => new EventView(entry.Seq, domainEvent.Kind, Describe(domainEvent)))
            : Array.Empty<EventView>();

    private static IReadOnlyDictionary<string, string> NewsText(string text) =>
        new Dictionary<string, string>(StringComparer.Ordinal) { ["text"] = text };

    public PlanResult<MovesView> Moves(string nationId, string unitId, bool compact = false)
    {
        var plan = Plan(nationId, snapshot => PlanViews.Moves(snapshot, nationId, unitId));
        return compact && plan.Value is { } moves ? plan with { Value = PlanViews.Compact(moves) } : plan;
    }

    public PlanResult<AttackOptionsView> CheckAttack(string nationId, string attackerId) =>
        Plan(nationId, snapshot => PlanViews.CheckAttack(snapshot, nationId, attackerId));

    public PlanResult<CityOrdersView> CityOrders(string nationId, string cityId) =>
        Plan(nationId, snapshot => PlanViews.CityOrders(snapshot, nationId, cityId));

    public PlanResult<TaxPreviewView> TaxPreview(string nationId, int rate) =>
        Plan(nationId, snapshot => PlanViews.TaxPreview(snapshot, nationId, rate));

    private PlanResult<T> Plan<T>(string nationId, Func<CampaignSnapshot, PlanResult<T>> build) where T : class
    {
        var snapshot = Snapshot;
        if (Authority.RefuseAct(nationId, snapshot) is { } refusal)
        {
            return new PlanResult<T>(null, new PlanRefusal(refusal.Code, refusal.Message));
        }

        return build(snapshot);
    }

    private static IReadOnlyDictionary<string, string> Describe(DomainEvent domainEvent)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (domainEvent is BattleResolved resolved)
        {
            var result = resolved.Result;
            values["attackerId"] = result.AttackerId;
            values["defenderId"] = result.DefenderId;
            values["attackerNationId"] = result.AttackerNationId;
            values["defenderNationId"] = result.DefenderNationId;
            values["attackerPower"] = Convert.ToString(result.AttackerPower, CultureInfo.InvariantCulture);
            values["defenderPower"] = Convert.ToString(result.DefenderPower, CultureInfo.InvariantCulture);
            values["winnerId"] = result.WinnerId;
            values["winnerNationId"] = result.WinnerNationId;
            return values;
        }

        var properties = EventProperties.GetOrAdd(
            domainEvent.GetType(),
            type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetIndexParameters().Length == 0 && property.Name is not ("Kind" or "IsNewsWorthy"))
                .Select(property => (Camel(property.Name), property))
                .ToArray());


        foreach (var (name, property) in properties)
        {
            var value = property.GetValue(domainEvent);
            if (value is string text)
            {
                values[name] = Limit(text);
            }
            else if (value is int or long or bool or ulong)
            {
                values[name] = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
            else if (value is System.Collections.IEnumerable items && items.Cast<object>()
                .All(item => item is int or long or bool or ulong or string))
            {
                values[name] = Limit(string.Join(
                    ',', items.Cast<object>().Select(item => Convert.ToString(item, CultureInfo.InvariantCulture))));
            }
        }

        return values;
    }

    private static string Camel(string name) =>
        name.Length == 0 || char.IsLower(name[0]) ? name : char.ToLowerInvariant(name[0]) + name[1..];

    private static string Limit(string text) => text.Length <= EventTextLimit ? text : text[..EventTextLimit];
}
