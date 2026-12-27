using System.Globalization;
using IC2.Engine.Presentation;
using IC2.Slice.Screens;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace IC2.Web;

public partial class App
{
    private sealed record BattlePauseSettings(double Shot, double Attack);

    private BattlePauseSettings _battlePauses = new(0.1, 0.2);
    private TacticalPlayback _battlePlayback = new();
    private IReadOnlyList<TacticalBattleFrame> _queuedBattleOpening = [];
    private TacticalPresentationSnapshot? _playbackOpening;
    private bool _playbackStarted;
    private bool PlayingBattle => _playbackOpening is not null;
    private TacticalPresentationSnapshot? DisplayedBattle => PlayingBattle
        ? (_playbackStarted ? _battlePlayback.Snapshot : null) ?? _playbackOpening
        : _battleSnapshot;

    private void ResetBattlePlayback()
    {
        _battlePlayback = new TacticalPlayback();
        _battleAudio = null;
        _queuedBattleOpening = [];
        _playbackOpening = null;
        _playbackStarted = false;
    }

    private async Task ChangeBattlePause(ChangeEventArgs args, bool shot)
    {
        if (!double.TryParse(args.Value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
            return;
        _battlePauses = shot
            ? _battlePauses with { Shot = BattlePauses.SnapShot(seconds) }
            : _battlePauses with { Attack = BattlePauses.SnapAttack(seconds) };
        await JS.InvokeVoidAsync("ic2.battlePauses.put", _battlePauses);
    }

    private IReadOnlyList<TacticalBattleFrame> FramesBeforeResult(SessionOutput output)
    {
        if (output.EndedBattleReport is null || output.OpenBattleView is not { IsOver: false } next)
            return output.TacticalTimeline;

        var frames = output.TacticalTimeline;
        var nextBattleId = frames.LastOrDefault(frame => frame.After.View == next)?.BattleId;
        if (nextBattleId is null)
            return frames;
        _queuedBattleOpening = frames.Where(frame => frame.BattleId == nextBattleId).ToArray();
        return frames.TakeWhile(frame => frame.BattleId != nextBattleId).ToArray();
    }

    private async Task PlayBattleFrames(IReadOnlyList<TacticalBattleFrame> frames, bool rewound = false)
    {
        if (rewound)
            ResetBattlePlayback();
        if (frames.Count == 0)
            return;

        var playback = _battlePlayback;
        AttachBattleAudio(playback);
        _playbackOpening = frames[0].Before;
        try
        {
            var reducedMotion = await JS.InvokeAsync<bool>("ic2.battlePauses.reducedMotion");
            if (!ReferenceEquals(playback, _battlePlayback))
                return;
            playback.ShotDelay = reducedMotion || rewound ? 0 : _battlePauses.Shot;
            playback.AttackDelay = reducedMotion || rewound ? 0 : _battlePauses.Attack;
            playback.Begin(frames);
            _playbackStarted = true;
            if (!playback.IsPlaying)
                return;

            _focusBattle |= _battleSnapshot is null || _battleResult is not null;
            StateHasChanged();
            var previous = await JS.InvokeAsync<double>("ic2.battlePauses.frame");
            while (playback.IsPlaying && ReferenceEquals(playback, _battlePlayback))
            {
                var now = await JS.InvokeAsync<double>("ic2.battlePauses.frame");
                if (!ReferenceEquals(playback, _battlePlayback))
                    return;
                if (_demoBattlePaused)
                {
                    previous = now;
                    continue;
                }
                var elapsed = Math.Clamp((now - previous) / 1000, 0, 0.1);
                playback.Advance(_demoDisplay is null ? elapsed : elapsed * _demoBattlePercent / 100.0);
                previous = now;
                StateHasChanged();
            }
        }
        catch (JSException)
        {
            // A stopped browser animation must still reconcile to the completed session output.
        }
        finally
        {
            if (ReferenceEquals(playback, _battlePlayback))
            {
                playback.Finish();
                _playbackOpening = null;
                _playbackStarted = false;
            }
        }
    }

    private void SkipBattlePlayback() => _battlePlayback.Finish();

    private void BattleOverlayKey(KeyboardEventArgs key)
    {
        if (key.Key == "Escape" && PlayingBattle)
            SkipBattlePlayback();
    }
}
