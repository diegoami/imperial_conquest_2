using System.Text;
using IC2.Engine.Battle.Tactical;
using IC2.Host.Campaigns;

namespace IC2.Host.Observation;

public sealed record BattleUnitView(
    int Slot, string Side, string Nation, string UnitTypeId, string Name, int X, int Y,
    int Troops, int Quality, int Morale, int Moves, int Shots);

public sealed record BattleView(
    bool Open,
    string? AttackerNationId,
    string? DefenderNationId,
    string? AttackerArmyId,
    string? DefenderArmyId,
    string? SideToMove,
    string? Placement,
    int HalfRound,
    int Width,
    int Height,
    int HomeRows,
    bool AttackerComputerGeneral,
    bool DefenderComputerGeneral,
    IReadOnlyList<string> Rows,
    IReadOnlyList<string> Legend,
    IReadOnlyList<BattleUnitView> Units);

public static class BattleViews
{
    private const string Letters = "abcdefghijklmnopqrst";

    private static readonly BattleView Closed = new(
        false, null, null, null, null, null, null, 0, 0, 0, 0, false, false, [], [], []);

    public static BattleView Of(CampaignSnapshot snapshot)
    {
        if (snapshot.OpenBattle is not { } battle)
        {
            return Closed;
        }

        var rules = snapshot.Ruleset.Combat.Tactical;
        var letters = new Dictionary<int, char>();
        foreach (var (index, _) in battle.UnitTypeIds.Select((id, position) => (position, id)).OrderBy(pair => pair.id, StringComparer.Ordinal))
        {
            letters[index] = Letters[letters.Count];
        }

        var cells = new char[rules.BoardWidth * rules.BoardHeight];
        Array.Fill(cells, '.');
        var units = new List<BattleUnitView>();
        for (var slot = 0; slot < battle.Slots.Count; slot++)
        {
            var unit = battle.Slots[slot];
            if (!unit.IsLive)
            {
                continue;
            }

            var attacker = slot < battle.Slots.Count / 2;
            var glyph = letters[unit.Type];
            cells[(unit.X * rules.BoardHeight) + unit.Y] = attacker ? glyph : char.ToUpperInvariant(glyph);
            units.Add(new BattleUnitView(
                slot,
                attacker ? "attacker" : "defender",
                attacker ? battle.AttackerNationId : battle.DefenderNationId,
                battle.UnitTypeIds[unit.Type],
                unit.Name,
                unit.X,
                unit.Y,
                unit.Troops,
                unit.Quality,
                unit.Morale,
                unit.Moves,
                unit.Shots));
        }

        var rows = new List<string>(rules.BoardHeight);
        for (var y = 0; y < rules.BoardHeight; y++)
        {
            var row = new StringBuilder(rules.BoardWidth);
            for (var x = 0; x < rules.BoardWidth; x++)
            {
                row.Append(cells[(x * rules.BoardHeight) + y]);
            }

            rows.Add(row.ToString());
        }

        var placing = battle.Placed ? null : battle.SideToMove == 0 ? battle.AttackerNationId : battle.DefenderNationId;
        return new BattleView(
            true,
            battle.AttackerNationId,
            battle.DefenderNationId,
            battle.AttackerArmyId,
            battle.DefenderArmyId,
            battle.SideToMove == 0 ? battle.AttackerNationId : battle.DefenderNationId,
            placing,
            battle.Counter,
            rules.BoardWidth,
            rules.BoardHeight,
            rules.HomeRows,
            battle.ComputerGeneral[0],
            battle.ComputerGeneral[1],
            rows,
            letters.Select(pair => $"{pair.Value} attacker {battle.UnitTypeIds[pair.Key]}, {char.ToUpperInvariant(pair.Value)} defender {battle.UnitTypeIds[pair.Key]}")
                .Append($". empty; the attacker places in rows 0 to {rules.HomeRows - 1}, the defender in {rules.BoardHeight - rules.HomeRows} to {rules.BoardHeight - 1}")
                .ToArray(),
            units);
    }
}
