using System.Text.Json;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace IC2.Web;

public partial class App
{
    private const string SavePath = "/ic2-web-campaign.json";
    private const long MaxImportBytes = 16 * 1024 * 1024;

    private sealed record CameraPreference(double X, double Y, double Scale);
    private sealed record SavePreferences(CameraPreference? Camera, string? SelectedId, string? SelectedKind, bool Realm,
        HashSet<ForcePosition>? TurnStartForces = null, int? TurnStartTreasury = null);
    private sealed record SaveSummary(string Campaign, int Slot, string Name, string Nation, int Turn, int Year, bool Battle = false);
    private sealed record StoredSave(SaveSummary Summary, string Text, SavePreferences? Preferences);

    private SaveSummary? _resume;
    private SaveSummary? _lastSafeSave;
    private GameState? _androidCheckpoint;
    private SaveSummary[] _slots = [];
    private SaveSummary[] _allSaves = [];
    private readonly string[] _slotNames = ["", "Slot 1", "Slot 2", "Slot 3"];
    private CameraPreference? _pendingCamera;
    private bool _saveMenu;
    private bool _settingsOnly;
    private bool _loadMenu;
    private bool _hasSave;
    private bool _writeAutoOnDraw;
    private bool _saveBusy;

    private async Task RefreshSaves()
    {
        var campaigns = Campaigns.Select(campaign => campaign.Id).ToArray();
        _resume = await JS.InvokeAsync<SaveSummary?>("ic2.saves.latest", (object)campaigns);
        if (_android)
            _lastSafeSave = await JS.InvokeAsync<SaveSummary?>("ic2.saves.latest", campaigns, 0);
        _slots = await JS.InvokeAsync<SaveSummary[]>("ic2.saves.list", _campaign.Id);
        _hasSave = _slots.Length != 0;
        for (var index = 1; index <= 3; index++)
            _slotNames[index] = _slots.FirstOrDefault(slot => slot.Slot == index)?.Name ?? $"Slot {index}";
    }

    private void OpenSaveMenu() => ShowCampaignMenu(settingsOnly: false);

    private void OpenSettingsMenu() => ShowCampaignMenu(settingsOnly: true);

    private void ShowCampaignMenu(bool settingsOnly)
    {
        _settingsOnly = settingsOnly;
        _saveMenu = true;
    }

    private void CloseSaveMenu() => _saveMenu = false;

    /// <summary>
    /// #2159: the start screen's load-only panel. It lists every campaign's saves in this browser, so a save
    /// of another campaign opens without starting a new game first.
    /// </summary>
    private async Task OpenLoadMenu()
    {
        var all = new List<SaveSummary>();
        foreach (var campaign in Campaigns)
            all.AddRange(await JS.InvokeAsync<SaveSummary[]>("ic2.saves.list", campaign.Id));
        _allSaves = [.. all];
        _loadMenu = true;
    }

    private void CloseLoadMenu() => _loadMenu = false;

    /// <summary>The campaign a save file belongs to, or null when the file names none.</summary>
    private static string? ScenarioIdOf(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.TryGetProperty(SaveFormat.PayloadField, out var payload) &&
            payload.TryGetProperty("scenarioId", out var scenario) ? scenario.GetString() : null;
    }

    /// <summary>
    /// #2159: import from the start screen, where no campaign is open. The file's own campaign is the one
    /// that opens; the in-game import still wants the open campaign to be the save's.
    /// </summary>
    private async Task ImportSaveFile(InputFileChangeEventArgs args)
    {
        if (_saveBusy)
            return;
        _saveBusy = true;
        try
        {
            await using var stream = args.File.OpenReadStream(MaxImportBytes);
            using var reader = new StreamReader(stream);
            var text = await reader.ReadToEndAsync();
            var scenarioId = ScenarioIdOf(text);
            var campaign = Campaigns.FirstOrDefault(candidate => candidate.Id == scenarioId) ??
                throw new InvalidOperationException(
                    $"This save belongs to '{scenarioId ?? "an unnamed campaign"}', which this build does not offer.");
            await RestoreGame(campaign, text, null, importing: true);
            _writeAutoOnDraw = !BattleVisible;
            _message = "Saved game imported.";
            if (BattleVisible)
                _battleMessage = _message;
        }
        catch (Exception error)
        {
            _message = $"Could not import the game. {error.Message}";
        }
        finally
        {
            _saveBusy = false;
        }
    }

