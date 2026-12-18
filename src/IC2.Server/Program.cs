using IC2.Host;
using IC2.Host.Orchestration;
using IC2.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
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
                    perMinute = int.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--burst":
                    burst = int.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture);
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
        if (options.Urls is { } urls)
        {
            builder.WebHost.UseUrls(urls);
        }

        
        var host = GameHost.Open(options.GameDataDirectory, options.DataDirectory);
        var tokens = HostTokenStore.Open(options);
        builder.Services.AddSingleton(host);
        builder.Services.AddSingleton(tokens);
        builder.Services.AddSingleton(options);
        HttpApi.AddServices(builder.Services, options);

        var app = builder.Build();
        HttpApi.UsePipeline(app, options);
        HttpApi.Map(app, options, host, tokens);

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
            _ = host.StartTurnClock(TimeSpan.FromSeconds(1));
        }

        return app;
    }

    public static async Task Main(string[] args)
    {
        var options = TestOptions?.Invoke() ?? ParseOptions(args);
        await Build(options).RunAsync();
    }
}
