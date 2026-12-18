using System.Globalization;
using System.Reflection;
using IC2.Engine.Core;
using IC2.Host.Events;
using IC2.Host.Observation;
using IC2.Host.Orders;

namespace IC2.Host.Campaigns;

public sealed partial class CampaignHost
{
    public const int EventLogCapacity = 512;

    public CampaignStatusView Status(string nationId) => ReadViews.Status(Snapshot, nationId);

    public MapView Map(int x, int y, int width, int height) => ReadViews.Map(Snapshot, x, y, width, height);

    public IReadOnlyList<NationRow> Nations(string viewerNationId) => ReadViews.Nations(Snapshot, viewerNationId);

    public IReadOnlyList<ArmyRow> Armies(string? nationId) => ReadViews.Armies(Snapshot, nationId);

    public IReadOnlyList<FleetRow> Fleets(string? nationId) => ReadViews.Fleets(Snapshot, nationId);

    public IReadOnlyList<CityRow> Cities(string? nationId) => ReadViews.Cities(Snapshot, nationId);

    public NationView? Nation(string nationId) => ReadViews.Nation(Snapshot, nationId);

    public CityView? City(string cityId) => ReadViews.City(Snapshot, cityId);

    public ForceView? Force(string unitId) => ReadViews.Force(Snapshot, unitId);

    public EventsView Events(string nationId, int sinceSeq)
    {
        _gate.Wait();
        try
        {
            var ids = SeatInvolvement.IdsOf(Snapshot.State, nationId);
            var events = _eventLog
                .Where(entry => entry.Seq > sinceSeq)
                .SelectMany(entry => entry.Events
                    .Where(domainEvent => SeatInvolvement.Involves(domainEvent, ids))
                    .Select(domainEvent => new EventView(entry.Seq, domainEvent.Kind, Describe(domainEvent))))
                .ToArray();
            return new EventsView(sinceSeq, events.Length == 0 ? sinceSeq : events[^1].Seq, events);
        }
        finally
        {
            _gate.Release();
        }
    }

    public PlanResult<MovesView> Moves(string nationId, string unitId) =>
        Plan(nationId, snapshot => PlanViews.Moves(snapshot, nationId, unitId));

    public PlanResult<AttackOptionsView> CheckAttack(string nationId, string attackerId) =>
        Plan(nationId, snapshot => PlanViews.CheckAttack(snapshot, nationId, attackerId));

    public PlanResult<CityOrdersView> CityOrders(string nationId, string cityId) =>
        Plan(nationId, snapshot => PlanViews.CityOrders(snapshot, nationId, cityId));

    public PlanResult<TaxPreviewView> TaxPreview(string nationId, int rate) =>
        Plan(nationId, snapshot => PlanViews.TaxPreview(snapshot, nationId, rate));

    private PlanResult<T> Plan<T>(string nationId, Func<CampaignSnapshot, PlanResult<T>> build) where T : class
    {
        if (Authority.RefuseAct(nationId, Snapshot) is { } refusal)
        {
            return new PlanResult<T>(null, new PlanRefusal(refusal.Code, refusal.Message));
        }

        return build(Snapshot);
    }

    private static IReadOnlyDictionary<string, string> Describe(DomainEvent domainEvent)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in domainEvent.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || (property.PropertyType == typeof(string) && property.Name == "Kind"))
            {
                continue;
            }

            var value = property.GetValue(domainEvent);
            if (value is string text)
            {
                values[property.Name] = text;
            }
            else if (value is int or long or bool or ulong)
            {
                values[property.Name] = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
            else if (value is System.Collections.IEnumerable items
                && items.Cast<object>().All(item => item is int or long or bool or ulong or string))
            {
                values[property.Name] = string.Join(
                    ',', items.Cast<object>().Select(item => Convert.ToString(item, CultureInfo.InvariantCulture)));
            }
        }

        return values;
    }
}
