using System.Text.Json.Nodes;
using IC2.Engine.Serialization;
using static IC2.Host.Tests.HostTestbed;

namespace IC2.Host.Tests;

internal sealed class HostSandbox : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ic2-host-").FullName;

    public HostSandbox(bool surePeaceOffers = false)
    {
        var gameData = Path.Combine(_root, "data");
        HostData = Path.Combine(_root, "host");
        foreach (var (file, name) in new[]
        {
            ("worlds", "toy-3city.json"),
            ("worlds", "example-tiny-duel.json"),
            ("rulesets", "toy-ruleset.json"),
            ("scenarios", "toy-3city.json"),
            ("scenarios", "example-tiny-duel.json"),
        })
        {
            Directory.CreateDirectory(Path.Combine(gameData, file));
            File.Copy(Path.Combine(DataRoot, file, name), Path.Combine(gameData, file, name));
        }

        if (surePeaceOffers)
        {
            var rulesetPath = Path.Combine(gameData, "rulesets", "toy-ruleset.json");
            var ruleset = JsonNode.Parse(File.ReadAllText(rulesetPath))!;
            ruleset["combat"]!["autoPeaceChanceNumerator"] = ruleset["combat"]!["autoPeaceChanceDenominator"]!.GetValue<int>();
            ruleset["combat"]!["autoPeaceLoserUnityThreshold"] = -1;
            ruleset["combat"]!["autoPeaceLoserCityThreshold"] = 0;
            File.WriteAllText(rulesetPath, ruleset.ToJsonString());
            var worldPath = Path.Combine(gameData, "worlds", "toy-3city.json");
            var world = JsonNode.Parse(File.ReadAllText(worldPath))!;
            world["startingArmies"]!.AsArray().Add(JsonNode.Parse(
                "{\"id\":\"north-reserve\",\"nation\":\"north\",\"x\":2,\"y\":1,\"morale\":100,\"money\":0,\"supplyTons\":100,\"moves\":5,"
                + "\"units\":[{\"mercenaryLabel\":0,\"unitTypeId\":\"heavy_infantry\",\"troops\":15000,\"quality\":5,\"name\":\"Reserve\"}]}"));
            File.WriteAllText(worldPath, world.ToJsonString());
        }

        Repository = GameDataRepository.Load(gameData);
    }

    public string HostData { get; }

    public GameDataRepository Repository { get; }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
