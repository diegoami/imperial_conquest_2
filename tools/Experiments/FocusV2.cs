using Piece = IC2.Host.Observation.BattleUnitView;

namespace IC2.Experiments;

public sealed partial class FocusGeneral
{
    private static int Gap(int x, int y, Piece p) => Math.Max(Math.Abs(p.X - x), Math.Abs(p.Y - y));
    private static int Distance(Piece a, Piece b) => Gap(a.X, a.Y, b);
    private static bool Bow(Piece u) => u.UnitTypeId == "archers";
    private static bool Armoured(Piece u) => u.UnitTypeId is "heavy_infantry" or "heavy_cavalry";
    private static double Strength(Piece u) => u.Troops * (10.0 * u.Quality + u.Morale);

    // Prioritise finishing a rout. Each rout cuts morale across the opposing army.
    private static double Fragility(Piece u) => (u.Morale <= 40 ? 2.0 : 1.0) / u.Troops;
    private static double Vulnerability(Piece u) => u.UnitTypeId switch
    {
        "heavy_infantry" => 2, "heavy_cavalry" => 4, "light_cavalry" => 15, _ => 18,
    };

    private static void PlayV2(bool placing, bool attacking, int clock, int width, int height, int home,
        Func<IReadOnlyList<Piece>> read, Action<Order> send)
    {
        var side = attacking ? "attacker" : "defender";
        var start = read();
        var own = start.Where(u => u.Side == side).ToArray();
        int Depth(int y) => attacking ? y : height - 1 - y;
        if (placing)
        {
            // Deploy a short front. Leave archers behind it and cavalry on the open wing.
            foreach (var u in own.OrderByDescending(Armoured).ThenByDescending(Strength))
            {
                var occupied = read();
                var row = Bow(u) ? 0 : u.UnitTypeId.EndsWith("cavalry", StringComparison.Ordinal) ? 1 : home - 1;
                var cell = (from x in Enumerable.Range(0, width)
                            from y in Enumerable.Range(0, height)
                            where Depth(y) < home && !occupied.Any(a => a.Slot != u.Slot && Gap(x, y, a) == 0)
                            orderby 3 * Math.Abs(row - Depth(y)) + x
                            select (x, y)).First();
                if (cell != (u.X, u.Y))
                    send(new("place", u.Slot, cell.x, cell.y));
            }
            return;
        }

        // Shoot and manoeuvre first. Assign melee after the last shot so routs cannot waste targets.
        var reserved = new Dictionary<int, int>();
        var superior = own.Sum(a => a.Troops) > start.Where(v => v.Side != side).Sum(v => v.Troops);
        foreach (var unit in own.OrderByDescending(Bow).ThenBy(u => u.Moves).ThenByDescending(Strength))
        {
            while (true)
            {
                var board = read();
                var u = board.FirstOrDefault(a => a.Slot == unit.Slot);
                var foes = board.Where(v => v.Side != side).ToArray();
                if (u == null || u.Moves <= 0 || foes.Length == 0)
                    break;

                var archer = Bow(u) && u.Shots > 0;
                var range = archer ? 2 : 1;
                int Support(Piece v) => own.Count(a => Distance(a, v) <= a.Moves);
                int Allies(Piece v) => reserved.GetValueOrDefault(v.Slot);
                int Exposure(int x, int y) => foes.Count(v => Gap(x, y, v) == 1);
                var adjacent = Exposure(u.X, u.Y);
                var shot = foes.Where(v => u.Shots > 0 && Distance(u, v) <= range)
                    .MaxBy(v => Vulnerability(v) * Fragility(v) * (Distance(u, v) < range ? 2 : 1));
                if (shot != null && (archer || u.Moves > 1 || (Armoured(shot) && Support(shot) < 2)))
                {
                    send(new("shoot", u.Slot, shot.Slot));
                    continue;
                }

                var target = foes.OrderByDescending(v => Distance(u, v) < u.Moves + range)
                    .ThenByDescending(v => Allies(v) is > 0 and < 4)
                    .ThenByDescending(v => Math.Min(4, Support(v)))
                    .ThenBy(v => Distance(u, v)).ThenByDescending(Fragility).First();
                var gap = Distance(u, target);
                if (gap <= range)
                {
                    reserved[target.Slot] = Allies(target) + 1;
                    break;
                }

                // Wait for a charge that leaves an action in hand. Do not send a lone rider ahead.
                if (clock < 20 && (gap >= u.Moves + range || (gap > (superior ? 3 : 2) && Support(target) < 4)))
                    break;

                var cells = (from x in Enumerable.Range(Math.Max(0, u.X - 1), Math.Min(width, u.X + 2) - Math.Max(0, u.X - 1))
                             from y in Enumerable.Range(Math.Max(0, u.Y - 1), Math.Min(height, u.Y + 2) - Math.Max(0, u.Y - 1))
                             where !board.Any(a => Gap(x, y, a) == 0) && Gap(x, y, target) < gap
                             orderby Exposure(x, y), Math.Abs(x - target.X) + Math.Abs(y - target.Y)
                             select (x, y)).ToArray();
                if (cells.Length == 0 || (archer && adjacent == 0 && Exposure(cells[0].x, cells[0].y) > 0 && clock < 20))
                    break;
                send(new("move", u.Slot, cells[0].x, cells[0].y));
            }
        }

        var final = read();
        var free = final.Where(u => u.Side == side && u.Moves > 0).ToList();
        var enemies = final.Where(u => u.Side != side).ToArray();
        // Allocate groups together. A fourth attacker still improves every exchange. A fifth does not.
        foreach (var enemy in enemies.OrderByDescending(v => Math.Min(4, free.Count(a => Distance(a, v) == 1)))
                     .ThenByDescending(Fragility))
        {
            var group = free.Where(a => Distance(a, enemy) == 1).OrderByDescending(Strength).Take(4).ToList();
            foreach (var u in group)
            {
                if (group.Count == 1 && Armoured(enemy) && !Armoured(u) && clock < 20)
                    continue;
                send(new("attack", u.Slot, enemy.Slot));
                free.Remove(u);
            }
        }
    }
}
