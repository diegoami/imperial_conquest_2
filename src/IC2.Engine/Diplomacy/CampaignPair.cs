using IC2.Engine.Core;
using IC2.Engine.Model;

namespace IC2.Engine.Diplomacy;

/// <summary>A Classical campaign opening with two playable seats in the normal turn order.</summary>
public sealed record CampaignPair(string First, string Second)
{
    public static IReadOnlyList<CampaignPair> Presets { get; } =
        Array.AsReadOnly(new CampaignPair[] { new("dacia", "thracia"), new("galatia", "bithynia"), new("illyria", "greece") });

    public string Id => $"{First}-{Second}";
    public bool Includes(string id) => id == First || id == Second;

    public static CampaignPair Find(string id) =>
        Presets.SingleOrDefault(pair => pair.Id == id) ?? throw new ArgumentException($"Unknown two-seat opening '{id}'.");

    public Scenario Playable(Scenario scenario) => scenario with
    {
        Seats = ValueList.From(scenario.Seats.Select(seat => seat with
        {
            Control = Includes(seat.Nation) ? SeatControl.Human : SeatControl.Ai,
        })),
    };

    internal GameState Prepare(GameState state, Ruleset rules, bool joint)
    {
        if (state.NationById(First) is null || state.NationById(Second) is null || First == Second)
            throw new ArgumentException("Both campaign seats must exist and be distinct.");
        var codes = rules.Diplomacy.StateCodes;
        if (state.Relations.Get(First, Second) != codes.Alliance)
            state = RelationTransitions.FormAlliance(state, rules, First, Second);
        return joint ? RelationTransitions.ShareOpeningWars(state with { JointAlliance = this }, rules, this) : state;
    }

    internal static string? Partner(GameState state, string id)
    {
        if (state.JointAlliance is not { } pair || !pair.Includes(id)
            || state.NationById(pair.First) is not { Control: SeatControl.Human, Eliminated: false }
            || state.NationById(pair.Second) is not { Control: SeatControl.Human, Eliminated: false })
            return null;
        return id == pair.First ? pair.Second : pair.First;
    }

    public static bool Protects(GameState state, string first, string second) => Partner(state, first) == second;
}
