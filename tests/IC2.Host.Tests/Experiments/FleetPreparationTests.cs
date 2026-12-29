using IC2.Experiments;
using IC2.Host.Observation;
using Xunit;

namespace IC2.Host.Tests.Experiments;

public sealed class FleetPreparationTests
{
    [Fact]
    public void Only_live_Classical_Focus_v3_prepares_in_advance()
    {
        const string classical = "classical-mediterranean";
        var player = new Strategist(new StrategistSettings());
        Assert.False(player.UsesFleetPreparation(classical));
        player.UseFocusV3 = true;
        Assert.True(player.UsesFleetPreparation(classical));
        Assert.False(player.UsesFleetPreparation("italy-500bc"));
        Assert.False(player.UsesFleetPreparation("example-classical-improved"));
        player.HistoricalShowcase = true;
        Assert.False(player.UsesFleetPreparation(classical));
    }

    [Fact]
    public void Keep_the_reserve_unity_and_time_to_use_the_ship()
    {
        Assert.True(Strategist.CanPrepareFleet(4000, 740, 740, 8, 460));
        Assert.False(Strategist.CanPrepareFleet(3999, 740, 740, 8, 460));
        Assert.False(Strategist.CanPrepareFleet(4000, 739, 740, 8, 460));
        Assert.False(Strategist.CanPrepareFleet(4000, 740, 740, 7, 460));
        Assert.False(Strategist.CanPrepareFleet(4000, 740, 740, 8, 461));
    }

    [Fact]
    public void Savings_cap_at_build_time_and_distant_departures_wait()
    {
        Assert.True(Strategist.FleetValue(2, 100, 40) <= 0.15);
        var full = Strategist.FleetValue(12, 100, 40);
        Assert.True(full > 0.15);
        Assert.Equal(full, Strategist.FleetValue(22, 100, 40));
        Assert.Equal(0, Strategist.FleetValue(22.01, 100, 40));
        Assert.True(Strategist.FleetValue(12, 100, 330) < full);
    }

    [Fact]
    public void Leave_straits_and_available_ships_to_ordinary_scheduling()
    {
        var ship = new FleetRow("f", "rome", 1, 2, 0, 20, 100, 0, 0, false, null, null);
        Assert.False(Strategist.NeedsLongCrossing(1, 1, [], []));
        Assert.False(Strategist.NeedsLongCrossing(1, 2, [ship], []));
        Assert.False(Strategist.NeedsLongCrossing(1, 2, [ship with { UnderConstruction = true }], []));
        Assert.True(Strategist.NeedsLongCrossing(1, 2, [ship], ["f"]));
        Assert.True(Strategist.NeedsLongCrossing(1, 2, [ship with { Ships = 19 }], []));
    }
}
