using IC2.Engine.Presentation;
using IC2.Engine.Model;

namespace IC2.Engine.Battle.Tactical;

/// <summary>
/// The working copy every routine mutates: the battle block as arrays, the trace as a list, and the draw
/// seam. A public routine thaws a <see cref="TacticalBattleState"/> into one, runs, and freezes the result,
/// so the state the caller sees stays immutable.
/// </summary>
internal sealed class TacticalBoard
{
    private readonly IBattleDraws? _draws;
    private readonly bool[] _pendingPlacement;

    private TacticalBoard(TacticalBattleState state, TacticalContext context, IBattleDraws? draws)
    {
        Context = context;
        _draws = draws;
        AttackerArmyId = state.AttackerArmyId;
        DefenderArmyId = state.DefenderArmyId;
        SideToMove = state.SideToMove;
        Placed = state.Placed;
        Counter = state.Counter;
        IsOver = state.IsOver;
        Capped = state.Capped;
        Slots = state.Slots.ToArray();
        _pendingPlacement = new bool[Slots.Length];
        Grid = state.Grid.ToArray();
        ComputerControlled = state.ComputerControlled.ToArray();
        ComputerGeneral = state.ComputerGeneral.ToArray();
        GeneralClaims = state.GeneralClaims.ToArray();
        Selected = state.Selected;
        Log = new ObservedLog(state.Log, this);
        context.Observer?.Invoke(state, null, null);
    }

    public TacticalContext Context { get; }

    public TacticalBattleRules Rules => Context.Rules;

    public string AttackerArmyId { get; }

    public string DefenderArmyId { get; }

    public int SideToMove { get; set; }

    public bool Placed { get; set; }

    public int Counter { get; set; }

    public bool IsOver { get; set; }

    public bool Capped { get; set; }

    public TacticalSlot[] Slots { get; }

    public int[] Grid { get; }

    public bool[] ComputerControlled { get; }

    public bool[] ComputerGeneral { get; }

    /// <summary>FUN_00438378: only this side's nation and runtime general flag drive its units.</summary>
    public bool IsComputerDriven(int side) => ComputerControlled[side] || ComputerGeneral[side];

    public int[] GeneralClaims { get; }

    public int Selected { get; set; }

    public ObservedLog Log { get; }

    public int SlotsPerSide => Slots.Length / 2;

    public static TacticalBoard Thaw(TacticalBattleState state, TacticalContext context, IBattleDraws? draws)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(context);
        if (state.Slots.Count != 2 * context.SlotsPerSide)
        {
            throw new ArgumentException(
                $"The battle has {state.Slots.Count} slots; the ruleset's armies have {context.SlotsPerSide} units a side.",
                nameof(state));
        }

        if (state.Grid.Count != context.Rules.BoardWidth * context.Rules.BoardHeight)
        {
            throw new ArgumentException("The battle's grid does not match the ruleset's board.", nameof(state));
        }

