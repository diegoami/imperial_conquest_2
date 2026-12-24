using IC2.Engine.Presentation;
using IC2.Host.Campaigns;
using IC2.Host.Orders;
using IC2.Host.Persistence;

namespace IC2.Host.Authority;

public sealed class SeatAuthority
{
    private readonly Dictionary<string, SeatAssignment> _seats = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _tokenHashes = new(StringComparer.Ordinal);

    public SeatAuthority(IReadOnlyDictionary<string, SeatAssignment> seats, IReadOnlyDictionary<string, string> tokens)
    {
        Adopt(seats);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var seat in seats.Values.Where(seat => seat.IsExternal))
        {
            if (!tokens.TryGetValue(seat.NationId, out var token))
            {
                throw new ArgumentException($"Seat '{seat.NationId}' has no token.", nameof(tokens));
            }

            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException($"The token of seat '{seat.NationId}' is empty.", nameof(tokens));
            }

            var hash = TokenHash.Of(token);
            if (!seen.Add(hash))
            {
                throw new ArgumentException("Two seats share one token.", nameof(tokens));
            }

            hashes[seat.NationId] = hash;
        }

        Bind(hashes);
    }

    private SeatAuthority(IReadOnlyDictionary<string, SeatAssignment> seats) => Adopt(seats);

    public static SeatAuthority FromHashes(IReadOnlyDictionary<string, SeatAssignment> seats, IReadOnlyDictionary<string, string> hashes)
    {
        var authority = new SeatAuthority(seats);
        if (hashes.Values.Distinct(StringComparer.Ordinal).Count() != hashes.Count)
        {
            throw new ArgumentException("Two seats share one token.", nameof(hashes));
        }

        authority.Bind(hashes);
        return authority;
    }

    public IReadOnlyDictionary<string, SeatAssignment> Seats => _seats;

    public IReadOnlyDictionary<string, string> TokenHashes => _tokenHashes;

    public bool CanAct(string nationId, CampaignSnapshot snapshot) => RefuseAct(nationId, snapshot) is null;

    public OrderRefusal? RefuseAct(string nationId, CampaignSnapshot snapshot)
    {
        if (!_seats.TryGetValue(nationId, out var seat))
        {
            return new OrderRefusal(OrderCodes.UnknownSeat, $"'{nationId}' holds no seat in this campaign.");
        }

        if (!seat.IsExternal)
        {
            return new OrderRefusal(OrderCodes.NotYourSeat, $"'{nationId}' is played by the computer.");
        }

        if (snapshot.IsGameOver)
        {
            return new OrderRefusal(OrderCodes.GameOver, "The game is over. No further orders are accepted.");
        }

        if (snapshot.IsPaused)
        {
            return new OrderRefusal(OrderCodes.CampaignPaused, "The campaign is paused.");
        }

        if (snapshot.OpenBattle is not null)
        {
            return new OrderRefusal(OrderCodes.BattleOpen, "A battle is open. Only battle orders are accepted until it ends.");
        }

        if (!snapshot.Seats.TryGetValue(nationId, out var state) || state.HasFallen)
        {
            return new OrderRefusal(OrderCodes.SeatFallen, $"'{nationId}' has fallen and is played by the computer from now on.");
        }

        if (snapshot.ActiveNationId != nationId)
        {
            return new OrderRefusal(
                OrderCodes.NotYourTurn,
                snapshot.ActiveNationId is { } active ? $"It is '{active}'s turn, not '{nationId}'s." : "No seat is to move.");
        }

        return null;
    }

    public static int? SideOf(TacticalBattleView battle, string nationId) =>
        nationId == battle.AttackerNationId ? 0 : nationId == battle.DefenderNationId ? 1 : null;

    public static string NationOf(TacticalBattleView battle, int side) => side == 0 ? battle.AttackerNationId : battle.DefenderNationId;

    public static OrderRefusal? RefuseBattleMove(string nationId, TacticalBattleView battle)
    {
        if (SideOf(battle, nationId) is not { } side)
        {
            return new OrderRefusal(OrderCodes.NotYourBattleMove, $"'{nationId}' is not fighting this battle.");
        }

        if (battle.SideToMove != side)
        {
            return new OrderRefusal(
                OrderCodes.NotYourBattleMove,
                $"It is {NationOf(battle, battle.SideToMove)}'s move in the battle, not {nationId}'s.");
        }

        return battle.ComputerGeneral[side]
            ? new OrderRefusal(OrderCodes.NotYourBattleMove, $"The Computer general is playing {nationId}'s side of the battle.")
            : null;
    }

    public OrderRefusal? RefuseBattleOrder(string nationId, CampaignSnapshot snapshot)
    {
        if (!_seats.TryGetValue(nationId, out var seat))
        {
            return new OrderRefusal(OrderCodes.UnknownSeat, $"'{nationId}' holds no seat in this campaign.");
        }

        if (!seat.IsExternal)
        {
            return new OrderRefusal(OrderCodes.NotYourSeat, $"'{nationId}' is played by the computer.");
        }

        if (snapshot.IsGameOver)
        {
            return new OrderRefusal(OrderCodes.GameOver, "The game is over. No further orders are accepted.");
        }

        if (snapshot.IsPaused)
        {
            return new OrderRefusal(OrderCodes.CampaignPaused, "The campaign is paused.");
        }

        if (snapshot.OpenBattle is not { } battle)
        {
            return new OrderRefusal(OrderCodes.BattleClosed, "No battle is open.");
        }

        if (!snapshot.Seats.TryGetValue(nationId, out var state) || state.HasFallen)
        {
            return new OrderRefusal(OrderCodes.SeatFallen, $"'{nationId}' has fallen and is played by the computer from now on.");
        }

        return RefuseBattleMove(nationId, battle);
    }

    public void Reassign(string nationId, SeatKind kind, string tokenHash)
    {
        if (!_seats.TryGetValue(nationId, out var seat) || !seat.IsExternal)
        {
            throw new ArgumentException($"Nation '{nationId}' holds no external seat.", nameof(nationId));
        }

        if (kind == SeatKind.Computer)
        {
            throw new ArgumentException("A seat can be handed to a person or a model, not to the computer.", nameof(kind));
        }

        if (_tokenHashes.Any(pair => pair.Value == tokenHash && pair.Key != nationId))
        {
            throw new ArgumentException("The token is already used by another seat.", nameof(tokenHash));
        }

        _seats[nationId] = seat with { Kind = kind };
        _tokenHashes[nationId] = tokenHash;
    }

    private void Adopt(IReadOnlyDictionary<string, SeatAssignment> seats)
    {
        foreach (var (nationId, seat) in seats)
        {
            _seats[nationId] = seat;
        }
    }

    private void Bind(IReadOnlyDictionary<string, string> hashes)
    {
        foreach (var (nationId, hash) in hashes)
        {
            if (!_seats.TryGetValue(nationId, out var seat) || !seat.IsExternal)
            {
                throw new ArgumentException($"Nation '{nationId}' holds no external seat.", nameof(hashes));
            }

            _tokenHashes[nationId] = hash;
        }

        if (_tokenHashes.Count != _seats.Values.Count(seat => seat.IsExternal))
        {
            throw new ArgumentException("Every external seat needs exactly one token.", nameof(hashes));
        }
    }
}
