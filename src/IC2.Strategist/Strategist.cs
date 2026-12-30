using System.Globalization;
using System.Text.Json.Nodes;
using IC2.Host.Observation;

namespace IC2.Experiments;

/// <summary>An army as the player tracks it during its turn.</summary>
internal sealed class Stack(ArmyRow row, int tile)
{
    public string Id { get; } = row.Id;

    public string Nation { get; } = row.Nation;

    public int Tile { get; set; } = tile;

    public int Moves { get; } = row.Moves;

    public int Morale { get; } = row.Morale;

    public int Troops { get; set; } = row.Troops;

    public int Units { get; set; } = row.Units;

    public int Supply { get; set; } = row.SupplyTons;

    public int Money { get; set; } = row.Money;

    public int Field { get; } = row.FieldStrength;

    public int Siege { get; } = row.SiegeStrength ?? 0;

    /// <summary>Its strength against a town once it is supplied and rested: morale rises by one a turn up to 70.</summary>
    public int Rested => Siege * 70 / Math.Max(1, Morale);
}

/// <summary>What was tuned. A run records these, so a result belongs to one set of numbers.</summary>
public sealed record StrategistSettings
{
    public double SiegeMargin { get; init; } = 1.1;

    public double AttackRatio { get; init; } = 1.25;

    public double AvoidRatio { get; init; } = 0.85;

    public int AvoidTiles { get; init; } = 11;

    /// <summary>Units at which a stack leaves its recruiting town.</summary>
    public int MarchUnits { get; init; } = 16;

    public int HoldUnity { get; init; } = 740;

    public int WallUnity { get; init; } = 520;

    /// <summary>Share of the debt limit that is borrowed.</summary>
    public double Credit { get; init; } = 0.8;

    /// <summary>Stacks go for a capital that ends its nation, across the sea too, whatever else there is to take; at least this many towns must come with it.</summary>
    public int PrizeTowns { get; init; } = 8;

    /// <summary>Strikes at such capitals under way at the same time.</summary>
    public int Strikes { get; init; } = 2;

    /// <summary>How many tiles of detour a crossing without a voyage is worth.</summary>
    public int Voyage { get; init; } = 40;

    /// <summary>Landmasses with fewer rival towns than this wait until little else is left.</summary>
    public int SmallShore { get; init; } = 3;

    /// <summary>Stacks that must stand at the shore before the first of them lands where we have none: one alone is lost.</summary>
    public int Muster { get; init; } = 4;

    /// <summary>From how many turns away a stack comes back for an army that is taking our towns.</summary>
    public int RaidTurns { get; init; } = 14;

    /// <summary>Battalions that go round for mercenaries at the same time.</summary>
    public int Recruiters { get; init; } = 1;

    /// <summary>Men at which a recruiter comes back as a stack.</summary>
    public int RecruiterMen { get; init; } = 45_000;

    /// <summary>How far, in march cost, it goes for the next offer.</summary>
    public int RecruiterReach { get; init; } = 120;

    /// <summary>For how many quarters the money at hand must carry a stack that the income does not.</summary>
    public int PayQuarters { get; init; } = 8;

    /// <summary>A stack that no tile in reach makes safe runs as far as it can.</summary>
    public bool Flee { get; init; } = true;

    /// <summary>No light infantry is recruited: a nation that cannot pay for heavy infantry now saves for it.</summary>
    public bool Quality { get; init; } = true;

    /// <summary>Recruiters take light infantry too.</summary>
    public bool LightMercs { get; init; } = true;

    /// <summary>Battalions of heavy infantry a nation with little credit buys before each ten of archers.</summary>
    public int PoorHeavy { get; init; } = 3;

    /// <summary>Most men in a stack. The rules allow 100,000, but no region feeds them, and a hungry stack is a quarter weaker and slower.</summary>
    public int StackMen { get; init; } = 100_000;

    /// <summary>The settings with some of them changed: "Name=value,Name=value".</summary>
    public StrategistSettings With(string changes)
    {
        var json = System.Text.Json.JsonSerializer.SerializeToNode(this)!.AsObject();
        foreach (var change in changes.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var (name, value) = (change.Split('=')[0], change.Split('=')[1]);
            json[name] = json.ContainsKey(name) ? JsonNode.Parse(value) : throw new ArgumentException($"There is no setting '{name}'.");
        }

        return System.Text.Json.JsonSerializer.Deserialize<StrategistSettings>(json)!;
    }

    /// <summary>Rival towns left on a landmass at which stacks leave it.</summary>
    public int Leftover { get; init; } = 8;
}

