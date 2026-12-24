using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using IC2.Host;
using IC2.Host.Campaigns;
using IC2.Host.Orchestration;
using IC2.Host.Observation;
using IC2.Host.Persistence;
using Microsoft.AspNetCore.RateLimiting;

namespace IC2.Server;

public sealed record HandOverRequest(string Token, string Kind);

public sealed record OrderRequest(string? Verb, JsonElement? Arguments, [property: JsonPropertyName("request_id")] string? RequestId);

public sealed record BattleOrderRequest(string? Action, JsonElement? Arguments, [property: JsonPropertyName("request_id")] string? RequestId);

public sealed record BattleGeneralRequest(string? Nation);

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
                (string)context.Items[PartitionKey]!,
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

    public static void UsePipeline(WebApplication app, ServerOptions options, GameHost host, HostTokens tokens)
    {
        app.UseExceptionHandler(error => error.Run(async context =>
        {
            var failure = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
            var known = failure switch
            {
                HttpError http => http,
                ArgumentException argument => new HttpError(400, "invalid_request", argument.Message),
                KeyNotFoundException missing => new HttpError(400, "invalid_request", missing.Message),
                BadHttpRequestException tooLarge => new HttpError(400, "body_too_large", $"The body is larger than {options.MaximumBodyBytes} bytes."),
                UnknownSeatTokenException => new HttpError(401, "unauthorized", "A seat token is required."),
                UnknownCampaignException gone => new HttpError(404, "unknown_campaign", gone.Message),
                CampaignBrokenException => new HttpError(409, "campaign_broken", "The campaign is suspended because its journal could not be written."),
                _ => new HttpError(500, "internal", "The server could not handle the request."),
            };
            if (known.Status == 401)
            {
                context.Response.Headers.WWWAuthenticate = "Bearer";
            }

            context.Response.StatusCode = known.Status;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(HostJson.Serialize(new { error = new { code = known.Code, message = known.Message } }));
        }));

        if (options.AllowOrigin is not null)
        {
            app.UseCors("allowed");
        }

        app.Use(async (context, next) =>
        {
            var maximum = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
            if (maximum is not null && !maximum.IsReadOnly)
            {
                maximum.MaxRequestBodySize = options.MaximumBodyBytes;
            }

            context.Items[PartitionKey] = Partition(context, tokens, host);
            await next();
            if (!context.Response.HasStarted && context.Response.StatusCode == StatusCodes.Status400BadRequest)
            {
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(HostJson.Serialize(new { error = new { code = "invalid_request", message = "The request could not be read." } }));
            }
        });

        app.UseRateLimiter();
    }

    private const string PartitionKey = "ic2.partition";

    private static string Partition(HttpContext context, HostTokens tokens, GameHost host)
    {
        var token = Bearer(context);
        if (token is not null && (HostTokenStore.RoleOf(tokens, token) is not null || host.ResolveSeat(token) is not null))
        {
            return "token:" + TokenHash.Of(token);
        }

        return "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
    }

    public static void Map(WebApplication app, ServerOptions options, GameHost host, HostTokens tokens)
    {
        var api = app.MapGroup("/api").RequireRateLimiting(RatePolicy);

        api.MapPost("/admin/campaigns", async (HttpRequest request, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "admin");
            var created = await host.CreateCampaignAsync(
                await ReadBody<CreateCampaignRequest>(request, options.MaximumBodyBytes, ct) ?? throw new HttpError(400, "invalid_json", "A body is required."), ct);
            return Json(new { campaign = created.Info, seatTokens = created.SeatTokens });
        });

        api.MapGet("/admin/campaigns", (HttpContext context) =>
        {
            Require(context, tokens, host, "admin");
            return Json(host.ListCampaigns());
        });

        api.MapGet("/admin/scenarios", (HttpContext context) =>
        {
            Require(context, tokens, host, "admin");
            return Json(host.Scenarios());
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

        api.MapGet("/admin/campaigns/{campaignId}/battle", (string campaignId, HttpContext context) =>
        {
            Require(context, tokens, host, "admin", "spectator");
            return Json(host.BattleOf(campaignId));
        });

        api.MapPost("/admin/campaigns/{campaignId}/battle/general", async (
            string campaignId, HttpRequest request, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "admin");
            var body = await ReadBody<BattleGeneralRequest>(request, options.MaximumBodyBytes, ct) ?? throw new HttpError(400, "invalid_json", "A body is required.");
            return Json(await host.SwitchBattleGeneralAsync(campaignId, body.Nation ?? string.Empty, ct));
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
            string campaignId, string nationId, HttpRequest request, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "admin");
            var handOver = await ReadBody<HandOverRequest>(request, options.MaximumBodyBytes, ct) ?? throw new HttpError(400, "invalid_json", "A body is required.");
            if (!Enum.TryParse<SeatKind>(handOver.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind) || kind == SeatKind.Computer)
            {
                throw new HttpError(400, "invalid_request", "'kind' is llm or human.");
            }

            if (string.IsNullOrWhiteSpace(handOver.Token))
            {
                throw new HttpError(400, "invalid_request", "'token' is required.");
            }

            await host.HandOverSeatAsync(campaignId, nationId, kind, handOver.Token, ct);
            return Results.NoContent();
        });

        api.MapDelete("/admin/campaigns/{campaignId}", (string campaignId, HttpContext context) =>
        {
            Require(context, tokens, host, "admin");
            return host.DeleteCampaign(campaignId) ? Results.NoContent() : Results.NotFound();
        });

        api.MapGet("/campaigns/{campaignId}/me", (string campaignId, HttpContext context) =>
        {
            var token = Seat(context, tokens, host, campaignId);
            var status = host.Status(token);
            return Json(new { campaignId, nationId = status.You.NationId, status, turns = host.Turns(campaignId) });
        });

        api.MapGet("/campaigns/{campaignId}/turns", (string campaignId, HttpContext context) =>
        {
            Seat(context, tokens, host, campaignId);
            return Json(host.Turns(campaignId));
        });

        api.MapGet("/campaigns/{campaignId}/views/{view}", (string campaignId, string view, HttpContext context) =>
        {
            var token = Seat(context, tokens, host, campaignId);
            return Json(Read(host, token, view, context.Request.Query));
        });

        api.MapGet("/campaigns/{campaignId}/plan/{view}", (string campaignId, string view, HttpContext context) =>
        {
            var token = Seat(context, tokens, host, campaignId);
            return Json(Plan(host, token, view, context.Request.Query));
        });

        api.MapPost("/campaigns/{campaignId}/orders", async (string campaignId, HttpRequest request, HttpContext context, CancellationToken ct) =>
        {
            var token = Seat(context, tokens, host, campaignId);
            var body = await ReadBody<OrderRequest>(request, options.MaximumBodyBytes, ct) ?? throw new HttpError(400, "invalid_json", "A body is required.");
            if (body.Arguments is { ValueKind: not (JsonValueKind.Object or JsonValueKind.Null) })
            {
                throw new HttpError(400, "invalid_request", "'arguments' must be an object.");
            }

            var arguments = body.Arguments is { ValueKind: JsonValueKind.Object } element ? JsonNode.Parse(element.GetRawText()) as JsonObject : null;
            return Json(await host.SubmitOrderAsync(token, body.Verb, arguments, body.RequestId, ct));
        });

        api.MapGet("/campaigns/{campaignId}/battle", (string campaignId, HttpContext context) =>
        {
            var token = Seat(context, tokens, host, campaignId);
            return Json(host.Battle(token));
        });

        api.MapPost("/campaigns/{campaignId}/battle", async (string campaignId, HttpRequest request, HttpContext context, CancellationToken ct) =>
        {
            var token = Seat(context, tokens, host, campaignId);
            var body = await ReadBody<BattleOrderRequest>(request, options.MaximumBodyBytes, ct) ?? throw new HttpError(400, "invalid_json", "A body is required.");
            if (body.Arguments is { ValueKind: not (JsonValueKind.Object or JsonValueKind.Null) })
            {
                throw new HttpError(400, "invalid_request", "'arguments' must be an object.");
            }

            var arguments = body.Arguments is { ValueKind: JsonValueKind.Object } element ? JsonNode.Parse(element.GetRawText()) as JsonObject : null;
            return Json(await host.SubmitBattleOrderAsync(token, body.Action, arguments, body.RequestId, ct));
        });

        api.MapGet("/campaigns/{campaignId}/feed", async (string campaignId, int? afterIndex, HttpContext context, CancellationToken ct) =>
        {
            Seat(context, tokens, host, campaignId);
            await WriteFeedAsync(context.Response, (cursor, version) => host.FeedIfChanged(campaignId, cursor, version), afterIndex ?? 0, ct);
        });

        api.MapGet("/spectator/campaigns/{campaignId}", (string campaignId, HttpContext context) =>
        {
            Require(context, tokens, host, "spectator");
            return Json(host.Turns(campaignId));
        });

        api.MapGet("/spectator/campaigns/{campaignId}/feed", async (string campaignId, int? afterIndex, HttpContext context, CancellationToken ct) =>
        {
            Require(context, tokens, host, "spectator");
            await WriteFeedAsync(context.Response, (cursor, version) => host.FeedIfChanged(campaignId, cursor, version), afterIndex ?? 0, ct);
        });

        if (options.EnableFaultEndpoint)
        {
            api.MapGet("/admin/fault", (HttpContext _) => throw new InvalidOperationException("injected fault"));
        }
    }

    private static IResult Json(object value) => Results.Text(HostJson.Serialize(value), "application/json");

    internal static string? Bearer(HttpContext context)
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

        if (token is null || (role is null && host.ResolveSeat(token) is null))
        {
            throw new HttpError(401, "unauthorized", "A valid bearer token is required.");
        }

        throw new HttpError(403, "forbidden", "This token may not do that.");
    }

    private static string Seat(HttpContext context, HostTokens tokens, GameHost host, string campaignId)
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

    private static async Task<T?> ReadBody<T>(HttpRequest request, long maximum, CancellationToken ct)
    {
        if (request.ContentLength > maximum)
        {
            throw new HttpError(400, "body_too_large", $"The body is larger than {maximum} bytes.");
        }

        try
        {
            return await JsonSerializer.DeserializeAsync<T>(new CappedStream(request.Body, maximum), new JsonSerializerOptions(JsonSerializerDefaults.Web), ct);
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
        "city_table" => host.CityTable(token, new CityQuery(
            query["nation"], true, query["near"], Int(query, "within", 0), query.ContainsKey("changed_since_seq") ? Int(query, "changed_since_seq", 0) : null)),
        "digest" => host.TurnDigest(token) ?? throw new HttpError(404, "no_digest", "The host has no record of your last end of turn. The next turn has a digest."),
        "orders" => host.SubmittedOrders(token, query.ContainsKey("since") ? Int(query, "since", 0) : null, query["request_id"]),
        "nation" => host.Nation(token, Required(query, "nation")) ?? throw new HttpError(404, "unknown_nation", "No such nation."),
        "city" => host.City(token, Required(query, "id")) ?? throw new HttpError(404, "unknown_city", "No such city."),
        "force" => host.Force(token, Required(query, "id")) ?? throw new HttpError(404, "unknown_force", "No such army or fleet."),
        "events" => host.Events(token, Int(query, "since", 0)),
        "battle" => host.Battle(token),
        "rules" => host.Rules(token, query["topic"]),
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

    private static async Task WriteFeedAsync(HttpResponse response, Func<int, int, (int Version, IReadOnlyList<FeedEvent> Events)> next, int cursor, CancellationToken ct)
    {
        response.ContentType = "text/event-stream";
        response.Headers.CacheControl = "no-cache";
        var version = -1;
        var keepAlive = DateTimeOffset.UtcNow;
        while (!ct.IsCancellationRequested)
        {
            var (seen, events) = next(cursor, version);
            version = seen;
            for (var index = 0; index < events.Count; index++)
            {
                var feed = events[index];
                var last = index == events.Count - 1 || events[index + 1].Index != feed.Index;
                await response.WriteAsync(
                    (last ? $"id: {feed.Index}\n" : string.Empty) + $"event: {feed.Kind}\ndata: {HostJson.Serialize(feed)}\n\n", ct);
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

    private sealed class CappedStream(Stream inner, long maximum) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var read = inner.Read(buffer[..Allowed(buffer.Length)]);
            return Count(read);
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer[..Allowed(buffer.Length)], cancellationToken);
            return Count(read);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Allowed(int requested) => (int)Math.Min(requested, maximum - _read + 1);

        private int Count(int read)
        {
            _read += read;
            return _read > maximum ? throw new HttpError(400, "body_too_large", $"The body is larger than {maximum} bytes.") : read;
        }
    }
}
