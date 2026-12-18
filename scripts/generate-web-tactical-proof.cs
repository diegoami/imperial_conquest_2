#:project ../src/IC2.Engine/IC2.Engine.csproj
#:property PublishAot=false

using System.Globalization;
using System.Text;
using IC2.Engine.Battle.Tactical;
using IC2.Engine.Model;
using IC2.Engine.Persistence;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

var repositoryRoot = Directory.GetCurrentDirectory();
var data = GameDataRepository.Load(Path.Combine(repositoryRoot, "data"));
var opening = data.Resolve("toy-3city");
var root = Path.Combine(repositoryRoot, "rendered", "web-tactical-proof");
var combatOrders = File.ReadAllLines(Path.Combine(repositoryRoot, "tests", "fixtures", "cli", "tactical-battle.txt"));
var firstRun = Path.Combine(root, "first");
var secondRun = Path.Combine(root, "second");
Generate(firstRun);
Generate(secondRun);

foreach (var name in new[] { "combat", "ai-interruption", "faithful", "improved" })
{
    var reference = Path.Combine(firstRun, name);
    var repeated = Path.Combine(secondRun, name);
    foreach (var file in Directory.EnumerateFiles(reference))
    {
        var repeat = Path.Combine(repeated, Path.GetFileName(file));
        Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(repeat)),
            $"Fixture output changed on repeat: {name}/{Path.GetFileName(file)}.");
    }
}
Console.WriteLine($"Four deterministic tactical references written to {firstRun}.");

void Generate(string destination)
{
    Run(destination, "combat", Commands(opening.World, opening.Ruleset, seed: null), play =>
    {
        play.Save("opening.json");
        foreach (var order in combatOrders)
        {
            if (order is "news" or "status mine" or "quit")
                break;
            var output = play.Submit(order);
            if (order.StartsWith("battle place ", StringComparison.Ordinal))
            {
                var placed = output.OpenBattleView;
                var restored = play.Submit("battle undo");
                Check(restored.TacticalRewound, "Undo did not reconcile placement.");
                Check(play.Submit(order).OpenBattleView == placed, "Replayed placement changed the board.");
            }
        }
        Check(play.Frames.Contains(TacticalFrameKind.Shot), "Combat did not produce a shot.");
        Check(play.Frames.Contains(TacticalFrameKind.Melee), "Combat did not produce melee.");
        Check(play.Session.BattleResultAwaitingAcknowledgement, "Combat did not reach a provisional result.");
        play.Submit("battle accept");
        play.Save("finished.json");
    });

    // Same adjacent strong/weak setup as the engine's AI-phase regression, on authored toy terrain.
    var north = opening.World.StartingArmies.Single(army => army.Nation == "north");
    var south = opening.World.StartingArmies.Single(army => army.Nation == "south");
    var threatened = opening.World with
    {
        StartingArmies = ValueList.Of(
            north with { Units = ValueList.Of(north.Units[0] with { Troops = 400, Quality = 6 }) },
            south with { X = 4, Y = 2, Units = ValueList.Of(south.Units[0] with { Troops = 6000, Quality = 6 }) })
    };
    Run(destination, "ai-interruption", Commands(threatened, opening.Ruleset, seed: 1), play =>
    {
        play.Submit("declare-war south");
        play.Save("opening.json");
        var opened = play.Submit("end").OpenBattleView;
        Check(opened?.DefenderNationId == "north" && play.Session.State.ActiveNationId == "south",
            "The AI did not suspend its lap to attack the human army.");
        play.CheckRefusal("opening.json", "Finish the battle first: the turn is in progress.");
        Check(play.Submit("battle surrender yes").EndedBattleReport is not null, "Surrender did not produce a result.");
        if (play.Session.BattleResultAwaitingAcknowledgement)
            play.Submit("battle accept");
        Check(play.Session.OpenTacticalBattle is null && play.Session.State.ActiveNationId == "north",
            "The resumed AI lap did not return to the human.");
        play.Save("finished.json");
    });

    SavePolicy(destination, "faithful", data.RulesetById("classical-faithful")!, exact: false);
    SavePolicy(destination, "improved", data.RulesetById("improved")!, exact: true);
}

void SavePolicy(string destination, string name, Ruleset rules, bool exact)
{
    Run(destination, name, Commands(opening.World, rules, seed: null), play =>
    {
        play.Save("opening.json");
        play.Submit(combatOrders[0]);
        var opened = play.Submit(combatOrders[1]).OpenBattleView;
        Check(opened is { Placed: false }, $"No placement view under {name}.");
        var checkpoint = play.Save("checkpoint.json");
        var placed = play.Submit(combatOrders[2]).OpenBattleView;
        Check(placed is not null && placed != opened, $"Placement did not change the board under {name}.");
        if (exact)
            play.CheckRefusal("checkpoint.json", "Save at the start of a half-round, before giving any battle order.");
        else
            checkpoint = play.Save("checkpoint.json");

        var saved = SaveManager.LoadFile("checkpoint.json", play.Session.World, rules);
        var reopened = Commands(play.Session.World, rules, seed: null, saved);
        Check(reopened.OpenTacticalBattle is not null && reopened.InitialTacticalTimeline.Count > 0,
            $"Reload did not restore a board under {name}.");
        var resume = new ReferenceRun(reopened, play.Transcript);
        var restored = resume.Save("restored.json");
        Check(exact ? restored == checkpoint : reopened.OpenTacticalBattle!.Counter == placed!.Counter + 1,
            $"Reload did not apply the expected {name} policy.");
    });
}

GameSession Commands(World world, Ruleset rules, ulong? seed, SaveGame? saved = null)
{
    var scenario = opening.Scenario with { RulesetId = rules.Id };
    var session = saved is null
        ? new GameSession(world, rules, scenario, seed)
            { HumanBattles = HumanBattleMode.Tactical }
        : new GameSession(world, rules, scenario, saved)
            { HumanBattles = HumanBattleMode.Tactical };
    session.TacticalUndoEnabled = true;
    return session;
}

void Run(string destination, string name, GameSession session, Action<ReferenceRun> run)
{
    var directory = Directory.CreateDirectory(Path.Combine(destination, name));
    Directory.SetCurrentDirectory(directory.FullName);
    try
    {
        var play = new ReferenceRun(session, new StringBuilder());
        run(play);
        File.WriteAllText("transcript.txt", play.Transcript.ToString());
    }
    finally
    {
        Directory.SetCurrentDirectory(repositoryRoot);
    }
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

sealed class ReferenceRun(GameSession session, StringBuilder transcript)
{
    public GameSession Session => session;
    public StringBuilder Transcript => transcript;
    public HashSet<TacticalFrameKind> Frames { get; } = [];

    public SessionOutput Submit(string command)
    {
        var output = session.Submit(command);
        foreach (var line in output.Lines)
            transcript.Append(line).Append('\n');
        Frames.UnionWith(output.TacticalTimeline.Select(frame => frame.Kind));
        return output;
    }

    public string Save(string path)
    {
        var output = Submit($"save {path}");
        if (!output.Lines.Contains($"Saved to '{path}'."))
            throw new InvalidOperationException(string.Join('\n', output.Lines));
        return File.ReadAllText(path);
    }

    public void CheckRefusal(string path, string reason)
    {
        var saved = File.ReadAllText(path);
        var output = Submit($"save {path}");
        if (!output.Lines.Contains(reason) || File.ReadAllText(path) != saved)
            throw new InvalidOperationException(string.Join('\n', output.Lines));
    }
}
