using IC2.Host;
using IC2.Host.Orchestration;
using IC2.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IC2.Server;

public partial class Program
{
    public static ServerOptions ParseOptions(string[] args)
    {
        string? data = null;
        string? urls = null;
        string? origin = null;
        string? gameData = null;
        var perMinute = 120;
        var burst = 30;
        var clock = true;
        for (var index = 0; index < args.Length; index++)
        {
            string Next() => index + 1 < args.Length ? args[++index] : throw new ArgumentException($"'{args[index]}' needs a value.");

            int Whole(string text, string name) =>
                int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed) && parsed > 0
                    ? parsed
                    : throw new ArgumentException($"'{name}' needs a whole number.");

            switch (args[index])
            {
                case "serve":
                    break;
                case "--environment":
                    _ = Next();
                    break;
                case "--data-dir":
                    data = Next();
                    break;
                case "--urls":
                    urls = Next();
                    break;
                case "--allow-origin":
                    origin = Next();
                    break;
                case "--game-data":
                    gameData = Next();
                    break;
                case "--requests-per-minute":
                    perMinute = Whole(Next(), "--requests-per-minute");
                    break;
                case "--burst":
                    burst = Whole(Next(), "--burst");
                    break;
                case "--no-clock":
                    clock = false;
                    break;
                default:
                    if (args[index].StartsWith('-') && args[index].Contains('='))
                    {
                        break;
                    }

                    throw new ArgumentException($"Unknown argument '{args[index]}'.");
            }
        }

        if (perMinute < 60)
        {
            throw new ArgumentException("--requests-per-minute is at least 60.");
        }

        return new ServerOptions
        {
            DataDirectory = data ?? throw new ArgumentException("--data-dir <directory> is required."),
            GameDataDirectory = gameData ?? GameHost.FindGameData(AppContext.BaseDirectory),
            Urls = urls,
            AllowOrigin = origin,
            RequestsPerMinute = perMinute,
            Burst = burst,
            StartClock = clock,
        };
    }

    public static Func<ServerOptions>? TestOptions { get; set; }

    public static WebApplication Build(ServerOptions options)
    {
        options = TestOptions?.Invoke() ?? options;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.UseUrls(options.Urls ?? "http://127.0.0.1:5173");

        var host = GameHost.Open(options.GameDataDirectory, options.DataDirectory);
        var tokens = HostTokenStore.Open(options);
        builder.Services.AddSingleton(host);
        builder.Services.AddSingleton(tokens);
        builder.Services.AddSingleton(options);
        HttpApi.AddServices(builder.Services, options);
        Mcp.McpApi.AddServices(builder.Services, host);

        var app = builder.Build();
        var webRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (Directory.Exists(webRoot))
        {
            var files = new PhysicalFileProvider(webRoot);
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                OnPrepareResponse = (context) => context.Context.Response.Headers.CacheControl = "no-cache",
            });
        }

        HttpApi.UsePipeline(app, options, host, tokens);
        HttpApi.Map(app, options, host, tokens);
        Mcp.McpApi.Map(app, host, tokens);

        if (tokens.NewlyIssued.Count > 0)
        {
            Console.Out.WriteLine("Issued host tokens (shown once; store them now):");
            foreach (var issued in tokens.NewlyIssued)
            {
                Console.Out.WriteLine("  " + issued);
            }
        }

        foreach (var issue in host.RecoveryIssues)
        {
            Console.Out.WriteLine($"Recovery: {issue.CampaignId}: {issue.Message}");
        }

        if (options.StartClock)
        {
            var clock = host.StartTurnClock(TimeSpan.FromSeconds(1));
            app.Lifetime.ApplicationStopping.Register(clock.Dispose);
        }

        return app;
    }

    public static async Task<int> Main(string[] args)
    {
        try
        {
            var token = Environment.GetEnvironmentVariable(Mcp.McpApi.SeatTokenVariable);
            if (args.FirstOrDefault() == "mcp")
            {
                return await Mcp.McpStdioProxy.RunAsync(Mcp.McpStdioProxy.Parse(args.Skip(1).ToArray(), token), Console.In, Console.Out, Console.Error);
            }

            if (args.FirstOrDefault() == "bot")
            {
                var player = Mcp.ScriptedPlayer.Parse(args.Skip(1).ToArray(), token);
                using (var script = File.OpenText(player.ScriptPath))
                {
                    return await Mcp.ScriptedPlayer.RunAsync(player, script, Console.Out, Console.Error);
                }
            }

            if (args.FirstOrDefault() == "agent")
            {
                return await Agents.AgentCommand.RunAsync(Agents.AgentCommand.Parse(args.Skip(1).ToArray()), Console.Out, Console.Error);
            }

            await Build(TestOptions?.Invoke() ?? ParseOptions(args)).RunAsync();
            return 0;
        }
        catch (ArgumentException error)
        {
            await Console.Error.WriteLineAsync(error.Message);
            return 2;
        }
    }
}
