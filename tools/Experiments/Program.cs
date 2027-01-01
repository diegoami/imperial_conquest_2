using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using IC2.Engine.Model;
using IC2.Experiments;
using IC2.Host.Observation;
using IC2.Host.Persistence;

namespace IC2.Experiments
{
    public static class Cli
    {
        private const string Usage = """
            run     [--information full|player] [--computer-battles formula|map] [--repeat-turn on|off] [--map-peace auto|legacy] --out <dir> [--player production|pass|strategist|strategist-v2|strategist-v3|strategist-v4] [--battles instant|computer-generals|tactical|focus-v2|human-seat-general] [--scenario classical-mediterranean] [--seat seleucid] [--seed 270] [--rounds 480] [--trace <file>] [--tune Name=value,...]
            adopt   <dir with campaign.json and journal.jsonl> --out <dir> --player <name> --version <v> [--settings <text>]
            verify  <run dir> [--alter <seq> | --visual-out <new HTML file>]
            compare <run dir>... [--json <file>]
            focus-training [--general focus-v2|focus-v3] --out <new JSONL file> --split development|evaluation
            field-study --out <new JSONL file> --general computer|focus|focus-v2|focus-v3 --split development|evaluation|evaluation-v3
            arena   --out <dir> [--split all|development|evaluation] [--attacker computer|focus|focus-v2|focus-v3|pass] [--defender computer|focus|focus-v2|focus-v3|pass] [--limit 400]
            campaign-trial --config <fresh start JSON> --orders <journal> [--replay yes]
            replay-strategist --orders <observer JSONL journal>
            observe-strategist [--trace <file>] [--staging-trace <file>] [--information full|player|campaign] [--computer-battles formula|map] [--repeat-turn on|off] [--map-peace auto|legacy] [--verify-orders <file>] [--player strategist|strategist-v3|strategist-v4|strategist-conservative|strategist-guarded] --seat <nation> --seed <seed> --out <new JSONL file> [--scenario classical-mediterranean] [--battles instant|computer-generals|focus-v2|focus-v3]

            run plays and records one campaign. adopt makes the same record from a campaign that was played through the host (tools/McpPlay).
            verify plays a record again from the opening and compares every round, and every order of an external seat. compare prints runs
            side by side. Exit codes: 0 done, 1 the record does not hold, 2 usage, 3 the run failed (its record is kept).
            """;

        private const string AiNote =
            "Every seat is played by the engine's AI. The ruleset's faithful seat asymmetry gives an AI seat other rules than an external one "
            + "(readiness and range of recruits, moves after a split, a landing or a mobilization, transport capacity, debt, trade and peace offers), "
            + "so compare with an external player as a reference, not as the same task.";

        private const string SeatNote =
            "The designated seat has the human seat's rules; the other seats are played by the engine's AI. The seat is offered peace and "
            + "treaties, and it is not deposed the way an AI seat is.";

        public static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            try
            {
                return args.FirstOrDefault() switch
                {
                    "run" => Run(new Options(args[1..], "out", "player", "scenario", "seat", "seed", "rounds", "battles", "trace", "tune", "information", "computer-battles", "repeat-turn", "map-peace")),
                    "adopt" => Adopt(new Options(args[1..], "out", "player", "version", "settings")),
                    "verify" => Verify(new Options(args[1..], "alter", "visual-out")),
                    "compare" => Compare(new Options(args[1..], "json")),
                    "focus-training" => TacticalArena.FocusTraining(new Options(args[1..], "out", "split", "general")),
                    "field-study" => TacticalArena.FieldStudy(new Options(args[1..], "out", "general", "split")),
                    "arena" => TacticalArena.Run(new Options(args[1..], "out", "split", "attacker", "defender", "limit")),
                    "campaign-trial" => CampaignTrialRun.Run(new Options(args[1..], "config", "orders", "replay")),
                    "replay-strategist" => ObserverOrderReplay.Run(new Options(args[1..], "orders")),
                    "observe-strategist" => ObserverStrategistRun.Run(new Options(args[1..], "seat", "seed", "out", "scenario", "battles", "player", "verify-orders", "trace", "staging-trace", "information", "computer-battles", "repeat-turn", "map-peace")),
                    _ => throw new ArgumentException("Name a command."),
                };
            }
            catch (DivergedException error)
            {
                Console.WriteLine("DIVERGED at " + error.Message);
                return 1;
            }
            catch (Exception error) when (error is ArgumentException or FormatException or DirectoryNotFoundException or FileNotFoundException or System.Text.Json.JsonException)
            {
                Console.Error.WriteLine(error.Message + "\n\n" + Usage);
                return 2;
            }
        }

