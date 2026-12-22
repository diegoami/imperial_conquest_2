using IC2.Engine.Core;
using IC2.Engine.Presentation;
using IC2.Slice.Audio;
using IC2.Slice.Screens;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IC2.Web;

public partial class App
{
    private bool _soundEnabled = true;
    private TacticalPlaybackAudio? _battleAudio;

    /// <summary>Reads the stored preference once the page can call into JavaScript.</summary>
    private async Task LoadSoundPreference()
    {
        try
        {
            _soundEnabled = await JS.InvokeAsync<bool>("ic2Sound.enabled");
        }
        catch (JSException)
        {
            _soundEnabled = true;
        }
    }

    private async Task ChooseSound(ChangeEventArgs args)
    {
        _soundEnabled = args.Value?.ToString() == "On";
        await JS.InvokeVoidAsync("ic2Sound.setEnabled", _soundEnabled);
    }

    /// <summary>
    /// #2169: plays the desktop's cues for one submission (godot/Audio/SoundCues.cs), so the browser hears what
    /// the desktop plays: the human seat's own army and fleet steps, and every seat's battles, captures, failed
    /// sieges, sunk fleets and conquests. A displayed tactical battle sounds its exchanges instead.
    /// </summary>
    private async Task PlayCues(CampaignAction action, SessionOutput output)
    {
        var cues = SoundCues.ForEvents(action.Latest, _session!.State, output.TacticalTimeline);
        if (cues.Count == 0)
            return;
        try
        {
            await JS.InvokeVoidAsync("ic2Sound.play", cues);
        }
        catch (JSException)
        {
            // A browser that cannot play audio must not break the order.
        }
    }

    /// <summary>Submits one order outside a campaign action and plays its cues.</summary>
    private SessionOutput SubmitWithSound(Func<GameSession, SessionOutput> submit)
    {
        var action = new CampaignAction(_session!);
        var output = action.Submit(submit);
        _ = PlayCues(action, output);
        return output;
    }

    /// <summary>Undo drops what is still queued or playing, as the desktop's SoundPlayer.ResetAfterUndo does.</summary>
    private void StopSound()
    {
        try
        {
            _ = JS.InvokeVoidAsync("ic2Sound.stop");
        }
        catch (JSException)
        {
            // Audio is best effort.
        }
    }

    /// <summary>Routes the displayed exchanges of a tactical playback to the desktop's exchange cues.</summary>
    private void AttachBattleAudio(TacticalPlayback playback)
    {
        if (_battleAudio is not null)
            playback.ExchangeEntered -= _battleAudio.ExchangeEntered;
        _battleAudio = new TacticalPlaybackAudio(_session!.Ruleset, () => _soundEnabled, PlayTacticalCue);
        playback.ExchangeEntered += _battleAudio.ExchangeEntered;
    }

    private void PlayTacticalCue(TacticalAudioCue cue) => _ = PlayTacticalCueAsync(cue);

    private async Task PlayTacticalCueAsync(TacticalAudioCue cue)
    {
        try
        {
            await JS.InvokeVoidAsync("ic2Sound.play", new[] { cue.Key });
        }
        catch (JSException)
        {
            // As above: audio is best effort.
        }
    }
}
