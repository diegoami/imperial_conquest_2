using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IC2.Web;

public partial class App
{
    private sealed record Campaign(string Id, string Title, string Brief);

    private static readonly Campaign[] Campaigns =
    [
        new("italy-500bc", "Italy, 500 BC",
            "Unite Italy as Rome or hold the peninsula against it. The Greek cities and Carthage contest the southern coast."),
        new("mediterranean-270bc", "Classical Mediterranean, 270 BC",
            "Rome has taken Tarentum. Carthage and Syracuse watch the Strait of Messina, where the Mamertines hold a foothold.")
    ];

    private readonly Dictionary<string, ResolvedScenario> _openings = new(StringComparer.Ordinal);
    private Campaign _campaign = Campaigns[0];
    private string _seat = "rome";
    private string HumanNation { get; set; } = "rome";
    private bool _loadingCampaigns = true;
    private bool _starting;
    private bool _realm;
    private bool _dockOpen = true;
    private string? _inspectingNation;
    private string? _warTarget;
    private bool _thumbnailPending;

    private ResolvedScenario? ChosenOpening => _openings.GetValueOrDefault(_campaign.Id);
    private IEnumerable<NationDefinition> Seats => ChosenOpening?.World.Nations.Where(nation =>
        nation.Id != ChosenOpening.Scenario.Barbarians?.NationId) ?? [];

    protected override async Task OnInitializedAsync()
    {
        const string root = "/ic2-data";
        try
        {
            var files = Campaigns.SelectMany(campaign => new[]
            {
                $"worlds/{campaign.Id}.json", $"worlds/{campaign.Id}.terrain.b64",
                $"rulesets/{campaign.Id}.json", $"scenarios/{campaign.Id}.json"
            });
            await Task.WhenAll(files.Select(async document =>
            {
                var data = await Http.GetByteArrayAsync($"data/{document}");
                var path = Path.Combine(root, document);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, data);
            }));
            var repository = GameDataRepository.Load(root);
            foreach (var campaign in Campaigns)
                _openings[campaign.Id] = repository.Resolve(campaign.Id);
            ChooseCampaign(Campaigns[0]);
            await RefreshSaves();
            _message = string.Empty;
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

    private void ChooseCampaign(Campaign campaign)
    {
        _campaign = campaign;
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
            if (!_openings.TryGetValue(campaign.Id, out var opening))
                continue;
            var world = opening.World;
            var terrain = world.Terrain.Decode(world.Width, world.Height).Select(code => checked((byte)code)).ToArray();
            var water = world.TileTypes.Where(tile => tile.PassableByFleets && !tile.PassableByArmies)
                .Select(tile => tile.Code).ToArray();
            await JS.InvokeVoidAsync("ic2Map.thumbnail", campaign.Id, world.Width, world.Height, terrain, water);
        }
    }

    private async Task Begin()
    {
        if (_starting || ChosenOpening is not { } opening || string.IsNullOrEmpty(_seat))
            return;

        _starting = true;
        _message = "Preparing the campaign…";
        try
        {
            StateHasChanged();
            await JS.InvokeVoidAsync("ic2.nextPaint");
            HumanNation = _seat;
            AttachSession(new GameSession(opening.World, opening.Ruleset, opening.Scenario, Seed, _seat));
            _writeAutoOnDraw = true;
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
        if (_mapReady)
            await JS.InvokeVoidAsync("ic2Map.destroy", _canvas);
        _session = null;
        _mapReady = false;
        _thumbnailPending = true;
        await RefreshSaves();
        _message = string.Empty;
    }

    private IEnumerable<MapPiece> AttentionForces => Forces.Where(piece => piece.Nation == HumanNation &&
        piece.Moves > 0 && (piece.Kind == "army"
            ? _turnStart?.ArmyById(piece.Id) is { } army && (army.X, army.Y, army.Moves) == (piece.X, piece.Y, piece.Moves)
            : _turnStart?.FleetById(piece.Id) is { } fleet && (fleet.X, fleet.Y, fleet.Moves) == (piece.X, piece.Y, piece.Moves)));

    private IEnumerable<CityState> EmptyProduction => _session!.State.Cities.Where(city => city.Owner == HumanNation &&
        !(_session.State.NationById(HumanNation)?.RecruitmentSlots.Any(slot => slot.TargetCityId == city.Id) ?? false) &&
        !_session.State.Fleets.Any(fleet => fleet.BuildCityId == city.Id && fleet.IsUnderConstruction) &&
        city.FortificationCode < (_session.Ruleset.CityOrders.Orders.FirstOrDefault(order => order.Id == "fortify")?.InProgressEncodingRadix ?? int.MaxValue));

    private void OpenRealm()
    {
        _report = null;
        _realm = true;
        _dockOpen = true;
        _inspectingNation = null;
        _warTarget = null;
    }

    private void OpenOrders()
    {
        _report = null;
        _realm = false;
        _dockOpen = true;
        _inspectingNation = null;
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
        _inspectingNation = id;
        _warTarget = null;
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
            return "Alliance";
        return relation == codes.Trade ? "Trade" : "Peace";
    }

    private void Diplomacy(string verb, string target)
    {
        if (_turnInProgress || _session!.IsGameOver || target != _inspectingNation ||
            _session.State.NationById(target) is not { Eliminated: false } || target == HumanNation)
            return;
        if (verb == "declare-war" && _warTarget != target)
        {
            _warTarget = target;
            return;
        }
        var output = _session.Submit($"{verb} {target}");
        _message = string.Join('\n', output.Lines);
        _warTarget = null;
    }
}