        private static int Run(Options options)
        {
            var name = options.Get("player") ?? Players.Production;
            var battles = options.Get("battles") ?? "instant";
            var isStrategist = name is "strategist" or "strategist-v2" or "strategist-v3" or "strategist-v4";
            if (options.PlayerReports && !isStrategist) throw new ArgumentException("Player reports require a Strategist.");
            var forecast = name is "strategist-v3" or "strategist-v4" || (name == "strategist" && battles == "focus-v2");
            if (forecast && battles != "focus-v2")
                throw new ArgumentException("Strategist v3 and v4 require --battles focus-v2.");
            if ((battles is "tactical" or "focus-v2" or Runner.HumanSeatGeneral) && !isStrategist)
                throw new ArgumentException($"Only strategist supports --battles {battles}.");
            var settings = new StrategistSettings();
            if (options.Get("tune") is { } tune)
                settings = settings.With(tune);
            var player = name == Players.Production ? null
                : isStrategist ? new Strategist(settings, battles is "tactical" or "focus-v2", forecast, name == "strategist-v4")
                : Players.All.TryGetValue(name, out var make) ? make() : throw new ArgumentException($"There is no player '{name}'.");
            var setup = new Setup(
                options.Get("scenario") ?? "classical-mediterranean", options.Get("seat") ?? "seleucid", ulong.Parse(options.Get("seed") ?? "270"),
                battles, player is null ? Runner.AiController : Runner.SeatController, int.Parse(options.Get("rounds") ?? "480"),
                options.ComputerBattles(battles == Runner.ComputerGenerals ? "map" : "formula"), options.RepeatTurn,
                options.LegacyPeace ? "legacy" : "auto", options.PlayerReports ? "player" : "full");
            Check(setup);
            var engine = Identity.Engine();
            var info = player?.Info ?? new PlayerInfo(Players.Production, engine.SourceHash[..12], "the engine's AI, as for every other seat");
            if (battles == "focus-v2" && !forecast)
                info = info with { Version = "2-focus-v2" };
            if (options.PlayerReports) info = info with { Version = info.Version + "-player" };
            using var trace = options.Get("trace") is { } path ? new StreamWriter(path) { AutoFlush = true, NewLine = "\n" } : null;
            if (player is Strategist strategist)
            {
                strategist.Trace = trace;
            }

            var data = player is null ? null : Directory.CreateTempSubdirectory("ic2-experiment-").FullName;
            try
            {
                return Record(options.Need("out"), info, setup, engine, onRound => player is null
                    ? Runner.Production(setup, onRound)
                    : Runner.Play(setup, player, data!, onRound, options.PlayerReports), data);
            }
            finally
            {
                if (data is not null)
                {
                    Directory.Delete(data, recursive: true);
                }
            }
        }

        private static int Adopt(Options options)
        {
            var source = options.Place(0);
            var campaign = JsonNode.Parse(File.ReadAllText(Path.Combine(source, "campaign.json")))!;
            var seats = campaign["seats"]!.AsObject().Where(seat => seat.Value!.GetValue<string>() != "computer").Select(seat => seat.Key).ToArray();
            if (seats.Length != 1)
            {
                throw new ArgumentException("Only a campaign with one external seat can be adopted.");
            }

            var journal = Journal(Path.Combine(source, "journal.jsonl"));
            var battles = campaign["battles"]!.GetValue<string>();
            var setup = new Setup(
                campaign["resolvedScenarioId"]!.GetValue<string>(), seats[0], campaign["seed"]!.GetValue<ulong>(),
                battles == "computerGenerals" ? Runner.ComputerGenerals : battles,
                Runner.SeatController, 480, campaign["computerBattles"]?.GetValue<string>(),
                campaign["repeatInterruptedTurn"]?.GetValue<bool>(), campaign["legacyMapPeace"]?.GetValue<bool>() == true ? "legacy" : "auto");
            Check(setup);
            return Record(
                options.Need("out"), new PlayerInfo(options.Need("player"), options.Need("version"), options.Get("settings") ?? ""), setup, Identity.Engine(),
                onRound => Runner.Replay(setup, journal, null, onRound), null, Path.Combine(source, "journal.jsonl"));
        }

