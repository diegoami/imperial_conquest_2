using IC2.Engine.Battle.Tactical.General;
using System.Text.Json.Nodes;
using IC2.Engine.Battle.Tactical;
using IC2.Engine.Model;
using IC2.Host.Observation;

namespace IC2.Experiments;

/// <summary>One half-round, using only live pieces and the public dimensions and clock.</summary>
public sealed class FocusGeneral(bool versionTwo = false) : ITacticalGeneral
{
    internal sealed record Order(string Action, int Unit, int X, int Y = 0)
    {
        public JsonObject Arguments => Action is "place" or "move"
            ? new() { ["unit"] = Unit, ["x"] = X, ["y"] = Y }
            : new() { ["unit"] = Unit, ["enemy"] = X };
    }

    internal void Play(bool placing, bool attacking, int clock, int width, int height, int home,
        Func<IReadOnlyList<BattleUnitView>> read, Action<Order> send)
    {
        if (versionTwo)
            ImprovedComputerGeneral.Play(placing, attacking, clock, width, height, home,
                () => read().Select(u => new ImprovedComputerGeneral.Piece(u.Slot, u.Side, u.UnitTypeId, u.X, u.Y,
                    u.Troops, u.Quality, u.Morale, u.Moves, u.Shots)).ToArray(),
                o => send(new Order(o.Action, o.Unit, o.X, o.Y)));
        else
            PlayV1(placing, attacking, clock, width, height, home, read, send);
    }

    private static void PlayV1(bool placing, bool attacking, int clock, int width, int height, int home,
        Func<IReadOnlyList<BattleUnitView>> read, Action<Order> send)
    {
        var side = attacking ? "attacker" : "defender";
        var focus = new Dictionary<int, int>();
        var units = read().Where(u => u.Side == side).OrderBy(u => u.Moves).ThenByDescending(u => u.Troops).ToList();
        int Distance(int x, int y, BattleUnitView v) => Math.Max(Math.Abs(x - v.X), Math.Abs(y - v.Y));
        IEnumerable<(int X, int Y)> Cells() =>
            from x in Enumerable.Range(0, width) from y in Enumerable.Range(0, height) select (x, y);

        foreach (var piece in units)
        {
            if (placing)
            {
                var occupied = read();
                int Depth(int y) => attacking ? y : height - 1 - y;
                var cell = Cells().Where(c => Depth(c.Y) < home && !occupied.Any(v => v.Slot != piece.Slot && Distance(c.X, c.Y, v) == 0))
                    .MinBy(c => c.X + 2 * Depth(c.Y));
                if (cell != (piece.X, piece.Y))
                    send(new("place", piece.Slot, cell.X, cell.Y));
                continue;
            }

            while (true)
            {
                var board = read();
                var u = board.FirstOrDefault(v => v.Slot == piece.Slot);
                var enemies = board.Where(v => v.Side != side).ToArray();
                if (u is null || u.Moves <= 0 || enemies.Length == 0)
                    break;

                int Range(BattleUnitView v) => v.UnitTypeId == "archers" ? 2 : 1;
                int Gap(BattleUnitView v) => Distance(u.X, u.Y, v);
                var shot = enemies.Where(v => u.Shots > 0 && Gap(v) <= Range(u))
                    .OrderBy(Gap).ThenBy(v => v.Morale).ThenBy(v => v.Troops).FirstOrDefault();
                if (shot != null && (u.Moves > 1 || Gap(shot) > 1))
                {
                    send(new("shoot", u.Slot, shot.Slot));
                    continue;
                }

                int Support(BattleUnitView v) => units.Count(a => Distance(a.X, a.Y, v) <= a.Moves);
                var target = enemies.OrderByDescending(v => Gap(v) <= u.Moves)
                    .ThenByDescending(v => focus.GetValueOrDefault(v.Slot) is > 0 and < 4)
                    .ThenByDescending(Support).ThenBy(Gap).ThenBy(v => v.Troops).First();
                if (Gap(target) == 1)
                {
                    send(new("attack", u.Slot, target.Slot));
                    focus[target.Slot] = focus.GetValueOrDefault(target.Slot) + 1;
                    break;
                }

                // Wait for contact, then close. After the opening, pursue even a passive opponent.
                if (clock < 22 && (Gap(target) > u.Moves || Gap(target) > 3))
                    break;
                var steps = Cells().Where(c => Distance(c.X, c.Y, u) == 1 && !board.Any(v => Distance(c.X, c.Y, v) == 0))
                    .Where(c => Distance(c.X, c.Y, target) < Gap(target))
                    .OrderBy(c => enemies.Count(v => Distance(c.X, c.Y, v) == 1))
                    .ThenBy(c => Math.Abs(c.X - target.X) + Math.Abs(c.Y - target.Y)).ToArray();
                if (steps.Length == 0)
                    break;
                send(new("move", u.Slot, steps[0].X, steps[0].Y));
            }
        }
    }

    public TacticalBattleState Place(TacticalBattleState state, TacticalContext context, IBattleDraws draws) =>
        Move(state, context, draws);

    public TacticalBattleState Move(TacticalBattleState state, TacticalContext context, IBattleDraws draws)
    {
        if (versionTwo)
            return new ImprovedComputerGeneral().Move(state, context, draws);

        // Preserve the frozen AI copy-in. Hand only the current half-round to human order validation.
        var current = state with
        {
            ComputerControlled = ValueList.From(state.ComputerControlled.Select((flag, i) => flag && i != state.SideToMove)),
        };
        BattleUnitView[] Read() => current.Slots.Select((u, i) => (u, i)).Where(p => p.u.IsLive)
            .Select(p => new BattleUnitView(p.i, state.SideOf(p.i) == 0 ? "attacker" : "defender", "",
                context.Ruleset.UnitTypes[p.u.Type].Id, p.u.Name, p.u.X, p.u.Y, p.u.Troops, p.u.Quality,
                p.u.Morale, p.u.Moves, p.u.Shots)).ToArray();
        void Send(Order o)
        {
            var result = o.Action switch
            {
                "place" => TacticalOrders.Place(current, o.Unit, o.X, o.Y, context),
                "move" => TacticalOrders.Move(current, o.Unit, o.X, o.Y, context, draws),
                "shoot" => TacticalOrders.Shoot(current, o.Unit, o.X, context, draws),
                "attack" => TacticalOrders.SetTarget(current, o.Unit, o.X, context),
                _ => throw new InvalidOperationException(o.Action),
            };
            current = result.Accepted ? result.State : throw new InvalidOperationException(result.Rejection);
        }

        var rules = context.Rules;
        Play(!state.Placed, state.SideToMove == 0, state.Counter, rules.BoardWidth, rules.BoardHeight, rules.HomeRows, Read, Send);
        return current with { ComputerControlled = state.ComputerControlled };
    }
}
