using IC2.Engine.Economy;
using Xunit;

namespace IC2.Engine.Tests.Economy;

/// <summary>
/// Issue #2220 / OpenIC2 matched <c>SupplyArmy</c>: morale is written only on the original's two active
/// branches - decay <c>max(floor, m - 2)</c> and regen <c>+1</c> while <c>m &lt; ceiling</c> - and the dead
/// band (10..15) or an already-at-ceiling regen leaves the stored value untouched, even outside 51..70.
/// </summary>
public sealed class SupplyMoraleClampTests
{
    [Fact]
    public void RegenAtCeiling_StaysAtCeiling()
    {
        var (morale, penalty) = SupplyMoraleRule.ApplyToMorale(currentMorale: 70, supplyPercent: 100, EconomyTestbed.Ruleset);
        Assert.Equal(70, morale);
        Assert.Equal(0, penalty);
    }

    [Fact]
    public void DecayAtFloor_StaysAtFloor()
    {
        var (morale, penalty) = SupplyMoraleRule.ApplyToMorale(currentMorale: 51, supplyPercent: 0, EconomyTestbed.Ruleset);
        Assert.Equal(51, morale);
        Assert.Equal(1, penalty);
    }

    [Fact]
    public void DecayOneAboveFloor_ClampsToFloorNotBelow()
    {
        // 52 - 2 = 50 unclamped; the confirmed floor forces 51, not 50.
        var (morale, penalty) = SupplyMoraleRule.ApplyToMorale(currentMorale: 52, supplyPercent: 0, EconomyTestbed.Ruleset);
        Assert.Equal(51, morale);
        Assert.Equal(1, penalty);
    }

    [Theory]
    [InlineData(51)]
    [InlineData(52)]
    [InlineData(60)]
    [InlineData(69)]
    [InlineData(70)]
    public void PropertyStyle_EveryStartingMoraleInRange_StaysInRangeAfterDecayOrRegen(int startingMorale)
    {
        var ruleset = EconomyTestbed.Ruleset;

        var (afterDecay, _) = SupplyMoraleRule.ApplyToMorale(startingMorale, supplyPercent: 0, ruleset);
        var (afterRegen, _) = SupplyMoraleRule.ApplyToMorale(startingMorale, supplyPercent: 100, ruleset);
        var (afterDeadBand, _) = SupplyMoraleRule.ApplyToMorale(startingMorale, supplyPercent: 12, ruleset);

        Assert.InRange(afterDecay, 51, 70);
        Assert.InRange(afterRegen, 51, 70);
        Assert.InRange(afterDeadBand, 51, 70);

        // The dead band (10 <= pct <= 15) is a genuine no-op, not merely "still in range".
        Assert.Equal(startingMorale, afterDeadBand);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(15)]
    [InlineData(16)]
    public void DeadBandBoundaries_10And15AreInertButTheNeighboursAreNot(int pct)
    {
        var (morale, penalty) = SupplyMoraleRule.ApplyToMorale(currentMorale: 60, supplyPercent: pct, EconomyTestbed.Ruleset);

        if (pct is 10 or 15)
        {
            Assert.Equal(60, morale);
            Assert.Equal(0, penalty);
        }
        else if (pct == 9)
        {
            Assert.Equal(58, morale);
            Assert.Equal(1, penalty);
        }
        else // 16
        {
            Assert.Equal(61, morale);
            Assert.Equal(0, penalty);
        }
    }

    /// <summary>
    /// Issue #2220: out-of-range values from imported saves or tactical battles are not silently
    /// normalised on branches the original does not write.
    /// </summary>
    [Theory]
    [InlineData(0, 0, 51)]
    [InlineData(50, 0, 51)]
    [InlineData(50, 100, 51)]
    [InlineData(71, 100, 71)]
    [InlineData(75, 12, 75)]
    [InlineData(40, 16, 41)]
    [InlineData(72, 16, 72)]
    [InlineData(72, 0, 70)]
    public void OutOfRangeMorale_FollowsTheOriginalsBranchLocalWrites(int startingMorale, int pct, int expected)
    {
        var (morale, _) = SupplyMoraleRule.ApplyToMorale(startingMorale, pct, EconomyTestbed.Ruleset);
        Assert.Equal(expected, morale);
    }

    [Fact]
    public void DeadBand_BelowOrAboveRange_IsLeftAlone()
    {
        Assert.Equal(40, SupplyMoraleRule.ApplyToMorale(40, 12, EconomyTestbed.Ruleset).Morale);
        Assert.Equal(75, SupplyMoraleRule.ApplyToMorale(75, 12, EconomyTestbed.Ruleset).Morale);
    }
}
