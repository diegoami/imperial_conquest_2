using IC2.Host.Campaigns;
using IC2.Host.Orders;

namespace IC2.Host.Authority;

public sealed class SeatAuthority
{
    public SeatAuthority(IReadOnlyDictionary<string, SeatAssignment> seats, IReadOnlyDictionary<string, string> tokens)
    {
        Seats = seats;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (nationId, seat) in seats.Where(pair => pair.Value.IsExternal))
        {
            if (!tokens.TryGetValue(nationId, out var token))
            {
                throw new ArgumentException($"Seat '{nationId}' has no token.", nameof(tokens));
            }

            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException($"The token of seat '{nationId}' is empty.", nameof(tokens));
            }

            if (!seen.Add(token))
            {
                throw new ArgumentException("Two seats share one token.", nameof(tokens));
            }
        }
    }

    public IReadOnlyDictionary<string, SeatAssignment> Seats { get; }

    public bool CanAct(string nationId, CampaignSnapshot snapshot) => RefuseAct(nationId, snapshot) is null;

    public OrderRefusal? RefuseAct(string nationId, CampaignSnapshot snapshot)
    {
        if (!Seats.TryGetValue(nationId, out var seat))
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
}
