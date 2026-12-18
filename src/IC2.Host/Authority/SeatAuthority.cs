using IC2.Engine.Model;
using IC2.Host.Campaigns;
using IC2.Host.Orders;

namespace IC2.Host.Authority;

public sealed class SeatAuthority
{
    private readonly Dictionary<string, string> _nationByToken = new(StringComparer.Ordinal);

    public SeatAuthority(IReadOnlyDictionary<string, SeatAssignment> seats, IReadOnlyDictionary<string, string> tokens)
    {
        Seats = seats;
        foreach (var (nationId, token) in tokens)
        {
            if (!seats.TryGetValue(nationId, out var seat) || !seat.IsExternal)
            {
                throw new ArgumentException($"Nation '{nationId}' holds no external seat.", nameof(tokens));
            }

            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException($"The token of seat '{nationId}' is empty.", nameof(tokens));
            }

            if (!_nationByToken.TryAdd(token, nationId))
            {
                throw new ArgumentException("Two seats share one token.", nameof(tokens));
            }
        }

        if (_nationByToken.Count != seats.Values.Count(seat => seat.IsExternal))
        {
            throw new ArgumentException("Every external seat needs exactly one token.", nameof(tokens));
        }
    }

    public IReadOnlyDictionary<string, SeatAssignment> Seats { get; }

    public string? NationFor(string? token) =>
        token is not null && _nationByToken.TryGetValue(token, out var nationId) ? nationId : null;

    public bool CanAct(string nationId, CampaignSnapshot snapshot) =>
        RefuseAct(nationId, snapshot) is null;

    public OrderRefusal? RefuseAct(string nationId, CampaignSnapshot snapshot)
    {
        if (!Seats.TryGetValue(nationId, out var seat))
        {
            return new OrderRefusal("unknown_seat", $"'{nationId}' holds no seat in this campaign.");
        }

        if (!seat.IsExternal)
        {
            return new OrderRefusal("not_your_seat", $"'{nationId}' is played by the computer.");
        }

        if (snapshot.IsGameOver)
        {
            return new OrderRefusal("game_over", "The game is over. No further orders are accepted.");
        }

        if (snapshot.OpenBattle is not null)
        {
            return new OrderRefusal("battle_open", "A battle is open. Only battle orders are accepted until it ends.");
        }

        if (!snapshot.Seats.TryGetValue(nationId, out var state) || state.HasFallen)
        {
            return new OrderRefusal("seat_fallen", $"'{nationId}' has fallen and is played by the computer from now on.");
        }

        if (snapshot.ActiveNationId != nationId)
        {
            return new OrderRefusal(
                "not_your_turn",
                snapshot.ActiveNationId is { } active ? $"It is '{active}'s turn, not '{nationId}'s." : "No seat is to move.");
        }

        return null;
    }
}