/// <summary>
/// An autonomous player for any nation (#2188). It carries what docs/strategy/classical-seleucid.md found, and works out from the map
/// and the seat's reads what that plan had written down by hand: whom to break next, where to cross the sea, what it can afford.
/// The parts: this file has the turn and the economy, Aims.cs the choice of enemies, March.cs what a stack does, Ferries.cs the sea.
/// </summary>
public sealed partial class Strategist(StrategistSettings settings, bool tactical = false, bool focusPlanning = false, bool reinforcements = false) : IPlayer
{
    private static readonly Dictionary<string, UnitFacts> Kinds = new(StringComparer.Ordinal)
    {
        ["light_infantry"] = new(15_000, 2, 1, 1, 20),
        ["archers"] = new(3_500, 4, 1, 3, 40),
        ["heavy_infantry"] = new(6_000, 20, 2, 1.5, 100),
        ["light_cavalry"] = new(7_000, 15, 3, 1, 60),
        ["heavy_cavalry"] = new(2_500, 30, 4, 1, 120),
    };

    private readonly Dictionary<string, CityFact> _cities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _goals = new(StringComparer.Ordinal);
    private readonly HashSet<string> _refusedOnce = new(StringComparer.Ordinal);
    private Seat _seat = null!;
    private Geography _map = null!;
    private Dictionary<int, CityFact> _townAt = [];
    private Dictionary<string, Stack> _armies = [];
    private Dictionary<string, NationRow> _nations = [];
    private NationView _own = null!;
    private List<MercenaryView> _offers = [];
    private Dictionary<string, int> _claimed = [];
    private HashSet<string> _reserved = [];
    private Dictionary<string, Stack> _before = [];
    private readonly SortedDictionary<string, int> _acts = new(StringComparer.Ordinal);
    private List<string> _held = [];
    private readonly List<(int Turn, int Tile)> _raids = []; // towns lost in the last turns
    private Dictionary<string, string> _dangers = [];
    private readonly Dictionary<string, string> _did = new(StringComparer.Ordinal);
    private int _hired;
    private Dictionary<string, string> _founders = []; // who held each town at the opening
    private int? _citiesSeq;
    private int _named;
    private int _recruited;
    private int _turn;
    private int _money;
    private int _debtLimit;
    private readonly Queue<(int Turn, int Limit, int Cities)> _recentLimits = new();
    private int _floor;

    private sealed record UnitFacts(int Size, int Price, int Pay, double Worth, int Weight);

    internal ArmyPreservation Preservation { get; init; }
    internal RecruitmentReserve ReservePolicy { get; set; }
    internal bool UseFocusV3 { get; set; }
    internal bool FocusPlanning { get; set; } = focusPlanning;

    private bool Reinforcements => FocusPlanning && reinforcements;

    private string Version => UseFocusV3 ? Preservation switch
    {
        ArmyPreservation.Conservative => "3-conservative-focus-v3",
        ArmyPreservation.Guarded => "3-guarded-focus-v3",
        _ => Guard ? "3-guard-focus-v3" : "3-focus-v3",
    } : Reinforcements ? "4-focus-v2" : FocusPlanning ? "3-focus-v2" : tactical ? "2-focus" : "2";

    public PlayerInfo Info => new("strategist", Version, settings.ToString());

    /// <summary>Where the reasons go, if anywhere: one line a decision.</summary>
    public TextWriter? Trace { get; set; }

    private string Me => _seat.NationId;

    private IEnumerable<Stack> Mine => _armies.Values.Where(army => army.Nation == Me);

    private IEnumerable<CityFact> Homes => _cities.Values.Where(city => city.Owner == Me);

    private int Unity => _own.Nation.Unity;

