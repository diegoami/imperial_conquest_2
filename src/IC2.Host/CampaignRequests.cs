using System.Security.Cryptography;
using IC2.Engine.Presentation;
using IC2.Host.Campaigns;

namespace IC2.Host;

public sealed record ScenarioInfo(string Id, string Name, bool Listed, IReadOnlyList<string> Nations);

public sealed record CreateCampaignRequest(
    string? ScenarioId,
    IReadOnlyDictionary<string, string> Seats,
    [property: System.Text.Json.Serialization.JsonIgnore]
    string? OpeningSavePath = null,
    ulong? Seed = null,
    string Battles = "tactical",
    int? LlmTurnTimeoutSeconds = 600,
    int? HumanTurnTimeoutSeconds = null,
    string ComputerBattles = "formula",
    bool? RepeatInterruptedTurn = null);

public sealed record CreatedCampaign(CampaignInfo Info, IReadOnlyDictionary<string, string> SeatTokens);

public static class CampaignRequests
{
    public const int MaximumTimeoutSeconds = 86_400;

    public static CampaignOptions ToOptions(CreateCampaignRequest request)
    {
        if (request.Seats.Count == 0)
        {
            throw new ArgumentException("A campaign needs at least one seat.", nameof(request));
        }

        if (request.ScenarioId is null && request.OpeningSavePath is null)
        {
            throw new ArgumentException("A campaign needs a scenario or an opening save.", nameof(request));
        }

        foreach (var (nation, kind) in request.Seats)
        {
            if (!Enum.TryParse<SeatKind>(kind, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                throw new ArgumentException($"Seat '{nation}' has an unknown kind '{kind}': use llm, human or computer.", nameof(request));
            }
        }

        foreach (var timeout in new[] { request.LlmTurnTimeoutSeconds, request.HumanTurnTimeoutSeconds })
        {
            if (timeout is { } value && (value < 1 || value > MaximumTimeoutSeconds))
            {
                throw new ArgumentException($"A turn timeout is between 1 and {MaximumTimeoutSeconds} seconds, or null for none.", nameof(request));
            }
        }

        var battles = request.Battles.Equals("tactical", StringComparison.OrdinalIgnoreCase)
            ? HumanBattleMode.Tactical
            : request.Battles.Equals("instant", StringComparison.OrdinalIgnoreCase)
                ? HumanBattleMode.Instant
                : throw new ArgumentException($"'{request.Battles}' is not a battle mode; use 'tactical' or 'instant'.", nameof(request));

        return new CampaignOptions(
            request.ScenarioId,
            request.Seed,
            request.Seats.ToDictionary(pair => pair.Key, pair => Enum.Parse<SeatKind>(pair.Value, ignoreCase: true), StringComparer.Ordinal),
            battles,
            request.OpeningSavePath,
            request.LlmTurnTimeoutSeconds,
            request.HumanTurnTimeoutSeconds,
            request.ComputerBattles switch
            {
                "formula" => ComputerBattleMode.Formula,
                "map" => ComputerBattleMode.Map,
                _ => throw new ArgumentException("Computer battles must use formula or map.", nameof(request)),
            },
            request.RepeatInterruptedTurn);
    }

    public static string NewToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToHexStringLower(bytes);
    }

    public static IReadOnlyDictionary<string, string> TokensFor(IEnumerable<string> nations) =>
        nations.ToDictionary(nation => nation, _ => NewToken(), StringComparer.Ordinal);
}
