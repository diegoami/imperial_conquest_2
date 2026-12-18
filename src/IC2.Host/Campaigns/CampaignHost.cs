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

public sealed class CampaignHost
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly GameSession _session;
    private readonly List<string> _lines = new();
    private IReadOnlyList<DomainEvent> _lastEvents = Array.Empty<DomainEvent>();

    private CampaignHost(string campaignId, CampaignOptions options, GameSession session, SeatAuthority authority)
    {
        CampaignId = campaignId;
        Options = options;
        _session = session;
        Authority = authority;
        _session.EventsPublished += batch => _lastEvents = batch;
        Snapshot = Capture();
    }

    public string CampaignId { get; }

    public CampaignOptions Options { get; }

    public SeatAuthority Authority { get; }

    public IReadOnlyList<string> OpeningLines { get; private set; } = Array.Empty<string>();

    public IReadOnlyList<string> SubmittedLines => _lines;

    public int Seq { get; private set; }

    public CampaignSnapshot Snapshot { get; private set; }

    internal GameSession Session => _session;

    public CampaignInfo Info => new(
        CampaignId,
        _session.State.ScenarioId,
        Authority.Seats.ToDictionary(pair => pair.Key, pair => pair.Value.Kind, StringComparer.Ordinal),
        _session.State.Calendar.TurnIndex,
        Snapshot.ActiveNationId,
        Snapshot.IsGameOver);

    public string ScenarioId => _session.State.ScenarioId;

    public static CampaignHost Start(
        string campaignId,
        CampaignOptions options,
        IReadOnlyDictionary<string, string> seatTokens,
        GameDataRepository repository)
    {
        var seats = CampaignSeats.Resolve(options, repository);
        var session = CampaignSessions.Open(options, repository);
        var host = new CampaignHost(campaignId, options, session, new SeatAuthority(seats, seatTokens));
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
        return output.Lines.Where(line => line.Length > 0 && !line.StartsWith("> ", StringComparison.Ordinal)).ToArray();
    }

    private OrderOutcome Submit(string nationId, string? verb, JsonObject? arguments, string? requestId)
    {
        var before = Snapshot;
        var hash = GameStateHash.Compute(_session.State);
        var refusal = Authority.RefuseAct(nationId, before);
        if (refusal is null)
        {
            refusal = OrderGateway.TryBuild(verb, arguments, out var line);
            if (refusal is null)
            {
                return SubmitLine(nationId, verb!, line, requestId);
            }
        }

        return new OrderOutcome(false, verb, refusal.Code, refusal.Message, Array.Empty<string>(), Array.Empty<string>(), Seq, hash, requestId);
    }

    private OrderOutcome SubmitLine(string nationId, string verb, string line, string? requestId)
    {
        var ids = SeatInvolvement.IdsOf(_session.State, nationId);
        var output = _session.Submit(line);
        _lines.Add(line);
        Seq++;
        Snapshot = Capture();

        var typed = _session.LastOrderResult;
        bool accepted;
        string? code = null;
        string? message = null;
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
        else
        {
            accepted = false;
            code = "refused";
            message = output.Lines.Skip(1).FirstOrDefault(line2 => line2.Length > 0) ?? "The engine refused the order.";
        }

        return new OrderOutcome(
            accepted,
            verb,
            accepted ? null : code,
            message,
            output.Lines.Skip(1).ToArray(),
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
            active,
            _session.IsGameOver,
            _session.OpenTacticalBattle,
            offers,
            state.PendingOffer,
            seats);
    }
}

public static class CampaignSeats
{
    public static IReadOnlyDictionary<string, SeatAssignment> Resolve(CampaignOptions options, GameDataRepository repository)
    {
        if (options.OpeningSavePath is { } path)
        {
            var save = SaveManager.LoadFile(path, repository).Save;
            var humans = save.State.Nations
                .Where(nation => nation.Control == SeatControl.Human)
                .Select(nation => nation.Id)
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToArray();
            if (!humans.ToHashSet(StringComparer.Ordinal).SetEquals(options.Seats.Keys))
            {
                throw new ArgumentException(
                    $"The save's human seats are [{string.Join(", ", humans)}]; kinds were given for [{string.Join(", ", options.Seats.Keys)}].",
                    nameof(options));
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
            if (!playable.Contains(nationId))
            {
                throw new ArgumentException($"Scenario '{scenarioId}' has no seat for nation '{nationId}'.", nameof(options));
            }

            if (kind != SeatKind.Computer)
            {
                if (nationId == barbarians)
                {
                    throw new ArgumentException("The barbarian faction is computer-controlled.", nameof(options));
                }

                external++;
            }

            seats[nationId] = new SeatAssignment(nationId, kind);
        }

        if (external == 0)
        {
            throw new ArgumentException("A campaign needs at least one external seat.", nameof(options));
        }

        foreach (var nationId in playable.Where(nationId => !seats.ContainsKey(nationId)))
        {
            seats[nationId] = new SeatAssignment(nationId, SeatKind.Computer);
        }

        return seats;
    }
}

public static class CampaignSessions
{
    public static GameSession Open(CampaignOptions options, GameDataRepository repository)
    {
        if (options.OpeningSavePath is { } path)
        {
            var resolved = SaveManager.LoadFile(path, repository);
            return new GameSession(resolved.World, resolved.Ruleset, resolved.Scenario, resolved.Save)
            {
                HumanBattles = options.Battles,
            };
        }

        var campaign = repository.Resolve(options.ScenarioId!);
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