    public void Turn(Seat seat)
    {
        _seat = seat;
        Open();
        Diplomacy();
        Tax();
        Mobilize();
        Merge();
        ChooseAims();
        Recruit();
        Strikes();
        Recruiters();
        Ferry();
        Pay();
        _money = Status().You.Treasury;
        Solvency();
        Fortify();
        foreach (var id in MarchingOrder())
        {
            if (_armies.TryGetValue(id, out var army) && !_reserved.Contains(id))
            {
                March(army);
            }
        }

        ReadArmies();
        _held = [.. Homes.Select(home => home.Id)];
        _before = Mine.ToDictionary(army => army.Id, StringComparer.Ordinal);
        _dangers = Mine.ToDictionary(army => army.Id, army => $"{_did.GetValueOrDefault(army.Id, "-")}; enemies in 11: " + string.Join(' ', _armies.Values
            .Where(other => Hostile(other.Nation) && _map.Distance(other.Tile, army.Tile) <= 11).OrderByDescending(other => other.Field).Take(4)
            .Select(other => $"{other.Field}@{_map.Distance(other.Tile, army.Tile)}")), StringComparer.Ordinal);
        _did.Clear();
        var you = Status().You;
        if (_turn % 30 == 29)
        {
            Say("  acts: " + string.Join(' ', _acts.Select(act => $"{act.Key} {act.Value}")));
            _acts.Clear();
        }

        if (_turn % 6 == 0)
        {
            var near = _offers.Where(offer => _townAt.TryGetValue(_map.At(offer.X, offer.Y), out var town) && !Hostile(town.Owner)
                && Homes.Any(home => Geography.Distance(home.X, home.Y, offer.X, offer.Y) <= 12)).ToList();
            Say($"  offers near: {near.Count} with {near.Sum(offer => offer.Troops) / 1000}k men, sizes {string.Join(' ', near.Select(offer => offer.Troops).OrderDescending().Take(12))}");
        }

        Say($"turn {_turn}: {you.Cities} towns, treasury {you.Treasury} (limit -{_debtLimit}, {Net} a quarter), tax {_own.TaxRatePercent}, unity {you.Unity}, {Mine.Count()} stacks with "
            + $"{Mine.Sum(army => army.Troops) / 1000}k men, field {Mine.Sum(army => army.Field) / 1000}k, morale {(Mine.Any() ? (int)Mine.Average(army => army.Morale) : 0)}, hired {_hired / 1000}k of {_offers.Sum(offer => offer.Troops) / 1000 + (_hired / 1000)}k; aims {string.Join(' ', _aims.Take(4))}; war with "
            + string.Join(' ', _nations.Values.Where(nation => Hostile(nation.Id) && !nation.Eliminated).Select(nation => $"{nation.Id} {nation.Cities}/{nation.Unity}")));
    }

    // ---- reading ---------------------------------------------------------------------------------------------------------------

