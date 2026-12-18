using IC2.Engine.Battle.Tactical;
using IC2.Engine.Presentation;

namespace IC2.Web;

internal sealed class WebBattleHistory
{
    private readonly List<string> _entries = [];
    private string? _battleId;
    private long _lastFrame;
    private TacticalBattleView? _lastView;

    public IReadOnlyList<string> Entries => _entries;
    public IReadOnlyList<string> ResultEntries { get; private set; } = [];

    public void Reset()
    {
        _entries.Clear();
        _battleId = null;
        _lastFrame = 0;
        _lastView = null;
        ResultEntries = [];
    }

    public void Apply(SessionOutput output, Func<string, string> nationName)
    {
        if (output.TacticalRewound)
            Reset();

        ResultEntries = [];
        if (output.EndedBattleReport is { } report)
        {
            var resultView = output.TacticalTimeline.LastOrDefault(frame => frame.After.View.IsOver &&
                ((frame.After.View.AttackerArmyId == report.WinnerArmyId && frame.After.View.DefenderArmyId == report.LoserArmyId) ||
                 (frame.After.View.DefenderArmyId == report.WinnerArmyId && frame.After.View.AttackerArmyId == report.LoserArmyId)))?.After.View
                ?? _lastView;
            ResultEntries = report.ExchangeLog.Select(item => Describe(item, resultView, nationName)).OfType<string>().ToArray();
        }

        foreach (var frame in output.TacticalTimeline)
        {
            if (_battleId != frame.BattleId)
            {
                _battleId = frame.BattleId;
                _lastFrame = 0;
                _entries.Clear();
            }
            if (frame.FrameId <= _lastFrame)
                continue;
            _lastFrame = frame.FrameId;
            _lastView = frame.After.View;
            if (Describe(frame.Event, frame.Before.View, nationName) is { } entry)
                _entries.Add(entry);
        }
    }

    private static string? Describe(TacticalEvent? item, TacticalBattleView? view, Func<string, string> nationName)
    {
        string Unit(int slot) => view is not null && slot >= 0 && slot < view.Slots.Count
            && !string.IsNullOrWhiteSpace(view.Slots[slot].Name) ? view.Slots[slot].Name : $"Unit {slot + 1}";
        string Side(int side) => view is null ? side == 0 ? "Attacker" : "Defender"
            : nationName(side == 0 ? view.AttackerNationId : view.DefenderNationId);

        return item switch
        {
            TacticalShotEvent shot => $"{Unit(shot.Shooter)} shoots at {Unit(shot.Target)}. Troop losses {shot.Loss:N0}.",
            TacticalMeleeEvent melee => $"{Unit(melee.Attacker)} attacks {Unit(melee.Defender)}. " +
                $"Attacker losses {melee.AttackerLoss:N0}. Defender losses {melee.DefenderLoss:N0}.",
            TacticalRoutedEvent routed => $"{Unit(routed.Slot)} routed.",
            TacticalCascadeRemovedEvent removed => $"{Unit(removed.Slot)} left the battle after a nearby rout.",
            TacticalSurrenderedEvent surrendered => $"{Side(surrendered.Side)} surrendered.",
            TacticalComputerGeneralEvent general => $"Computer general for {Side(general.Side)} turned {(general.On ? "on" : "off")}.",
            TacticalCapReachedEvent => "The half-round limit was reached.",
            _ => null
        };
    }
}