        /// <summary>Writes the manifest first and the rounds as they finish, so a run that fails or is stopped leaves what it had.</summary>
        private static int Record(
            string folder, PlayerInfo player, Setup setup, EngineInfo engine, Func<Action<RoundRow>, Result> play, string? hostData, string? journal = null)
        {
            if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            {
                throw new ArgumentException($"{folder} is not empty. A record is never overwritten.");
            }

            Directory.CreateDirectory(folder);
            var game = Runner.Resolve(setup.ScenarioId);
            var manifest = new Manifest(
                Manifest.Current, Path.GetFileName(Path.GetFullPath(folder)), "running", DateTimeOffset.UtcNow, player, setup,
                "the engine's production AI at engine.sourceHash", setup.Controller == Runner.AiController ? AiNote : SeatNote, engine,
                Identity.Inputs(setup.ScenarioId, game.World.Id, game.Ruleset.Id), null, null, null);
            var page = Path.Combine(folder, "manifest.json");
            File.WriteAllText(page, Json.Indented(manifest));

            var clock = Stopwatch.StartNew();
            var (last, slowest, rounds) = (0.0, 0.0, -1);
            Result? result = null;
            Exception? failure = null;
            RoundRow? latest = null;
            using (var rows = new StreamWriter(Path.Combine(folder, "rounds.jsonl")) { AutoFlush = true, NewLine = "\n" })
            {
                try
                {
                    result = play(row =>
                    {
                        rows.WriteLine(Json.Compact(row));
                        latest = row;
                        var now = clock.Elapsed.TotalMilliseconds;
                        slowest = rounds++ < 0 ? 0 : Math.Max(slowest, now - last);
                        last = now;
                        if (row.Round > 0 && row.Round % 24 == 0)
                        {
                            Console.WriteLine($"round {row.Round}: {row.Cities} cities (+{row.Gained} -{row.Lost}), {row.SurvivingOpponents} opponents, {now / 1000:F0} s");
                        }
                    });
                }
                catch (Exception error) when (error is not DivergedException and not OutOfMemoryException)
                {
                    failure = error;
                }
            }

            var seconds = clock.Elapsed.TotalSeconds;
            if (hostData is not null)
            {
                journal = Directory.GetFiles(hostData, "journal.jsonl", SearchOption.AllDirectories).SingleOrDefault();
            }

            if (journal is not null)
            {
                File.Copy(journal, Path.Combine(folder, "journal.jsonl"));
            }

            manifest = manifest with
            {
                Status = failure is null ? "finished" : $"failed after round {latest?.Round}: {failure.GetType().Name}: {failure.Message}",
                Result = result,
                Timing = new Timing(Math.Round(seconds, 1), Math.Round(1000 * seconds / Math.Max(1, rounds), 1), Math.Round(slowest, 1)),
                Files = new SortedDictionary<string, string>(
                    Directory.GetFiles(folder, "*.jsonl").ToDictionary(path => Path.GetFileName(path)!, Identity.Sha), StringComparer.Ordinal),
            };
            File.WriteAllText(page, Json.Indented(manifest));
            if (failure is not null)
            {
                Console.Error.WriteLine(manifest.Status);
                return 3;
            }

            Console.WriteLine(Table([manifest]));
            return 0;
        }

