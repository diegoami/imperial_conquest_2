using IC2.Host.Abstractions;
using IC2.Host.Observation;

namespace IC2.Experiments;

/// <summary>
/// The public map as the seat reads it: march costs, landmasses and sea lanes. Everything the player knows about where things are is
/// worked out here, so that no town, coast or crossing is written into the player.
/// </summary>
public sealed class Geography
{
    public const int Far = 1 << 28;
    private const int MaximumStep = 4;

    private readonly byte[] _cost;
    private readonly bool[] _sea;
    private readonly bool[] _city;
    private readonly int[] _landmass;
    private readonly Dictionary<int, int[]> _marches = [];
    private readonly Dictionary<int, int[]> _lanes = [];

    public Geography(ICampaignSeatApi reads, string token, IEnumerable<CityFact> cities)
    {
        var first = reads.Map(token, 0, 0, 0, 0);
        (Width, Height) = (first.WorldWidth, first.WorldHeight);
        _cost = new byte[Width * Height];
        _sea = new bool[Width * Height];
        _city = new bool[Width * Height];
        _landmass = new int[Width * Height];
        for (var top = 0; top < Height; top += first.Height)
        {
            for (var left = 0; left < Width; left += first.Width)
            {
                Read(reads.Map(token, left, top, first.Width, first.Height));
            }
        }

        foreach (var city in cities)
        {
            _city[At(city.X, city.Y)] = true;
        }

        for (var tile = 0; tile < _landmass.Length; tile++)
        {
            if (_landmass[tile] == 0 && Walkable(tile))
            {
                Landmasses++;
                Flood(tile, Landmasses);
            }
        }
    }

    public int Width { get; }

    public int Height { get; }

    public int Landmasses { get; private set; }

    public int At(int x, int y) => (y * Width) + x;

    public (int X, int Y) Spot(int tile) => (tile % Width, tile / Width);

    public bool IsSea(int tile) => _sea[tile];

    public bool Walkable(int tile) => !_sea[tile] && !_city[tile];

    public int Landmass(int tile) => _landmass[tile];

    public static int Distance(int x1, int y1, int x2, int y2) => Math.Max(Math.Abs(x1 - x2), Math.Abs(y1 - y2));

    public int Distance(int a, int b) => Distance(a % Width, a / Width, b % Width, b / Width);

