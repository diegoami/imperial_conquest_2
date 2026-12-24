using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using IC2.Host;
using IC2.Host.Campaigns;
using IC2.Host.Orders;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace IC2.Server.Mcp;

public sealed record ToolError(string Code, string Message);

public sealed class ToolRefusal(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed record McpIdentity(string Token, string? CampaignId, string? NationId, bool IsSpectator)
{
    public const string AuthenticationType = "Bearer";
    public const string TokenClaim = "ic2:token";
    public const string CampaignClaim = "ic2:campaign";
    public const string NationClaim = "ic2:nation";

    public static McpIdentity? From(ClaimsPrincipal? user)
    {
        if (user is null || user.Identity is not { IsAuthenticated: true } || user.FindFirst(TokenClaim)?.Value is not { } token)
        {
            return null;
        }

        return new McpIdentity(
            token,
            user.FindFirst(CampaignClaim)?.Value,
            user.FindFirst(NationClaim)?.Value,
            user.IsInRole("spectator"));
    }

    public ClaimsPrincipal ToPrincipal()
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, IsSpectator ? "spectator" : CampaignId + "/" + NationId),
            new(TokenClaim, Token),
            new(ClaimTypes.Role, IsSpectator ? "spectator" : "seat"),
        };
        if (CampaignId is { } campaign)
        {
            claims.Add(new Claim(CampaignClaim, campaign));
        }

        if (NationId is { } nation)
        {
            claims.Add(new Claim(NationClaim, nation));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, AuthenticationType));
    }
}

public readonly record struct ToolCall(
    GameHost Host, McpIdentity Identity, IReadOnlyDictionary<string, JsonElement> Arguments, CancellationToken CancellationToken)
{
    public string Token => Identity.Token;

    public void Only(params string[] names)
    {
        var unknown = Arguments.Keys.Where(name => !names.Contains(name, StringComparer.Ordinal)).ToArray();
        if (unknown.Length > 0)
        {
            throw new ToolRefusal(
                OrderCodes.InvalidArguments,
                $"'{string.Join("', '", unknown)}' is not an argument here. The arguments are: {string.Join(", ", names)}.");
        }
    }

    public string? Text(string name) =>
        !Arguments.TryGetValue(name, out var value) || value.ValueKind is JsonValueKind.Null ? null
        : value.ValueKind is JsonValueKind.String ? value.GetString()
        : throw Expected(name, "text");

    public string Need(string name) => Text(name) ?? throw Expected(name, "text");

    public int? Number(string name, int minimum = 0, int maximum = OrderGateway.MaximumNumber)
    {
        if (!Arguments.TryGetValue(name, out var value) || value.ValueKind is JsonValueKind.Null)
        {
            return null;
        }

        var number = value.ValueKind is JsonValueKind.Number && value.TryGetInt32(out var parsed) ? parsed
            : value.ValueKind is JsonValueKind.String && int.TryParse(value.GetString(), out var read) ? read
            : throw Expected(name, "a whole number");
        return number >= minimum && number <= maximum ? number
            : throw new ToolRefusal(OrderCodes.InvalidArguments, $"'{name}' must be between {minimum} and {maximum}.");
    }

    public bool Flag(string name, bool fallback = false) =>
        !Arguments.TryGetValue(name, out var value) || value.ValueKind is JsonValueKind.Null ? fallback
        : value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean()
        : value.ValueKind is JsonValueKind.String && bool.TryParse(value.GetString(), out var read) ? read
        : throw Expected(name, "true or false");

    public int NeedNumber(string name, int minimum = 0, int maximum = OrderGateway.MaximumNumber) =>
        Number(name, minimum, maximum) ?? throw Expected(name, "a whole number");

    public JsonObject? Object(string name) =>
        !Arguments.TryGetValue(name, out var value) || value.ValueKind is JsonValueKind.Null ? null
        : value.ValueKind is JsonValueKind.Object ? JsonNode.Parse(value.GetRawText()) as JsonObject
        : throw Expected(name, "an object");

    private ToolRefusal Expected(string name, string kind) =>
        new(OrderCodes.InvalidArguments, $"'{name}' is required and must be {kind}.");
}

