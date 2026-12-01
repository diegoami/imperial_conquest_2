using IC2.Engine.Battle.Commands;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Naval;
using IC2.Engine.Presentation;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IC2.Web;

public partial class App
{
    private readonly List<CampaignReport> _reports = [];
    private CampaignReport? _selectedReport;
    private bool _reportOpen;
    private bool _turnInProgress;
    private bool _skipProgress;
    private string? _playingNation;
    private int _currentPin;
    private bool _revealReportEntry;
    private int _answeredOfferTurn = -1;

    private PendingDiplomaticOffer? UnansweredOffer
    {
        get
        {
            var state = _session!.State;
            if (state.PendingOffer is not { } offer || _answeredOfferTurn == state.Calendar.TurnIndex ||
                state.Relations.Get(HumanNation, offer.ProposingNationId) == offer.ProposedRelationCode)
                return null;
            return offer;
        }
    }

    private IEnumerable<MapPiece> IdleArmyPieces => AttentionForces.Where(piece => piece.Kind == "army");
    private int IdleArmies => IdleArmyPieces.Count();
    private bool HasReportLocations =>
        _selectedReport?.Entries.Any(entry => entry.Place is not null) == true;

    private Task NextIdleArmy()
    {
        if (_session is null || _session.IsGameOver || _turnInProgress)
            return Task.CompletedTask;
        var idle = IdleArmyPieces.ToArray();
        if (idle.Length == 0)
            return Task.CompletedTask;
        var current = Array.FindIndex(idle, piece => piece.Id == _selected?.Id);
        return ShowPiece(idle[(current + 1) % idle.Length]);
    }

    private async Task EndTurn()
    {
        if (_session is null || _session.IsGameOver || _turnInProgress)
            return;

        _turnInProgress = true;
        _skipProgress = false;
        CloseReport();
        _selectedReport = null;
        _currentPin = 0;
        ClearDraft();
        var before = _session.State;
        var nations = before.TurnOrder.Skip(before.ActiveSeatIndex + 1)
            .Concat(before.TurnOrder.Take(before.ActiveSeatIndex))
            .Where(id => before.NationById(id) is { Control: SeatControl.Ai, Eliminated: false })
            .Select(NationName).ToArray();
        _playingNation = nations.FirstOrDefault();
        try
        {
            await JS.InvokeVoidAsync("ic2Map.clearPins", _canvas);
            StateHasChanged();
            await JS.InvokeVoidAsync("ic2.nextPaint");
            var output = CaptureEvents("end", out var events);
            var report = TurnReport.Build(_session, HumanNation, events, output.StrategicTimeline, before);
            foreach (var nation in nations)
            {
                if (_skipProgress)
                    break;
                _playingNation = nation;
                StateHasChanged();
                await Task.Delay(65);
            }
            AddReport(report);
            _message = output.GameOver ? string.Join('\n', output.Lines) : string.Empty;
            _turnStartForces = TurnStartForces(_session.State);
            if (_session.State.Calendar.TurnIndex != before.Calendar.TurnIndex)
                _turnStartTreasury = CurrentTreasury;
            RefreshSelection();
            _writeAutoOnDraw = true;
        }
        finally
        {
            _playingNation = null;
            _turnInProgress = false;
        }
    }

    private SessionOutput CaptureEvents(string command, out IReadOnlyList<DomainEvent> events)
    {
        IReadOnlyList<DomainEvent> recorded = [];
        void Receive(IReadOnlyList<DomainEvent> batch) => recorded = batch.ToArray();
        _session!.EventsPublished += Receive;
        try
        {
            return _session.Submit(command);
        }
        finally
        {
            _session.EventsPublished -= Receive;
            events = recorded;
        }
    }

    private void AddReport(CampaignReport report)
    {
        _reports.Add(report);
        if (_reports.Count > 10)
            _reports.RemoveAt(0);
        _selectedReport = report;
        _currentPin = 0;
        OpenReport();
    }

    private void OpenReport()
    {
        CancelLanding();
        _reportOpen = true;
        _dockOpen = true;
        _revealReportEntry = _currentPin != 0;
    }

    private void CloseReport() => _reportOpen = false;
    private void SkipProgress() => _skipProgress = true;

    private string ReportHistoryLabel(int index)
    {
        var report = _reports[index];
        var label = $"Turn {report.Turn} · {report.Action}";
        bool SameAction(CampaignReport candidate) => candidate.Turn == report.Turn && candidate.Action == report.Action;
        return _reports.Count(SameAction) > 1 ? $"{label} ({_reports.Take(index + 1).Count(SameAction)})" : label;
    }

    private void SelectReport(ChangeEventArgs args)
    {
        if (int.TryParse(args.Value?.ToString(), out var index) && index >= 0 && index < _reports.Count)
        {
            _selectedReport = _reports[index];
            _currentPin = 0;
            _revealReportEntry = false;
        }
    }

    private async Task JumpTo(ReportEntry entry)
    {
        if (entry.Place is { } place)
        {
            _currentPin = entry.Number;
            _revealReportEntry = _reportOpen;
            await JS.InvokeVoidAsync("ic2Map.jump", _canvas, place.X, place.Y, true);
        }
    }