    private async Task ChooseScheme(ChangeEventArgs arguments)
    {
        _scheme = arguments.Value?.ToString() ?? "";
        await JS.InvokeVoidAsync("ic2.scheme.put", _scheme);
    }

    private async Task QuitToStart()
    {
        if (_saveBusy)
            return;
        CloseSaveMenu();
        await ReturnToCampaigns();
    }

    private static string NativeSave(GameSession session)
    {
        File.Delete(SavePath);
        var output = session.Submit($"save {SavePath}");
        return File.Exists(SavePath) ? File.ReadAllText(SavePath) :
            throw new InvalidOperationException(string.Join(' ', output.Lines));
    }

    private async Task StoreSave(int slot, bool announce)
    {
        if (_session is not { IsGameOver: false } session || _saveBusy ||
            (slot == 0 && session.OpenTacticalBattle is not null))
            return;
        _saveBusy = true;
        try
        {
            var text = NativeSave(session);
            var preferences = new SavePreferences(null, _selected?.Id, _selected?.Kind, _realm, _turnStartForces, _turnStartTreasury);
            var state = session.State;
            var name = slot == 0 ? "Autosave" : _slotNames[slot].Trim();
            var summary = new SaveSummary(_campaign.Id, slot, name.Length > 0 ? name : $"Slot {slot}",
                NationName(HumanNation), state.Calendar.TurnIndex, state.Calendar.YearBc, session.OpenTacticalBattle is not null);
            var camera = _mapReady ? await JS.InvokeAsync<CameraPreference?>("ic2Map.readCamera", _canvas) : null;
            if (!ReferenceEquals(session, _session))
                return;
            await JS.InvokeVoidAsync("ic2.saves.put", new StoredSave(summary, text, preferences with { Camera = camera }));
            await RefreshSaves();
            if (announce)
                _message = _android ? "Saved on this device." : "Saved in this browser.";
        }
        catch (Exception error)
        {
            var location = _android ? "on this device" : "in this browser";
            _message = $"Could not save {location}. {error.Message}";
        }
        finally
        {
            _saveBusy = false;
        }
    }

    private Task Save() => StoreSave(1, true);
    private Task Reload() => LoadSlot(_slots.FirstOrDefault()?.Slot ?? 0, _campaign.Id);
    private string CheckpointLabel => _android ? "Last safe state" : "Autosave";
    private string CheckpointAction => _android ? "Recover last safe state" : "Load autosave";
    private Task ContinueOpening() => _resume is { } resume ? LoadSlot(resume.Slot, resume.Campaign) : Task.CompletedTask;
    private Task RecoverLastSafeSave() => _lastSafeSave is { } save ? LoadSlot(0, save.Campaign) : Task.CompletedTask;

    private async Task LoadSlot(int slot, string campaign)
    {
        if (_saveBusy)
            return;
        _saveBusy = true;
        try
        {
            var stored = await JS.InvokeAsync<StoredSave?>("ic2.saves.read", campaign, slot);
            if (stored is null)
                throw new InvalidOperationException("This slot has no saved campaign.");
            var entry = Campaigns.FirstOrDefault(candidate => candidate.Id == campaign) ??
                throw new InvalidOperationException("This campaign is unavailable.");
            await RestoreGame(entry, stored.Text, stored.Preferences, importing: false);
            _message = "Saved campaign reloaded.";
            if (BattleVisible)
                _battleMessage = _message;
        }
        catch (Exception error)
        {
            _message = $"Could not reload the campaign. {error.Message}";
        }
        finally
        {
            _saveBusy = false;
        }
    }

