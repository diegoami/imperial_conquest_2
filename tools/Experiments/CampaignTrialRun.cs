using System.Text.Json;
using System.Text.Json.Serialization;
using IC2.Engine.Core;
using IC2.Engine.Diplomacy;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Victory;

namespace IC2.Experiments;

internal static class CampaignTrialRun
{
    private static readonly JsonSerializerOptions ConfigJson = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
    };

    private sealed record Step(int Round, string Seat, string[] Orders, string Hash);

    public static int Run(Options options)
    {
        var config = JsonSerializer.Deserialize<CampaignTrial>(File.ReadAllText(options.Need("config")), ConfigJson)
            ?? throw new ArgumentException("Expected a campaign configuration.");
        var nations = config.Nations();
        var opening = Runner.Resolve("classical-mediterranean");
        var orderFile = options.Need("orders");
        var replay = options.Get("replay") switch
        {
            null => false,
            "yes" => true,
            _ => throw new ArgumentException("--replay expects yes."),
        };
        var orders = new List<string>();
        var session = config.CreateObserver(opening, replay ? null : (_, line) => orders.Add(line),
            replay ? _ => orders : null);
        using var input = replay ? File.OpenText(orderFile) : null;
        using var output = replay ? null : new StreamWriter(new FileStream(orderFile, FileMode.CreateNew));
        var pair = config.Pair is null ? null : CampaignPair.Find(config.Pair);
        var codes = session.Ruleset.Diplomacy.StateCodes;
        var header = Json.Compact(new
        {
            config, scenario = opening.Scenario.Id, ruleset = session.Ruleset.Id, battles = "focus-v3",
            settings = ObserverStrategist.Settings(config.Profile.Mode, config.Profile.Tune),
            opening = nations.Select(nation => new
            {
                nation, towns = session.State.CountCitiesOwnedBy(nation),
                wars = session.State.Relations.NationIds.Where(enemy => session.State.Relations.Get(nation, enemy) == codes.War),
            }),
            openingRelation = pair is null ? (int?)null : opening.World.StartingRelations?.Get(pair.First, pair.Second),
            presetRelation = pair is null ? (int?)null : session.State.Relations.Get(pair.First, pair.Second),
        });
        CheckLine(header);
        var peaks = nations.ToDictionary(nation => nation, session.State.CountCitiesOwnedBy);
        var handoffs = nations.ToDictionary(nation => nation, _ => 0);
        var hashes = 0;
        var lastAlliance = pair is not null && session.State.Relations.Get(pair.First, pair.Second) == codes.Alliance;
        var breaks = new List<int>();
        while (!session.IsGameOver)
        {
            var before = session.State;
            var round = before.Calendar.TurnIndex;
            var active = before.ActiveNationId;
            orders.Clear();
            if (input is not null)
            {
                var step = Json.Read<Step>(input.ReadLine() ?? throw new DivergedException("truncated trial journal"));
                if (step.Seat != active || step.Round != round || step.Orders is null
                    || step.Orders.Length > 0 && (!nations.Contains(active) || before.NationById(active)?.Control != SeatControl.Human))
                    throw new DivergedException($"turn order at step {hashes}");
                orders.AddRange(step.Orders);
                var actual = Advance();
                if (actual != step.Hash) throw new DivergedException($"state at step {hashes}");
            }
            else
            {
                var actual = Advance();
                output!.WriteLine(Json.Compact(new Step(round, active, orders.ToArray(), actual)));
            }
            hashes++;

            string Advance()
            {
                if (handoffs.ContainsKey(active) && before.NationById(active)?.Control == SeatControl.Human)
                    handoffs[active]++;
                var turn = session.Submit("observer-step");
                var after = session.State;
                if (!session.IsGameOver && after.Calendar == before.Calendar && after.ActiveSeatIndex == before.ActiveSeatIndex)
                    throw new InvalidOperationException($"Observer made no progress at {round}/{active}.");
                foreach (var nation in nations)
                    if (!session.ObserverStrategistFalls.ContainsKey(nation))
                        peaks[nation] = Math.Max(peaks[nation], after.CountCitiesOwnedBy(nation));
                if (pair is not null)
                {
                    var allied = after.Relations.Get(pair.First, pair.Second) == codes.Alliance;
                    if (lastAlliance && !allied) breaks.Add(after.Calendar.TurnIndex);
                    lastAlliance = allied;
                }
                return GameStateHash.Compute(after);
            }
        }

        var verdict = VictoryEvaluator.Evaluate(session.State, session.Ruleset, session.Scenario);
        var result = Json.Compact(new
        {
            header = Json.Read<System.Text.Json.JsonElement>(header), round = session.State.Calendar.TurnIndex,
            verdict = verdict.Status.ToString(), winner = verdict.WinningNationId, allianceBreaks = breaks,
            steps = hashes, finalStateHash = GameStateHash.Compute(session.State),
            seats = nations.Select(nation =>
            {
                var fall = session.ObserverStrategistFalls.GetValueOrDefault(nation);
                return new
                {
                    nation,
                    outcome = fall?.Seat.Reason.ToString() ?? (verdict.WinningNationId == nation ? "Won"
                        : verdict.WinningNationId is not null ? "OpponentWon" : "Deadline"),
                    round = fall?.Round ?? session.State.Calendar.TurnIndex,
                    finalTowns = fall?.Seat.EndCityCount ?? session.State.CountCitiesOwnedBy(nation),
                    peakTowns = Math.Max(peaks[nation], fall?.Seat.EndCityCount ?? 0),
                    conqueror = fall?.Seat.ConquerorNationId,
                    treasury = fall?.Seat.EndTreasury, debtLimit = fall?.DebtLimit, unity = fall?.Unity,
                    turns = handoffs[nation],
                };
            }),
        });
        CheckLine(result);
        if (input?.ReadLine() is not null) throw new DivergedException("extra trial journal entries");
        Console.WriteLine(result);
        return 0;

        void CheckLine(string line)
        {
            if (input is not null && input.ReadLine() != line) throw new DivergedException("trial receipt");
            output?.WriteLine(line);
        }
    }
}
