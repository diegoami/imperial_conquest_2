using System.Text.Json.Nodes;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Host.Authority;
using IC2.Host.Events;
using IC2.Host.Orders;

namespace IC2.Host.Campaigns;

public sealed partial class CampaignHost
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<string> _lines = new();
    private readonly List<(int Seq, IReadOnlyList<DomainEvent> Events, IReadOnlyDictionary<string, IReadOnlySet<string>> Watched, IReadOnlyList<string> News)> _eventLog = new();
    private readonly GameSession _session;
    private IReadOnlyList<DomainEvent> _lastEvents = Array.Empty<DomainEvent>();
    private volatile CampaignSnapshot _snapshot;

    private CampaignHost(
        string campaignId,
        CampaignOptions options,
        GameSession session,
        IReadOnlyDictionary<string, SeatAssignment> seats,
        IReadOnlyDictionary<string, string> seatTokens)
    {
        CampaignId = campaignId;
        Options = options;
        _session = session;
        Authority = new SeatAuthority(seats, seatTokens);
        _session.EventsPublished += batch => _lastEvents = batch;
        _snapshot = Capture();
    }

    public string CampaignId { get; }

    public CampaignOptions Options { get; }

    public SeatAuthority Authority { get; }

    public IReadOnlyList<string> OpeningLines { get; private set; } = Array.Empty<string>();

    public int Seq { get; private set; }

    public CampaignSnapshot Snapshot => _snapshot;

    public IReadOnlyList<string> SubmittedLines
    {
        get
        {
            _gate.Wait();
            try
            {
                return _lines.ToArray();
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    public CampaignInfo Info
    {
        get
        {
            var snapshot = Snapshot;
            return new CampaignInfo(
                CampaignId,
                snapshot.State.ScenarioId,
                Authority.Seats.ToDictionary(pair => pair.Key, pair => pair.Value.Kind, StringComparer.Ordinal),
                snapshot.State.Calendar.TurnIndex,
                snapshot.ActiveNationId,
                snapshot.IsGameOver);
        }
    }

    public static CampaignHost Start(
        string campaignId,
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens,
        GameDataRepository repository)
    {
        if (options.Battles == HumanBattleMode.Tactical)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Tactical battles are not hosted before T325.");
        }

        var save = options.OpeningSavePath is { } path ? SaveManager.LoadFile(path, repository) : null;
        var seats = CampaignSeats.Resolve(options, save, repository);
        var session = CampaignSessions.Open(options, repository, save);
        var host = new CampaignHost(campaignId, options, session, seats, seatTokens);
        host.OpeningLines = host.FlushOpening();
        return host;
    }

    public async Task<OrderOutcome> SubmitOrderAsync(
        string nationId,
        string? verb,
        JsonObject? arguments,
        string? requestId,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return Submit(nationId, verb, arguments, requestId);
        }
        finally
        {
            _gate.Release();
        }
    }

    private IReadOnlyList<string> FlushOpening()
    {
        var output = _session.Submit(string.Empty);
        return Rendered(output).ToArray();
    }

    private OrderOutcome Submit(string nationId, string? verb, JsonObject? arguments, string? requestId)
    {
        var refusal = Authority.RefuseAct(nationId, Snapshot);
        if (refusal is null)
        {
            refusal = OrderGateway.TryBuild(verb, arguments, out var line);
            if (refusal is null)
            {
                return SubmitLine(nationId, verb!, line, requestId);
            }
        }

        return new OrderOutcome(
            false, verb, refusal.Code, refusal.Message, Array.Empty<string>(), Array.Empty<string>(),
            Seq, GameStateHash.Compute(Snapshot.State), requestId);
    }

    private OrderOutcome SubmitLine(string nationId, string verb, string line, string? requestId)
    {
        var watchedIds = Authority.Seats.Values
            .Where(seat => seat.IsExternal)
            .ToDictionary(seat => seat.NationId, seat => SeatInvolvement.IdsOf(_session.State, seat.NationId), StringComparer.Ordinal);
        var ids = SeatInvolvement.IdsOf(_session.State, nationId);
        var newsBefore = _session.State.NewsLog.Slots.ToHashSet(ReferenceEqualityComparer.Instance);
        var output = _session.Submit(line);
        _lines.Add(line);
        Seq++;
        _snapshot = Capture();
        var news = _session.State.NewsLog.Slots
            .Where(slot => !newsBefore.Contains(slot))
            .Select(slot => slot.Text)
            .ToArray();
        _eventLog.Add((Seq, _lastEvents, watchedIds, news));

        if (_eventLog.Count > EventLogCapacity)
        {
            _eventLog.RemoveAt(0);
        }

        var typed = _session.LastOrderResult;
        bool accepted;
        string? code = null;
        string? message = null;
        var rendered = Rendered(output).ToArray();
        if (verb == "end")
        {
            accepted = true;
        }
        else if (typed is not null)
        {
            accepted = typed.IsAccepted;
            code = typed.Code?.Value;
            message = typed.Rejection?.Message;
        }
        else if (output.OpenBattleView is not null)
        {
            accepted = false;
            code = OrderCodes.BattleOpen;
            message = "The order opened a battle on the board.";
        }
        else
        {
            accepted = false;
            var first = rendered.FirstOrDefault(text => text.Length > 0) ?? "The engine refused the order.";
            code = first.StartsWith("Usage:", StringComparison.Ordinal) ? OrderCodes.InvalidArguments : OrderCodes.SessionRefused;
            message = first;
        }

        return new OrderOutcome(
            accepted,
            verb,
            accepted ? null : code,
            message,
            rendered,
            SeatInvolvement.Kinds(_lastEvents, ids),
            Seq,
            GameStateHash.Compute(_session.State),
            requestId);
    }

    private CampaignSnapshot Capture()
    {
        var state = _session.State;
        var active = state.ActiveNationId;
        var seats = new Dictionary<string, SeatState>(StringComparer.Ordinal);
        var offers = new Dictionary<string, PendingPeaceOffer>(StringComparer.Ordinal);
        foreach (var (nationId, seat) in Authority.Seats)
        {
            var nation = state.NationById(nationId);
            seats[nationId] = new SeatState(
                nationId,
                seat.Kind,
                nation?.Control == SeatControl.Human,
                nation?.Eliminated ?? true,
                nationId == active);
            if (_session.PendingPeaceOfferFor(nationId) is { } offer)
            {
                offers[nationId] = offer;
            }
        }

        return new CampaignSnapshot(
            CampaignId,
            Seq,
            state,
            _session.World,
            _session.Ruleset,
            active,
            _session.IsGameOver,
            _session.OpenTacticalBattle,
            offers,
            state.PendingOffer,
            seats);
    }

    private static IEnumerable<string> Rendered(SessionOutput output) =>
        output.Lines.Where(line => line.Length > 0 && !line.StartsWith("> ", StringComparison.Ordinal));
}