        private static int Verify(Options options)
        {
            var folder = options.Place(0);
            var manifest = Load(folder);
            if (manifest.Result is not { } result || manifest.Files is null)
            {
                throw new DivergedException($"the record itself: it is not finished ({manifest.Status})");
            }

            foreach (var (name, sha) in manifest.Files)
            {
                if (!File.Exists(Path.Combine(folder, name)) || Identity.Sha(Path.Combine(folder, name)) != sha)
                {
                    throw new DivergedException($"the record itself: {name} is not the file the manifest names");
                }
            }

            var game = Runner.Resolve(manifest.Setup.ScenarioId);
            foreach (var (name, sha) in Identity.Inputs(manifest.Setup.ScenarioId, game.World.Id, game.Ruleset.Id))
            {
                if (manifest.Inputs.GetValueOrDefault(name) != sha)
                {
                    throw new DivergedException($"the input data: {name} is not the one the run used (commit {manifest.Engine.Commit})");
                }
            }

            if (Identity.Engine().SourceHash != manifest.Engine.SourceHash)
            {
                Console.WriteLine($"note: the engine's sources differ from the run's (commit {manifest.Engine.Commit}); the state hashes decide.");
            }

            var recorded = File.ReadAllLines(Path.Combine(folder, "rounds.jsonl"));
            var at = 0;
            void Round(RoundRow row)
            {
                var now = Json.Compact(row);
                if (at >= recorded.Length || recorded[at] != now)
                {
                    throw new DivergedException($"round {row.Round}: recorded {(at < recorded.Length ? recorded[at] : "nothing")}, now {now}");
                }

                at++;
            }

            var alter = options.Get("alter") is { } seq ? int.Parse(seq) : (int?)null;
            var visualOut = options.Get("visual-out");
            if (visualOut is not null && (manifest.Setup.Controller != Runner.SeatController || alter is not null))
            {
                throw new ArgumentException("Visual export requires an unaltered external-seat record.");
            }

            if (alter is not null && manifest.Setup.Controller == Runner.AiController)
            {
                throw new ArgumentException("A production run has no orders of its own to alter.");
            }

            var capture = visualOut is null ? null : new ReplayCapture();
            Action<GameState, int, JournalEntry>? onFrame = capture is null ? null : capture.Frame;
            // A successful historical replay can still contain zero-move embarkations (#2251).
            GameState? previous = null;
            var boardings = new List<int>();
            onFrame += (state, _, entry) =>
            {
                if (entry.Accepted == true && entry.Verb == "embark-army")
                {
                    var id = entry.Line!.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1];
                    var army = previous?.ArmyById(id) ?? throw new DivergedException($"Missing boarding army {id} at {entry.Seq}.");
                    if (army.Moves <= 0) boardings.Add(entry.Seq);
                }
                previous = state;
            };
            var clock = Stopwatch.StartNew();
            var again = manifest.Setup.Controller == Runner.AiController
                ? Runner.Production(manifest.Setup, Round)
                : Runner.Replay(manifest.Setup, Journal(Path.Combine(folder, "journal.jsonl")), alter, Round, onFrame);
            if (at != recorded.Length)
            {
                throw new DivergedException($"the end: {recorded.Length} rounds are recorded, the replay has {at}");
            }

            // The replay stops where the orders stop, so only it cannot say that a cap ended the run.
            if (Json.Compact(again with { Termination = result.Termination }) != Json.Compact(result))
            {
                throw new DivergedException($"the result: recorded {Json.Compact(result)}, now {Json.Compact(again)}");
            }

            if (visualOut is not null)
            {
                capture!.Write(visualOut, manifest, game.World, result);
            }

