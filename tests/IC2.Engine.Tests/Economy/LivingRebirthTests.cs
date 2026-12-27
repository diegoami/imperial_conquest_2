using IC2.Engine.Ai;
using IC2.Engine.Cities.Capture;
using IC2.Engine.Core;
using IC2.Engine.Economy;
using IC2.Engine.Model;
using IC2.Engine.Serialization;
using IC2.Engine.Tests.Model;
using Xunit;

namespace IC2.Engine.Tests.Economy;

/// <summary>Keep the original reset in faithful and protect surviving nations in improved.</summary>
public sealed class LivingRebirthTests
{
    [Theory]
    [InlineData("classical-faithful")]
    [InlineData("improved")]
    public void Only_faithful_resets_a_living_nation_during_the_quarter(string preset)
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
        Assert.Equal(original.CapitalCityId, after.CapitalCityId);
        var capacity = state.CityById(original.CapitalCityId!)!.MaxPopulationThousands;
        var improved = preset == "improved";
        if (improved)
        {
            Assert.Equal(300, after.Unity);
            Assert.True(after.Treasury > living.Treasury);
            Assert.Equal(72, after.MobilizedPercent);
            Assert.Equal(capacity, result.CityById(after.CapitalCityId!)!.MaxPopulationThousands);
            Assert.Equal(living.LeaderName, after.LeaderName);
            Assert.Equal(living.TaxRatePercent, after.TaxRatePercent);
            Assert.Equal(3500, Assert.Single(after.RecruitmentSlots).Troops);
            Assert.Equal(rules.Diplomacy.StateCodes.Trade, result.Relations.Get(nation, "media"));
        }
        else
        {
            Assert.Equal(483, after.Unity);
            Assert.Equal(3149, after.Treasury);
            Assert.Equal(6884, after.TaxBase);
            Assert.Equal(47, after.MobilizedPercent);
            Assert.Equal(-4, result.Relations.Get(nation, "rome"));
            Assert.Equal(capacity + rules.Capture.CapitalMoveNewCapitalMaxPopulationGain,
                result.CityById(after.CapitalCityId!)!.MaxPopulationThousands);
            Assert.NotEqual(living.LeaderName, after.LeaderName);
            Assert.Equal(rules.Economy.RebirthTaxRatePercent, after.TaxRatePercent);
            Assert.Equal(0, Assert.Single(after.RecruitmentSlots).Troops);
            Assert.Equal(0, result.Relations.Get(nation, "media"));
        }
        Assert.Equal(rules.Diplomacy.StateCodes.Trade, result.Relations.Get("media", nation));
        Assert.Equal(74, result.CountCitiesOwnedBy(nation));
        Assert.All(state.Cities.Where(c => c.Owner == nation || rebels.Contains(c.Id)),
            city => Assert.Equal(nation, result.CityById(city.Id)!.Owner));
        // An original holding remains available for capture after the spurious rebirth.
        var retaken = Capture(result);
        Assert.Equal("rome", retaken.CityById(target)!.Owner);
        Assert.Equal(73, retaken.CountCitiesOwnedBy(nation));
        Assert.False(after.Eliminated);
        // A single rebel below the rebirth threshold must defect without drawing a leader.
        var lone = state with
        {
            Cities = ValueList.From(state.Cities.Select(c => c.Id == rebels.First() ? c : c with { Loyalty = 90 })),
        };
        var defected = Rebellion.Run(lone, game.World, rules, lone.CityById(rebels.First())!,
            NullEventSink.Instance, new ScriptedRng());
        Assert.Equal(improved ? 66 : 65, defected.CountCitiesOwnedBy(nation));
        Assert.Equal(improved ? -87 : -90, defected.NationById(nation)!.Unity);

        // A landless nation must still wait for actual rebirth, even in Improved.
        var landless = state with
        {
            Cities = ValueList.From(state.Cities.Select(c => c.Owner == nation ? c with { Owner = "rome" } : c)),
        };
        var tick = new QuarterlyNationEconomySystem().OnQuarterBoundary(
            new QuarterBoundaryContext(landless, rules, game.World, 0, new ScriptedRng(), NullEventSink.Instance));
        Assert.Equal(living, tick.NationById(nation));
        var reborn = Rebellion.Run(tick, game.World, rules, tick.CityById(rebels.First())!,
            NullEventSink.Instance, new ScriptedRng(nextIntDraws: [0]));
        Assert.Equal(9, reborn.CountCitiesOwnedBy(nation));
        Assert.True(reborn.NationById(nation)!.Unity > 0);

        // Ordinary AI waits until the national tick has restored unity.
        var quiet = state with
        {
            Cities = ValueList.From(state.Cities.Select(c => c with { Loyalty = 90 })),
            ActiveSeatIndex = Array.IndexOf(state.TurnOrder.ToArray(), nation),
        };
        for (int i = 0; i < (improved ? 1 : 4); i++)
        {
            var ai = AiTurn.Run(quiet, rules, game.World, UnavailableCommandDispatch.Instance,
                SplitMix64Rng.ForStream(1, "ai.turn"), NullEventSink.Instance);
            Assert.Same(quiet, ai.State);
            Assert.Equal(0, ai.CommandsIssued);
            Assert.Contains(ai.Log, line => line.Contains("zero unity", StringComparison.Ordinal));
            quiet = turns.FireQuarterBoundary(quiet, i);
            Assert.Equal(improved ? 300 : -90, quiet.NationById(nation)!.Unity);
            Assert.Equal(improved ? 72 : 75, quiet.NationById(nation)!.MobilizedPercent);
        }
    }
}
