using System.Text.Json.Nodes;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Recruitment;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using IC2.Host.Orders;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Observation;

public sealed class PlanViewTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static Dictionary<string, SeatKind> Kinds(params (string Nation, SeatKind Kind)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Kind, StringComparer.Ordinal);

    private static Dictionary<string, string> Tokens(params (string Nation, string Token)[] pairs) =>
        pairs.ToDictionary(pair => pair.Nation, pair => pair.Token, StringComparer.Ordinal);

    private static async Task<(GameHost Host, string CampaignId)> NewCampaignAsync(CampaignOptions options, Dictionary<string, string> tokens)
    {
        var host = new GameHost(Repository);
        var info = await host.CreateCampaignAsync(options, tokens, None);
        return (host, info.CampaignId);
    }

    private static Task<(GameHost Host, string CampaignId)> NewToyAsync() =>
        NewCampaignAsync(new CampaignOptions("toy-3city", null, Kinds(("north", SeatKind.Llm))), Tokens(("north", NorthToken)));

    private static Task<OrderOutcome> OrderAsync(GameHost host, string verb, params (string Name, JsonNode? Value)[] arguments) =>
        host.SubmitOrderAsync(NorthToken, verb, Args(arguments), null, None);

    [Fact]
    public async Task Reach_equals_what_the_engine_does_tile_by_tile()
    {
        var options = new CampaignOptions("italy-500bc", 42UL, Kinds(("samnites", SeatKind.Llm)));
        var (host, campaignId) = await NewCampaignAsync(options, Tokens(("samnites", NorthToken)));
        var snapshot = host.Campaign(campaignId).Snapshot;
        var world = snapshot.World;
        var cells = world.Terrain.Decode(world.Width, world.Height);
        var army = snapshot.State.ArmyById("army-samnites")!;

        var moves = host.Moves(NorthToken, "army-samnites").Value!;

        Assert.Equal("army-samnites", moves.UnitId);
        Assert.Equal(army.Moves, moves.MovesLeft);
        var tiles = new List<MoveOption>();
        foreach (var predicate in new Func<MoveOption, bool>[] { t => Tile(t.X, t.Y) == "forest", t => Tile(t.X, t.Y) == "mountains", _ => true })
        {
            tiles.AddRange(moves.Tiles.Where(predicate).Where(tile => tiles.All(chosen => chosen.X != tile.X || chosen.Y != tile.Y)).Take(10));
        }

        Assert.True(tiles.Count >= 20, $"sampled {tiles.Count} of {moves.Tiles.Count}");
        Assert.Contains(tiles, tile => Tile(tile.X, tile.Y) == "forest");
        Assert.Contains(tiles, tile => Tile(tile.X, tile.Y) == "mountains");

        foreach (var tile in tiles)
        {
            var fresh = CampaignSessions.Open(options, Repository, null);
            fresh.Submit($"move army-samnites {tile.X} {tile.Y}");

            Assert.True(fresh.LastOrderResult?.IsAccepted == true, $"{tile.X},{tile.Y}: {fresh.LastOrderResult?.Code}");
            var after = fresh.State.ArmyById("army-samnites")!;
            Assert.Equal((tile.X, tile.Y), (after.X, after.Y));
            Assert.Equal(tile.Cost, army.Moves - after.Moves);
        }

        var omittedAll = new List<(int X, int Y)>();
        for (var dx = -army.Moves; dx <= army.Moves; dx++)
        {
            for (var dy = -army.Moves; dy <= army.Moves; dy++)
            {
                var x = army.X + dx;
                var y = army.Y + dy;
                if ((dx == 0 && dy == 0) || x < 0 || y < 0 || x >= world.Width || y >= world.Height
                    || moves.Tiles.Any(tile => tile.X == x && tile.Y == y))
                {
                    continue;
                }

                omittedAll.Add((x, y));
            }
        }

        var omitted = Enumerable.Range(0, 8).Select(index => omittedAll[(index * omittedAll.Count) / 8]).ToArray();
        Assert.NotEmpty(omitted);
        foreach (var (x, y) in omitted)
        {
            var fresh = CampaignSessions.Open(options, Repository, null);
            fresh.Submit($"move army-samnites {x} {y}");
            var after = fresh.State.ArmyById("army-samnites")!;
            Assert.True(fresh.LastOrderResult?.IsAccepted != true || after.X != x || after.Y != y, $"{x},{y} was omitted but reached");
        }

        var (toy, toyId) = await NewToyAsync();
        var toyWorld = toy.Campaign(toyId).Snapshot.World;
        var fleet = toy.Campaign(toyId).Snapshot.State.FleetById("north-fleet-1")!;
        var fleetMoves = toy.Moves(NorthToken, "north-fleet-1").Value!;

        Assert.Equal("fleet", fleetMoves.Kind);
        Assert.NotEmpty(fleetMoves.Tiles);
        var toyCells = toyWorld.Terrain.Decode(toyWorld.Width, toyWorld.Height);
        Assert.Contains(fleetMoves.Tiles, tile => IsNextToLand(tile.X, tile.Y));
        foreach (var tile in fleetMoves.Tiles.Take(4))
        {
            var fresh = CampaignSessions.Open(toy.Campaign(toyId).Options, Repository, null);
            fresh.Submit($"move-fleet north-fleet-1 {tile.X} {tile.Y}");

            Assert.True(fresh.LastOrderResult?.IsAccepted == true, $"{tile.X},{tile.Y}: {fresh.LastOrderResult?.Code}");
            var after = fresh.State.FleetById("north-fleet-1")!;
            Assert.Equal((tile.X, tile.Y), (after.X, after.Y));
            Assert.Equal(tile.Cost, fleet.Moves - after.Moves);
        }

        string Tile(int x, int y) => world.TileTypeByCode(cells[(y * world.Width) + x])?.Id ?? "?";

        bool IsNextToLand(int x, int y)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    var nx = x + dx;
                    var ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < toyWorld.Width && ny < toyWorld.Height
                        && toyWorld.TileTypeByCode(toyCells[(ny * toyWorld.Width) + nx]) is { PassableByArmies: true })
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    [Fact]
    public async Task Attack_options_match_what_the_engine_accepts_and_refuses()
    {
        var directory = Directory.CreateTempSubdirectory("ic2-t312-");
        try
        {
            var save = AdjacentSave(directory.FullName);
            var kinds = Kinds(("north", SeatKind.Llm), ("south", SeatKind.Llm));
            var tokens = Tokens(("north", NorthToken), ("south", SouthToken));

            var (war, _) = await NewCampaignAsync(new CampaignOptions(null, null, kinds, Battles: HumanBattleMode.Instant, OpeningSavePath: save), tokens);
            var beforeWar = war.CheckAttack(NorthToken, "north-army-1").Value!;
            Assert.Equal("army", beforeWar.Kind);
            var option = beforeWar.Options.Single(o => o.TargetId == "south-army-1");
            Assert.True(option.Legal, option.Code);
            Assert.True(option.DeclaresWar);
            Assert.Contains("north:south", option.WarBeginsWith);
            Assert.Contains("north:south", option.AgreementsEnded);
            Assert.True(option.AttackerStrength > 0);
            Assert.True(option.DefenderStrength > 0);
            Assert.DoesNotContain(beforeWar.Options, o => o.TargetId == "south-far" || o.TargetId == "arx");
            var accepted = await OrderAsync(war, "attack-army", ("army_id", "north-army-1"), ("target_army_id", "south-army-1"));
            Assert.True(accepted.Accepted, accepted.Code);
            Assert.Equal("war", war.Nations(NorthToken).Single(row => row.Id == "south").RelationToYou);
            Assert.Contains(war.Events(SouthToken, 0).Events, e => e.Kind == "battle.resolved" && e.Properties["defenderNationId"] == "south");
            Assert.Contains(war.Events(SouthToken, 0).Events, e => e.Kind == "news" && e.Properties["text"].Contains("SOUTHERN", StringComparison.Ordinal));

            var (other, otherId) = await NewCampaignAsync(new CampaignOptions(null, null, kinds, Battles: HumanBattleMode.Instant, OpeningSavePath: save), tokens);
            var farOutcome = await OrderAsync(other, "attack-army", ("army_id", "north-army-1"), ("target_army_id", "south-far"));
            Assert.Equal(("battle.not-adjacent", false), (farOutcome.Code, farOutcome.Accepted));
            var own = await OrderAsync(other, "besiege-city", ("army_id", "north-port"), ("city_id", "arx"));
            Assert.Equal(("battle.own-city", false), (own.Code, own.Accepted));

            Assert.True((await OrderAsync(other, "declare-war", ("nation_id", "south"))).Accepted);
            Assert.Contains(other.Events(NorthToken, 0).Events, e => e.Kind == "news" && e.Properties["text"].Contains("DECLARES WAR", StringComparison.Ordinal));
            Assert.Contains(other.Events(SouthToken, 0).Events, e => e.Kind == "news" && e.Properties["text"].Contains("DECLARES WAR", StringComparison.Ordinal));
            Assert.Contains(other.Events(NorthToken, 0).News, line => line.Contains("DECLARES WAR", StringComparison.Ordinal));
            Assert.Equal(3, other.Events(NorthToken, 0).NextSeq);
            Assert.All(other.CheckAttack(NorthToken, "north-army-1").Value!.Options, o => Assert.False(o.DeclaresWar));

            var siege = other.CheckAttack(NorthToken, "north-sieger").Value!.Options.Single(o => o.TargetId == "meridia");
            Assert.True(siege.Legal, siege.Code);
            Assert.True(siege.AttackerStrength > 0);
            Assert.True(siege.DefenderStrength > 0);
            Assert.True((await OrderAsync(other, "besiege-city", ("army_id", "north-sieger"), ("city_id", "meridia"))).Accepted);

            var fleet = other.CheckAttack(NorthToken, "north-fleet-1").Value!.Options.Single(o => o.TargetId == "south-fleet-1");
            Assert.True(fleet.Legal, fleet.Code);
            Assert.Null(fleet.AttackerStrength);
            Assert.Null(fleet.DefenderStrength);
            Assert.True((await OrderAsync(other, "attack-fleet", ("fleet_id", "north-fleet-1"), ("target_fleet_id", "south-fleet-1"))).Accepted);

            var (aboard, _) = await NewCampaignAsync(new CampaignOptions(null, null, kinds, Battles: HumanBattleMode.Instant, OpeningSavePath: save), tokens);
            var embarked = await OrderAsync(aboard, "embark-army", ("army_id", "north-port"), ("fleet_id", "north-fleet-1"));
            Assert.True(embarked.Accepted, embarked.Code);
            var embarkedOption = aboard.CheckAttack(NorthToken, "north-port").Value!.Options.Single(o => o.TargetId == "south-port");
            Assert.Equal(("battle.attacker-embarked", false), (embarkedOption.Code, embarkedOption.Legal));
            var refused = await OrderAsync(aboard, "attack-army", ("army_id", "north-port"), ("target_army_id", "south-port"));
            Assert.Equal(("battle.attacker-embarked", false), (refused.Code, refused.Accepted));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Quotes_equal_the_engine_and_an_order_costs_what_was_quoted()
    {
        var (host, campaignId) = await NewToyAsync();
        var quote = host.CityOrders(NorthToken, "arx").Value!;
        var ruleset = host.Campaign(campaignId).Snapshot.Ruleset;
        var treasury = host.Status(NorthToken).You.Treasury;
        var heavy = quote.Recruit.Single(r => r.UnitTypeId == "heavy_infantry");
        Assert.Equal(StandingRecruitmentCost.InitialCost(heavy.MaxTroops, "heavy_infantry", ruleset), heavy.CostForMax);
        Assert.Equal(StandingRecruitmentCost.QuarterlyCost(heavy.MaxTroops, "heavy_infantry", ruleset), heavy.QuarterlyForMax);
        Assert.Equal(ruleset.Naval.BuildCostPerShip, quote.Fleet.CostPerShip);

        var fortify = await OrderAsync(host, "order-city", ("city_id", "arx"), ("order_id", "fortify"), ("points", 1));
        Assert.True(fortify.Accepted, fortify.Code);
        Assert.Equal(quote.Fortify.CostPerPoint, treasury - host.Status(NorthToken).You.Treasury);

        var (recruitHost, _) = await NewToyAsync();
        var affordable = quote.Recruit.Where(r => r.CostForMax > 0 && r.CostForMax <= treasury).OrderBy(r => r.CostForMax).First();
        var recruit = await OrderAsync(recruitHost, "recruit-standing", ("city_id", "arx"), ("unit_type_id", affordable.UnitTypeId), ("troops", affordable.MaxTroops));
        Assert.True(recruit.Accepted, recruit.Code);
        Assert.Equal(affordable.CostForMax, treasury - recruitHost.Status(NorthToken).You.Treasury);
        var (brokeHost, _) = await NewToyAsync();
        var unaffordable = quote.Recruit.Where(r => r.CostForMax > treasury).OrderByDescending(r => r.CostForMax).First();
        var refused = await OrderAsync(brokeHost, "recruit-standing", ("city_id", "arx"), ("unit_type_id", unaffordable.UnitTypeId), ("troops", unaffordable.MaxTroops));
        Assert.Equal(("recruitment.insufficient-treasury", false), (refused.Code, refused.Accepted));

        var (ships, _) = await NewCampaignAsync(
            new CampaignOptions("italy-500bc", 42UL, Kinds(("rome", SeatKind.Llm))), Tokens(("rome", NorthToken)));
        var shipQuote = ships.CityOrders(NorthToken, ships.Status(NorthToken).You.CapitalCityId!).Value!.Fleet;
        Assert.NotNull(shipQuote.BuildCityId);
        var shipTreasury = ships.Status(NorthToken).You.Treasury;
        var shipOutcome = await OrderAsync(ships, "order-fleet", ("city_id", shipQuote.BuildCityId), ("ships", shipQuote.MinShips), ("new_fleet_id", "fleet-rome-new"));

        Assert.True(shipOutcome.Accepted, shipOutcome.Code);
        Assert.Equal(shipQuote.MinShips * shipQuote.CostPerShip, shipTreasury - ships.Status(NorthToken).You.Treasury);
    }

    [Fact]
    public async Task The_tax_preview_follows_the_engines_range()
    {
        var (host, campaignId) = await NewToyAsync();
        var nation = host.Campaign(campaignId).Snapshot.State.NationById("north")!;
        var ruleset = host.Campaign(campaignId).Snapshot.Ruleset;

        Assert.Equal(IC2.Engine.Economy.TaxIncome.Compute(nation.TaxBase, 40, ruleset), host.TaxPreview(NorthToken, 40).Value!.Income);
        Assert.Equal(nation.Treasury, host.TaxPreview(NorthToken, 40).Value!.Treasury);
        Assert.Equal(OrderCodes.InvalidArguments, host.TaxPreview(NorthToken, 41).Refusal!.Code);
        Assert.Equal(OrderCodes.InvalidArguments, host.TaxPreview(NorthToken, -1).Refusal!.Code);
        Assert.True((await OrderAsync(host, "set-tax", ("rate", 40))).Accepted);
        Assert.Equal("economy.tax-rate-out-of-range", (await OrderAsync(host, "set-tax", ("rate", 41))).Code);
    }

    [Fact]
    public async Task Planning_outside_the_turn_or_with_a_foreign_unit_is_refused()
    {
        var (host, _) = await NewCampaignAsync(
            new CampaignOptions("example-tiny-duel", null, Kinds(("north-realm", SeatKind.Llm), ("south-realm", SeatKind.Llm))),
            Tokens(("north-realm", NorthToken), ("south-realm", SouthToken)));

        Assert.Equal(OrderCodes.NotYourTurn, host.Moves(SouthToken, "south-army-1").Refusal!.Code);
        Assert.Equal(OrderCodes.NotYourTurn, host.Moves(SouthToken, "ghost").Refusal!.Code);
        Assert.Equal(OrderCodes.NotYourTurn, host.CheckAttack(SouthToken, "south-army-1").Refusal!.Code);
        Assert.Equal(OrderCodes.NotYourTurn, host.CityOrders(SouthToken, "south-capital").Refusal!.Code);
        Assert.Equal(OrderCodes.NotYourTurn, host.TaxPreview(SouthToken, 10).Refusal!.Code);
        Assert.Equal(OrderCodes.NotYourUnit, host.Moves(NorthToken, "south-army-1").Refusal!.Code);
        Assert.Equal(OrderCodes.NotYourUnit, host.CheckAttack(NorthToken, "south-army-1").Refusal!.Code);
        Assert.Equal(OrderCodes.NotYourCity, host.CityOrders(NorthToken, "south-capital").Refusal!.Code);
        Assert.Equal(OrderCodes.InvalidArguments, host.Moves(NorthToken, "ghost").Refusal!.Code);
        Assert.Equal(OrderCodes.InvalidArguments, host.CityOrders(NorthToken, "rome").Refusal!.Code);
        Assert.NotNull(host.Moves(NorthToken, "north-army-1").Value);
        Assert.Equal(0, host.Campaign(host.ListCampaigns().Single().CampaignId).Seq);
    }

    private static string AdjacentSave(string directory)
    {
        var toy = Repository.Resolve("toy-3city");
        var codes = toy.Ruleset.Diplomacy.StateCodes;
        var armies = toy.World.StartingArmies.ToList();
        var world = toy.World with
        {
            StartingArmies = ValueList.From(new[]
            {
                armies.Single(army => army.Id == "north-army-1") with { X = 3, Y = 2 },
                armies.Single(army => army.Id == "south-army-1") with { X = 4, Y = 2 },
                Army("north-port", "north", 1, 2),
                Army("north-sieger", "north", 3, 3) with
                {
                    Units = ValueList.Of(
                        new UnitSlot(0, "light_infantry", 5000, 6, "Reserve"),
                        new UnitSlot(0, "archers", 2000, 6, "Bows")),
                },
                Army("south-port", "south", 1, 3),
                Army("south-far", "south", 5, 4),
            }),
            StartingFleets = ValueList.From(toy.World.StartingFleets.Select(fleet =>
                fleet.Id == "south-fleet-1" ? fleet with { X = 0, Y = 2 } : fleet)),
            StartingRelations = DiplomaticRelations.Uniform(ValueList.Of("north", "south"), codes.Peace)
                .WithRelation("north", "south", codes.Trade),
        };
        var hotseat = toy.Scenario with
        {
            Seats = ValueList.From(toy.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Human })),
        };
        var session = new GameSession(world, toy.Ruleset, hotseat);
        Assert.True(session.TryBuildSaveGame(out var save, out var refusal), refusal);
        var path = Path.Combine(directory, "adjacent.json");
        SaveManager.WriteFile(path, save!);
        return path;
    }

    private static StartingArmy Army(string id, string nation, int x, int y) =>
        new(id, nation, X: x, Y: y, Morale: 68, Money: 0, SupplyTons: 100, Moves: 5,
            Units: ValueList.Of(new UnitSlot(0, "light_infantry", 5000, 6, "Reserve")));
}
