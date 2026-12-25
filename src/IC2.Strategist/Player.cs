using System.Text.Json.Nodes;
using IC2.Host.Abstractions;
using IC2.Host.Orders;

namespace IC2.Experiments;

/// <summary>
/// What a programmed player gets: the seat's own reads and orders, as the MCP tools give them, and nothing of the host behind them.
/// The seat's token goes with every call of <see cref="Reads"/>.
/// </summary>
public sealed class Seat(IStrategistReads api, string token, string nationId, Func<string, JsonObject?, OrderOutcome> order)
{
    public string NationId { get; } = nationId;

    public string Token { get; } = token;

    public IStrategistReads Reads { get; } = api;

    public OrderOutcome Order(string verb, JsonObject? arguments = null) => order(verb, arguments);
}

/// <summary>A player of one seat. Add a class here and to the experiment runner to benchmark it (#2188).</summary>
public interface IPlayer
{
    PlayerInfo Info { get; }

    /// <summary>Gives this turn's orders. The runner ends the turn.</summary>
    void Turn(Seat seat);
}

public sealed record PlayerInfo(string Name, string Version, string Settings);