        return new TacticalBoard(state, context, draws);
    }

    /// <summary>Captures silent mutations at explicit boundaries without changing the conformance trace.</summary>
    public void Capture(TacticalFrameKind? boundary = null, int actor = -1, int target = -1) =>
        Context.Observer?.Invoke(Snapshot(includeLog: false), null, CaptureBoundary(boundary, actor, target));

    public void BeginPlacement()
    {
        for (var s = FirstSlotOf(SideToMove); s < FirstSlotOf(SideToMove) + SlotsPerSide; s++)
            _pendingPlacement[s] = IsLive(s);
    }

    public void MarkPlaced(int slot) => _pendingPlacement[slot] = false;

    private TacticalCaptureBoundary CaptureBoundary(TacticalFrameKind? kind = null, int actor = -1, int target = -1) =>
        new(kind, actor, target, ValueList.From(Enumerable.Range(0, Slots.Length).Where(s => _pendingPlacement[s])));

    public TacticalBattleState Freeze()
    {
        Capture();
        return Snapshot();
    }

    private TacticalBattleState Snapshot(bool includeLog = true) =>
        new(
            AttackerArmyId,
            DefenderArmyId,
            SideToMove,
            Placed,
            Counter,
            IsOver,
            ValueList.From(Slots),
            ValueList.From(Grid),
            ValueList.From(ComputerControlled),
            ValueList.From(ComputerGeneral),
            ValueList.From(GeneralClaims),
            Selected,
            includeLog ? ValueList.From(Log) : ValueList<TacticalEvent>.Empty, Capped);

    /// <summary>One <c>Random(n)</c> through the seam, recorded on the trace.</summary>
    public int Draw(int n)
    {
        if (_draws is null)
        {
            throw new InvalidOperationException("This routine draws, but no draw seam was supplied.");
        }

        var value = _draws.Random(n);
        Log.Add(new TacticalDrawEvent(n, value));
        return value;
    }

    public int SideOf(int slot) => slot < SlotsPerSide ? TacticalBattleState.AttackerSide : TacticalBattleState.DefenderSide;

    public int FirstSlotOf(int side) => side * SlotsPerSide;

    public static int Other(int side) => 1 - side;

    public bool IsLive(int slot) => Slots[slot].Troops > 0;

    public bool OnBoard(int x, int y) => x >= 0 && x < Rules.BoardWidth && y >= 0 && y < Rules.BoardHeight;

    public int CellIndex(int x, int y) => (x * Rules.BoardHeight) + y;

    /// <summary>Whether the cell's icon code is empty; the grid is the occupancy map (report §1).</summary>
    public bool IsEmptyCell(int x, int y) => Grid[CellIndex(x, y)] == TacticalIcon.Empty;

    /// <summary>Chebyshev distance, <c>max(|dx|, |dy|)</c> (<c>FUN_00449018</c>, report §1).</summary>
    public static int Distance(int x1, int y1, int x2, int y2) => Math.Max(Math.Abs(x1 - x2), Math.Abs(y1 - y2));

    public int Distance(int a, int b) => Distance(Slots[a].X, Slots[a].Y, Slots[b].X, Slots[b].Y);

    /// <summary>
    /// The slot at a cell (<c>FUN_004383BC</c>): the 40 slots scanned for a live unit at that position;
    /// when two share a cell, the last one in the scan wins (report §1). <c>−1</c> for none.
    /// </summary>
    public int SlotAt(int x, int y)
    {
        var found = -1;
        for (var s = 0; s < Slots.Length; s++)
        {
            var slot = Slots[s];
            if (slot.Troops > 0 && slot.X == x && slot.Y == y)
            {
                found = s;
            }
        }

        return found;
    }

    /// <summary>Writes the slot's icon code into its cell (recomputed after every loss, report §10).</summary>
    public void PaintIcon(int slot)
    {
        var unit = Slots[slot];
        Grid[CellIndex(unit.X, unit.Y)] =
            TacticalIcon.Code(SideOf(slot), unit.Type, unit.Troops, Context.StandardOf(unit.Type));
    }

    /// <summary>Repaints the slot's icon when it still has troops; a removed unit's cell stays as written.</summary>
    public void PaintIconIfLive(int slot)
    {
        if (IsLive(slot))
        {
            PaintIcon(slot);
        }
    }

    /// <summary>
    /// #1106 B1: a move or a human placement (<c>FUN_00438A6C</c>, <c>FUN_004375EC</c>) copies the code
    /// stored in the old cell to the new one, then writes empty into the old cell. The code is not
    /// recomputed from the slot, so a stale or doubled code travels with the unit, and a cell left behind
    /// reads empty even when another unit still stands on it.
    /// </summary>
    public void CarryIcon(int fromX, int fromY, int toX, int toY)
    {
        var from = CellIndex(fromX, fromY);
        var code = Grid[from];
        Grid[from] = TacticalIcon.Empty;
        Grid[CellIndex(toX, toY)] = code;
        // The carried icon may belong to the unit left behind.
        if (Rules.ResolveOverlaps && RepaintOccupant(fromX, fromY))
            RepaintOccupant(toX, toY);
    }

    private bool RepaintOccupant(int x, int y)
    {
        var slot = SlotAt(x, y);
        if (slot < 0) return false;
        PaintIcon(slot);
        return true;
    }

    /// <summary>Takes a unit out of the battle: troops 0, its cell empty (report §6).</summary>
    public void Remove(int slot, bool routed = false)
    {
        var unit = Slots[slot];
        // combat.tactical.retreatLosses / winnerRoutedUnitsRejoin preserve exit troops exactly once.
        var escaped = unit.RoutedTroops;
        if (routed && escaped == 0 && (Rules.RetreatLosses || Rules.WinnerRoutedUnitsRejoin))
        {
            escaped = Math.Max(0, unit.Troops);
        }
        Slots[slot] = unit with { Troops = 0, RoutedTroops = escaped };
        Grid[CellIndex(unit.X, unit.Y)] = TacticalIcon.Empty;
        if (Rules.ResolveOverlaps) RepaintOccupant(unit.X, unit.Y);
    }

    /// <summary>The winner: the attacker if any attacker slot has troops, else the defender (report §8).</summary>
    public int Winner()
    {
        if (Capped) return TacticalBattleState.DefenderSide;
        for (var s = FirstSlotOf(TacticalBattleState.AttackerSide); s < SlotsPerSide; s++)
        {
            if (IsLive(s))
            {
                return TacticalBattleState.AttackerSide;
            }
        }

        return TacticalBattleState.DefenderSide;
    }

    public bool HasLiveUnit(int side)
    {
        var first = FirstSlotOf(side);
        for (var s = first; s < first + SlotsPerSide; s++)
        {
            if (IsLive(s))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Ends the battle once, with its winner on the trace.</summary>
    public void EndBattle()
    {
        if (IsOver)
        {
            return;
        }

        IsOver = true;
        Log.Add(new TacticalBattleOverEvent(Winner()));
    }
    // Keep Log.Add as the existing trace write boundary, including copy-in in its unowned producer.
    // The callback snapshots the live board now; it never reconstructs state from event payloads.
    internal sealed class ObservedLog : List<TacticalEvent>
    {
        private readonly TacticalBoard _board;
        public ObservedLog(IEnumerable<TacticalEvent> events, TacticalBoard board) : base(events) => _board = board;
        public new void Add(TacticalEvent evidence)
        {
            base.Add(evidence);
            if (evidence is not (TacticalDrawEvent or TacticalPromotionEvent))
                _board.Context.Observer?.Invoke(_board.Snapshot(includeLog: false), evidence, _board.CaptureBoundary());
        }
    }

}
