namespace IC2.Experiments;

/// <summary>Gives no order: what the seat is worth when nobody plays it. It takes the same human-seat rules as any external player.</summary>
public sealed class PassPlayer : IPlayer
{
    public PlayerInfo Info { get; } = new("pass", "1", "ends every turn at once");

    public void Turn(Seat seat)
    {
    }
}

public static class Players
{
    public const string Production = "production";

    public static Dictionary<string, Func<IPlayer>> All { get; } =
        new(StringComparer.Ordinal) {
            ["pass"] = () => new PassPlayer(),
            ["strategist"] = () => new Strategist(new StrategistSettings()),
        };
}
