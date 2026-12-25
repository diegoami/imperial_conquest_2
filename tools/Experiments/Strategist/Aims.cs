namespace IC2.Experiments;

/// <summary>Whom to break next, and which town to take for it.</summary>
public sealed partial class Strategist
{
    private readonly Dictionary<string, string> _trainAim = new(StringComparer.Ordinal);
    private List<string> _aims = [];
    private string? _gather;
    private bool _busy;
    private string? _next;
    private CityFact? _prize;

    /// <summary>The enemy capital whose fall would end a whole nation now, the most towns for the least wall.</summary>
    private CityFact? Prize()
    {
        var best = _aims.Where(Hostile).Select(CapitalOf).Where(capital => capital is not null)
            .Select(capital => (Capital: capital!, Held: _cities.Values.Where(city => city.Owner == capital!.Owner).ToList()))
            .Where(entry => entry.Held.Count >= settings.PrizeTowns && Worn(entry.Capital) <= settings.PrizeWall && Ends(entry.Capital, _nations[entry.Capital.Owner].Unity, entry.Held))
            .OrderByDescending(entry => entry.Held.Count / (40_000.0 + Worn(entry.Capital))).ThenBy(entry => entry.Capital.Id, StringComparer.Ordinal)
            .Select(entry => entry.Capital).FirstOrDefault();
        if (best is not null && best.Id != _prize?.Id)
        {
            Say($"  prize: {best.Id} ({best.Defence}) would end {best.Owner}, unity {_nations[best.Owner].Unity}, {_nations[best.Owner].Cities} towns");
        }

        return best;
    }
    private string? _opening;
    private readonly Dictionary<string, double> _weights = new(StringComparer.Ordinal); // this turn's; cleared when a relation may have changed

    /// <summary>Whether we could stand one more enemy: our field strength against that of all we would then be at war with.</summary>
    private bool CanAfford(string nation)
    {
        if (settings.WarRatio <= 0 || Homes.Count() < 30)
        {
            return true;
        }

        var ours = Mine.Sum(army => (double)army.Field);
        var theirs = _armies.Values.Where(army => army.Nation == nation || Hostile(army.Nation)).Sum(army => (double)army.Field);
        return ours >= settings.WarRatio * theirs;
    }

    private bool MayOpenWar(int homes) => settings.OpenWars && homes >= 40 && Unity >= settings.HoldUnity
        && _nations.Values.Count(nation => Hostile(nation.Id) && !nation.Eliminated && nation.Cities > 6) < (Restless ? 4 : 3);
    private readonly HashSet<string> _lazy = new(StringComparer.Ordinal);
    private int _idleTurns;

    /// <summary>Many stacks have had nothing to do for some turns: time for the next war, the next wall or the next shore.</summary>
    private bool Restless => _idleTurns >= 4;

    private void CountIdle()
    {
        var stacks = Mine.Count(army => army.Siege >= 12_000);
        var lazy = Mine.Count(army => army.Siege >= 12_000 && _lazy.Contains(army.Id));
        _idleTurns = lazy >= 2 && lazy >= 0.35 * stacks ? Math.Min(_idleTurns + 1, 8) : Math.Max(_idleTurns - 1, 0);
    }

    /// <summary>
    /// The rivals whose towns lie among ours come first, those at war with us before the others, and the nation being broken stays the
    /// aim until it is gone. A rival nobody can march to ranks by its size, last.
    /// </summary>
    private void ChooseAims()
    {
        var homes = Homes.ToList();
        var shores = homes.SelectMany(home => _map.Shores(Tile(home))).ToHashSet();
        var before = _aims.FirstOrDefault();
        var ranked = new List<(double Score, string Id)>();
        foreach (var nation in _nations.Values.Where(nation => nation.Id != Me && !nation.Eliminated && nation.Cities > 0))
        {
            var towns = _cities.Values.Where(city => city.Owner == nation.Id).ToList();
            var reachable = towns.Where(town => _map.Shores(Tile(town)).Any(shores.Contains)).ToList();
            var beside = reachable.Count(town => homes.Any(home => Geography.Distance(home.X, home.Y, town.X, town.Y) <= 14));
            // Low unity: its towns come over in groups, and its capital ends it soon.
            var brittle = Math.Clamp((1200 - nation.Unity) / 600.0, 0.35, 1.4);
            var score = (Math.Min(beside, 10) * brittle * (Hostile(nation.Id) ? 3.0 : 20.0 / (20 + nation.Cities))) + (nation.Cities * (Hostile(nation.Id) ? 0.15 : 0.02));

            ranked.Add((nation.Id == before && beside > 0 ? score * 1.5 : score, nation.Id));
        }

        _aims = ranked.OrderByDescending(entry => entry.Score).ThenBy(entry => entry.Id, StringComparer.Ordinal).Select(entry => entry.Id).ToList();
        if (_aims.FirstOrDefault() != before && _aims.Count > 0)
        {
            Say($"  aim: {_aims[0]}, then {string.Join(' ', _aims.Skip(1).Take(3))}");
        }

        CountIdle();
        _weights.Clear();
        _opening = null;
        _next = _aims.FirstOrDefault(aim => !Hostile(aim) && _cities.Values.Any(city => city.Owner == aim && _map.Shores(Tile(city)).Any(shores.Contains)));
        _busy = !Restless && _aims.Take(3).Any(aim => Hostile(aim) && _cities.Values.Count(city => city.Owner == aim && _map.Shores(Tile(city)).Any(shores.Contains)) > 2);
        _prize = Prize();
        _gather = LastWall();
        SendTrains();
    }

