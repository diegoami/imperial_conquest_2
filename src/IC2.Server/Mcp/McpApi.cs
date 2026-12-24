using IC2.Host;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace IC2.Server.Mcp;

public static class McpApi
{
    public const string Path = "/mcp";
    public const string ServerName = "ic2";
    public const string SeatTokenVariable = "IC2_SEAT_TOKEN";

    public static void AddServices(IServiceCollection services, GameHost host)
    {
        services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation
                {
                    Name = ServerName,
                    Version = typeof(McpApi).Assembly.GetName().Version?.ToString(3) ?? "0.0.0",
                };

                options.Capabilities = new ServerCapabilities { Tools = new ToolsCapability(), Resources = new ResourcesCapability() };
            })
            .WithHttpTransport(transport =>
            {
                transport.SessionMode = HttpServerSessionMode.StatefulForInitializeClients;
                transport.ConfigureSessionOptions = (context, options, _) =>
                {
                    var identity = McpIdentity.From(context.User)
                        ?? throw new InvalidOperationException("The MCP endpoint authenticated no caller.");
                    var collection = new McpServerResourceCollection();
                    foreach (var resource in McpResources.For(host, identity))
                    {
                        collection.Add(resource);
                    }

                    options.ResourceCollection = collection;
                    return Task.CompletedTask;
                };
            })
            .AddAuthorizationFilters()
            .WithTools(McpTools.All(host));
    }

    public static void Map(WebApplication app, GameHost host, HostTokens tokens)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments(Path))
            {
                context.User = Authenticate(context, host, tokens).ToPrincipal();
            }

            await next();
        });
        app.MapMcp(Path).RequireRateLimiting(HttpApi.RatePolicy);
    }

    public static McpIdentity Authenticate(HttpContext context, GameHost host, HostTokens tokens)
    {
        var token = HttpApi.Bearer(context);
        var role = token is null ? null : HostTokenStore.RoleOf(tokens, token);
        if (role is "admin")
        {
            throw new HttpError(403, "forbidden", "Use a seat or spectator token here.");
        }

        return role is "spectator" ? new McpIdentity(token!, null, null, true)
            : token is not null && host.ResolveSeat(token) is { } seat ? new McpIdentity(token, seat.CampaignId, seat.NationId, false)
            : throw new HttpError(401, "unauthorized", "A seat or spectator bearer token is required.");
    }
}