    public IEnumerable<int> Near(int tile)
    {
        var (x, y) = Spot(tile);
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if ((dx != 0 || dy != 0) && x + dx >= 0 && x + dx < Width && y + dy >= 0 && y + dy < Height)
                {
                    yield return tile + dx + (dy * Width);
                }
            }
        }
    }

    /// <summary>The landmasses an army can stand on beside this tile.</summary>
    public IEnumerable<int> Shores(int tile) => Near(tile).Where(Walkable).Select(Landmass).Distinct();

    /// <summary>March cost from every land tile to a tile beside the goal. Kept, because towns do not move.</summary>
    public int[] MarchTo(int goal) =>
        _marches.TryGetValue(goal, out var known) ? known : _marches[goal] = Search(Near(goal).Where(Walkable), Walkable, Far);

    /// <summary>The same for a goal that is gone next turn.</summary>
    public int[] MarchOnceTo(int goal) => Search(Near(goal).Where(Walkable), Walkable, Far);

    /// <summary>March cost from here to every land tile within reach of the limit.</summary>
    public int[] MarchFrom(int tile, int limit) => Search([tile], Walkable, limit);

    /// <summary>Sailing cost from every sea tile to this one.</summary>
    public int[] LaneTo(int seaTile) =>
        _lanes.TryGetValue(seaTile, out var known) ? known : _lanes[seaTile] = Search([seaTile], IsSea, Far);

    /// <summary>The cheapest crossing between two landmasses: where to board, where to land. The same tile when it touches both.</summary>
    public (int Board, int Land, int Cost)? Crossing(int from, int to, Func<int, int> boardPenalty, Func<int, int> landPenalty, int voyage)
    {
        var sources = new List<int>();
        var ends = new List<int>();
        for (var tile = 0; tile < _sea.Length; tile++)
        {
            if (!_sea[tile])
            {
                continue;
            }

            var (a, b) = (false, false);
            foreach (var near in Near(tile))
            {
                a |= _landmass[near] == from;
                b |= _landmass[near] == to;
            }

            if (a)
            {
                sources.Add(tile);
            }

            if (b)
            {
                ends.Add(tile);
            }
        }

        if (sources.Count == 0 || ends.Count == 0)
        {
            return null;
        }

        // One search from all boarding tiles at once, each starting at its own penalty, remembering which one it came from.
        var cost = new int[_sea.Length];
        var origin = new int[_sea.Length];
        Array.Fill(cost, Far);
        var queue = new PriorityQueue<int, int>();
        foreach (var tile in sources)
        {
            var penalty = boardPenalty(tile);
            if (penalty < Far && penalty < cost[tile])
            {
                (cost[tile], origin[tile]) = (penalty, tile);
                queue.Enqueue(tile, penalty);
            }
        }

        while (queue.TryDequeue(out var tile, out var so))
        {
            if (so > cost[tile])
            {
                continue;
            }

            foreach (var next in Near(tile))
            {
                if (_sea[next] && so + _cost[next] < cost[next])
                {
                    (cost[next], origin[next]) = (so + _cost[next], origin[tile]);
                    queue.Enqueue(next, cost[next]);
                }
            }
        }

        (int, int, int)? best = null;
        var least = Far;
        foreach (var tile in ends)
        {
            // A tile that touches both shores carries every stack beside it in one turn; any other lane one stack in three turns or more.
            var total = cost[tile] + landPenalty(tile);
            total += origin[tile] == tile ? 0 : voyage;
            if (cost[tile] < Far && total < least)
            {
                (least, best) = (total, (origin[tile], tile, total));
            }
        }

        return best;
    }

    private int[] Search(IEnumerable<int> starts, Func<int, bool> open, int limit)
    {
        var cost = new int[_cost.Length];
        Array.Fill(cost, Far);
        var rings = new List<int>[MaximumStep + 1];
        for (var i = 0; i < rings.Length; i++)
        {
            rings[i] = [];
        }

        var waiting = 0;
        foreach (var tile in starts)
        {
            cost[tile] = 0;
            rings[0].Add(tile);
            waiting++;
        }

        for (var so = 0; waiting > 0 && so <= limit; so++)
        {
            var ring = rings[so % rings.Length];
            for (var i = 0; i < ring.Count; i++)
            {
                var tile = ring[i];
                waiting--;
                if (cost[tile] != so)
                {
                    continue;
                }

                // Leaving a tile costs what the tile costs, both ways alike to within one tile.
                var next = so + _cost[tile];
                var (x, y) = (tile % Width, tile / Width);
                for (var dy = -1; dy <= 1; dy++)
                {
                    if (y + dy < 0 || y + dy >= Height)
                    {
                        continue;
                    }

                    for (var dx = -1; dx <= 1; dx++)
                    {
                        if (x + dx < 0 || x + dx >= Width)
                        {
                            continue;
                        }

                        var near = tile + dx + (dy * Width);
                        if (next < cost[near] && open(near))
                        {
                            cost[near] = next;
                            rings[next % rings.Length].Add(near);
                            waiting++;
                        }
                    }
                }
            }

            ring.Clear();
        }

        return cost;
    }

    private void Read(MapView view)
    {
        var names = view.Legend.ToDictionary(entry => entry[0], entry => entry[2..]);
        for (var row = 0; row < view.Rows.Count; row++)
        {
            for (var column = 0; column < view.Rows[row].Length; column++)
            {
                var name = names[view.Rows[row][column]];
                var tile = At(view.X + column, view.Y + row);
                _sea[tile] = name.Contains("sea", StringComparison.Ordinal);
                _cost[tile] = name switch
                {
                    "sea_rough" => 3,
                    "forest" => 2,
                    _ when name.Contains("river", StringComparison.Ordinal) || name.Contains("mount", StringComparison.Ordinal) => 4,
                    _ => 1,
                };
            }
        }
    }

    private void Flood(int start, int number)
    {
        var stack = new Stack<int>([start]);
        _landmass[start] = number;
        while (stack.TryPop(out var tile))
        {
            foreach (var near in Near(tile))
            {
                if (_landmass[near] == 0 && Walkable(near))
                {
                    _landmass[near] = number;
                    stack.Push(near);
                }
            }
        }
    }
}

/// <summary>What the compact city table says of one town.</summary>
public sealed record CityFact(
    string Id, string Owner, int X, int Y, int People, int Walls, int Loyalty, int Supply, int Defence, bool Capital)
{
    public static CityFact Parse(string row)
    {
        var cell = row.Split(',');
        int Number(int index) => int.TryParse(cell[index], out var number) ? number : 0;
        return new CityFact(cell[0], cell[1], Number(2), Number(3), Number(4), Number(5), Number(6), Number(7), Number(9), cell[10] == "1");
    }
}
