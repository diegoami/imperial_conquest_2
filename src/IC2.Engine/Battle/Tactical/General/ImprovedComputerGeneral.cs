using IC2.Engine.Model;

namespace IC2.Engine.Battle.Tactical.General;

/// <summary>Focus v2. Decisions see only the pieces and actions available to a player.</summary>
public sealed class ImprovedComputerGeneral(bool playerReports = false) : ITacticalGeneral
{
    internal bool UsesPlayerReports => playerReports;

    public sealed record Piece(int Slot, string Side, string UnitTypeId, int X, int Y, int Troops,
        int Quality, int Morale, int Moves, int Shots);
    public sealed record Order(string Action, int Unit, int X, int Y = 0);

    public TacticalBattleState Place(TacticalBattleState state, TacticalContext context, IBattleDraws draws) =>
        Move(state, context, draws);

    public TacticalBattleState Move(TacticalBattleState state, TacticalContext context, IBattleDraws draws) =>
        Execute(state, context, draws, null, playerReports);

    // Null leaves the original Focus v2 decisions intact.
    internal enum Manoeuvre { Concentrate, Hold, Screen, Assault }
    internal sealed record Plan(Manoeuvre Mode, int? Target = null);

    internal static TacticalBattleState Execute(TacticalBattleState state, TacticalContext context, IBattleDraws draws, Plan? plan, bool estimate = false)
    {
        // Use the ordinary order validators and human movement for this half-round.
        // Keep the real controller flags on the timeline and at the driver's handoff.
        var side = state.SideToMove;
        var current = state with
        {
            ComputerControlled = ValueList.From(state.ComputerControlled.Select((flag, i) => flag && i != side)),
            ComputerGeneral = ValueList.From(state.ComputerGeneral.Select((flag, i) => flag && i != side)),
        };
        TacticalBattleState Restore(TacticalBattleState s) => s with
        {
            ComputerControlled = state.ComputerControlled, ComputerGeneral = state.ComputerGeneral,
        };
        var orders = TacticalContext.From(context.Ruleset);
        if (context.Observer is { } observe)
            orders.Observer = (s, e, boundary) => observe(Restore(s), e, boundary);

        Piece[] Read() => (estimate ? BattleSight.Estimate(current) : current).Slots.Select((u, i) => (u, i)).Where(p => p.u.IsLive)
            .Select(p => new Piece(p.i, state.SideOf(p.i) == 0 ? "attacker" : "defender",
                context.Ruleset.UnitTypes[p.u.Type].Id, p.u.X, p.u.Y, p.u.Troops, p.u.Quality,
                p.u.Morale, p.u.Moves, p.u.Shots)).ToArray();
        void Send(Order o)
        {
            var result = o.Action switch
            {
                "place" => TacticalOrders.Place(current, o.Unit, o.X, o.Y, orders),
                "move" => TacticalOrders.Move(current, o.Unit, o.X, o.Y, orders, draws),
                "shoot" => TacticalOrders.Shoot(current, o.Unit, o.X, orders, draws),
                "attack" => TacticalOrders.SetTarget(current, o.Unit, o.X, orders),
                _ => throw new InvalidOperationException(o.Action),
            };
            current = result.Accepted ? result.State : throw new InvalidOperationException(result.Rejection);
        }

        var rules = context.Rules;
        PlayPlan(plan, !state.Placed, side == 0, state.Counter, rules.BoardWidth, rules.BoardHeight, rules.HomeRows, Read, Send, rules.ResolveOverlaps);
        return Restore(current);
    }

    private static int Gap(int x, int y, Piece p) => Math.Max(Math.Abs(p.X - x), Math.Abs(p.Y - y));
    private static int Distance(Piece a, Piece b) => Gap(a.X, a.Y, b);
    private static bool Bow(Piece u) => u.UnitTypeId == "archers";
    private static bool Armoured(Piece u) => u.UnitTypeId is "heavy_infantry" or "heavy_cavalry";
    private static bool Mounted(Piece u) => u.UnitTypeId is "light_cavalry" or "heavy_cavalry";
    private static double Strength(Piece u) => u.Troops * (10.0 * u.Quality + u.Morale);