    private Task ChangePin(int direction)
    {
        var pins = _selectedReport?.Entries.Where(entry => entry.Place is not null).ToArray();
        if (pins is not { Length: > 0 })
            return Task.CompletedTask;
        var current = Array.FindIndex(pins, entry => entry.Number == _currentPin);
        var index = current < 0 ? direction > 0 ? 0 : pins.Length - 1
            : (current + direction + pins.Length) % pins.Length;
        return JumpTo(pins[index]);
    }

    [JSInvokable]
    public Task OpenPin(int number)
    {
        var entry = _selectedReport?.Entries.FirstOrDefault(entry => entry.Number == number && entry.Place is not null);
        if (entry is null || _turnInProgress)
            return Task.CompletedTask;
        OpenReport();
        return InvokeAsync(async () =>
        {
            await JumpTo(entry);
            StateHasChanged();
        });
    }

    private void AnswerOffer(bool accept)
    {
        if (_session!.State.PendingOffer is not { } offer)
            return;
        if (accept)
        {
            var output = _session.Submit("accept-offer");
            _message = string.Join('\n', output.Lines);
            if (_session.State.Relations.Get(HumanNation, offer.ProposingNationId) != offer.ProposedRelationCode)
                return;
        }
        else
        {
            var output = _session.Submit("decline-offer");
            _message = _session.State.PendingOffer is null ? "Offer declined." : string.Join('\n', output.Lines);
            if (_session.State.PendingOffer is not null)
                return;
        }
        _answeredOfferTurn = _session.State.Calendar.TurnIndex;
    }

    private void AnswerPeace(bool accept)
    {
        var output = _session!.Submit(accept ? "peace-yes" : "peace-no");
        _message = string.Join('\n', output.Lines);
        RefreshSelection();
    }

    private sealed record MapTargetOrder(string Command, string Action, string Explanation, MapPiece? Carrier = null, string? Refusal = null);

    private MapTargetOrder? TargetOrder
    {
        get
        {
            if (_inspectList || _turnInProgress || _session!.IsGameOver || _selected is not { Kind: not "city", Moves: > 0 } force ||
                _inspected is not { } target || _stack.Length > 1)
                return null;
            if (IsEmbarkTarget(target))
            {
                var army = _session.State.ArmyById(force.Id)!;
                var fleet = _session.State.FleetById(target.Id)!;
                var refusal = ArmyTransportCapacity.Exceeds(army.TotalTroops, fleet.Ships, _session.Ruleset, SeatControl.Human)
                    ? "The army is too large for this fleet."
                    : null;
                return new($"embark-army {force.Id} {target.Id}", "Embark army",
                    $"Board {target.Id}. The army and fleet will spend their remaining moves.", target, refusal);
            }
            if (target.Nation == HumanNation || Math.Max(Math.Abs(force.X - target.X), Math.Abs(force.Y - target.Y)) > 1)
                return null;
            var state = _session.State;
            var rules = _session.Ruleset;
            var war = rules.Diplomacy.StateCodes.War;
            var atWar = state.Relations.Get(HumanNation, target.Nation) == war;
            // Probe the attack after the proposed declaration without changing the session.
            var battleState = !atWar && state.Relations.IndexOf(HumanNation) >= 0 && state.Relations.IndexOf(target.Nation) >= 0
                ? state with { Relations = state.Relations.WithRelation(HumanNation, target.Nation, war) }
                : state;
            (string? verb, CommandRejection? rejection) = (force.Kind, target.Kind) switch
            {
                ("army", "army") => ("attack-army", AttackLegality.Check(battleState, rules,
                    new AttackArmyCommand(HumanNation, force.Id, target.Id))),
                ("army", "city") => ("besiege-city", AttackLegality.Check(battleState, rules,
                    new BesiegeCityCommand(HumanNation, force.Id, target.Id))),
                ("fleet", "fleet") => ("attack-fleet", AttackLegality.Check(battleState, rules,
                    new AttackFleetCommand(HumanNation, force.Id, target.Id))),
                _ => (null, null)
            };
            if (verb is null)
                return null;
            var enemy = NationName(target.Nation);
            var action = target.Kind == "city" ? $"Besiege {PieceName(target)}" : $"Attack {enemy}";
            var consequence = atWar ? "The battle resolves immediately."
                : $"This order declares war on {enemy} and breaks any trade or alliance.";
            var combatRefusal = rejection?.Code == BesiegeCityRejections.AttackerHasNoStrength
                ? "This army has no siege strength."
                : rejection?.Message;
            return new($"{verb} {force.Id} {target.Id}", action, consequence, Refusal: combatRefusal);
        }
    }

    private void ResolveTargetOrder(string command)
    {
        if (TargetOrder is not { Refusal: null } target || target.Command != command)
            return;
        var before = _session!.State;
        var output = CaptureEvents(command, out var events);
        _message = string.Join('\n', output.Lines);
        if (output.Battles.Count > 0)
            AddReport(TurnReport.Build(_session, HumanNation, events, output.StrategicTimeline, before, target.Action));
        var boarded = target.Carrier is { } carrier && _session.State.FleetById(carrier.Id)?.CarriedArmyId == _selected?.Id;
        if (boarded)
            _selected = target.Carrier;
        RefreshSelection(resetMeter: boarded);
    }
}
