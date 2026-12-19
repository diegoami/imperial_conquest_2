using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IC2.Engine.Model;
using IC2.Engine.Serialization;
using IC2.Host.Campaigns;
using IC2.Host.Observation;
using IC2.Host.Orders;
using IC2.Host.Rules;
using IC2.Slice.UI;
using static IC2.Host.Tests.HostTestbed;
using Xunit;

namespace IC2.Host.Tests.Observation;

public sealed class RulesViewTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData("toy-3city", "north")]
    [InlineData("classical-mediterranean", "rome")]
    public async Task Every_how_to_play_section_is_served_verbatim(string scenario, string seat)
    {
        var (host, token) = await HostAsync(scenario, seat);
        var loaded = Loaded(scenario);

        var help = host.Rules(token, "how-to-play");
        Assert.Equal("how-to-play", help.Topic);
        Assert.Null(help.Orders);
        Assert.Null(help.Facts);
        Assert.Equal(HostJson.Serialize(HowToPlay.Sections(loaded.Ruleset)), HostJson.Serialize(help.Sections));

        var all = host.Rules(token, null);
        Assert.Equal("all", all.Topic);
        Assert.Equal(HostJson.Serialize(help.Sections), HostJson.Serialize(all.Sections));
        Assert.NotNull(all.Orders);
        Assert.NotNull(all.Facts);

        var one = host.Rules(token, "diplomacy");
        Assert.Equal("Diplomacy", Assert.Single(one.Sections!).Title);
        Assert.Null(one.Orders);
        Assert.Throws<ArgumentException>(() => host.Rules(token, "nonsense"));
    }

    [Theory]
    [InlineData("toy-3city", "north")]
    [InlineData("classical-mediterranean", "rome")]
    public async Task Each_fact_equals_the_loaded_ruleset_value(string scenario, string seat)
    {
        var (host, token) = await HostAsync(scenario, seat);
        var loaded = Loaded(scenario);
        var facts = host.Rules(token, "facts").Facts!;

        Assert.Equal(
            new[] { "campaign", "victory", "calendar", "economy", "recruitment", "armyManagement", "naval", "terrain", "cityOrders", "unitTypes" },
            facts.Select(pair => pair.Key));

        foreach (var (group, node) in facts.Where(pair => pair.Key != "campaign"))
        {
            Compare(node!, typeof(Ruleset).GetProperty(char.ToUpperInvariant(group[0]) + group[1..])!.GetValue(loaded.Ruleset)!, group);
        }

        var campaign = (JsonObject)facts["campaign"]!;
        Assert.Equal(Lower(loaded.Scenario.Victory.Type), campaign["condition"]!.GetValue<string>());
        Assert.Equal(loaded.Scenario.Victory.Goal, campaign["goal"]?.GetValue<string>());
        Assert.Equal(loaded.Scenario.TurnLimit ?? loaded.Ruleset.Victory.DefaultTurnLimit, campaign["turnLimit"]?.GetValue<int?>());
        Assert.InRange(HostJson.Serialize(host.Rules(token, "all")).Length, 1, 32768);
    }

    [Fact]
    public void The_primer_names_each_documented_tool_and_no_other_and_quotes_no_number()
    {
        var names = Regex.Matches(Primer.Text, @"`([a-z_]+)`").Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var codes = typeof(OrderCodes).GetFields().Select(field => (string)field.GetValue(null)!).Append("request_id").ToArray();

        Assert.Equal(DocumentedTools().OrderBy(name => name, StringComparer.Ordinal), names.Except(codes).OrderBy(name => name, StringComparer.Ordinal));
        Assert.DoesNotMatch(@"[%°]|\d", Primer.Text);
        Assert.DoesNotMatch(@"(?i)\b(talents?|percent|minutes?|seconds?|weeks?|hours?|days?|seasons?)\b", Primer.Text);
    }

    [Fact]
    public async Task The_order_reference_is_the_gateway_s()
    {
        var (host, token) = await HostAsync("toy-3city", "north");

        var reference = host.Rules(token, "orders");
        Assert.Equal("orders", reference.Topic);
        Assert.Null(reference.Sections);
        Assert.Null(reference.Facts);
        Assert.Equal(OrderGateway.Verbs, reference.Orders!.Select(order => order.Verb));
        Assert.All(reference.Orders!, order => Assert.Equal(OrderGateway.Shapes[order.Verb], order.Arguments));
    }

    [Fact]
    public void Every_shape_builds_a_line_and_the_gateway_refuses_what_the_shape_forbids()
    {
        Assert.Equal(OrderGateway.Verbs, OrderGateway.Shapes.Keys.OrderBy(verb => verb, StringComparer.Ordinal));

        foreach (var (verb, shapes) in OrderGateway.Shapes)
        {
            var least = shapes.Where(shape => shape.Required || FirstOfGroup(shapes, shape)).ToList();
            var most = shapes.Where(shape => shape.OneOf is null || FirstOfGroup(shapes, shape)).ToList();

            Assert.True(OrderGateway.TryBuild(verb, Arguments(least), out var line) is null, verb);
            Assert.StartsWith(verb, line, StringComparison.Ordinal);
            Assert.True(OrderGateway.TryBuild(verb, Arguments(most), out _) is null, verb);

            foreach (var shape in shapes.Where(shape => shape.Required))
            {
                Refused(verb, Arguments(least.Where(candidate => candidate != shape)));
            }

            foreach (var group in shapes.Select(shape => shape.OneOf).OfType<string>().Distinct())
            {
                var members = shapes.Where(shape => shape.OneOf == group).ToList();
                Refused(verb, Arguments(least.Where(shape => shape.OneOf != group)));
                Refused(verb, Arguments(shapes.Where(shape => shape.OneOf is null).Concat(members.Take(2))));
            }

            foreach (var member in shapes.Where(shape => shape.Paired is not null).GroupBy(shape => shape.Paired!).SelectMany(group => group.Skip(1)))
            {
                Refused(verb, Arguments(shapes.Where(shape => shape != member)));
            }

            var extra = Arguments(least);
            extra["extra"] = 1;
            Refused(verb, extra);

            foreach (var number in shapes.Where(shape => shape.Kind is "number" or "text"))
            {
                var below = Arguments(least);
                below[number.Name] = number.Kind == "number" ? number.Minimum!.Value - 1 : new string('a', number.Maximum!.Value + 1);
                Refused(verb, below);

                var above = Arguments(least);
                above[number.Name] = number.Kind == "number" ? number.Maximum!.Value + 1 : string.Empty;
                Refused(verb, above);
            }

            foreach (var list in shapes.Where(shape => shape.Kind is "indexes" or "unit_steps"))
            {
                var shortList = Arguments(least);
                shortList[list.Name] = Items(Math.Max(0, list.Minimum!.Value - 1));
                Refused(verb, shortList);
            }
        }
    }

    private static bool FirstOfGroup(IReadOnlyList<OrderShape> shapes, OrderShape shape) =>
        shape.OneOf is not null && shapes.First(candidate => candidate.OneOf == shape.OneOf) == shape;

    private static void Compare(JsonNode? node, object? value, string path)
    {
        switch (node)
        {
            case JsonObject group:
                foreach (var (name, child) in group)
                {
                    var property = value!.GetType().GetProperty(char.ToUpperInvariant(name[0]) + name[1..])
                        ?? throw new InvalidOperationException($"{path}.{name} is not a property of {value.GetType().Name}.");
                    Compare(child, property.GetValue(value), path + "." + name);
                }

                break;
            case JsonArray array:
                var items = ((System.Collections.IEnumerable)value!).Cast<object?>().ToArray();
                Assert.Equal(items.Length, array.Count);
                for (var index = 0; index < items.Length; index++)
                {
                    Compare(array[index], items[index], path + "[" + index + "]");
                }

                break;
            default:
                Assert.True(JsonNode.DeepEquals(Expected(value), node), path);
                break;
        }
    }

    private static JsonNode? Expected(object? value) => value switch
    {
        null => null,
        Enum enumeration => JsonValue.Create(Lower(enumeration)),
        int number => JsonValue.Create(number),
        bool flag => JsonValue.Create(flag),
        string text => JsonValue.Create(text),
        _ => throw new InvalidOperationException(value.GetType().Name),
    };

    private static string Lower(Enum value)
    {
        var name = value.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private static JsonObject Arguments(IEnumerable<OrderShape> shapes)
    {
        var arguments = new JsonObject();
        foreach (var shape in shapes)
        {
            arguments[shape.Name] = shape.Kind switch
            {
                "id" => JsonValue.Create("a1"),
                "number" => JsonValue.Create(Math.Max(shape.Minimum ?? 0, 1)),
                "indexes" => Items(shape.Minimum ?? 1),
                "unit_steps" => new JsonArray((JsonNode?)JsonValue.Create("a1:a")),
                "text" => JsonValue.Create("Legio"),
                _ => throw new InvalidOperationException(shape.Kind),
            };
        }

        return arguments;
    }

    private static JsonArray Items(int count) => new(Enumerable.Range(0, count).Select(index => (JsonNode?)JsonValue.Create(index)).ToArray());

    private static void Refused(string verb, JsonObject arguments)
    {
        var refusal = OrderGateway.TryBuild(verb, arguments, out var line);
        Assert.True(refusal is not null, verb);
        Assert.Equal(OrderCodes.InvalidArguments, refusal!.Code);
        Assert.Empty(line);
    }

    private static string[] DocumentedTools()
    {
        var lines = File.ReadAllLines(Path.Combine(RepositoryRoot, "docs", "design", "mcp-llm-players.md"));
        var tools = Regex.Matches(lines.Single(line => line.StartsWith("- **Tools** (", StringComparison.Ordinal)), "`([a-z_]+)`")
            .Select(match => match.Groups[1].Value);
        var table = Array.FindIndex(lines, line => line.StartsWith("| Request | Engine verbs |", StringComparison.Ordinal));
        var requests = lines.Skip(table + 2)
            .TakeWhile(line => line.StartsWith('|'))
            .Select(line => Regex.Match(line, @"^\| `([a-z_]+)` \|").Groups[1].Value);
        return tools.Concat(requests).ToArray();
    }

    private static async Task<(GameHost Host, string Token)> HostAsync(string scenario, string seat)
    {
        var host = new GameHost(Repository);
        await host.CreateCampaignAsync(
            new CampaignOptions(scenario, null, new Dictionary<string, SeatKind>(StringComparer.Ordinal) { [seat] = SeatKind.Llm }),
            new Dictionary<string, string>(StringComparer.Ordinal) { [seat] = NorthToken },
            None);
        return (host, NorthToken);
    }

    private static ResolvedScenario Loaded(string scenario) => Repository.Resolve(scenario);
}