    private async Task RestoreGame(Campaign campaign, string text, SavePreferences? preferences, bool importing)
    {
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        if (!root.TryGetProperty(SaveFormat.VersionField, out var version) ||
            !root.TryGetProperty(SaveFormat.PayloadField, out var payload))
            throw new InvalidOperationException("Choose an Open Imperial Conquest save file.");
        if (importing && (!version.TryGetInt32(out var number) || number != SaveFormat.CurrentVersion))
            throw new InvalidOperationException($"This save file is from a different version. Choose a version {SaveFormat.CurrentVersion} save.");
        if (!payload.TryGetProperty("scenarioId", out var scenario) || scenario.GetString() != campaign.Id)
            throw new InvalidOperationException("This save belongs to a different campaign. Open that campaign before importing its save.");
        var opening = await LoadOpening(campaign);
        var save = SaveManager.Load(SavePath, text, opening.World, opening.Ruleset);
        var human = save.State.Nations.Where(nation => nation.Control == SeatControl.Human).ToArray();
        if (human.Length == 0)
            throw new InvalidOperationException("This save needs a player seat.");
        var session = new GameSession(opening.World, opening.Ruleset, opening.Scenario, save) { HumanBattles = _humanBattleMode, ComputerBattles = _computerMode, RepeatInterruptedTurn = RepeatTurn };
        var replaceMap = _mapReady && _campaign.Id != campaign.Id;
        var canvas = _canvas;
        if (replaceMap)
            _mapReady = false;
        _campaign = campaign;
        _seat = HumanNation = human.FirstOrDefault(nation => nation.Id == session.State.ActiveNationId)?.Id ?? human[0].Id;
        AttachSession(session, preferences);
        ViewActiveBattleSeat(session.OpenTacticalBattle);
        // Loading a named slot must not overwrite the recovery point until play resumes.
        if (_android && !importing)
            _androidCheckpoint = session.State;
        if (preferences is { } ui)
        {
            _selected = Pieces.FirstOrDefault(piece => piece.Id == ui.SelectedId &&
                piece.Kind == ui.SelectedKind && piece.Nation == HumanNation);
            if (_selected is { } piece)
                _moveMaximum = piece.Moves;
            _realm = ui.Realm;
            _pendingCamera = ui.Camera;
        }
        else
        {
            _pendingCamera = null;
        }
        if (session.OpenTacticalBattle is { } battle)
        {
            var openingFrames = session.InitialTacticalTimeline;
            _battlePlayback.Begin(openingFrames);
            _battlePlayback.Finish();
            _campaignAction = new CampaignAction(session);
            _actionLabel = "Field battle";
            UpdateTacticalDisplay(new SessionOutput([], false)
            {
                OpenBattleView = battle,
                TacticalTimeline = openingFrames,
            });
        }
        CloseSaveMenu();
        CloseLoadMenu();
        if (replaceMap)
            await JS.InvokeVoidAsync("ic2Map.destroy", canvas);
        await RefreshSaves();
    }

    private async Task ExportSave()
    {
        if (_session is not { IsGameOver: false } session || _saveBusy)
            return;
        _saveBusy = true;
        try
        {
            var exported = await JS.InvokeAsync<bool>("ic2.saves.download",
                $"{_campaign.Id}-turn-{session.State.Calendar.TurnIndex}.json", NativeSave(session));
            _message = exported ? "Saved game exported." : "Export cancelled.";
        }
        catch (Exception error)
        {
            _message = $"Could not export the game. {error.Message}";
        }
        finally
        {
            _saveBusy = false;
        }
    }

    private async Task ImportSave(InputFileChangeEventArgs args)
    {
        if (_saveBusy)
            return;
        _saveBusy = true;
        try
        {
            await using var stream = args.File.OpenReadStream(MaxImportBytes);
            using var reader = new StreamReader(stream);
            var text = await reader.ReadToEndAsync();
            await RestoreGame(_campaign, text, null, importing: true);
            _writeAutoOnDraw = !BattleVisible;
            _message = "Saved game imported.";
            if (BattleVisible)
                _battleMessage = _message;
        }
        catch (Exception error)
        {
            _message = $"Could not import the game. {error.Message}";
        }
        finally
        {
            _saveBusy = false;
        }
    }
}
