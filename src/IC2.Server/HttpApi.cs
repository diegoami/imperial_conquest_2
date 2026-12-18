using System.Text.Json.Nodes;
using System.Text.Json;
using System.Threading.RateLimiting;
using IC2.Host;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using IC2.Host.Orchestration;
using IC2.Host.Persistence;
using Microsoft.AspNetCore.RateLimiting;

namespace IC2.Server;

public sealed record HandOverRequest(string Token, string Kind);

public sealed record OrderRequest(string? Verb, JsonElement? Arguments, string? RequestId);

public sealed record RequestKey(string? RequestId);

public sealed class HttpError(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;

    public string Code { get; } = code;
}

public static class HttpApi
{
    public const string RatePolicy = "per-token";

    public static void AddServices(IServiceCollection services, ServerOptions options)
    {
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(RatePolicy, context => RateLimitPartition.GetTokenBucketLimiter(
                Partition(context),
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = options.Burst,
                    TokensPerPeriod = Math.Max(1, options.RequestsPerMinute / 60),
                    ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }));
            limiter.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.Headers.RetryAfter = "1";
                await context.HttpContext.Response.WriteAsync(HostJson.Serialize(new { error = new { code = "rate_limited", message = "Too many requests; retry later." } }), cancellationToken);
            };
        });

        if (options.AllowOrigin is { } origin)
        {
            services.AddCors(cors => cors.AddPolicy("allowed", policy => policy.WithOrigins(origin).AllowAnyHeader().AllowAnyMethod()));
        }
    }

    public static void UsePipeline(WebApplication app, ServerOptions options)
    {
        app.UseExceptionHandler(error => error.Run(async context =>
        {
            var failure = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
            var error2 = failure switch
            {
                HttpError known => known,
                ArgumentException argument => new HttpError(400, "invalid_request", argument.Message),
                KeyNotFoundException missing => new HttpError(400, "invalid_request", missing.Message),
                UnknownSeatTokenException => new HttpError(401, "unauthorized", "A seat token is required."),
                UnknownCampaignException gone => new HttpError(404, "unknown_campaign", gone.Message),
                CampaignBrokenException broken => new HttpError(409, "campaign_broken", broken.Message),
                _ => new HttpError(500, "internal", "The server could not handle the request."),
            };
            context.Response.StatusCode = error2.Status;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(HostJson.Serialize(new { error = new { code = error2.Code, message = error2.Message } }));
        }));

        if (options.AllowOrigin is not null)
        {
            app.UseCors("allowed");
        }

        app.Use(async (context, next) =>
        {
            if (context.Request.ContentLength > options.MaximumBodyBytes)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(HostJson.Serialize(new
                {
                    error = new { code = "body_too_large", message = $"The body is larger than {options.MaximumBodyBytes} bytes." },
                }));
                return;
            }

            await next();
        });

        app.UseRateLimiter();
    }

    public static void Map(WebApplication app, ServerOptions options, GameHost host, HostTokens tokens)
    {
        var api = app.MapGroup("/api").RequireRateLimiting(RatePolicy);

        api.MapPost("/admin/campaigns", async (CreateCampaignRequest request, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "admin");
            var created = await host.CreateCampaignAsync(request, ct);
            return Json(new { campaign = created.Info, seatTokens = created.SeatTokens });
        });

        api.MapGet("/admin/campaigns", (HttpContext context) =>
        {
            Require(context, tokens, host, "admin");
            return Json(host.ListCampaigns());
        });

        api.MapGet("/admin/recovery", (HttpContext context) =>
        {
            Require(context, tokens, host, "admin");
            return Json(new { issues = host.RecoveryIssues, recovered = host.RecoveredCampaignIds, clockFailures = host.ClockFailures });
        });

        api.MapGet("/admin/campaigns/{campaignId}/turns", (string campaignId, HttpContext context) =>
        {
            Require(context, tokens, host, "admin", "spectator");
            return Json(host.Turns(campaignId));
        });

        api.MapGet("/admin/campaigns/{campaignId}/feed", (string campaignId, int? afterIndex, HttpContext context) =>
        {
            Require(context, tokens, host, "admin", "spectator");
            return Json(host.Feed(campaignId, afterIndex ?? 0));
        });

        api.MapPost("/admin/campaigns/{campaignId}/pause", async (string campaignId, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "admin");
            await host.PauseAsync(campaignId, ct);
            return Results.NoContent();
        });

        api.MapPost("/admin/campaigns/{campaignId}/resume", async (string campaignId, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "admin");
            await host.ResumeAsync(campaignId, ct);
            return Results.NoContent();
        });

        api.MapPost("/admin/campaigns/{campaignId}/checkpoints", async (string campaignId, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "admin");
            return Json(new { written = await host.CheckpointAsync(campaignId, ct) });
        });

        api.MapPut("/admin/campaigns/{campaignId}/seats/{nationId}", async (
            string campaignId, string nationId, HandOverRequest request, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "admin");
            if (!Enum.TryParse<SeatKind>(request.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind) || kind == SeatKind.Computer)
            {
                throw new HttpError(400, "invalid_request", "'kind' is llm or human.");
            }

            ArgumentException.ThrowIfNullOrWhiteSpace(request.Token);
            await host.HandOverSeatAsync(campaignId, nationId, kind, request.Token, ct);
            return Results.NoContent();
        });

        api.MapDelete("/admin/campaigns/{campaignId}", (string campaignId, HttpContext context) =>
        {
            Require(context, tokens, host, "admin");
            return host.DeleteCampaign(campaignId) ? Results.NoContent() : Results.NotFound();
        });

        api.MapGet("/campaigns/{campaignId}/me", (string campaignId, HttpContext context) =>
        {
            var token = Seat(context, tokens, host, campaignId, write: false);
            var status = host.Status(token);
            return Json(new { campaignId, nationId = status.You.NationId, status, turns = host.Turns(campaignId) });
        });

        api.MapGet("/campaigns/{campaignId}/turns", (string campaignId, HttpContext context) =>
        {
            Seat(context, tokens, host, campaignId, write: false);
            return Json(host.Turns(campaignId));
        });

        api.MapGet("/campaigns/{campaignId}/views/{view}", (string campaignId, string view, HttpContext context) =>
        {
            var token = Seat(context, tokens, host, campaignId, write: false);
            return Json(Read(host, token, view, context.Request.Query));
        });

        api.MapGet("/campaigns/{campaignId}/plan/{view}", (string campaignId, string view, HttpContext context) =>
        {
            var token = Seat(context, tokens, host, campaignId, write: false);
            return Json(Plan(host, token, view, context.Request.Query));
        });

        api.MapPost("/campaigns/{campaignId}/orders", async (string campaignId, HttpRequest request, HttpContext context, CancellationToken ct) =>
        {
            var token = Seat(context, tokens, host, campaignId, write: true);
            var body = await ReadBody<OrderRequest>(request, ct) ?? throw new HttpError(400, "invalid_json", "A body is required.");
            if (body.Arguments is { ValueKind: not (JsonValueKind.Object or JsonValueKind.Null) })
            {
                throw new HttpError(400, "invalid_request", "'arguments' must be an object.");
            }

            var arguments = body.Arguments is { ValueKind: JsonValueKind.Object } element ? JsonNode.Parse(element.GetRawText()) as JsonObject : null;
            return Json(await host.SubmitOrderAsync(token, body.Verb, arguments, body.RequestId, ct));
        });

        api.MapGet("/campaigns/{campaignId}/feed", async (string campaignId, int? afterIndex, HttpContext context, CancellationToken ct) =>
        {
            Seat(context, tokens, host, campaignId, write: false);
            await WriteFeedAsync(context.Response, afterIndex ?? 0, cursor => host.Feed(campaignId, cursor), ct);
            return Results.Empty;
        });

        api.MapGet("/spectator/campaigns/{campaignId}", (string campaignId, HttpContext context) =>
        {
            Require(context, tokens, host, "spectator");
            var turns = host.Turns(campaignId);
            return Json(turns);
        });

        api.MapGet("/spectator/campaigns/{campaignId}/feed", async (string campaignId, int? afterIndex, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "spectator");
            await WriteFeedAsync(context.Response, afterIndex ?? 0, cursor => host.Feed(campaignId, cursor), ct);
            return Results.Empty;
        });

        if (options.EnableFaultEndpoint)
        {
            api.MapGet("/admin/fault", (HttpContext _) => throw new InvalidOperationException("injected fault"));
        }
    }

    private static IResult Json(object value) => Results.Text(HostJson.Serialize(value), "application/json");

    private static string? Bearer(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..].Trim() : null;
    }

    private static void Require(HttpContext context, HostTokens tokens, GameHost host, params string[] roles)
    {
        var token = Bearer(context);
        var role = token is null ? null : HostTokenStore.RoleOf(tokens, token);
        if (role is not null && roles.Contains(role, StringComparer.Ordinal))
        {
            return;
        }

        throw new HttpError(
            role is null && token is not null && host.ResolveSeat(token) is null ? 401 : 403,
            role is null && token is not null && host.ResolveSeat(token) is null ? "unauthorized" : "forbidden",
            role is null && token is not null && host.ResolveSeat(token) is null ? "A valid bearer token is required." : "This token may not do that.");
    }

    private static string Seat(HttpContext context, HostTokens tokens, GameHost host, string campaignId, bool write)
    {
        var token = Bearer(context);
        if (token is not null && HostTokenStore.RoleOf(tokens, token) is { } role)
        {
            throw new HttpError(
                403,
                "forbidden",
                role == "spectator" ? "A spectator token reads through the spectator endpoints; it does not act." : "Use the admin endpoints.");
        }

        if (token is null || host.ResolveSeat(token) is not { } seat)
        {
            throw new HttpError(401, "unauthorized", "A seat token is required.");
        }

        if (seat.CampaignId != campaignId)
        {
            throw new HttpError(403, "other_campaign", "The token belongs to another campaign.");
        }

        return token;
    }

    private static async Task<T?> ReadBody<T>(HttpRequest request, CancellationToken ct)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(request.Body, new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
        }
        catch (JsonException)
        {
            throw new HttpError(400, "invalid_json", "The body is not valid JSON.");
        }
    }

    private static object Read(GameHost host, string token, string view, IQueryCollection query) => view switch
    {
        "status" => host.Status(token),
        "map" => host.Map(token, Int(query, "x", 0), Int(query, "y", 0), Int(query, "w", 80), Int(query, "h", 50)),
        "nations" => host.Nations(token),
        "armies" => host.Armies(token, query["nation"]),
        "fleets" => host.Fleets(token, query["nation"]),
        "cities" => host.Cities(token, query["nation"]),
        "nation" => host.Nation(token, Required(query, "nation")) ?? throw new HttpError(404, "unknown_nation", "No such nation."),
        "city" => host.City(token, Required(query, "id")) ?? throw new HttpError(404, "unknown_city", "No such city."),
        "force" => host.Force(token, Required(query, "id")) ?? throw new HttpError(404, "unknown_force", "No such army or fleet."),
        "events" => host.Events(token, Int(query, "since", 0)),
        _ => throw new HttpError(404, "unknown_view", $"'{view}' is not a view."),
    };

    private static object Plan(GameHost host, string token, string view, IQueryCollection query) => view switch
    {
        "moves" => host.Moves(token, Required(query, "id")),
        "check_attack" => host.CheckAttack(token, Required(query, "id")),
        "city_orders" => host.CityOrders(token, Required(query, "id")),
        "tax_preview" => host.TaxPreview(token, Int(query, "rate", 0)),
        _ => throw new HttpError(404, "unknown_view", $"'{view}' is not a plan view."),
    };

    private static string Required(IQueryCollection query, string name) =>
        query.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.ToString()
            : throw new HttpError(400, "missing_argument", $"'{name}' is required.");

    private static int Int(IQueryCollection query, string name, int fallback) =>
        query.TryGetValue(name, out var value) && int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;

    private static string Partition(HttpContext context)
    {
        var token = Bearer(context);
        return token is null ? "ip:" + context.Connection.RemoteIpAddress : "token:" + TokenHash.Of(token);
    }

    private static async Task WriteFeedAsync(HttpResponse response, int cursor, Func<int, IReadOnlyList<FeedEvent>> next, CancellationToken ct)
    {
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        var keepAlive = DateTimeOffset.UtcNow;
        while (!ct.IsCancellationRequested)
        {
            foreach (var feed in next(cursor))
            {
                await response.WriteAsync($"id: {feed.Index}\nevent: {feed.Kind}\ndata: {HostJson.Serialize(feed)}\n\n", ct);
                cursor = feed.Index;
            }

            await response.Body.FlushAsync(ct);
            if (DateTimeOffset.UtcNow - keepAlive > TimeSpan.FromSeconds(15))
            {
                await response.WriteAsync(": keep-alive\n\n", ct);
                await response.Body.FlushAsync(ct);
                keepAlive = DateTimeOffset.UtcNow;
            }

            await Task.Delay(250, ct);
        }
    }
}
