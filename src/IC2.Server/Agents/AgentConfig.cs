using System.Text.Json;
using System.Text.Json.Nodes;

namespace IC2.Server.Agents;

public sealed record ProviderConfig(string BaseUrl, string ApiKeyEnv);

public sealed record AgentConfig(
    IReadOnlyDictionary<string, ProviderConfig> Providers,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Seats)
{
    public const string FileName = "agents.json";

    public const string PathVariable = "IC2_AGENTS_CONFIG";

    public static string DefaultLocation =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ic2", FileName);

    public static AgentConfig Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new ArgumentException($"There is no agent config at {path}. It names the environment variables that hold the provider keys and the seat tokens; the host guide shows its shape.");
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            throw new ArgumentException($"The agent config at {path} cannot be read: {failure.Message}");
        }

        return Parse(text, path);
    }

    public static AgentConfig Parse(string json, string path)
    {
        JsonObject? root;
        try
        {
            root = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            root = null;
        }

        if (root is null)
        {
            throw new ArgumentException($"The agent config at {path} is not a JSON object.");
        }

        var providers = new Dictionary<string, ProviderConfig>(StringComparer.Ordinal);
        foreach (var (name, node) in root["providers"] as JsonObject ?? new JsonObject())
        {
            if (node is not JsonObject provider)
            {
                throw new ArgumentException($"The agent config at {path}: the provider '{name}' is not an object.");
            }

            var baseUrl = Required(provider, "baseUrl", name, path);
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https"))
            {
                throw new ArgumentException($"The agent config at {path}: the provider '{name}' needs a baseUrl that is an http or https address.");
            }

            providers[name] = new ProviderConfig(baseUrl.TrimEnd('/'), Variable(provider, "apiKeyEnv", name, path));
        }

        var seats = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (campaign, node) in root["seats"] as JsonObject ?? new JsonObject())
        {
            if (node is not JsonObject nations)
            {
                throw new ArgumentException($"The agent config at {path}: the campaign '{campaign}' is not an object of seats.");
            }

            var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (nation, entry) in nations)
            {
                if (entry is not JsonObject seat)
                {
                    throw new ArgumentException($"The agent config at {path}: the seat '{nation}' of campaign '{campaign}' is not an object.");
                }

                tokens[nation] = Variable(seat, "tokenEnv", nation, path);
            }

            seats[campaign] = tokens;
        }

        return new AgentConfig(providers, seats);
    }

    private static string Required(JsonObject parent, string name, string owner, string path) =>
        parent[name] is JsonValue value && value.TryGetValue(out string? text) && text.Trim().Length > 0 ? text.Trim()
            : throw new ArgumentException($"The agent config at {path}: '{name}' of '{owner}' is required and must be text.");

    private static string Variable(JsonObject parent, string name, string owner, string path)
    {
        var variable = Required(parent, name, owner, path);
        if (variable.Length > 200 || !char.IsAsciiLetter(variable[0]) && variable[0] != '_'
            || variable.Skip(1).Any(letter => !char.IsAsciiLetterOrDigit(letter) && letter != '_'))
        {
            throw new ArgumentException($"The agent config at {path}: '{name}' of '{owner}' must be an environment variable name: letters, digits and underscores.");
        }

        return variable;
    }
}