    private void Open()
    {
        _turn = Status().Calendar.TurnIndex;
        _own = _seat.Reads.Nation(_seat.Token, Me)!;
        _offers = [.. _own.Mercenaries];
        ReadCities();
        if (_founders.Count == 0)
        {
            _founders = _cities.Values.ToDictionary(city => city.Id, city => city.Owner, StringComparer.Ordinal);
        }

        _map ??= new Geography(_seat.Reads, _seat.Token, _cities.Values);
        _townAt = _cities.Values.ToDictionary(city => _map.At(city.X, city.Y));
        ReadNations();
        ReadArmies();
        _money = _own.Nation.Treasury;
        _debtLimit = _own.DebtLimit;
        if (ReservePolicy is RecruitmentReserve.UnderPressure or RecruitmentReserve.ProtectDefence)
        {
            while (_recentLimits.TryPeek(out var oldest) && oldest.Turn < _turn - 6)
                _recentLimits.Dequeue();
            _recentLimits.Enqueue((_turn, _debtLimit, _own.Nation.Cities));
        }
        _floor = -(int)(_debtLimit * settings.Credit);
        _claimed = [];
        _reserved = [];
        _hired = 0;
        _raids.RemoveAll(raid => raid.Turn < _turn - 5);
        foreach (var gone in _held.Where(id => _cities[id].Owner != Me).GroupBy(id => _cities[id].Owner, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            Say($"  towns lost to {gone.Key}: {string.Join(' ', gone)}");
            _raids.AddRange(gone.Select(id => (_turn, Tile(_cities[id]))));
        }

        CountLosses();
    }

    /// <summary>What the other nations did to our stacks since our last turn.</summary>
    private void CountLosses()
    {
        foreach (var (id, was) in _before)
        {
            var now = _armies.TryGetValue(id, out var army) ? army.Troops : 0;
            if (was.Troops - now >= 4_000)
            {
                var foe = _armies.Values.Where(other => Hostile(other.Nation)).OrderBy(other => _map.Distance(other.Tile, was.Tile)).ThenBy(other => other.Id, StringComparer.Ordinal).FirstOrDefault();
                Say($"  lost: {id} {was.Troops} to {now} men (field {was.Field}, siege {was.Siege}) at {_map.Spot(was.Tile)}"
                    + (foe is null ? "" : $"; nearest enemy {foe.Nation} {foe.Field} at {_map.Distance(foe.Tile, was.Tile)}") + $" | it did: {_dangers.GetValueOrDefault(id)}");
            }
        }
    }

    private CampaignStatusView Status() => _seat.Reads.Status(_seat.Token);

    private void ReadCities()
    {
        var table = _seat.Reads.CityTable(_seat.Token, new CityQuery(Compact: true, ChangedSinceSeq: _citiesSeq));
        foreach (var row in table.Rows!)
        {
            var city = CityFact.Parse(row);
            _cities[city.Id] = city;
            if (_map is not null)
            {
                _townAt[_map.At(city.X, city.Y)] = city;
            }
        }

        _citiesSeq = table.Seq;
    }

    private void ReadNations()
    {
        _nations = _seat.Reads.Nations(_seat.Token).ToDictionary(nation => nation.Id, StringComparer.Ordinal);
        _weights.Clear();
    }

    private void ReadArmies()
    {
        ForgetFormations();
        _armies = _seat.Reads.Armies(_seat.Token, null).Where(army => !army.Aboard)
            .ToDictionary(army => army.Id, army => new Stack(army, _map.At(army.X, army.Y)), StringComparer.Ordinal);
    }

    private int Tile(CityFact city) => _map.At(city.X, city.Y);

    private bool Hostile(string nation) => _nations.TryGetValue(nation, out var row) && row.RelationToYou == "war";

    private CityFact? CapitalOf(string nation) => _cities.Values.FirstOrDefault(city => city.Capital && city.Owner == nation);

    // ---- orders ----------------------------------------------------------------------------------------------------------------

    private bool Order(string verb, params (string Name, JsonNode? Value)[] arguments)
    {
        var json = new JsonObject();
        foreach (var (name, value) in arguments)
        {
            json[name] = value;
        }

        if (Guard && verb == "transfer-money" && json["via_fleet_id"] is null &&
            json["unit_id"] is JsonNode id && !TownInReach(id.ToString()))
            return false;

        var outcome = _seat.Order(verb, json);
        if (FocusPlanning && outcome.Accepted && verb is "join-units" or "hire-mercenary" or "join-armies" or "disband-unit")
            ForgetFormations();
        if (!outcome.Accepted && _refusedOnce.Add($"{verb} {outcome.Code}"))
        {
            Say($"  first refusal of {verb}: {outcome.Code} {outcome.Message}");
        }

        return outcome.Accepted;
    }

    /// <summary>Counts what the strong stacks do with their turns, for the trace.</summary>
    private void Tally(Stack army, string act)
    {
        _did[army.Id] = act;
        if (army.Siege >= 20_000)
        {
            _acts[act] = _acts.GetValueOrDefault(act) + 1;
        }
    }

    private void Say(string line) => Trace?.WriteLine(line);

    private string NewName() => "s" + (++_named).ToString(CultureInfo.InvariantCulture);

    // ---- the state -------------------------------------------------------------------------------------------------------------

    /// <summary>What a quarter brings, all bills paid.</summary>
    private int Net => _own.TaxIncome + _own.TaxBaseQuarterShare + _own.TradeIncome - _own.CityAndWealthUpkeep - _own.RecruitmentSlotUpkeep
        - _own.RegularsUpkeep - _own.MercenariesPay - _own.ShipUpkeep;

    /// <summary>Talents that can be spent now without the next two quarters leading below the credit line.</summary>
    private int Spare => _money - _floor + (2 * Math.Min(0, Net));

    // Use the current campaign aim even when the offer interrupts another nation's turn.
    public bool AcceptBattlePeace(string opponent, int unity) =>
        !RefuseOffer(opponent, unity);

    private bool RefuseOffer(string parties, int unity) =>
        _aims.Take(1).Any(aim => parties.Split(':').Contains(aim)) && unity >= settings.HoldUnity;

    private void Diplomacy()
    {
        foreach (var decision in Status().Decisions)
        {
            var refused = RefuseOffer(decision.Id, Unity);
            if (decision.Kind == "peace_treaty")
            {
                Order(refused ? "peace-no" : "peace-yes");
            }
            else
            {
                var good = decision.Text.Contains("trade", StringComparison.Ordinal) || decision.Text.Contains("peace", StringComparison.Ordinal);
                Order(good && !refused ? "accept-offer" : "decline-offer");
            }
        }

        if (_turn % 6 != 0)
        {
            return;
        }

        var partners = _nations.Values.Count(nation => nation.RelationToYou is "trade" or "alliance");
        foreach (var nation in _nations.Values.Where(nation => nation.RelationToYou == "peace" && !nation.Eliminated && !_aims.Take(3).Contains(nation.Id))
                     .OrderByDescending(nation => nation.Cities).ThenBy(nation => nation.Id, StringComparer.Ordinal))
        {
            if (partners >= 3)
            {
                break;
            }

            if (Order("propose-trade", ("nation_id", nation.Id)))
            {
                partners++;
            }
        }
    }

    /// <summary>
    /// High tax wears loyalty down slowly, low tax restores it. What must not happen: a town under loyalty 30 rebels, and when its nation is
    /// dead and more than seven of that nation's old towns are under 40, all of those leave at once and the nation is reborn. With more
    /// money than there is use for, low tax also feeds unity.
    /// </summary>
    private void Tax()
    {
        var homes = Homes.ToList();
        var rebirth = homes.GroupBy(city => _founders[city.Id], StringComparer.Ordinal)
            .Any(group => group.Key != Me && (!_nations.TryGetValue(group.Key, out var nation) || nation.Eliminated)
                && group.Count(city => city.Loyalty < 42) > 6 && group.Any(city => city.Loyalty < 37));
        var fragile = homes.Count(city => city.Loyalty < 33 && !city.Capital) > Math.Max(1, homes.Count / 40);
        var pressed = _money + (2 * Math.Min(0, Net)) < -0.8 * _debtLimit;
        var high = pressed ? Unity >= 520 && !rebirth : Unity >= 720 && !rebirth && !fragile && _money < 25_000;
        var rate = high ? 40 : 10;
        if (_own.TaxRatePercent != rate)
        {
            Order("set-tax", ("rate", rate));
        }
    }

    /// <summary>
    /// A seat below its debt limit falls. In the last turn before a bill that would lead there, the battalions that cost most for what they
    /// are worth are dismissed, one by one, until the bill can be paid.
    /// </summary>
    private void Solvency()
    {
        var short_ = (int)(-0.96 * _debtLimit) - (_money + Net);
        if (_turn % 6 != 5 || short_ <= 0)
        {
            return;
        }

        var dismissed = 0;
        foreach (var dear in new[] { true, false })
        {
            foreach (var army in Mine.OrderBy(army => army.Siege + army.Field).ThenBy(army => army.Id, StringComparer.Ordinal).ToList())
            {
                var units = _seat.Reads.Force(_seat.Token, army.Id)?.Units.Select((unit, index) => (Unit: unit, Index: index, Cost: unit.Troops / 200 * Kinds[unit.UnitTypeId].Pay
                    * (unit.Mercenary ? unit.Quality / 5.0 : 1))).OrderByDescending(entry => entry.Index).ToList() ?? [];
                foreach (var entry in units.Take(units.Count - 1).Where(entry => Kinds[entry.Unit.UnitTypeId].Pay > 1 == dear))
                {
                    if (short_ > 0 && Order("disband-unit", ("army_id", army.Id), ("unit_index", entry.Index)))
                    {
                        short_ -= (int)entry.Cost;
                        dismissed++;
                    }
                }
            }
        }

        if (dismissed > 0)
        {
            Say($"  {dismissed} battalions dismissed: treasury {_money}, {Net} a quarter");
            ReadArmies();
        }
    }

    /// <summary>Every ready slot becomes a unit, last slot first so that the numbers of the others stay.</summary>
    /// <remarks>Recruits in a town defend it and are safe there. One battalion alone outside is lost to the first enemy that passes, so they come
    /// out together, or when a stack waits for them, and never while an enemy that could destroy them is near.</remarks>
    private void Mobilize()
    {
        ReadArmies();
        foreach (var group in _own.Training.GroupBy(slot => slot.CityId, StringComparer.Ordinal))
        {
            var ready = group.Where(slot => slot.Ready).OrderByDescending(slot => slot.SlotIndex).ToList();
            var tile = Tile(_cities[group.Key]);
            // A ready recruit gets permanent quality 4 at week eight and 6 at week twelve.
            // Train the reserve fully unless the town needs immediate relief.
            if (Reinforcements && (_turn >= 20 || _own.Nation.Cities >= 30) && _turn < 468 && Mine.Any(a => a.Siege >= 12_000)
                && !_armies.Values.Any(a => Hostile(a.Nation) && _map.Distance(a.Tile, tile) <= 8))
            {
                ready.RemoveAll(slot => slot.StateCode < 24);
            }

            var soon = group.Count(slot => !slot.Ready && slot.StateCode >= slot.ReadyAtStateCode - 8);
            var field = ready.Sum(slot => (double)slot.Troops * Kinds[slot.UnitTypeId].Weight / 100 / 80 * 59);
            var company = Mine.Where(army => _map.Distance(army.Tile, tile) <= 2).Sum(army => army.Field);
            var foe = _armies.Values.Where(army => Hostile(army.Nation) && _map.Distance(army.Tile, tile) <= settings.AvoidTiles).Select(army => army.Field).DefaultIfEmpty(0).Max();
            if (ready.Count > 0 && ((foe > 0 && foe * 1.1 > field + company) || (ready.Count + soon < 5 && company == 0 && ready.Count < 4)))
            {
                continue;
            }

            Release(ready);
        }

        ReadArmies();
    }

    private void Release(List<TrainingView> ready)
    {
        foreach (var slot in ready)
        {
            Order("mobilize", ("slot", slot.SlotIndex), ("new_army_id", NewName()));
        }
    }

    private List<CityFact> RecruitingTowns()
    {
        var fit = Homes.Where(city => city.Walls >= 75 || city.Id == _own.CapitalCityId).ToList();
        var capital = fit.Where(city => city.Id == _own.CapitalCityId).ToList();
        if (Reinforcements && _own.Nation.Cities >= 60 && capital.Count > 0 && Unity >= settings.HoldUnity)
            return [ReinforcementTown(fit, capital[0])];

        return capital.Count > 0 ? capital : fit;
    }

    /// <summary>
    /// The next unit. Heavy infantry wins the field and archers take the towns; they come in batches, because units that are ready
    /// together become one stack. A poor nation gets smaller batches, and light infantry where heavy is out of reach.
    /// </summary>
    private string NextKind()
    {
        var rich = _debtLimit >= 15_000;
        (string Kind, int Count)[] batches = rich
            ? [("heavy_infantry", 10), ("archers", 22), ("heavy_infantry", 10), ("archers", 20), ("heavy_infantry", 8), ("archers", 20)]
            : [("heavy_infantry", settings.PoorHeavy), ("archers", 10), ("heavy_infantry", settings.PoorHeavy), ("archers", 10)];
        var number = _recruited;
        foreach (var (kind, count) in batches)
        {
            if (number < count)
            {
                return kind;
            }

            number -= count;
        }

        // From here on mobilization is the limit, and in a large nation every order takes the same share of it. Heavy infantry costs
        // most and is worth most: stacks are lost in the field.
        if (Reinforcements) return number % 3 == 0 ? "heavy_infantry" : "archers";
        return Spare > 5_000 ? number % 3 < 2 ? "heavy_infantry" : "archers"
            : number % 2 == 0 ? "heavy_infantry" : _money > 0 ? "light_infantry" : "archers";
    }

    // Estimate lost borrowing capacity using the reported limit, never the engine's exact wealth.
    // One average town per enemy or the last quarter's losses, bounded for small kingdoms.
    public static int CityLossReserve(int borrowingTarget, int cities, int enemies, int recentLosses, bool hasArmy,
        int quarterlyNet = 0)
    {
        if (!hasArmy || enemies == 0 || cities <= 0) return 0;
        var exposed = Math.Min(3, Math.Max(enemies, recentLosses));
        var target = Math.Min(borrowingTarget / 4, borrowingTarget * exposed / cities);
        // A projected surplus can offset this extra precaution, never fund extra spending.
        return Math.Max(0, target - Math.Max(0, quarterlyNet));
    }

    // Only the reported balance sheet and visible city counts enter this decision.
    public static bool UnderRecruitmentPressure(int treasury, int limit, int recentPeak,
        int losses, int net, int cities, int largestEnemy)
    {
        if (limit <= 0 || -2L * treasury < limit || cities <= 0 || largestEnemy <= 0) return false;
        return (losses > 0 && limit < recentPeak) || (net < 0 && largestEnemy >= 2L * cities);
    }

    private int RecruitmentBuffer()
    {
        if (ReservePolicy == RecruitmentReserve.None) return 0;
        var enemies = _nations.Values.Where(n => !n.Eliminated && Hostile(n.Id)).ToArray();
        var cities = _own.Nation.Cities;
        var reserve = CityLossReserve(-_floor, cities, enemies.Length, _raids.Count, Mine.Any(),
            ReservePolicy == RecruitmentReserve.CityLossAfterSurplus ? Net : 0);
        if (ReservePolicy is not (RecruitmentReserve.UnderPressure or RecruitmentReserve.ProtectDefence)) return reserve;

        var peak = _recentLimits.Max(entry => entry.Limit);
        var largest = enemies.Select(n => n.Cities).DefaultIfEmpty().Max();
        var active = reserve > 0 && UnderRecruitmentPressure(_money, _debtLimit, peak,
            _raids.Count, Net, cities, largest);
        Say($"  pressure: turn {_turn}, active={active}, treasury={_money}, limit={_debtLimit}, peak={peak}, losses={_raids.Count}, net={Net}, cities={cities}, largestEnemy={largest}");
        return active ? reserve : 0;
    }

    // D only considers orders that the normal budget permits and C would defer.
    // Distances are a proximity test, not a promise that a recruit can arrive in time.
    private string? RecruitmentException(CityFact origin)
    {
        if (ReservePolicy != RecruitmentReserve.ProtectDefence) return null;
        var then = _recentLimits.Peek().Cities;
        if (_own.Nation.Cities > then) return $"growth from={then} to={_own.Nation.Cities}";

        var source = Tile(origin);
        var shores = _map.Shores(source).ToHashSet();
        foreach (var home in Homes)
        {
            var tile = Tile(home);
            if (_map.Distance(source, tile) > 10) continue;
            foreach (var land in _map.Shores(tile).Where(shores.Contains))
            {
                int friendly = 0, enemy = 0;
                foreach (var army in _armies.Values)
                {
                    if (_map.Landmass(army.Tile) != land || _map.Distance(tile, army.Tile) > 10) continue;
                    if (army.Nation == Me) friendly = Math.Max(friendly, army.Field);
                    else if (Hostile(army.Nation)) enemy = Math.Max(enemy, army.Field);
                }
                if (enemy > friendly) return $"defence town={home.Id} enemy={enemy} friendly={friendly}";
            }
        }
        return null;
    }

    private void Recruit()
    {
        var towns = RecruitingTowns();
        if (towns.Count == 0)
        {
            return;
        }

        // A small nation cannot outgrow its bills in time, so what a recruit will cost each quarter counts from the start.
        var ahead = _debtLimit < 2_500 ? 3 : 0;
        var bills = 0;
        int Left() => _money - _floor + (ahead == 0 ? 2 * Math.Min(0, Net) : Math.Min(2, ahead) * Math.Min(0, Net - bills)) - (ahead == 3 ? bills : 0);
        var free = 40 - _seat.Reads.Nation(_seat.Token, Me)!.Training.Count;
        var reserve = RecruitmentBuffer();
        for (var i = 0; i < free; i++)
        {
            var kind = NextKind();
            var cost = Kinds[kind].Size / 200 * Kinds[kind].Price;
            if (settings.Quality && kind == "light_infantry")
            {
                kind = "heavy_infantry";
                cost = Kinds[kind].Size / 200 * Kinds[kind].Price;
            }

            if (settings.Quality && kind == "heavy_infantry" && Left() < cost && Mine.Sum(army => army.Troops) >= 25_000)
            {
                break; // it saves
            }

            if (kind == "heavy_infantry" && Left() < cost * (settings.Quality ? 1 : 2))
            {
                kind = "light_infantry";
                cost = Kinds[kind].Size / 200 * Kinds[kind].Price;
            }

            var remaining = Left() - cost - ahead * Kinds[kind].Size / 200 * Kinds[kind].Pay;
            if (remaining < 0) break;
            var origin = towns[_recruited / 20 % towns.Count];
            var reason = remaining < reserve ? RecruitmentException(origin) : null;
            if (remaining < reserve && reason is null)
            {
                Say($"  city-loss reserve: turn {_turn}, defer {kind}, price {cost}, remaining {remaining}, reserve {reserve}");
                break;
            }
            var accepted = Order("recruit-standing", ("city_id", origin.Id), ("unit_type_id", kind), ("troops", Kinds[kind].Size));
            if (reason != null)
                Say($"  reserve exception: turn {_turn} {reason} origin={origin.Id} price={cost} remaining={remaining} reserve={reserve} accepted={accepted}");
            if (!accepted) break;

            _money -= cost;
            bills += Kinds[kind].Size / 200 * Kinds[kind].Pay;
            _recruited++;
        }
    }

    /// <summary>Joins neighbours into one stack while the limits allow.</summary>
    private void Merge()
    {
        for (var again = true; again;)
        {
            again = false;
            var mine = Mine.OrderByDescending(army => army.Units).ThenBy(army => army.Id, StringComparer.Ordinal).ToList();
            foreach (var a in mine)
            {
                var b = _recruiters.Contains(a.Id) ? null : mine.FirstOrDefault(b => b != a && !_recruiters.Contains(b.Id) && _map.Distance(a.Tile, b.Tile) == 1 && a.Units + b.Units <= 20 && a.Troops + b.Troops <= settings.StackMen
                    && a.Units < settings.MarchUnits && b.Units < settings.MarchUnits);
                if (b is not null && Order("join-armies", ("army_id", a.Id), ("absorbed_army_id", b.Id)))
                {
                    ReadArmies();
                    again = true;
                    break;
                }
            }
        }
    }

    /// <summary>Two worn units of one kind become one, which frees a place in the stack.</summary>
    private void Consolidate(Stack army)
    {
        for (var tries = 0; tries < 12 && army.Units >= 8; tries++)
        {
            var units = _seat.Reads.Force(_seat.Token, army.Id)!.Units;
            var regular = units.Select((unit, index) => (Unit: unit, Index: index)).Where(entry => !entry.Unit.Mercenary)
                .OrderBy(entry => entry.Unit.Troops).ThenBy(entry => entry.Index).ToList();
            var pair = regular.SelectMany((a, i) => regular.Skip(i + 1).Select(b => (A: a, B: b)))
                .FirstOrDefault(p => p.A.Unit.UnitTypeId == p.B.Unit.UnitTypeId && p.A.Unit.Troops + p.B.Unit.Troops <= Kinds[p.A.Unit.UnitTypeId].Size);
            if (pair.A.Unit is null || !Order("join-units", ("army_id", army.Id),
                    ("unit_indexes", new JsonArray(Math.Min(pair.A.Index, pair.B.Index), Math.Max(pair.A.Index, pair.B.Index)))))
            {
                return;
            }

            army.Units--;
        }
    }

    /// <summary>Feeds the stack from the towns beside it: its own for nothing, a neutral one for a talent per five tons from its purse.</summary>
    private void Supply(Stack army)
    {
        var room = (army.Troops / 100) - army.Supply;
        foreach (var town in _map.Near(army.Tile).Select(tile => _townAt.GetValueOrDefault(tile)).Where(town => town is not null && town.Supply > 0 && !Hostile(town.Owner))
                     .OrderBy(town => town!.Owner != Me).ThenByDescending(town => town!.Supply).ToList())
        {
            if (room <= Math.Min(20, army.Troops / 400))
            {
                return;
            }

            var tons = Math.Min(room, town!.Supply);
            if (town.Owner != Me)
            {
                if (Spare < 1_000 || army.Supply * 100 > army.Troops / 2)
                {
                    return;
                }

                if (army.Money < (tons / 5) + 5 && Order("transfer-money", ("unit_id", army.Id), ("amount", (tons / 5) + 5 - army.Money)))
                {
                    army.Money += (tons / 5) + 5 - army.Money;
                }
            }

            if (Order("buy", ("army_id", army.Id), ("city_id", town.Id), ("tons", tons)))
            {
                army.Supply += tons;
                room -= tons;
                _cities[town.Id] = town with { Supply = town.Supply - tons };
                _townAt[Tile(town)] = _cities[town.Id];
            }
        }
    }

    /// <summary>Money that nothing else can use goes into walls, first where an enemy is near. A walled town also trains recruits.</summary>
    private void Fortify()
    {
        var budget = _money - 15_000;
        foreach (var town in Homes.Where(town => town.Walls < 90).Select(town => (Town: town, Danger: _armies.Values.Where(army => Hostile(army.Nation))
                         .Select(army => _map.Distance(army.Tile, Tile(town))).DefaultIfEmpty(99).Min()))
                     .Where(entry => entry.Danger is > 1 and <= 14).OrderBy(entry => entry.Danger).ThenBy(entry => entry.Town.Id, StringComparer.Ordinal).ToList())
        {
            var cost = 10 * town.Town.People;
            if (budget < cost)
            {
                return;
            }

            if (Order("order-city", ("city_id", town.Town.Id), ("order_id", "fortify"), ("points", Math.Min(10, 100 - town.Town.Walls))))
            {
                budget -= cost;
                _money -= cost;
            }
        }
    }

    /// <summary>Mercenaries beside the stack. They do not count toward mobilization; their pay comes from the army's purse.</summary>
    private void Hire(Stack army)
    {
        foreach (var offer in _offers.Where(offer => offer.Troops >= 1500 && Geography.Distance(offer.X, offer.Y, army.Tile % _map.Width, army.Tile / _map.Width) == 1)
                     .OrderByDescending(offer => offer.Troops * Kinds[offer.UnitTypeId].Worth).ToList())
        {
            var town = _townAt.GetValueOrDefault(_map.At(offer.X, offer.Y));
            var cost = offer.Troops * Kinds[offer.UnitTypeId].Pay / 1000 * offer.Quality;
            if (!settings.LightMercs && offer.UnitTypeId == "light_infantry")
            {
                continue;
            }

            if (town is null || Hostile(town.Owner) || army.Supply * 10_000L / Math.Max(1, army.Troops) < 15 || army.Units >= 20 || army.Troops + offer.Troops > settings.StackMen || cost + 100 > Math.Min(Spare, 1000))
            {
                continue;
            }

            if (army.Money < cost + 50)
            {
                var amount = Math.Min(1000, cost + 150 - army.Money);
                if (!Order("transfer-money", ("unit_id", army.Id), ("amount", amount)))
                {
                    return;
                }

                army.Money += amount;
                _money -= amount;
            }

            if (Order("hire-mercenary", ("army_id", army.Id), ("pool_slot", offer.SlotIndex)))
            {
                _hired += offer.Troops;
                army.Units++;
                army.Troops += offer.Troops;
                army.Money -= cost;
                _offers.Remove(offer);
            }
        }
    }

    /// <summary>Before the quarter ends every purse holds the mercenaries' pay; an empty one loses them.</summary>
    private void Pay()
    {
        if (_turn % 6 != 5)
        {
            return;
        }

        foreach (var army in Mine)
        {
            var due = _seat.Reads.Force(_seat.Token, army.Id)!.Units.Where(unit => unit.Mercenary)
                .Sum(unit => unit.Troops / 200 * Kinds[unit.UnitTypeId].Pay * unit.Quality / 5);
            if (due > 0 && army.Money < due + 20)
            {
                Order("transfer-money", ("unit_id", army.Id), ("amount", Math.Min(1000, due + 20 - army.Money)));
            }
        }
    }
}
