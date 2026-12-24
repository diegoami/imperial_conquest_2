using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using IC2.Host.Observation;
using IC2.Host.Orchestration;
using Xunit;

namespace IC2.Server.Tests;

public sealed class DiagnosticPageTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    [Fact]
    public async Task The_page_is_served_at_root_and_loads_nothing_from_the_network()
    {
        using var factory = new ServerFactory();
        using var client = factory.CreateClient();

        using var page = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("<table id=\"seats\">", html, StringComparison.Ordinal);
        Assert.Contains("<caption>Seats</caption>", html, StringComparison.Ordinal);
        Assert.Contains("<th scope=\"col\">Nation</th>", html, StringComparison.Ordinal);
        Assert.Contains("<ol id=\"feed\" aria-labelledby=\"feed-heading\">", html, StringComparison.Ordinal);
        Assert.Contains("<h3 id=\"feed-heading\">", html, StringComparison.Ordinal);
        Assert.Contains("<ol id=\"console-feed\" aria-labelledby=\"console-feed-heading\">", html, StringComparison.Ordinal);
        Assert.Contains("aria-live=\"polite\"", html, StringComparison.Ordinal);
        Assert.Contains("role=\"status\"", html, StringComparison.Ordinal);

        foreach (var (asset, type) in new[] { ("app.css", "text/css"), ("app.js", "javascript") })
        {
            using var response = await client.GetAsync("/" + asset);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains(type, response.Content.Headers.ContentType?.MediaType, StringComparison.OrdinalIgnoreCase);
        }

        var script = File.ReadAllText(Path.Combine(WebRoot(), "app.js"));
        Assert.True(
            Regex.IsMatch(script, @"admin-token'\)\.addEventListener\('change',[\s\S]{0,260}?loadScenarios\(\)\.then\(loadCampaigns\)"),
            "The page loads the scenarios when the admin token is entered after the page has loaded (#2145).");
        Assert.True(
            Regex.IsMatch(script, @"function clearError\(\)"),
            "The page can clear its error banner (#2149).");
        Assert.Contains("sendOrder('end', false)", script, StringComparison.Ordinal);

        var files = Directory.GetFiles(WebRoot(), "*", SearchOption.AllDirectories);
        Assert.Equal(3, files.Length);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.False(Regex.IsMatch(text, @"https?://|wss?://|//[a-z0-9.-]+\.[a-z]{2,}|@import|<base |<script[^>]*>[^<]", RegexOptions.IgnoreCase), Path.GetFileName(file));
        }

        Assert.Equal(
            [],
            Regex.Matches(html, "id=\"([^\"]+)\"").Select(match => match.Groups[1].Value).GroupBy(id => id).Where(group => group.Count() > 1).Select(group => group.Key));
        foreach (Match lookup in Regex.Matches(File.ReadAllText(Path.Combine(WebRoot(), "app.js")), @"byId\('([^']+)'\)"))
        {
            Assert.Contains($"id=\"{lookup.Groups[1].Value}\"", html, StringComparison.Ordinal);
        }

        foreach (Match reference in Regex.Matches(html, "(?:src|href)=\"([^\"]+)\""))
        {
            var target = reference.Groups[1].Value;
            Assert.False(target.StartsWith('/') || target.Contains(':'), target);
            Assert.True(File.Exists(Path.Combine(WebRoot(), target)), target);
        }
    }

    [Fact]
    public async Task The_endpoints_the_page_uses_drive_a_campaign_with_a_model_seat_and_a_computer_seat()
    {
        using var factory = new ServerFactory();
        using var client = factory.CreateClient();
        var admin = factory.AdminToken;
        var spectator = factory.SpectatorToken;

        var scenarios = await client.GetJsonAsync("api/admin/scenarios", admin);
        var duel = scenarios.EnumerateArray().Single(scenario => scenario.GetProperty("id").GetString() == "example-tiny-duel");
        Assert.False(duel.GetProperty("listed").GetBoolean());
        Assert.Equal(new[] { "north-realm", "south-realm" }, duel.GetProperty("nations").EnumerateArray().Select(nation => nation.GetString()));
        Assert.Contains(scenarios.EnumerateArray(), scenario => scenario.GetProperty("id").GetString() == "italy-500bc" && scenario.GetProperty("listed").GetBoolean());

        var created = await client.PostJsonAsync("api/admin/campaigns", admin, new
        {
            scenarioId = "example-tiny-duel",
            seats = new Dictionary<string, string> { ["north-realm"] = "llm" },
            battles = "instant",
            llmTurnTimeoutSeconds = (int?)null,
            seed = 3UL,
        });
        var campaignId = created.GetProperty("campaign").GetProperty("campaignId").GetString()!;
        var north = created.GetProperty("seatTokens").GetProperty("north-realm").GetString()!;
        Assert.Equal("computer", (await client.GetJsonAsync("api/admin/campaigns", admin)).EnumerateArray()
            .Single(info => info.GetProperty("campaignId").GetString() == campaignId).GetProperty("seats").GetProperty("south-realm").GetString());

        var me = await client.GetJsonAsync($"api/campaigns/{campaignId}/me", north);
        Assert.Equal("north-realm", me.GetProperty("nationId").GetString());
        var rules = await client.GetJsonAsync($"api/campaigns/{campaignId}/views/rules?topic=orders", north);
        Assert.Equal(39, rules.GetProperty("orders").GetArrayLength());
        foreach (var view in new[] { "status", "nations", "armies", "fleets", "cities", "events", "map" })
        {
            Assert.NotEqual(JsonValueKind.Undefined, (await client.GetJsonAsync($"api/campaigns/{campaignId}/views/{view}", north)).ValueKind);
        }

        var tax = await client.PostJsonAsync($"api/campaigns/{campaignId}/orders", north, new { verb = "set-tax", arguments = new { rate = 20 }, request_id = "page-1" });
        Assert.True(tax.GetProperty("accepted").GetBoolean(), tax.GetRawText());
        var events = await UntilAsync(
            client, admin, campaignId,
            feed => feed.Any(entry => entry.Kind == "order" && entry.Data["verb"] == "set-tax"));
        var order = events.Single(entry => entry.Kind == "order");
        Assert.Equal(("north-realm", "set-tax"), (order.Actor, order.Data["verb"]));

        var end = await client.PostJsonAsync($"api/campaigns/{campaignId}/orders", north, new { verb = "end", arguments = (object?)null, request_id = "page-2" });
        Assert.True(end.GetProperty("accepted").GetBoolean(), end.GetRawText());
        events = await UntilAsync(
            client, admin, campaignId,
            feed =>
            {
                var played = feed.FindIndex(entry => entry.Kind == "computer_seats_played");
                return played >= 0 && feed.Skip(played + 1).Any(entry => entry.Kind == "turn_started");
            });

        var kinds = events.Select(entry => entry.Kind).ToArray();
        var first = Array.IndexOf(kinds, "order");
        Assert.Equal(new[] { "turn_started", "order" }, kinds.Skip(first - 1).Take(2));
        Assert.Equal(new[] { "turn_ended", "computer_seats_played", "turn_started" }, kinds.Skip(first + 1).Take(3));
        Assert.Equal("south-realm", events.Single(entry => entry.Kind == "computer_seats_played").Data["seats"]);
        Assert.Equal("north-realm", events.Last(entry => entry.Kind == "turn_started").Actor);

        var watched = await client.GetJsonAsync($"api/spectator/campaigns/{campaignId}", spectator);
        Assert.Equal("north-realm", watched.GetProperty("activeNationId").GetString());
        Assert.Equal("active", watched.GetProperty("seats").EnumerateArray().Single(seat => seat.GetProperty("nationId").GetString() == "north-realm").GetProperty("phase").GetString());
        Assert.Equal(kinds.Length, (await client.GetJsonAsync($"api/admin/campaigns/{campaignId}/feed?afterIndex=0", spectator)).GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"api/admin/campaigns/{campaignId}/pause", null, admin)).StatusCode);
        Assert.Equal("campaign_paused", (await client.PostJsonAsync($"api/campaigns/{campaignId}/orders", north, new { verb = "end", request_id = "page-3" })).GetProperty("code").GetString());
        Assert.True((await client.GetJsonAsync($"api/admin/campaigns/{campaignId}/turns", spectator)).GetProperty("isPaused").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync($"api/admin/campaigns/{campaignId}/resume", null, admin)).StatusCode);
        events = await UntilAsync(client, admin, campaignId, feed => feed.Any(entry => entry.Kind == "paused") && feed.Any(entry => entry.Kind == "resumed"));
        Assert.Equal(["paused", "order_refused", "resumed"], events.Skip(events.FindIndex(entry => entry.Kind == "paused")).Select(entry => entry.Kind).Take(3));
    }

    private static async Task<List<FeedEvent>> UntilAsync(HttpClient client, string token, string campaignId, Func<List<FeedEvent>, bool> done)
    {
        using var deadline = new CancellationTokenSource(Limit);
        while (true)
        {
            var events = await FeedAsync(client, token, campaignId);
            if (done(events))
            {
                return events;
            }

            await Task.Delay(500, deadline.Token);
        }
    }

    private static async Task<List<FeedEvent>> FeedAsync(HttpClient client, string token, string campaignId) =>
        (await client.GetJsonAsync($"api/admin/campaigns/{campaignId}/feed?afterIndex=0", token)).EnumerateArray()
            .Select(entry => HostJson.Deserialize<FeedEvent>(entry.GetRawText())!)
            .ToList();

    private static string WebRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "IC2.Server", "wwwroot");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("src/IC2.Server/wwwroot");
    }
}
