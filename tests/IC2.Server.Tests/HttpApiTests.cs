using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using IC2.Host;
using IC2.Server;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace IC2.Server.Tests;

public sealed class HttpApiTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task A_campaign_plays_through_the_api_and_the_feed_reaches_a_second_subscriber_in_order()
    {
        using var factory = new ServerFactory();
        using var client = factory.CreateClient();
        var admin = factory.AdminToken;
        var created = await CreateDuelAsync(client, admin);
        var campaignId = created.CampaignId;
        var north = created.North;

        var first = factory.CaptureFeedAsync(campaignId, north, 6);
        var status = await client.GetJsonAsync($"api/campaigns/{campaignId}/me", north);
        Assert.Equal("north-realm", status.GetProperty("status").GetProperty("you").GetProperty("nationId").GetString());

        var tax = await client.PostJsonAsync($"api/campaigns/{campaignId}/orders", north, new { verb = "set-tax", arguments = new { rate = 20 }, request_id = (string?)null });
        Assert.True(tax.GetProperty("accepted").GetBoolean());
        var end = await client.PostJsonAsync($"api/campaigns/{campaignId}/orders", north, new { verb = "end", request_id = "turn-1" });
        Assert.True(end.GetProperty("accepted").GetBoolean());

        var firstEvents = await first;
        var ids = new List<int>();
        var secondEvents = await factory.CaptureFeedAsync(campaignId, north, 6, ids);
        Assert.Equal(new[] { 1, 2, 3, 4 }, ids);
        Assert.Empty(await factory.CaptureFeedAsync(campaignId, north, int.MaxValue, afterIndex: ids[^1], stopAfterQuietMilliseconds: 800));

        Assert.Equal(
            new[] { "campaign_started", "turn_started", "order", "turn_ended", "turn_started", "checkpoint" },
            secondEvents.Select(e => e.Kind));
        Assert.Equal(secondEvents.Select(e => (e.Index, e.Kind, e.Actor)), firstEvents.Select(e => (e.Index, e.Kind, e.Actor)));
        Assert.Contains(secondEvents, e => e.Actor == "north-realm" && e.Kind == "turn_ended");

        var turns = await client.GetJsonAsync($"api/campaigns/{campaignId}/turns", north);
        Assert.Equal("south-realm", turns.GetProperty("activeNationId").GetString());
        var armies = await client.GetJsonAsync($"api/campaigns/{campaignId}/views/armies", north);
        Assert.Equal(2, armies.GetArrayLength());
        var rules = await client.GetJsonAsync($"api/campaigns/{campaignId}/views/rules?topic=orders", north);
        Assert.Equal(39, rules.GetProperty("orders").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"api/campaigns/{campaignId}/views/rules?topic=nonsense", north)).StatusCode);
        var plan = await client.GetJsonAsync($"api/campaigns/{campaignId}/plan/moves?id=south-army-1", created.South);
        Assert.Equal(JsonValueKind.Object, plan.ValueKind);
        Assert.NotEqual(JsonValueKind.Null, plan.GetProperty("value").ValueKind);
        var resumed = await factory.CaptureFeedAsync(campaignId, north, 1, afterIndex: 1);
        Assert.Equal(("order", "north-realm"), (resumed[0].Kind, resumed[0].Actor));
        var fromId = await factory.CaptureFeedAsync(campaignId, north, 2, afterIndex: ids[^3]);
        Assert.Equal(new[] { ("turn_ended", "north-realm"), ("turn_started", "south-realm") }, fromId.Select(e => (e.Kind, e.Actor)));

        var adminTurns = await client.GetJsonAsync($"api/admin/campaigns/{campaignId}/turns", admin);
        Assert.Equal(2, adminTurns.GetProperty("seats").GetArrayLength());
    }

    [Fact]
    public async Task Tokens_decide_what_a_caller_may_do()
    {
        using var factory = new ServerFactory();
        using var client = factory.CreateClient();
        var admin = factory.AdminToken;
        var spectator = factory.SpectatorToken;
        var first = await CreateDuelAsync(client, admin);
        var second = await CreateDuelAsync(client, admin);

        var anonymous = await client.GetAsync($"api/campaigns/{first.CampaignId}/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("Bearer", string.Join(",", anonymous.Headers.WwwAuthenticate.Select(scheme => scheme.Scheme)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/admin/campaigns")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"api/spectator/campaigns/{first.CampaignId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"api/campaigns/{first.CampaignId}/me", "not-a-token")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendJsonAsync($"api/campaigns/{first.CampaignId}/orders", "not-a-token", new { verb = "end" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"api/campaigns/{second.CampaignId}/me", first.North)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendJsonAsync($"api/campaigns/{second.CampaignId}/orders", first.North, new { verb = "end" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("api/admin/campaigns", first.North)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendJsonAsync($"api/campaigns/{first.CampaignId}/orders", spectator, new { verb = "end" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"api/campaigns/{first.CampaignId}/me", spectator)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/admin/campaigns", admin + "x")).StatusCode);

        var watched = await client.GetJsonAsync($"api/spectator/campaigns/{first.CampaignId}", spectator);
        Assert.Equal("north-realm", watched.GetProperty("activeNationId").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/spectator/campaigns/{second.CampaignId}", spectator)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/admin/campaigns/{first.CampaignId}/turns", spectator)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"api/admin/campaigns/{first.CampaignId}/pause", new StringContent("", Encoding.UTF8, "application/json"))).StatusCode);

        var hostJson = File.ReadAllText(Path.Combine(factory.DataDirectory, "host.json"));
        Assert.DoesNotContain(admin, hostJson, StringComparison.Ordinal);
        Assert.DoesNotContain(spectator, hostJson, StringComparison.Ordinal);
        Assert.DoesNotContain(first.North, File.ReadAllText(Path.Combine(factory.DataDirectory, "campaigns", first.CampaignId, "campaign.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repeated_request_id_is_answered_from_the_journal()
    {
        using var factory = new ServerFactory();
        using var client = factory.CreateClient();
        var created = await CreateDuelAsync(client, factory.AdminToken);

        var again = await client.PostJsonAsync($"api/campaigns/{created.CampaignId}/orders", created.North, new { verb = "set-tax", arguments = new { rate = 20 }, request_id = "same" });
        var repeated = await client.PostJsonAsync($"api/campaigns/{created.CampaignId}/orders", created.North, new { verb = "set-tax", arguments = new { rate = 30 }, request_id = "same" });
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            client.PostJsonAsync($"api/campaigns/{created.CampaignId}/orders", created.North, new { verb = "set-tax", arguments = new { rate = 10 }, request_id = "race" })));

        Assert.Equal(again.GetRawText(), repeated.GetRawText());
        Assert.Equal(1, again.GetProperty("seq").GetInt32());
        Assert.Single(concurrent.Select(response => response.GetRawText()).Distinct());
        var journal = File.ReadAllLines(Path.Combine(factory.DataDirectory, "campaigns", created.CampaignId, "journal.jsonl"));
        Assert.Single(journal, line => line.Contains("\"requestId\":\"same\"", StringComparison.Ordinal));
        Assert.Single(journal, line => line.Contains("\"requestId\":\"race\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Limits_and_errors_are_typed()
    {
        using var factory = new ServerFactory();
        using var client = factory.CreateClient();
        var created = await CreateDuelAsync(client, factory.AdminToken);

        var malformed = await client.PostAsync($"api/campaigns/{created.CampaignId}/orders", new StringContent("{ not json", Encoding.UTF8, "application/json"), created.North);
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        Assert.Contains("invalid_json", await malformed.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var oversized = new StringContent(Oversized(), Encoding.UTF8, "application/json");
        var tooLarge = await client.PostAsync($"api/campaigns/{created.CampaignId}/orders", oversized, created.North);
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);
        Assert.Contains("body_too_large", await tooLarge.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var unknownView = await client.GetAsync($"api/campaigns/{created.CampaignId}/views/nothing", created.North);
        Assert.Equal(HttpStatusCode.NotFound, unknownView.StatusCode);
        var unknownVerb = await client.PostJsonAsync($"api/campaigns/{created.CampaignId}/orders", created.North, new { verb = "save", arguments = new { path = "C:\\tmp\\a.json" } });
        Assert.Equal("verb_not_allowed", unknownVerb.GetProperty("code").GetString());
        var injectedId = await client.PostJsonAsync($"api/campaigns/{created.CampaignId}/orders", created.North, new { verb = "move", arguments = new { army_id = "north-army-1 C:\\tmp\\a.json", x = 1, y = 2 } });
        Assert.Equal("invalid_arguments", injectedId.GetProperty("code").GetString());
        var reservedKey = await client.PostJsonAsync($"api/campaigns/{created.CampaignId}/orders", created.North, new { verb = "end", request_id = "auto-pass:0:north-realm" });
        Assert.Equal("invalid_arguments", reservedKey.GetProperty("code").GetString());

        var fault = await client.GetAsync("api/admin/fault");
        Assert.Equal(HttpStatusCode.InternalServerError, fault.StatusCode);
        var faultBody = await fault.Content.ReadAsStringAsync();
        Assert.Contains("internal", faultBody, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", faultBody, StringComparison.Ordinal);
        Assert.DoesNotContain("injected fault", faultBody, StringComparison.Ordinal);

        var absent = await client.GetAsync("api/admin/campaigns/not-a-campaign/turns", factory.AdminToken);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);

        var limited = await Task.WhenAll(Enumerable.Range(0, 45).Select(_ => client.GetAsync($"api/campaigns/{created.CampaignId}/me", created.North)));
        var rejected = limited.First(response => response.StatusCode == HttpStatusCode.TooManyRequests);
        Assert.Equal("1", rejected.Headers.RetryAfter?.ToString());
        Assert.Contains("rate_limited", await rejected.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Admin_pauses_hands_over_and_deletes()
    {
        using var factory = new ServerFactory();
        using var client = factory.CreateClient();
        var admin = factory.AdminToken;
        var created = await CreateDuelAsync(client, admin);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"api/admin/campaigns/{created.CampaignId}/pause", null, admin)).StatusCode);
        Assert.Equal("campaign_paused", (await client.PostJsonAsync($"api/campaigns/{created.CampaignId}/orders", created.North, new { verb = "end" })).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"api/campaigns/{created.CampaignId}/turns", created.North)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"api/admin/campaigns/{created.CampaignId}/resume", null, admin)).StatusCode);

        var handOver = new StringContent(JsonSerializer.Serialize(new { token = "handed-token-0123456789abcdef", kind = "human" }, Json), Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync($"api/admin/campaigns/{created.CampaignId}/seats/north-realm", handOver, admin)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"api/campaigns/{created.CampaignId}/me", created.North)).StatusCode);
        var handed = await client.GetJsonAsync($"api/campaigns/{created.CampaignId}/turns", "handed-token-0123456789abcdef");
        Assert.Equal("human", handed.GetProperty("seats")[0].GetProperty("kind").GetString());
        var badKind = new StringContent(JsonSerializer.Serialize(new { token = "another-token-0123456789", kind = "computer" }, Json), Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsync($"api/admin/campaigns/{created.CampaignId}/seats/north-realm", badKind, admin)).StatusCode);

        var listed = await client.GetJsonAsync("api/admin/campaigns", admin);
        Assert.Single(listed.EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"api/admin/campaigns/{created.CampaignId}/checkpoints", null, admin)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"api/admin/campaigns/{created.CampaignId}", admin)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"api/admin/campaigns/{created.CampaignId}", admin)).StatusCode);
        Assert.Empty((await client.GetJsonAsync("api/admin/campaigns", admin)).EnumerateArray());
        Assert.False(Directory.Exists(Path.Combine(factory.DataDirectory, "campaigns", created.CampaignId)));
    }

    [Fact]
    public async Task Cors_is_absent_unless_an_origin_is_allowed()
    {
        using var plain = new ServerFactory();
        using var plainClient = plain.CreateClient();
        var plainCreated = await CreateDuelAsync(plainClient, plain.AdminToken);
        plainClient.DefaultRequestHeaders.Add("Origin", "https://example.test");
        var plainResponse = await plainClient.GetAsync($"api/campaigns/{plainCreated.CampaignId}/me", plainCreated.North);
        Assert.False(plainResponse.Headers.Contains("Access-Control-Allow-Origin"));

        using var cors = new ServerFactory(allowOrigin: "https://example.test");
        using var corsClient = cors.CreateClient();
        var corsCreated = await CreateDuelAsync(corsClient, cors.AdminToken);
        corsClient.DefaultRequestHeaders.Add("Origin", "https://example.test");
        var corsResponse = await corsClient.GetAsync($"api/campaigns/{corsCreated.CampaignId}/me", corsCreated.North);
        Assert.Equal("https://example.test", string.Join(",", corsResponse.Headers.GetValues("Access-Control-Allow-Origin")));
    }

    [Fact]
    public void The_server_references_the_host_and_not_the_engine()
    {
        var references = typeof(Program).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToArray();

        Assert.Contains("IC2.Host", references);
        Assert.DoesNotContain("IC2.Engine", references);
    }

    [Fact]
    public void Host_tokens_are_issued_once()
    {
        var directory = Directory.CreateTempSubdirectory("ic2-t315-").FullName;
        try
        {
            var options = new ServerOptions { DataDirectory = directory, GameDataDirectory = GameData() };
            var first = HostTokenStore.Open(options);
            var second = HostTokenStore.Open(options);

            Assert.Equal(2, first.NewlyIssued.Count);
            Assert.Empty(second.NewlyIssued);
            Assert.Equal("admin", HostTokenStore.RoleOf(second, first.NewlyIssued[0]["admin:".Length..]));
            Assert.Equal("spectator", HostTokenStore.RoleOf(second, first.NewlyIssued[1]["spectator:".Length..]));
            Assert.Null(HostTokenStore.RoleOf(second, "guess"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Bad_input_is_a_typed_400_and_options_are_validated()
    {
        using var factory = new ServerFactory();
        using var client = factory.CreateClient();
        var admin = factory.AdminToken;

        var unknownScenario = await client.SendJsonAsync("api/admin/campaigns", admin, new { scenarioId = "no-such-scenario", seats = new Dictionary<string, string> { ["rome"] = "llm" } });
        Assert.Equal(HttpStatusCode.BadRequest, unknownScenario.StatusCode);
        Assert.Contains("invalid_request", await unknownScenario.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var wrongShape = await client.SendJsonAsync("api/admin/campaigns", admin, new { scenarioId = 5, seats = new Dictionary<string, string>() });
        Assert.Equal(HttpStatusCode.BadRequest, wrongShape.StatusCode);
        var wrongShapeBody = await wrongShape.Content.ReadAsStringAsync();
        Assert.Contains("\"error\"", wrongShapeBody, StringComparison.Ordinal);
        Assert.Contains("code", wrongShapeBody, StringComparison.Ordinal);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var chunked = new HttpRequestMessage(HttpMethod.Post, "api/admin/campaigns") { Content = new StringContent(Oversized(), Encoding.UTF8, "application/json") };
        chunked.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin);
        chunked.Headers.TransferEncodingChunked = true;
        using var chunkedResponse = await client.SendAsync(chunked, cts.Token);
        Assert.Equal(HttpStatusCode.BadRequest, chunkedResponse.StatusCode);
        Assert.Contains("body_too_large", await chunkedResponse.Content.ReadAsStringAsync(cts.Token), StringComparison.Ordinal);
        Assert.Empty((await client.GetJsonAsync("api/admin/campaigns", admin)).EnumerateArray());

        var unauthenticated = await Task.WhenAll(Enumerable.Range(0, 45).Select(index =>
            client.GetAsync("api/campaigns/any/me", "guess-" + index)));
        Assert.Contains(unauthenticated, response => response.StatusCode == HttpStatusCode.TooManyRequests);

        Assert.Equal(".", Program.ParseOptions(["serve", "--data-dir", ".", "--environment=Development", "--contentRoot=x"]).DataDirectory);
        Assert.Throws<ArgumentException>(() => Program.ParseOptions(["serve", "--data-dir", ".", "--requests-per-minute", "30"]));
        Assert.Throws<ArgumentException>(() => Program.ParseOptions(["serve", "--data-dir", ".", "--burst", "0"]));
        Assert.Throws<ArgumentException>(() => Program.ParseOptions(["serve", "--data-dir", ".", "--nonsense"]));
        Assert.Throws<ArgumentException>(() => Program.ParseOptions(["serve"]));
    }

    internal static string GameData()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "data");
            if (File.Exists(Path.Combine(candidate, "scenarios", "toy-3city.json")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("game data");
    }

    private static string Oversized() => "{\"scenarioId\":\"" + new string('x', 20 * 1024) + "\"}";

    private static async Task<Created> CreateDuelAsync(HttpClient client, string admin)
    {
        var request = new
        {
            scenarioId = "example-tiny-duel",
            seats = new Dictionary<string, string> { ["north-realm"] = "llm", ["south-realm"] = "llm" },
            battles = "instant",
            llmTurnTimeoutSeconds = (int?)null,
        };
        var json = await client.PostJsonAsync("api/admin/campaigns", admin, request);
        var tokens = json.GetProperty("seatTokens");
        return new Created(
            json.GetProperty("campaign").GetProperty("campaignId").GetString()!,
            tokens.GetProperty("north-realm").GetString()!,
            tokens.GetProperty("south-realm").GetString()!);
    }

    private sealed record Created(string CampaignId, string North, string South);

    private sealed record FeedEvent(int Index, string Kind, string Actor);
}

internal static class HttpClientExtensions
{
    public static async Task<HttpResponseMessage> SendJsonAsync(this HttpClient client, string url, string? token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json"),
        };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }

    public static async Task<JsonElement> PostJsonAsync(this HttpClient client, string url, string? token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json"),
        };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using var response = await client.SendAsync(request);
        using var content = await response.Content.ReadAsStreamAsync();
        using var document = await JsonDocument.ParseAsync(content);
        return document.RootElement.Clone();
    }

    public static async Task<HttpResponseMessage> GetAsync(this HttpClient client, string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    public static async Task<JsonElement> GetJsonAsync(this HttpClient client, string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);
        using var content = await response.Content.ReadAsStreamAsync();
        using var document = await JsonDocument.ParseAsync(content);
        return document.RootElement.Clone();
    }

    public static async Task<HttpResponseMessage> PostAsync(this HttpClient client, string url, HttpContent? content, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    public static async Task<HttpResponseMessage> PutAsync(this HttpClient client, string url, HttpContent? content, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    public static async Task<HttpResponseMessage> DeleteAsync(this HttpClient client, string url, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }
}

internal sealed class ServerFactory : WebApplicationFactory<Program>
{
    private readonly string? _allowOrigin;

    public ServerFactory(string? allowOrigin = null)
    {
        _allowOrigin = allowOrigin;
        DataDirectory = Path.Combine(Directory.CreateTempSubdirectory("ic2-t315-host-").FullName, "host");
        Program.TestOptions = () => new ServerOptions
        {
            DataDirectory = DataDirectory,
            GameDataDirectory = HttpApiTests.GameData(),
            AllowOrigin = _allowOrigin,
            EnableFaultEndpoint = true,
            StartClock = false,
        };
        var tokens = HostTokenStore.Open(new ServerOptions { DataDirectory = DataDirectory, GameDataDirectory = HttpApiTests.GameData() });
        AdminToken = tokens.NewlyIssued[0]["admin:".Length..];
        SpectatorToken = tokens.NewlyIssued[1]["spectator:".Length..];
        using var client = CreateClient();
    }

    public string DataDirectory { get; }

    public string AdminToken { get; }

    public string SpectatorToken { get; }

    public async Task<List<(int Index, string Kind, string Actor)>> CaptureFeedAsync(
        string campaignId, string token, int count, List<int>? ids = null, int afterIndex = 0, int stopAfterQuietMilliseconds = 0)
    {
        using var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/campaigns/{campaignId}/feed?afterIndex={afterIndex}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream);
        var events = new List<(int Index, string Kind, string Actor)>();
        while (events.Count < count)
        {
            using var quiet = stopAfterQuietMilliseconds > 0 ? new CancellationTokenSource(stopAfterQuietMilliseconds) : null;
            string? line;
            try
            {
                line = await reader.ReadLineAsync(quiet?.Token ?? CancellationToken.None);
            }
            catch (OperationCanceledException) when (quiet is not null && quiet.IsCancellationRequested)
            {
                break;
            }

            if (line is null)
            {
                break;
            }

            if (line.StartsWith("id: ", StringComparison.Ordinal) && ids is not null)
            {
                ids.Add(int.Parse(line["id: ".Length..], System.Globalization.CultureInfo.InvariantCulture));
            }

            if (line.StartsWith("data: ", StringComparison.Ordinal))
            {
                using var document = JsonDocument.Parse(line["data: ".Length..]);
                events.Add((document.RootElement.GetProperty("index").GetInt32(), document.RootElement.GetProperty("kind").GetString()!, document.RootElement.GetProperty("actor").GetString()!));
            }
        }

        return events;
    }

    protected override void Dispose(bool disposing)
    {
        Program.TestOptions = null;
        base.Dispose(disposing);
        try
        {
            Directory.Delete(Path.GetDirectoryName(DataDirectory)!, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
