using IC2.Engine.Ai;
using IC2.Engine.Cities.Capture;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Serialization;
using IC2.Engine.Tests.Model;
using Xunit;

namespace IC2.Engine.Tests.Economy;

/// <summary>Characterize the shipped rules, including the unwanted reset of a living nation.</summary>
public sealed class LivingRebirthTests
{
    [Theory]
    [InlineData("classical-faithful")]
    [InlineData("improved")]
    public void A_living_nation_can_be_reset_during_the_quarter(string preset)
    {
        const string nation = "seleucid";
        var data = GameDataRepository.Load(TestPaths.DataRoot);
        var game = data.Resolve("classical-mediterranean");
        var rules = data.RulesetById(preset)!;
        var state = GameStateFactory.CreateInitial(game.World, rules, game.Scenario with { RulesetId = preset });
        var capitals = state.Nations.Select(n => n.CapitalCityId).ToHashSet();
        var available = state.Cities.Where(c => c.Owner != nation && !capitals.Contains(c.Id)).ToArray();
        var extra = available.Take(65 - state.CountCitiesOwnedBy(nation)).Select(c => c.Id).ToHashSet();
        var rebels = available.Skip(extra.Count).Take(9).Select(c => c.Id).ToHashSet();
        var original = state.NationById(nation)!;
        var living = original with
        {
            Unity = -90, Treasury = 123456, TaxBase = 12345, TaxRatePercent = 30, MobilizedPercent = 75,
            LeaderName = "Incumbent",
            RecruitmentSlots = ValueList.Of(new RecruitmentSlot(original.CapitalCityId!, "archers", 3500, 1)),
        };
        state = state with
        {
            Nations = ValueList.From(state.Nations.Select(n => n.Id == nation ? living : n)),
            Cities = ValueList.From(state.Cities.Select(c => rebels.Contains(c.Id)
                ? c with { Owner = "rome", Allegiance = nation, Loyalty = 1 }
                : c with { Owner = extra.Contains(c.Id) ? nation : c.Owner, Loyalty = 90 })),
            Relations = state.Relations.WithRelation(nation, "media", rules.Diplomacy.StateCodes.Trade),
        };
        Assert.Equal(65, state.CountCitiesOwnedBy(nation));
        // Force one non-capital loss on a separate branch, just above the AI cut-off.
        var target = state.Cities.First(c => c.Owner == nation && !capitals.Contains(c.Id)).Id;
        GameState Capture(GameState source) => CityCaptureResolver.Capture(source,
            source.Armies.First(a => a.Nation == "rome").Id, target, rules, "archers",
            rules.CityOrders.Orders[0].Id, NullEventSink.Instance);
        var nearZero = state with
        {
            Nations = ValueList.From(state.Nations.Select(n => n.Id == nation ? n with { Unity = 10 } : n)),
        };
        var beaten = Capture(nearZero);
        Assert.Equal(-5, beaten.NationById(nation)!.Unity);
        Assert.Equal(64, beaten.CountCitiesOwnedBy(nation));

        var turns = new TurnCoordinator(SystemRegistry.FromEngineAssembly(), rules, game.World, NullEventSink.Instance);
        var result = turns.FireQuarterBoundary(state, 0);
        var after = result.NationById(nation)!;
        // Post-quarter values include defection credits, tax rebuild, decay and relation thaw.
        Assert.Equal(483, after.Unity);
        Assert.Equal(3149, after.Treasury);
        Assert.Equal(6884, after.TaxBase);
        Assert.Equal(47, after.MobilizedPercent);
        Assert.Equal(preset == "improved" ? -5 : -4, result.Relations.Get(nation, "rome"));
        Assert.Equal(original.CapitalCityId, after.CapitalCityId);
        Assert.Equal(state.CityById(original.CapitalCityId!)!.MaxPopulationThousands
            + rules.Capture.CapitalMoveNewCapitalMaxPopulationGain,
            result.CityById(after.CapitalCityId!)!.MaxPopulationThousands);
        Assert.Equal(74, result.CountCitiesOwnedBy(nation));
        Assert.All(state.Cities.Where(c => c.Owner == nation || rebels.Contains(c.Id)),
            city => Assert.Equal(nation, result.CityById(city.Id)!.Owner));
        // An original holding remains available for capture after the spurious rebirth.
        var retaken = Capture(result);
        Assert.Equal("rome", retaken.CityById(target)!.Owner);
        Assert.Equal(73, retaken.CountCitiesOwnedBy(nation));
        Assert.False(after.Eliminated);
        Assert.NotEqual(living.LeaderName, after.LeaderName);
        Assert.Equal(rules.Economy.RebirthTaxRatePercent, after.TaxRatePercent);
        Assert.Equal(0, Assert.Single(after.RecruitmentSlots).Troops);
        Assert.Equal(0, result.Relations.Get(nation, "media"));
        Assert.Equal(rules.Economy.RebirthPreservesInboundRelations ? rules.Diplomacy.StateCodes.Trade : 0,
            result.Relations.Get("media", nation));

        // With no new unrest, the nation tick alone cannot bring unity back above zero.
        var quiet = state with
        {
            Cities = ValueList.From(state.Cities.Select(c => c with { Loyalty = 90 })),
            ActiveSeatIndex = Array.IndexOf(state.TurnOrder.ToArray(), nation),
        };
        for (int i = 0; i < 4; i++)
        {
            var ai = AiTurn.Run(quiet, rules, game.World, UnavailableCommandDispatch.Instance,
                SplitMix64Rng.ForStream(1, "ai.turn"), NullEventSink.Instance);
            Assert.Same(quiet, ai.State);
            Assert.Equal(0, ai.CommandsIssued);
            Assert.Contains(ai.Log, line => line.Contains("zero unity", StringComparison.Ordinal));
            quiet = turns.FireQuarterBoundary(quiet, i);
            Assert.Equal(-90, quiet.NationById(nation)!.Unity);
            Assert.Equal(75, quiet.NationById(nation)!.MobilizedPercent);
        }
    }
}