    // Prioritise finishing a rout. Each rout cuts morale across the opposing army.
    private static double Fragility(Piece u) => (u.Morale <= 40 ? 2.0 : 1.0) / u.Troops;
    private static double Vulnerability(Piece u) => u.UnitTypeId switch
    {
        "heavy_infantry" => 2, "heavy_cavalry" => 4, "light_cavalry" => 15, _ => 18,
    };

    private static IEnumerable<(int X, int Y)> Steps(Piece u, int width, int height, IReadOnlyList<Piece> board)
    {
        for (var x = Math.Max(0, u.X - 1); x <= Math.Min(width - 1, u.X + 1); x++)
        for (var y = Math.Max(0, u.Y - 1); y <= Math.Min(height - 1, u.Y + 1); y++)
            if (!board.Any(a => Gap(x, y, a) == 0))
                yield return (x, y);
    }

    public static void Play(bool placing, bool attacking, int clock, int width, int height, int home,
        Func<IReadOnlyList<Piece>> read, Action<Order> send) =>
        PlayPlan(null, placing, attacking, clock, width, height, home, read, send);

    private static void PlayPlan(Plan? plan, bool placing, bool attacking, int clock, int width, int height, int home,
        Func<IReadOnlyList<Piece>> read, Action<Order> send, bool resolveOverlaps = false)
    {
        var side = attacking ? "attacker" : "defender";
        var start = read();
        var own = start.Where(u => u.Side == side).ToArray();
        int Depth(int y) => attacking ? y : height - 1 - y;
        if (placing)
        {
            // Deploy a short front. Keep archers behind it and cavalry in the middle row.
            foreach (var u in own.OrderByDescending(Armoured).ThenByDescending(Strength))
            {
                var occupied = read();
                var row = Bow(u) ? 0 : Mounted(u) ? 1 : home - 1;
                var cell = (from x in Enumerable.Range(0, width)
                            from y in Enumerable.Range(0, height)
                            where Depth(y) < home && !occupied.Any(a => a.Slot != u.Slot && Gap(x, y, a) == 0)
                            orderby 3 * Math.Abs(row - Depth(y)) + Math.Abs(x - (own.Length < 9 ? 1 : 3))
                            select (x, y)).First();
                if (cell != (u.X, u.Y))
                    send(new("place", u.Slot, cell.x, cell.y));
            }
            return;
        }

        // Shoot and manoeuvre first. Assign melee after the last shot so routs cannot waste targets.
        var reserved = new Dictionary<int, int>();
        var opposition = start.Where(v => v.Side != side).ToArray();
        var superior = own.Sum(a => a.Troops) > opposition.Sum(v => v.Troops);
        var press = superior && own.Length >= opposition.Length;
        var hold = !press && !attacking;
        // An assault opens lanes with the strongest front units before committing the reserves.
        var assault = plan?.Mode == Manoeuvre.Assault;
        var order = assault ? own.OrderByDescending(Strength)
            : own.OrderByDescending(Bow).ThenBy(u => u.Moves).ThenByDescending(Strength);
        foreach (var unit in order)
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
                // Pull exposed units behind stronger neighbours. Require a strict
                // reduction in contact so a formation cannot oscillate in place.
                if (plan?.Mode == Manoeuvre.Screen && adjacent > 0 && (!Armoured(u) || adjacent > 1 || u.Morale < 45))
                {
                    var cover = Steps(u, width, height, board)
                        .Where(c => Exposure(c.X, c.Y) < adjacent)
                        .OrderBy(c => Exposure(c.X, c.Y))
                        .ThenByDescending(c => board.Count(a => a.Side == side && Armoured(a) && Gap(c.X, c.Y, a) == 1))
                        .ToArray();
                    if (cover.Length > 0)
                    {
                        send(new("move", u.Slot, cover[0].X, cover[0].Y));
                        continue;
                    }
                }
                // Escape contact when a screened firing cell is available.
                if (archer && adjacent > 0 && u.Moves > 1 && (press || u.Morale <= 45))
                {
                    var escape = Steps(u, width, height, board)
                        .Where(c => Exposure(c.X, c.Y) == 0 && foes.Any(v => Gap(c.X, c.Y, v) == 2))
                        .OrderByDescending(c => board.Count(a => a.Side == side && Gap(c.X, c.Y, a) == 1)).ToArray();
                    if (escape.Length > 0)
                    {
                        send(new("move", u.Slot, escape[0].X, escape[0].Y));
                        continue;
                    }
                }

                var shot = foes.Where(v => u.Shots > 0 && Distance(u, v) <= range)
                    .MaxBy(v => Vulnerability(v) * Fragility(v) * (v.Slot == plan?.Target ? 3 : 1)
                        * (Distance(u, v) < range ? 2 : 1));
                if (shot != null && (archer || u.Moves > 1 || Armoured(shot))
                    && !(assault && !archer && u.Moves == 1 && Support(shot) >= 2))
                {
                    send(new("shoot", u.Slot, shot.Slot));
                    continue;
                }

                // Melee needs distance one. Leave a shared cell by a legal step,
                // minimizing exposure, then read the real board again.
                if (resolveOverlaps && foes.Any(v => Distance(u, v) == 0))
                {
                    var exits = Steps(u, width, height, board).OrderBy(c => Exposure(c.X, c.Y)).ToArray();
                    if (exits.Length > 0)
                    {
                        send(new("move", u.Slot, exits[0].X, exits[0].Y));
                        continue;
                    }
                }

                // On defence let the enemy enter the screen before committing reserves.
                if (!assault && plan?.Target is null && hold && clock < 14 && foes.Min(v => Distance(u, v)) > 3)
                    break;
                var target = foes.OrderByDescending(v => Distance(u, v) < u.Moves + range)
                    .ThenByDescending(v => v.Slot == plan?.Target && Allies(v) < 4)
                    .ThenByDescending(v => Allies(v) is > 0 and < 4)
                    .ThenByDescending(v => Mounted(u) && !Armoured(v) && (press || Support(v) >= 2))
                    .ThenByDescending(v => Math.Min(4, Support(v)))
                    .ThenBy(v => Distance(u, v)).ThenByDescending(Fragility).First();
                var gap = Distance(u, target);
                if (gap <= range)
                {
                    reserved[target.Slot] = Allies(target) + 1;
                    break;
                }

                // Close together. Stop short of spending the final action on an exposed step.
                if (plan?.Mode is Manoeuvre.Hold or Manoeuvre.Screen) break;
                if (!assault && target.Slot != plan?.Target && clock < 20 && gap >= u.Moves + range && (!press || gap <= 3))
                    break;
                if (!assault && Mounted(u) && gap > 3 && Support(target) < 2 && clock < 20 && !superior)
                    break;
                var cells = Steps(u, width, height, board).Where(c => Gap(c.X, c.Y, target) < gap)
                    .OrderBy(c => Exposure(c.X, c.Y))
                    .ThenBy(c => Math.Abs(c.X - target.X) + Math.Abs(c.Y - target.Y)).ToArray();
                if (cells.Length == 0 || (archer && adjacent == 0 && Exposure(cells[0].X, cells[0].Y) > 0 && clock < 20))
                    break;
                send(new("move", u.Slot, cells[0].X, cells[0].Y));
            }
        }

        var final = read();
        var free = final.Where(u => u.Side == side && u.Moves > 0).ToList();
        var enemies = final.Where(u => u.Side != side).ToArray();
        // Allocate groups together. A fourth attacker still improves every exchange. A fifth does not.
        foreach (var enemy in enemies.OrderByDescending(v => Math.Min(4, free.Count(a => Distance(a, v) == 1)))
                     .ThenByDescending(v => v.Slot == plan?.Target).ThenByDescending(Fragility))
        {
            var group = free.Where(a => Distance(a, enemy) == 1).OrderByDescending(Strength).Take(4).ToList();
            foreach (var u in group)
            {
                if (group.Count == 1 && clock < 20 && !Armoured(u)
                    && (Armoured(enemy) || Strength(u) * 2 < Strength(enemy)))
                    continue;
                send(new("attack", u.Slot, enemy.Slot));
                free.Remove(u);
            }
        }
    }
}
