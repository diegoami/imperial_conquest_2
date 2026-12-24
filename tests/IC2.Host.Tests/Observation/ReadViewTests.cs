using IC2.Host.Campaigns;
using IC2.Host.Observation;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Observation;

public sealed class ReadViewTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static Dictionary<string, SeatKind> Kinds(params (string Nation, SeatKind Kind)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Kind, StringComparer.Ordinal);

    private static Dictionary<string, string> Tokens(params (string Nation, string Token)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Token, StringComparer.Ordinal);

    private static async Task<GameHost> NewToyHostAsync()
    {
        var host = new GameHost(Repository);
        await host.CreateCampaignAsync(
            new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "move", Args(("army_id", "north-army-1"), ("x", 4), ("y", 2)), null, None);
        return host;
    }

    private static IEnumerable<(string Name, Func<GameHost, string> Build)> Views(string nationId = "north")
    {
        yield return ("status", host => J(host.Status(NorthToken)));
        yield return ("map", host => J(host.Map(NorthToken, 0, 0, 4, 3)));
        yield return ("nations", host => J(host.Nations(NorthToken)));
        yield return ("armies", host => J(host.Armies(NorthToken, nationId)));
        yield return ("armies-all", host => J(host.Armies(NorthToken, null)));
        yield return ("fleets", host => J(host.Fleets(NorthToken, nationId)));
        yield return ("cities", host => J(host.Cities(NorthToken, nationId)));
        yield return ("nation", host => J(host.Nation(NorthToken, nationId)));
        yield return ("city", host => J(host.City(NorthToken, "arx")));
        yield return ("force", host => J(host.Force(NorthToken, "north-army-1")));
        yield return ("events", host => J(host.Events(NorthToken, 0)));
        yield return ("moves", host => J(host.Moves(NorthToken, "north-army-1")));
        yield return ("check-attack", host => J(host.CheckAttack(NorthToken, "north-army-1")));
        yield return ("city-orders", host => J(host.CityOrders(NorthToken, "arx")));
        yield return ("tax-preview", host => J(host.TaxPreview(NorthToken, 20)));
        yield return ("rules", host => J(host.Rules(NorthToken, null)));
    }

    [Fact]
    public async Task Every_view_is_byte_identical_when_built_twice()
    {
        var host = await NewToyHostAsync();

        foreach (var (name, build) in Views())
        {
            Assert.NotEqual("null", build(host));
            Assert.Equal(build(host), build(host));
        }
    }

    [Fact]
    public async Task Views_describe_the_campaign()
    {
        var host = await NewToyHostAsync();

        var status = host.Status(NorthToken);
        Assert.Equal("north", status.You.NationId);
        Assert.Equal("north", status.ActiveNationId);
        Assert.Equal(2, status.Seats.Count);
        Assert.Equal(SeatKind.Computer, status.Seats.Single(seat => seat.NationId == "south").Kind);
        Assert.Equal(2, status.You.Cities);
        Assert.Equal(1, status.You.Armies);
        Assert.Equal(1, status.Seq);
        Assert.Empty(status.Decisions);

        var map = host.Map(NorthToken, 0, 0, 8, 6);
        Assert.Equal(6, map.Rows.Count);
        Assert.All(map.Rows, row => Assert.Equal(8, row.Length));
        Assert.NotEmpty(map.Legend);
        Assert.Contains(map.Markers, marker => marker.Kind == "city" && marker.Id == "arx" && marker.X == 2 && marker.Y == 1);
        Assert.Contains(map.Markers, marker => marker.Kind == "army" && marker.Id == "north-army-1" && marker.X == 4 && marker.Y == 2);

        Assert.Equal(2, host.Armies(NorthToken, null).Count);
        Assert.Single(host.Armies(NorthToken, "north"));
        Assert.Equal(3, host.Cities(NorthToken, null).Count);
        Assert.Equal(2, host.Nations(NorthToken).Count);
        Assert.Equal("peace", host.Nations(NorthToken).Single(row => row.Id == "south").RelationToYou);

        var city = host.City(NorthToken, "arx");
        Assert.NotNull(city);
        Assert.Equal("north", city!.City.Owner);
        Assert.True(city.City.Capital);
        Assert.Equal(5, host.City(NorthToken, "portus")!.City.X);
        Assert.Null(host.City(NorthToken, "rome"));

        var force = host.Force(NorthToken, "north-army-1");
        Assert.NotNull(force);
        Assert.Equal("army", force!.Kind);
        Assert.Equal(2, force.Units.Count);
        Assert.Equal("fleet", host.Force(NorthToken, "north-fleet-1")!.Kind);
        Assert.Null(host.Force(NorthToken, "ghost"));

        var nation = host.Nation(NorthToken, "south");
        Assert.NotNull(nation);
        Assert.Single(nation!.Relations);
        Assert.Equal("peace", nation.Relations[0].Relation);
        Assert.Null(host.Nation(NorthToken, "rome"));

        var events = host.Events(NorthToken, 0);
        Assert.Equal(1, events.NextSeq);
        Assert.Contains(events.Events, e => e.Kind == "movement.army-moved" && e.Properties["toX"] == "4");
        Assert.Empty(host.Events(NorthToken, 1).Events);
    }

    [Fact]
    public async Task Map_windows_are_clamped_to_the_world_and_the_budget()
    {
        var host = await NewToyHostAsync();

        var whole = host.Map(NorthToken, -5, -5, 500, 500);
        Assert.Equal((0, 0, 8, 6, 8, 6), (whole.X, whole.Y, whole.Width, whole.Height, whole.WorldWidth, whole.WorldHeight));

        var window = host.Map(NorthToken, 2, 1, 3, 2);
        Assert.Equal((2, 1, 3, 2), (window.X, window.Y, window.Width, window.Height));
        Assert.Equal(2, window.Rows.Count);
        Assert.All(window.Markers, marker =>
        {
            Assert.InRange(marker.X, 2, 4);
            Assert.InRange(marker.Y, 1, 2);
        });
    }

    [Fact]
    public async Task Views_fit_their_budgets_on_a_mid_game_italy_state()
    {
        var host = new GameHost(Repository);
        await host.CreateCampaignAsync(
            new CampaignOptions("italy-500bc", 42UL, Kinds(("rome", SeatKind.Llm))), Tokens(("rome", NorthToken)), None);
        await host.SubmitOrderAsync(NorthToken, "end", null, null, None);

        Assert.True(J(host.Status(NorthToken)).Length <= 4096, "status: " + J(host.Status(NorthToken)).Length);
        var map = host.Map(NorthToken, 0, 0, 500, 500);
        Assert.InRange(map.Width, 1, ReadViews.MaximumMapWidth);
        Assert.InRange(map.Height, 1, ReadViews.MaximumMapHeight);
        Assert.True(J(host.Armies(NorthToken, "rome")).Length <= 8192, "armies");
        Assert.True(J(host.Fleets(NorthToken, "rome")).Length <= 8192, "fleets");
        Assert.True(J(host.Cities(NorthToken, "rome")).Length <= 8192, "cities: " + J(host.Cities(NorthToken, "rome")).Length);
        Assert.True(J(host.Nations(NorthToken)).Length <= 8192, "nations: " + J(host.Nations(NorthToken)).Length);
        var corner = host.Map(NorthToken, 0, 0, 80, 80);
        var coast = host.Map(NorthToken, 95, 100, 12, 12);
        Assert.Contains(corner.Legend, entry => entry.EndsWith(" sea_calm") || entry.EndsWith(" sea_rough"));
        Assert.Equal(corner.Legend.Count, corner.Legend.Select(entry => entry[0]).Distinct().Count());
        Assert.Equal(
            corner.Legend.First(entry => entry.EndsWith(" plain"))[0],
            coast.Legend.First(entry => entry.EndsWith(" plain"))[0]);
        Assert.Equal(1, host.Status(NorthToken).Seq);
    }

    private static string J<T>(T value) => HostJson.Serialize(value);
}