    /// <summary>How much a town of this nation counts: the aim first, then those already at war with us.</summary>
    private double Weight(string nation) => _weights.TryGetValue(nation, out var known) ? known : _weights[nation] = Weigh(nation);

    private double Weigh(string nation)
    {
        var place = _aims.IndexOf(nation);
        var weight = place is >= 0 and < 5 ? 3.0 / (1 + place) : 0.6;
        if (Hostile(nation))
        {
            return weight;
        }

        // Every other nation is left in peace while there is work in the wars we have.
        if (!CanAfford(nation))
        {
            return 0;
        }

        return Unity >= settings.HoldUnity && nation == _next && (place == 0 || !_busy) ? Math.Max(weight, 1) : _busy ? 0 : weight * 0.05;
    }

    /// <summary>How many towns its fall should bring, by the public capture rules.</summary>
    private double Value(CityFact city, int strength)
    {
        var unity = _nations[city.Owner].Unity;
        var held = _cities.Values.Where(other => other.Owner == city.Owner).ToList();
        if (Ends(city, unity, held))
        {
            return held.Count;
        }

        var fall = unity - 15 >= 650 ? 0 : held.Count(other => other != city && !other.Capital && other.Loyalty < 65 && other.Defence < strength
            && Geography.Distance(other.X, other.Y, city.X, city.Y) < 9);
        return 1 + fall + (city.Capital ? 6 : 0);
    }

    /// <summary>A capital ends its nation at unity 400, at six other towns, or when no other town is far away; any town when fewer than six stay.</summary>
    private static bool Ends(CityFact city, int unity, List<CityFact> held) => city.Capital
        ? unity - 15 <= 400 || held.Count <= 7 || held.All(other => Geography.Distance(other.X, other.Y, city.X, city.Y) <= 10)
        : held.Count <= 6;

    /// <summary>
    /// The defence that is left once an assault or two have worn the town down. A capital counts five thirds until its loyalty is under 60,
    /// and every assault takes about three points of loyalty, so near that line one failed assault opens it.
    /// </summary>
    private static double Worn(CityFact city) => city.Capital && city.Loyalty is >= 60 and <= 64 ? city.Defence * 0.62 : city.Defence;

    /// <summary>A siege train: nearly all archers, whose strength against a town is out of proportion to what it costs.</summary>
    private static bool IsTrain(Stack army) => army.Units >= 9 && army.Siege >= 5.5 * army.Field;

    /// <summary>A capital whose fall should end its nation, with three stacks in reach that together can wear it down: all gather there.</summary>
    private string? LastWall()
    {
        foreach (var nation in _aims.Where(Hostile))
        {
            if (CapitalOf(nation) is not { } capital || (_nations[nation].Unity > settings.WallUnity && _nations[nation].Cities > 9 && !Restless))
            {
                continue;
            }

            var march = _map.MarchTo(Tile(capital));
            var near = Mine.Where(army => march[army.Tile] <= (capital.Id == _prize?.Id ? 160 : 90) && army.Siege >= 15_000).ToList();
            if (settings.WallTurns == 0 ? near.Count >= 2 && near.Sum(army => army.Siege) >= 1.6 * capital.Defence : Breaks(capital, near))
            {
                return capital.Id;
            }
        }

        return null;
    }

    /// <summary>
    /// Plays the siege ahead: every assault takes a twentieth off the town and about three points of loyalty, and costs the stack 6 percent
    /// of its men times defence over attack. True when one of the stacks gets in within the turns allowed.
    /// </summary>
    private bool Breaks(CityFact capital, List<Stack> stacks)
    {
        var strength = stacks.Select(army => (double)army.Siege).Order().ToArray();
        var bonus = capital.Loyalty >= 60 ? 5.0 / 3 : 1;
        var (bare, loyalty) = (capital.Defence / bonus, (double)capital.Loyalty);
        for (var turn = 0; turn < settings.WallTurns; turn++)
        {
            for (var i = 0; i < strength.Length; i++)
            {
                var defence = bare * (loyalty >= 60 ? 5.0 / 3 : 1);
                if (strength[i] > defence * 1.03)
                {
                    return true;
                }

                strength[i] *= 1 - Math.Min(0.15, 0.06 * defence / Math.Max(1, strength[i]));
                bare *= 0.955;
                loyalty -= 2.7;
            }
        }

        return false;
    }

    /// <summary>Each siege train gets one capital: the first of the aims it can march to and, once rested, take.</summary>
    private void SendTrains()
    {
        var taken = new HashSet<string>();
        foreach (var army in Mine.Where(IsTrain).OrderBy(army => !_trainAim.ContainsKey(army.Id)).ThenBy(army => army.Id, StringComparer.Ordinal).ToList())
        {
            string? choice = null;
            var candidates = _trainAim.TryGetValue(army.Id, out var old) ? _aims.Take(5).Prepend(old) : _aims.Take(5);
            foreach (var nation in candidates)
            {
                if (!taken.Contains(nation) && (Hostile(nation) || (nation == _aims[0] && Unity >= settings.HoldUnity)) && CapitalOf(nation) is { } capital
                    && Worn(capital) * (nation == old ? 0.75 : 0.95) < army.Rested && _map.MarchTo(Tile(capital))[army.Tile] < 200)
                {
                    choice = nation;
                    break;
                }
            }

            _trainAim.Remove(army.Id);
            if (choice is not null)
            {
                taken.Add(choice);
                _trainAim[army.Id] = choice;
                _goals[army.Id] = CapitalOf(choice)!.Id;
                if (choice != old)
                {
                    Say($"  train {army.Id} ({army.Rested} rested) goes for {CapitalOf(choice)!.Id} ({CapitalOf(choice)!.Defence})");
                }
            }
        }
    }
}
