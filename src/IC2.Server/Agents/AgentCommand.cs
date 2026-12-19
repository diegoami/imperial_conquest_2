using System.Globalization;
using ModelContextProtocol;
using ModelContextProtocol.Client;

namespace IC2.Server.Agents;

public sealed record AgentOptions(
    string Url,
    string Campaign,
    string Seat,
    string Provider,
    string Model,
    string ConfigPath,
    string DataDirectory,
    int ToolCalls,
    int Tokens,
    int WaitSeconds);

public static class AgentCommand
{
    public const int Failed = 1;

    public const int Usage = 2;

    public static readonly string[] Providers = [OpenAiProvider.Name, AnthropicProvider.Name];

    public static string DefaultDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ic2", "agents");

    public const string UsageText = "agent run --url <address of the host's /mcp> --campaign <id> --seat <nation> --provider <openai|anthropic-compatible> --model <name> [--config <file>] [--data-dir <directory>] [--tool-calls <n>] [--tokens <n>] [--wait <seconds>]";

    public static AgentOptions Parse(string[] args)
    {
        if (args.FirstOrDefault() != "run")
        {
            throw new ArgumentException("Usage: " + UsageText);
        }

        args = args.Skip(1).ToArray();
        string? url = null;
        string? campaign = null;
        string? seat = null;
        string? provider = null;
        string? model = null;
        string? config = null;
        string? data = null;
        var toolCalls = 60;
        var tokens = 1_000_000;
        var wait = 3600;
        for (var index = 0; index < args.Length; index++)
        {
            string Next() => index + 1 < args.Length ? args[++index] : throw new ArgumentException($"'{args[index]}' needs a value.");

            int Whole(string text, string name, int minimum, int maximum) =>
                int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed >= minimum && parsed <= maximum
                    ? parsed
                    : throw new ArgumentException($"'{name}' is a whole number from {minimum} to {maximum}.");

            switch (args[index])
            {
                case "--url":
                    url = Next();
                    break;
                case "--campaign":
                    campaign = Next();
                    break;
                case "--seat":
                    seat = Next();
                    break;
                case "--provider":
                    provider = Next();
                    break;
                case "--model":
                    model = Next();
                    break;
                case "--config":
                    config = Next();
                    break;
                case "--data-dir":
                    data = Next();
                    break;
                case "--tool-calls":
                    toolCalls = Whole(Next(), "--tool-calls", 1, 1000);
                    break;
                case "--tokens":
                    tokens = Whole(Next(), "--tokens", 1000, 100_000_000);
                    break;
                case "--wait":
                    wait = Whole(Next(), "--wait", 1, 86_400);
                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{args[index]}'.");
            }
        }

        var path = config ?? Environment.GetEnvironmentVariable(AgentConfig.PathVariable);
        return new AgentOptions(
            url is not null && Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme is "http" or "https" ? url.TrimEnd('/')
                : throw new ArgumentException("--url <address of the host's /mcp> is required."),
            campaign is { } id && IsName(id) ? id : throw new ArgumentException("--campaign <the campaign id> is required."),
            seat is { } nation && IsName(nation) ? nation : throw new ArgumentException("--seat <the id of your nation> is required."),
            provider is { } chosen && Providers.Contains(chosen, StringComparer.Ordinal) ? chosen
                : throw new ArgumentException($"--provider is one of: {string.Join(", ", Providers)}."),
            model is { Length: > 0 } name ? name : throw new ArgumentException("--model <the provider's name of the model> is required."),
            path is { Length: > 0 } named ? named : AgentConfig.DefaultLocation,
            data ?? DefaultDataDirectory,
            toolCalls,
            tokens,
            wait);
    }

    public static async Task<int> RunAsync(AgentOptions options, TextWriter output, TextWriter error)
    {
        var config = AgentConfig.Load(options.ConfigPath);
        var settings = config.Providers.GetValueOrDefault(options.Provider)
            ?? throw new ArgumentException(
                $"The agent config at {options.ConfigPath} has no provider named '{options.Provider}'. It has: {string.Join(", ", config.Providers.Keys)}.");
        var key = Secret(settings.ApiKeyEnv, options.ConfigPath);
        var tokenVariable = config.Seats.GetValueOrDefault(options.Campaign)?.GetValueOrDefault(options.Seat)
            ?? throw new ArgumentException($"The agent config at {options.ConfigPath} has no seat '{options.Seat}' in campaign '{options.Campaign}'.");
        var token = Secret(tokenVariable, options.ConfigPath);
        var redactor = new Redactor(key, token);

        McpClient client;
        try
        {
            client = await McpClient.CreateAsync(SeatConnection.Transport(options.Url, token), new McpClientOptions(), loggerFactory: null, CancellationToken.None);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            await error.WriteLineAsync(redactor.Clean($"Cannot reach the host at {options.Url}: {failure.Message}"));
            return Failed;
        }

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(4) };
        IAgentProvider provider = options.Provider == AnthropicProvider.Name
            ? new AnthropicProvider(http, settings.BaseUrl, key, options.Model, redactor)
            : new OpenAiProvider(http, settings.BaseUrl, key, options.Model, redactor);
        await using (client)
        {
            return await new AgentRunner(options, provider, new SeatConnection(client), redactor, output, error).RunAsync();
        }
    }

    private static string Secret(string variable, string path) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value ? value
            : throw new ArgumentException($"The environment variable {variable}, named in {path}, is not set.");

    private static bool IsName(string text) =>
        text.Length is > 0 and <= 64 && char.IsAsciiLetterOrDigit(text[0]) && text.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_');
}
