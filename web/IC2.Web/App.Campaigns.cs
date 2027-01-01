using System.Net.Http.Json;
using IC2.Engine.Diplomacy;
using IC2.Engine.Model;
using IC2.Engine.Movement;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using IC2.Experiments;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IC2.Web;

public partial class App
{
    private const string CampaignDataRoot = "/ic2-data";
    private sealed record CampaignSeat(string Id, string Name);
    private sealed record CampaignPreview(int Width, int Height, byte[] Terrain);
    private sealed record CampaignCatalog(Campaign[] Campaigns);
    private sealed record Campaign(string Id, string Title, string Brief, string WorldId, string RulesetId,
        string TerrainFile, CampaignSeat[]? Seats = null, CampaignPreview? Preview = null);

    private readonly Dictionary<string, ResolvedScenario> _openings = new(StringComparer.Ordinal);
    private Campaign[] Campaigns { get; set; } = [];
    private Campaign _campaign = default!;
    private string _seat = "rome";
    private string HumanNation { get; set; } = "rome";
    private bool _loadingCampaigns = true;
    private bool _starting;
    private string _pair = "";
    private bool _jointAlliance;
    private bool _realm;
    private bool _dockOpen = true;
    private string? _inspectingNation;
    private (GameState State, string Verb, string Target, string Warning)? _diplomacyConfirmation;
    private bool _thumbnailPending;
    private ComputerBattleMode _computerMode = ComputerBattleMode.Formula;
    private string _repeatMode = "default";
    private bool? RepeatTurn => _repeatMode switch { "on" => true, "off" => false, _ => null };

    private void ApplyComputerRules()
    {
        if (_session is null || DemoActive) return;
        _session.ComputerBattles = _computerMode;
        _session.RepeatInterruptedTurn = RepeatTurn;
    }
    private HumanBattleMode _humanBattleMode = HumanBattleMode.Tactical;