internal static class CampaignSeats
{
    public static IReadOnlyDictionary<string, SeatAssignment> Resolve(CampaignOptions options, ResolvedSave? save, GameDataRepository repository)
    {
        if (save is not null)
        {
            if (save.Save.Battle is not null)
            {
                throw new ArgumentException("A save with an open battle cannot be opened before T325.", nameof(options));
            }

            var humans = save.Save.State.Nations
                .Where(nation => nation.Control == SeatControl.Human)
                .Select(nation => nation.Id)
                .ToHashSet(StringComparer.Ordinal);
            if (humans.Count == 0)
            {
                throw new ArgumentException("A save with no human seat cannot be opened as a campaign.", nameof(options));
            }

            if (options.ScenarioId is { } named && named != save.Save.ScenarioId)
            {
                throw new ArgumentException($"The save is scenario '{save.Save.ScenarioId}', not '{named}'.", nameof(options));
            }

            if (!humans.SetEquals(options.Seats.Keys))
            {
                throw new ArgumentException(
                    $"The save's human seats are [{string.Join(", ", humans.OrderBy(id => id, StringComparer.Ordinal))}]; kinds were given for [{string.Join(", ", options.Seats.Keys.OrderBy(id => id, StringComparer.Ordinal))}].",
                    nameof(options));
            }

            if (options.Seats.Any(pair => pair.Value == SeatKind.Computer))
            {
                throw new ArgumentException("Every human seat of the save needs an external seat.", nameof(options));
            }

            return options.Seats.ToDictionary(
                pair => pair.Key,
                pair => new SeatAssignment(pair.Key, pair.Value),
                StringComparer.Ordinal);
        }

        if (options.ScenarioId is not { } scenarioId)
        {
            throw new ArgumentException("A campaign needs a scenario or an opening save.", nameof(options));
        }

        var scenario = repository.Resolve(scenarioId).Scenario;
        var playable = scenario.Seats.Select(seat => seat.Nation).ToHashSet(StringComparer.Ordinal);
        var barbarians = scenario.Barbarians?.NationId;
        var external = 0;
        var seats = new Dictionary<string, SeatAssignment>(StringComparer.Ordinal);
        foreach (var (nationId, kind) in options.Seats)
        {
            if (nationId == barbarians)
            {
                if (kind != SeatKind.Computer)
                {
                    throw new ArgumentException("The barbarian faction is computer-controlled.", nameof(options));
                }

                continue;
            }

            if (!playable.Contains(nationId))
            {
                throw new ArgumentException($"Scenario '{scenarioId}' has no seat for nation '{nationId}'.", nameof(options));
            }

            if (kind != SeatKind.Computer)
            {
                external++;
            }

            seats[nationId] = new SeatAssignment(nationId, kind);
        }

        if (external == 0)
        {
            throw new ArgumentException("A campaign needs at least one external seat.", nameof(options));
        }

        foreach (var nationId in playable.Where(nationId => nationId != barbarians && !seats.ContainsKey(nationId)))
        {
            seats[nationId] = new SeatAssignment(nationId, SeatKind.Computer);
        }

        return seats;
    }
}

internal static class CampaignSessions
{
    public static GameSession Open(CampaignOptions options, GameDataRepository repository, ResolvedSave? save)
    {
        if (save is not null)
        {
            return new GameSession(save.World, save.Ruleset, save.Scenario, save.Save)
            {
                HumanBattles = options.Battles,
            };
        }

        var campaign = repository.Resolve(options.ScenarioId!);
        return Build(campaign, options);
    }

    public static GameSession Build(ResolvedScenario campaign, CampaignOptions options)
    {
        var humans = options.Seats
            .Where(pair => pair.Value != SeatKind.Computer)
            .Select(pair => pair.Key)
            .ToArray();
        var scenario = campaign.Scenario with
        {
            Seats = ValueList.From(campaign.Scenario.Seats.Select(seat => humans.Contains(seat.Nation)
                ? seat with { Control = SeatControl.Human }
                : seat with { Control = SeatControl.Ai })),
        };

        return new GameSession(
            campaign.World,
            campaign.Ruleset,
            scenario,
            seedOverride: options.Seed,
            humanSeatNationId: humans.Length == 1 ? humans[0] : null)
        {
            HumanBattles = options.Battles,
        };
    }
}