            if (boardings.Count > 0)
                Console.WriteLine($"Zero-move embarkation sequences: {Json.Compact(boardings)}");
            Console.WriteLine($"verified {manifest.RunId}: {result.Rounds} rounds, {result.NationTurns} nation turns, outcome {result.Outcome}, "
                + $"final {result.FinalStateHash} ({clock.Elapsed.TotalSeconds:F0} s)");
            return 0;
        }

        private static int Compare(Options options)
        {
            var runs = options.Places.Select(Load).ToArray();
            if (runs.Length == 0)
            {
                throw new ArgumentException("Name the runs to compare.");
            }

            foreach (var group in runs.GroupBy(r => r.Setup.Battles))
            {
                Console.WriteLine($"## {group.Key}\n");
                Console.WriteLine(Table(group.ToArray()));
            }
            var differences = new (string Name, Func<Manifest, string> Of)[]
            {
                ("computer battles", run => run.Setup.ComputerBattles ?? "default"),
                ("repeat turn", run => run.Setup.RepeatTurn?.ToString() ?? "default"), ("map peace", run => run.Setup.MapPeace),
                ("information", run => run.Setup.Information), ("battles", run => run.Setup.Battles), ("scenario", run => run.Setup.ScenarioId), ("seat", run => run.Setup.Seat), ("input data", run => string.Join(",", run.Inputs.Values)),
                ("engine and opponents", run => run.Engine.SourceHash), ("round cap", run => run.Setup.RoundCap.ToString()),
                ("controller of the seat (other rules: see controllerNote)", run => run.Setup.Controller), ("seeds", run => run.Setup.Seed.ToString()),
            }.Where(difference => runs.Select(difference.Of).Distinct().Count() > 1).Select(difference => difference.Name).ToArray();
            Console.WriteLine(differences.Length == 0 ? "\nSame setup in every run." : "\nNot the same in every run: " + string.Join("; ", differences) + ".");
            if (options.Get("json") is { } path)
            {
                File.WriteAllText(path, Json.Indented(new { differences, runs = runs.Select(run => new { run.RunId, run.Status, run.Player, run.Setup, run.Result, run.Timing }) }));
            }

            return 0;
        }

        private static string Table(IReadOnlyList<Manifest> runs)
        {
            var lines = new List<string>
            {
                "| Run | Player | Seed | Outcome | Rounds | Nation turns | Cities start/peak/end | Gained | Lost | Opponents left | Refused | ms a round |",
                "| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |",
            };
            foreach (var run in runs)
            {
                lines.Add(run.Result is not { } r
                    ? $"| {run.RunId} | {run.Player.Name} {run.Player.Version} | {run.Setup.Seed} | {run.Status} | | | | | | | | |"
                    : $"| {run.RunId} | {run.Player.Name} {run.Player.Version} | {run.Setup.Seed} | {r.Outcome}{(r.SeatLostInRound is { } lost ? $" (round {lost})" : "")} | {r.Rounds} | {r.NationTurns} "
                        + $"| {r.CitiesAtStart}/{r.Peak.Cities}/{r.CitiesAtEnd} of {r.TotalCities} | {r.CitiesGained} | {r.CitiesLost} | {r.SurvivingOpponents} "
                        + $"| {r.OrdersRefused} of {r.OrdersAccepted + r.OrdersRefused} | {run.Timing!.MillisecondsPerRound} |");
            }

            return string.Join("\n", lines);
        }

        private static void Check(Setup setup)
        {
            var game = Runner.Resolve(setup.ScenarioId);
            if (game.Scenario.SeatFor(setup.Seat) is null)
            {
                throw new ArgumentException($"{setup.ScenarioId} has no seat '{setup.Seat}'.");
            }

            if (setup.RoundCap < 1)
            {
                throw new ArgumentException("--rounds must be at least 1.");
            }

            if (setup.ComputerBattles is not (null or "formula" or "map") || setup.MapPeace is not ("auto" or "legacy")
                || setup.MapPeace == "legacy" && setup.ComputerBattles != "map")
                throw new ArgumentException("Expected formula or map. Only map supports legacy peace.");
            if (setup.Controller == Runner.AiController && (setup.ComputerBattles == "map" || setup.RepeatTurn.HasValue))
                throw new ArgumentException("Select an external seat or observe-strategist for tactical computer battles and repeat turns.");
            if (setup.Battles is not ("instant" or Runner.ComputerGenerals or "tactical" or "focus-v2" or Runner.HumanSeatGeneral))
                throw new ArgumentException("--battles requires instant, computer-generals, tactical, focus-v2, or human-seat-general.");
            if (setup.Controller == Runner.AiController && setup.Battles != "instant")
                throw new ArgumentException("Tactical experiments require a programmed strategic seat.");
        }

        private static Manifest Load(string folder)
        {
            var manifest = Json.Read<Manifest>(File.ReadAllText(Path.Combine(folder, "manifest.json")));
            return manifest.FormatVersion == Manifest.Current ? manifest
                : throw new ArgumentException($"{folder} has format {manifest.FormatVersion}; this tool reads {Manifest.Current}.");
        }

        private static JournalEntry[] Journal(string path) =>
            File.ReadLines(path).Where(line => line.Length > 0).Select(line => HostJson.DeserializeStorage<JournalEntry>(line)!).ToArray();
    }

    internal sealed class Options
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

        public string ComputerBattles(string fallback) => (Get("computer-battles") ?? fallback) switch
        {
            "map" => "map",
            "formula" => "formula",
            _ => throw new ArgumentException("--computer-battles must be formula or map."),
        };
        public bool? RepeatTurn => Get("repeat-turn") switch
        {
            "on" => true, "off" => false, null => null,
            _ => throw new ArgumentException("--repeat-turn must be on or off."),
        };
        public bool LegacyPeace => Get("map-peace") switch
        {
            "legacy" => true, "auto" or null => false,
            _ => throw new ArgumentException("--map-peace must be auto or legacy."),
        };

        public bool PlayerReports => Get("information") switch
        {
            null or "full" => false,
            "player" => true,
            _ => throw new ArgumentException("--information must be full or player."),
        };

        public Options(string[] args, params string[] names)
        {
            for (var index = 0; index < args.Length; index++)
            {
                if (!args[index].StartsWith("--", StringComparison.Ordinal))
                {
                    Places.Add(args[index]);
                }
                else if (names.Contains(args[index][2..], StringComparer.Ordinal) && index + 1 < args.Length)
                {
                    _values[args[index][2..]] = args[++index];
                }
                else
                {
                    throw new ArgumentException($"'{args[index]}' is not an option here, or it has no value.");
                }
            }
        }

        public List<string> Places { get; } = [];

        public string? Get(string name) => _values.GetValueOrDefault(name);

        public string Need(string name) => Get(name) ?? throw new ArgumentException($"--{name} is required.");

        public string Place(int index) => index < Places.Count ? Places[index] : throw new ArgumentException("A directory is required.");
    }
}