    private IReadOnlyList<CampaignSeat> Seats => _campaign?.Seats ?? [];

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _android = await JS.InvokeAsync<bool>("ic2.isAndroid");
            if (_android)
            {
                var delay = await JS.InvokeAsync<int>("ic2.mapDelay.read");
                if (Array.IndexOf(MapTurnDelays, delay) >= 0)
                    _mapTurnDelay = delay;
            }
            var catalog = await Http.GetFromJsonAsync<CampaignCatalog>("data/campaign-catalog.json")
                ?? throw new InvalidOperationException("The campaign catalog is unavailable.");
            Campaigns = catalog.Campaigns;
            _research = await Http.GetFromJsonAsync<CampaignResearch>("data/strategist-research.json") ?? new([], []);
            ChooseCampaign(Campaigns[0]);
            _humanBattleMode = ParseBattleMode(await JS.InvokeAsync<string>("ic2.battleMode.read"));
            _battlePauses = await JS.InvokeAsync<BattlePauseSettings>("ic2.battlePauses.read");
            await RefreshSaves();
            _message = string.Empty;
            if (await JS.InvokeAsync<bool>("ic2.autoStartDemo"))
                await StartDemo();
        }
        catch (Exception error)
        {
            _message = $"Could not load the campaigns. {error.Message}";
        }
        finally
        {
            _loadingCampaigns = false;
        }
    }

    private async Task<ResolvedScenario> LoadOpening(Campaign campaign)
    {
        if (_openings.TryGetValue(campaign.Id, out var cached))
            return cached;

        string[] files =
        [
            $"worlds/{campaign.WorldId}.json", $"worlds/{campaign.TerrainFile}",
            $"rulesets/{campaign.RulesetId}.json", $"scenarios/{campaign.Id}.json"
        ];
        await Task.WhenAll(files.Select(async file =>
        {
            var path = Path.Combine(CampaignDataRoot, file);
            if (File.Exists(path))
                return;
            var data = await Http.GetByteArrayAsync($"data/{file}");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, data);
        }));
        return _openings[campaign.Id] = GameDataRepository.Load(CampaignDataRoot).Resolve(campaign.Id);
    }

    private void ChooseCampaign(Campaign campaign)
    {
        _campaign = campaign;
        _pair = "";
        _jointAlliance = false;
        _seat = Seats.FirstOrDefault(nation => nation.Id == "rome")?.Id ?? Seats.FirstOrDefault()?.Id ?? string.Empty;
        _thumbnailPending = true;
    }

    private async Task RenderThumbnails()
    {
        if (!_thumbnailPending)
            return;
        _thumbnailPending = false;
        foreach (var campaign in Campaigns)
        {
            if (campaign.Preview is { } preview)
            {
                await JS.InvokeVoidAsync("ic2Map.thumbnail", campaign.Id, preview.Width, preview.Height,
                    preview.Terrain, new[] { 0 });
                continue;
            }
            if (!_openings.TryGetValue(campaign.Id, out var opening))
                continue;
            var world = opening.World;
            var terrain = world.Terrain.Decode(world.Width, world.Height).Select(code => checked((byte)code)).ToArray();
            var water = world.TileTypes.Where(tile => tile.PassableByFleets && !tile.PassableByArmies)
                .Select(tile => tile.Code).ToArray();
            await JS.InvokeVoidAsync("ic2Map.thumbnail", campaign.Id, world.Width, world.Height, terrain, water);
        }
    }

    private string PairName(CampaignPair pair) =>
        string.Join("–", new[] { pair.First, pair.Second }.Select(id =>
            Campaigns.Single(campaign => campaign.Id == DemoScenario).Seats!.Single(seat => seat.Id == id).Name));

    private Task Begin() => BeginCampaign(string.IsNullOrEmpty(_pair) ? null : CampaignPair.Find(_pair), _jointAlliance);

    private Task BeginJoint(JointCampaignStart start)
    {
        ChooseCampaign(Campaigns.Single(campaign => campaign.Id == DemoScenario));
        return BeginCampaign(CampaignPair.Find(start.Pair), joint: true, start.Seed);
    }

    private async Task BeginCampaign(CampaignPair? pair, bool joint, ulong? fixedSeed = null)
    {
        if (_starting || string.IsNullOrEmpty(_seat))
            return;

        _starting = true;
        _message = "Preparing the campaign…";
        try
        {
            StateHasChanged();
            await JS.InvokeVoidAsync("ic2.nextPaint");
            var opening = await LoadOpening(_campaign);
            HumanNation = _seat;
            ulong? seed = _campaign.Id is "italy-500bc" or "mediterranean-270bc" ? Seed : null;
            if (pair is not null)
                seed = fixedSeed ?? (ulong)Random.Shared.NextInt64(1, int.MaxValue);
            var scenario = pair?.Playable(opening.Scenario) ?? opening.Scenario;
            var session = new GameSession(opening.World, opening.Ruleset, scenario, seed, pair is null ? _seat : null,
                humanBattles: _humanBattleMode, pair: pair, jointAlliance: pair is not null && joint)
            {
                ComputerBattles = fixedSeed is null ? _computerMode : ComputerBattleMode.Formula,
                RepeatInterruptedTurn = fixedSeed is null ? RepeatTurn : true,
            };
            if (pair is not null)
                HumanNation = session.State.NationById(session.State.ActiveNationId)?.Control == SeatControl.Human
                    ? session.State.ActiveNationId : pair.First;
            AttachSession(session);
            _writeAutoOnDraw = !await OpenStartingBattle();
            _message = string.Empty;
        }
        catch (Exception error)
        {
            _message = $"Could not start the campaign. {error.Message}";
        }
        finally
        {
            _starting = false;
        }
    }

    private async Task ReturnToCampaigns()
    {
        PauseDemo();
        _startDemoOnDraw = false;
        var destroyMap = _mapReady;
        var canvas = _canvas;
        _session = null;
        ResetBattleFlow();
        _mapReady = false;
        _thumbnailPending = true;
        if (destroyMap)
            await JS.InvokeVoidAsync("ic2Map.destroy", canvas);
        await RefreshSaves();
        _message = string.Empty;
    }

    private static HumanBattleMode ParseBattleMode(string? mode) =>
        mode == nameof(HumanBattleMode.Instant) ? HumanBattleMode.Instant : HumanBattleMode.Tactical;

    private async Task ChooseBattleMode(ChangeEventArgs args)
    {
        _humanBattleMode = ParseBattleMode(args.Value?.ToString());
        if (_session is { } session)
            session.HumanBattles = _humanBattleMode;
        await JS.InvokeVoidAsync("ic2.battleMode.put", _humanBattleMode.ToString());
    }

    private readonly record struct ForcePosition(string Kind, string Id, int X, int Y, int Moves);
    private HashSet<ForcePosition> _turnStartForces = [];
    private int _turnStartTreasury;
    private int CurrentTreasury => _session!.State.NationById(HumanNation)!.Treasury;

    private static HashSet<ForcePosition> TurnStartForces(GameState state) =>
        state.Armies.Select(army => new ForcePosition("army", army.Id, army.X, army.Y, army.Moves))
            .Concat(state.Fleets.Select(fleet => new ForcePosition("fleet", fleet.Id, fleet.X, fleet.Y, fleet.Moves)))
            .ToHashSet();

    private IEnumerable<MapPiece> AttentionForces => Forces.Where(piece => piece.Nation == HumanNation &&
        piece.Moves > 0 && _turnStartForces.Contains(new(piece.Kind, piece.Id, piece.X, piece.Y, piece.Moves)));

    private string AttentionForceLabel(MapPiece piece)
    {
        var site = MapLocations.NearbyCity(_session!.State, piece.Nation, new GridPoint(piece.X, piece.Y));
        var location = site is null
            ? $"at ({piece.X}, {piece.Y})"
            : $"{((site.X, site.Y) == (piece.X, piece.Y) ? "at" : "near")} {site.Name}";
        return $"{PieceName(piece)} {location} · {piece.Moves} moves";
    }

    private IEnumerable<CityState> EmptyProduction => _session!.State.Cities.Where(city => city.Owner == HumanNation &&
        !(_session.State.NationById(HumanNation)?.RecruitmentSlots.Any(slot => slot.TargetCityId == city.Id) ?? false) &&
        !_session.State.Fleets.Any(fleet => fleet.BuildCityId == city.Id && fleet.IsUnderConstruction) &&
        city.FortificationCode < (_session.Ruleset.CityOrders.Orders.FirstOrDefault(order => order.Id == "fortify")?.InProgressEncodingRadix ?? int.MaxValue));

    private void OpenRealm()
    {
        CancelLanding();
        CloseReport();
        _realm = true;
        _dockOpen = true;
        _inspectingNation = null;
        _diplomacyConfirmation = null;
    }

    private void OpenOrders()
    {
        CloseReport();
        _realm = false;
        _dockOpen = true;
        _inspectingNation = null;
    }

    private void SubmitTaxation(string command)
    {
        if (!_realm || _reportOpen || _turnInProgress || _session!.IsGameOver ||
            _session.State.ActiveNationId != HumanNation)
            return;
        var result = _session.Submit(command);
        _message = string.Join('\n', result.Lines);
    }

    private void ChooseCity(CityState city) => InspectPiece(new MapPiece("city", city.Id, city.Owner, city.X, city.Y, 0), true);
    private Task ShowCity(CityState city) => ShowPiece(new MapPiece("city", city.Id, city.Owner, city.X, city.Y, 0));
    private async Task ShowPiece(MapPiece piece)
    {
        InspectPiece(piece, true);
        await JS.InvokeVoidAsync("ic2Map.jump", _canvas, piece.X, piece.Y);
    }

    private void OpenNation(string id)
    {
        _inspectingNation = _inspectingNation == id ? null : id;
        _diplomacyConfirmation = null;
    }

    private async Task ShowNationCapital(string nationId)
    {
        if (_turnInProgress || !_realm || _reportOpen ||
            _session!.State.NationById(nationId)?.CapitalCityId is not { } capitalId ||
            _session.State.CityById(capitalId) is not { } capital)
            return;
        await JS.InvokeVoidAsync("ic2Map.jump", _canvas, capital.X, capital.Y);
    }

    private void ToggleDock() => _dockOpen = !_dockOpen;
    private void CloseDock() => _dockOpen = false;
    private static string ForceCount(int count, string singular, string plural) => $"{count} {(count == 1 ? singular : plural)}";

    private string RelationTo(string id)
    {
        var relation = _session!.State.Relations.Get(HumanNation, id);
        var codes = _session.Ruleset.Diplomacy.StateCodes;
        if (relation == codes.War)
            return "At war";
        if (relation == codes.Alliance)
            return CampaignPair.Protects(_session.State, HumanNation, id) ? "Joint alliance" : "Alliance";
        return relation == codes.Trade ? "Trade" : "Peace";
    }

    private GameState PreviewDeclaration(GameState state, string target) =>
        state.Relations.IndexOf(HumanNation) >= 0 && state.Relations.IndexOf(target) >= 0 &&
        state.NationById(target) is { Eliminated: false }
            ? RelationTransitions.DeclareWar(state, _session!.Ruleset, HumanNation, target)
            : state;

    private string DescribeDeclaration(GameState before, GameState after, string target) =>
        DescribeNewWars(before, after, target) ?? "War declaration is unavailable.";

    private string? AllianceWarWarning(string command)
    {
        var session = _session!;
        var draft = session.BeginDialogEdit(DialogEditKind.Diplomacy);
        return draft.Stage(command).Accepted ? DescribeNewWars(session.State, draft.WorkingState) : null;
    }

    private string? DescribeNewWars(GameState before, GameState after, string? target = null)
    {
        var codes = _session!.Ruleset.Diplomacy.StateCodes;
        var enemies = after.Relations.NationIds
            .Where(id => before.Relations.Get(HumanNation, id) != codes.War && after.Relations.Get(HumanNation, id) == codes.War)
            .OrderByDescending(id => id == target).ToArray();
        if (enemies.Length == 0)
            return null;

        var treaties = enemies.Select(id => (Id: id, Relation: before.Relations.Get(HumanNation, id)))
            .Where(entry => entry.Relation == codes.Trade || entry.Relation == codes.Alliance)
            .Select(entry => $"{(entry.Relation == codes.Trade ? "trade" : "the alliance")} with {NationName(entry.Id)}").ToArray();
        var declaration = $"This declares war on {JoinWithAnd(enemies.Select(NationName).ToArray())}.";
        return treaties.Length == 0 ? declaration : $"{declaration} It ends {JoinWithAnd(treaties)}.";
    }

    private static string JoinWithAnd(string[] items) => items.Length == 1 ? items[0]
        : $"{string.Join(", ", items[..^1])} and {items[^1]}";

    private void Diplomacy(string verb, string target)
    {
        if (_turnInProgress || _session!.IsGameOver || target != _inspectingNation ||
            _session.State.NationById(target) is not { Eliminated: false } || target == HumanNation)
            return;
        var state = _session.State;
        if (_diplomacyConfirmation is not { } choice || choice.Verb != verb || choice.Target != target ||
            !ReferenceEquals(choice.State, state))
        {
            var warning = verb switch
            {
                "declare-war" => DescribeDeclaration(state, PreviewDeclaration(state, target), target),
                "propose-alliance" => AllianceWarWarning($"{verb} {target}"),
                _ => null
            };
            if (warning is not null)
            {
                _diplomacyConfirmation = (state, verb, target, warning);
                return;
            }
        }
        var output = _session.Submit($"{verb} {target}");
        _message = string.Join('\n', output.Lines);
        _diplomacyConfirmation = null;
    }
}
