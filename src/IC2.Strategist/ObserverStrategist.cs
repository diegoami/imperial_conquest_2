using System.Text.Json.Nodes;
using IC2.Engine.Model;
using IC2.Engine.Battle.Tactical.General;
using IC2.Engine.Presentation;
using IC2.Host;
using IC2.Host.Campaigns;
using IC2.Host.Orders;

namespace IC2.Experiments;

public enum ArmyPreservation { Standard, Conservative, Guarded }

/// <summary>Connects the benchmark player to the observer's live session without exposing game internals to it.</summary>
public sealed class ObserverStrategist(GameSession session, string nationId, bool reinforcements = false, ArmyPreservation preservation = ArmyPreservation.Standard, bool playerReports = false, string? tune = null)
{
    private readonly Strategist _player = new(Settings(preservation, tune), reinforcements: reinforcements) { Preservation = preservation };
    public static StrategistSettings Settings(ArmyPreservation preservation, string? tune)
    {
        var defaults = preservation == ArmyPreservation.Conservative
            ? new StrategistSettings { Credit = 0.55, HoldUnity = 790 }
            : new StrategistSettings();
        return tune is null ? defaults : defaults.With(tune);
    }

    private StrategistReads? _reads;
    private int _seq;
    private CampaignSnapshot? _snapshot;

    public static void Attach(GameSession session, string nationId, bool reinforcements = false,
        Action<string>? recordOrder = null, ArmyPreservation preservation = ArmyPreservation.Standard, bool playerReports = false,
        bool campaignOnly = false, Action<StagingDecision>? observeStaging = null,
        Action<IC2.Engine.Recruitment.Commands.RecruitMobilized>? observeRecruit = null, TextWriter? trace = null, string? tune = null)
    {
        if (playerReports && !campaignOnly)
            session.StrategistTacticalPolicy = session.StrategistTacticalPolicy switch
            {
                FocusV3 => new FocusV3(playerReports: true),
                null or ImprovedComputerGeneral => new ImprovedComputerGeneral(playerReports: true),
                var other => other,
            };
        var driver = new ObserverStrategist(session, nationId, reinforcements, preservation, playerReports, tune);
        driver._player.Trace = trace;
        driver._player.ObserveStaging = observeStaging;
        session.SetObserverStrategist(nationId, submit => driver.Turn(line =>
        {
            recordOrder?.Invoke(line);
            var result = submit(line);
            if (observeRecruit != null && result.Command is { IsAccepted: true } command)
                foreach (var recruit in command.Events.OfType<IC2.Engine.Recruitment.Commands.RecruitMobilized>())
                    observeRecruit(recruit);
            return result;
        }));
    }

    public static bool UsesV3(GameSession session) =>
        session.ObserverTacticalBattles && session.StrategistImprovedGeneral && session.StrategistTacticalPolicy is null or ImprovedComputerGeneral or FocusV3;

    private void Turn(Func<string, GameSession.StrategistOrderResult> submit)
    {
        _seq++;
        // A paused observer can change generals. Keep campaign memory across switches.
        _player.HistoricalShowcase = session.LegacyMapPeace;
        _player.FocusPlanning = UsesV3(session);
        _player.UseFocusV3 = _player.FocusPlanning && session.StrategistTacticalPolicy is FocusV3;
        _player.Turn(new Seat(_reads ??= new StrategistReads(Snapshot, nationId, playerReports), "", nationId, (verb, arguments) => Order(submit, verb, arguments)));
    }

    private OrderOutcome Order(Func<string, GameSession.StrategistOrderResult> submit, string verb, JsonObject? arguments)
    {
        if (verb == "end")
            return new(false, verb, "verb_not_allowed", "The observer ends the seat's turn.", [], [], _seq, null, null);
        if (OrderGateway.TryBuild(verb, arguments, out var line) is { } refusal)
            return new(false, verb, refusal.Code, refusal.Message, [], [], _seq, null, null);

        var outcome = submit(line);
        _seq++;
        if (outcome.Command is { } command)
            return new(command.IsAccepted, verb, command.Code?.Value, command.Rejection?.Message, outcome.Lines, [], _seq, null, null);
        return new(false, verb, OrderCodes.SessionRefused,
            outcome.Lines.FirstOrDefault(line => !line.StartsWith("> ", StringComparison.Ordinal) && line.Length > 0),
            outcome.Lines, [], _seq, null, null);
    }

    private CampaignSnapshot Snapshot()
    {
        var state = session.State;
        if (_snapshot is { } cached && ReferenceEquals(cached.State, state) && cached.Seq == _seq) return cached;
        var seats = state.Nations.ToDictionary(n => n.Id,
            n => new SeatState(n.Id, n.Id == nationId ? SeatKind.Llm : SeatKind.Computer, n.Control == SeatControl.Human,
                n.Eliminated, n.Id == state.ActiveNationId), StringComparer.Ordinal);
        var peace = new Dictionary<string, PendingPeaceOffer>();
        if (session.PendingPeaceOfferFor(nationId) is { } offer)
            peace.Add(nationId, offer);
        return _snapshot = new("observer", _seq, state, session.World, session.Ruleset, state.ActiveNationId,
            session.IsGameOver, null, peace, state.PendingOffer, seats);
    }
}
