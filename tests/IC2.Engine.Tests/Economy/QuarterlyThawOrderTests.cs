using IC2.Engine.Cities.Capture;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy;
using IC2.Engine.Economy;
using IC2.Engine.Model;
using IC2.Engine.Tests.Cities.Capture;
using Xunit;

namespace IC2.Engine.Tests.Economy;

/// <summary>
/// Issue #2219 / OpenIC2 audit D1: the original thaws relation cooldowns after the AI deposition
/// reset, so a deposed AI nation's older cooldowns survive at -5/-3 instead of being wiped to 0.
/// </summary>
public sealed class QuarterlyThawOrderTests
{
    [Fact]
    public void A_deposed_ai_nations_older_cooldown_survives_the_quarters_thaw()
    {
        var state = EconomyTestbed.InitialState();
        var nations = state.Nations.Select(n => n.Id == "south"
            ? n with { Treasury = -21_000, Unity = 470, Wealth = 0 }
            : n);
        state = state with
        {
            Nations = ValueList.From(nations),
            Relations = state.Relations.WithRelation("north", "south", -6),
        };

        // Find a seed whose 1-in-9 deposition draw hits and whose two faithful thaw visits are not both
        // bonus draws; the cooldown then ends at -4 or -2 instead of being wiped to 0 by deposition.
        for (ulong seed = 0; seed < 500; seed++)
        {
            var seeded = state with { RandomSeed = seed };
            var sink = new RecordingEventSink();
            var coordinator = EconomyTestbed.CoordinatorOnly(
                sink, typeof(AiDepositionHandler), typeof(QuarterlyThawSystem));
            var after = coordinator.FireQuarterBoundary(seeded, endingSeasonIndex: 0);
            if (!sink.Events.OfType<AiLeaderDeposed>().Any())
            {
                continue;
            }

            var relation = after.Relations.Get("north", "south");
            if (relation < 0)
            {
                Assert.InRange(relation, -4, -2);
                return;
            }
        }

        Assert.Fail("No seed in 0..499 left the deposed nation's older cooldown after the thaw.");
    }

    [Fact]
    public void A_rebirths_defection_penalty_is_thawed_in_the_same_quarter()
    {
        var ruleset = EconomyTestbed.Ruleset with
        {
            Loyalty = EconomyTestbed.Ruleset.Loyalty with { AllegiantRecaptureTarget = 10 },
        };
        var dead = CaptureTestbed.Nation("dead", unity: 0, eliminated: true);
        var owner = CaptureTestbed.Nation("owner", unity: 600) with { TaxRatePercent = 50 };
        var receiverCap = CaptureTestbed.City(
            "receiver-cap", "ReceiverCap", 90, 90, "receiver", "receiver", loyalty: 90, fortificationCode: 0,
            populationThousands: 10, maxPopulationThousands: 20, tribute: 5);
        var receiver = CaptureTestbed.Nation("receiver", unity: 600, capitalCityId: "receiver-cap") with { TaxRatePercent = 50 };
        // owner keeps a non-qualifying city so the eight defections do not eliminate it and reset its
        // relations through RelationTransitions.ResetAllOnElimination.
        var ownerSpare = CaptureTestbed.City(
            "owner-spare", "OwnerSpare", 80, 80, "owner", "owner", loyalty: 90, fortificationCode: 0,
            populationThousands: 10, maxPopulationThousands: 20, tribute: 5);
        var cities = new List<CityState> { receiverCap, ownerSpare };
        for (var i = 0; i < 8; i++)
        {
            cities.Add(CaptureTestbed.City(
                $"q{i}", $"Q{i}", 0, 0, "owner", "dead", loyalty: 20,
                fortificationCode: i == 7 ? 90 : 0,
                populationThousands: i == 7 ? 400 : 10, maxPopulationThousands: 500, tribute: 5));
        }

        var state = EliminationForcesTestbed.StateWith(new[] { dead, owner, receiver }, cities);
        state = state with
        {
            Neighbours = ValueList.From(new[] { new NationNeighbours("dead", ValueList.From(new[] { "receiver" })) }),
        };

        var coordinator = EconomyTestbed.CoordinatorOnly(
            new RecordingEventSink(), typeof(QuarterlyCityEconomySystem), typeof(QuarterlyThawSystem));
        var after = coordinator.FireQuarterBoundary(state, endingSeasonIndex: 0);

        Assert.False(after.NationById("dead")!.Eliminated);
        var relation = after.Relations.Get("dead", "owner");
        Assert.InRange(relation, ruleset.Economy.RebirthDefectionRelationPenalty + 1, -1);
    }
}