internal static class McpJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        NumberHandling = JsonNumberHandling.Strict,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static JsonObject Schema(Type type) => (JsonObject)JsonNode.Parse(AIJsonUtilities.CreateJsonSchema(type, serializerOptions: Options).GetRawText())!;

    public static string Text(object? value) => JsonSerializer.Serialize(value, Options);

    public static JsonElement Element(JsonNode? node) => JsonSerializer.SerializeToElement(node, Options);

    public static JsonObject Input((JsonObject Properties, string[] Required) input) =>
        new()
        {
            ["type"] = "object",
            ["properties"] = input.Properties.DeepClone(),
            ["required"] = new JsonArray(input.Required.Select(name => (JsonNode?)JsonValue.Create(name)).ToArray()),
            ["additionalProperties"] = false,
        };
}

internal static class Schema
{
    public static JsonObject Text(string description, bool nullable = false) =>
        new() { ["type"] = nullable ? new JsonArray("string", "null") : "string", ["description"] = description };

    public static JsonObject Number(string description, int minimum, int maximum = OrderGateway.MaximumNumber) =>
        new() { ["type"] = "integer", ["minimum"] = minimum, ["maximum"] = maximum, ["description"] = description };

    public static JsonObject Flag(string description) => new() { ["type"] = "boolean", ["description"] = description };

    public static JsonObject OneOf(string description, params string[] values) =>
        new()
        {
            ["type"] = "string",
            ["enum"] = new JsonArray(values.Select(value => (JsonNode?)JsonValue.Create(value)).ToArray()),
            ["description"] = description,
        };

    public static JsonObject Object(string description) => new() { ["type"] = new JsonArray("object", "null"), ["description"] = description };

    public static (JsonObject Properties, string[] Required) Args(params (string Name, JsonObject Schema, bool Required)[] arguments) =>
        new(
            new JsonObject(arguments.Select(argument => KeyValuePair.Create<string, JsonNode?>(argument.Name, (JsonNode?)argument.Schema.DeepClone()))),
            arguments.Where(argument => argument.Required).Select(argument => argument.Name).ToArray());
}

internal enum Access
{
    Read,
    Plan,
    Act,
}

internal sealed class SeatTool(
    GameHost host,
    string name,
    string description,
    Access access,
    (JsonObject Properties, string[] Required) input,
    Type result,
    Func<ToolCall, CancellationToken, ValueTask<object?>> call) : McpServerTool
{
    private static readonly JsonObject ErrorSchema = McpJson.Schema(typeof(ToolError));

    public override Tool ProtocolTool { get; } = new()
    {
        Name = name,
        Description = description,
        InputSchema = McpJson.Element(McpJson.Input(input)),
        OutputSchema = McpJson.Element(access == Access.Act ? McpJson.Schema(result) : new JsonObject { ["anyOf"] = new JsonArray(McpJson.Schema(result), ErrorSchema.DeepClone()) }),
        Annotations = new ToolAnnotations
        {
            Title = name,
            ReadOnlyHint = access != Access.Act,
            IdempotentHint = access != Access.Act,
            DestructiveHint = access == Access.Act ? null : false,
            OpenWorldHint = false,
        },
    };

    public override IReadOnlyList<object> Metadata => [];

    public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
    {
        if (McpIdentity.From(request.User) is not { } identity)
        {
            return Fail(new ToolError("unauthorized", "A seat or spectator token is required."));
        }

        if (identity.IsSpectator)
        {
            return Fail(new ToolError("forbidden", "A spectator token has no seat. It reads the resources of each campaign instead."));
        }

        try
        {
            var arguments = request.Params.Arguments is { } given
                ? new Dictionary<string, JsonElement>(given, StringComparer.Ordinal)
                : new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            var node = JsonSerializer.SerializeToNode(await call(new ToolCall(host, identity, arguments, cancellationToken), cancellationToken), McpJson.Options);
            return new CallToolResult
            {
                StructuredContent = McpJson.Element(node as JsonObject ?? new JsonObject { ["value"] = node }),
                Content = [new TextContentBlock { Text = node?.ToJsonString(McpJson.Options) ?? "null" }],
            };
        }
        catch (ToolRefusal refusal)
        {
            return Fail(new ToolError(refusal.Code, refusal.Message));
        }
        catch (ArgumentException error)
        {
            return Fail(new ToolError(OrderCodes.InvalidArguments, error.Message));
        }
        catch (CampaignBrokenException error)
        {
            return Fail(new ToolError("campaign_broken", error.Message));
        }
    }

    private static CallToolResult Fail(ToolError error) =>
        new()
        {
            IsError = true,
            StructuredContent = McpJson.Element(JsonSerializer.SerializeToNode(error, McpJson.Options)),
            Content = [new TextContentBlock { Text = error.Code + ": " + error.Message }],
        };
}
