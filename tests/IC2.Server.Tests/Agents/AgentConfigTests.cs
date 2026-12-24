using System.Reflection;
using System.Text.Json.Nodes;
using IC2.Engine.Presentation;
using IC2.Server.Agents;
using Xunit;

namespace IC2.Server.Tests.Agents;

public sealed class AgentConfigTests
{
    private const string Complete = "run --url http://127.0.0.1:5173/mcp/ --campaign C1 --seat north-realm --provider openai --model test-model";

    [Fact]
    public void The_command_line_is_checked_before_anything_runs()
    {
        var parsed = AgentCommand.Parse(Complete.Split(' '));

        Assert.Equal(
            ("http://127.0.0.1:5173/mcp", "C1", "north-realm", "openai", "test-model", 60, 1_000_000, 3600),
            (parsed.Url, parsed.Campaign, parsed.Seat, parsed.Provider, parsed.Model, parsed.ToolCalls, parsed.Tokens, parsed.WaitSeconds));
        Assert.Equal(AgentConfig.DefaultLocation, parsed.ConfigPath);
        Assert.Equal(AgentCommand.DefaultDataDirectory, parsed.DataDirectory);

        var tuned = AgentCommand.Parse((Complete + " --tool-calls 5 --tokens 20000 --wait 30 --config agents.json --data-dir transcripts").Split(' '));
        Assert.Equal((5, 20000, 30), (tuned.ToolCalls, tuned.Tokens, tuned.WaitSeconds));
        Assert.Equal("agents.json", tuned.ConfigPath);
        Assert.Equal("transcripts", tuned.DataDirectory);

        foreach (var args in new[]
        {
            string.Empty,
            "run",
            "run --campaign C1 --seat n --provider openai --model m",
            "run --url ftp://host/mcp --campaign C1 --seat n --provider openai --model m",
            "run --url http://host/mcp --seat n --provider openai --model m",
            "run --url http://host/mcp --campaign ../C1 --provider openai --model m",
            "run --url http://host/mcp --campaign C1 --provider openai --model m",
            "run --url http://host/mcp --campaign C1 --seat n --model m",
            "run --url http://host/mcp --campaign C1 --seat n --provider other --model m",
            "run --url http://host/mcp --campaign C1 --seat n --provider openai",
            Complete + " --tool-calls 0",
            Complete + " --tokens 999",
            Complete + " --wait 0",
            Complete + " --wait x",
            Complete + " --url",
            Complete + " --nonsense",
        })
        {
            Assert.Throws<ArgumentException>(() => AgentCommand.Parse(args.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        }
    }

    [Fact]
    public void The_config_names_variables_and_no_message_repeats_a_value()
    {
        var config = AgentConfig.Parse(
            """
            {
              "providers": {
                "openai": { "baseUrl": "https://example.invalid/v1/", "apiKeyEnv": "A_KEY" },
                "anthropic-compatible": { "baseUrl": "http://127.0.0.1:8080", "apiKeyEnv": "B_KEY" }
              },
              "seats": { "C1": { "rome": { "tokenEnv": "ROME_TOKEN" } } }
            }
            """,
            "agents.json");

        Assert.Equal("https://example.invalid/v1", config.Providers["openai"].BaseUrl);
        Assert.Equal(("A_KEY", "B_KEY"), (config.Providers["openai"].ApiKeyEnv, config.Providers["anthropic-compatible"].ApiKeyEnv));
        Assert.Equal("http://127.0.0.1:8080", config.Providers["anthropic-compatible"].BaseUrl);
        Assert.Equal("ROME_TOKEN", config.Seats["C1"]["rome"]);

        var secret = "sk-" + Guid.NewGuid().ToString("N");
        foreach (var json in new[]
        {
            """{"providers":{"openai":{"baseUrl":"https://example.invalid","apiKeyEnv":"SECRET"}}}""",
            """{"providers":{"openai":{"baseUrl":"https://example.invalid","apiKeyEnv":"1KEY"}}}""",
            """{"providers":{"openai":{"apiKeyEnv":"A_KEY"}}}""",
            """{"providers":{"openai":{"baseUrl":7,"apiKeyEnv":"A_KEY"}}}""",
            """{"providers":{"openai":{"baseUrl":"ftp://example.invalid","apiKeyEnv":"A_KEY"}}}""",
            """{"providers":{"openai":"https://example.invalid"}}""",
            """{"seats":{"C1":{"rome":{}}}}""",
            """{"seats":{"C1":{"rome":"ROME_TOKEN"}}}""",
            """{"seats":{"C1":"rome"}}""",
            "not json",
            "[]",
            "null",
        })
        {
            var error = Assert.Throws<ArgumentException>(() => AgentConfig.Parse(json.Replace("SECRET", secret, StringComparison.Ordinal), "agents.json"));
            Assert.DoesNotContain(secret, error.Message, StringComparison.Ordinal);
            Assert.Contains("agents.json", error.Message, StringComparison.Ordinal);
        }

        var missing = Assert.Throws<ArgumentException>(() => AgentConfig.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "agents.json")));
        Assert.Contains("There is no agent config", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_runner_is_a_client_and_holds_no_engine_reference()
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Repository.Root, "src", "IC2.Server", "Agents"), "*.cs"))
        {
            Assert.DoesNotContain("IC2.Engine", File.ReadAllText(file), StringComparison.Ordinal);
        }

        var engine = typeof(GameSession).Assembly;
        var server = typeof(AgentCommand).Assembly;
        Assert.DoesNotContain(engine.GetName().Name, server.GetReferencedAssemblies().Select(name => name.Name));

        foreach (var type in server.GetTypes().Where(type => type.Namespace?.StartsWith("IC2.Server.Agents", StringComparison.Ordinal) == true))
        {
            foreach (var used in TypesUsedBy(type))
            {
                Assert.True(used.Assembly != engine, $"{type.Name} uses {used.FullName}, which is the engine's.");
            }
        }
    }

    [Fact]
    public void The_documented_config_shows_placeholders_only()
    {
        var lines = File.ReadAllLines(Path.Combine(Repository.Root, "docs", "mcp-server.md"));
        var start = Array.FindIndex(lines, line => line.Contains("## The built-in runner", StringComparison.Ordinal));
        Assert.True(start >= 0, "docs/mcp-server.md has no section for the built-in runner.");
        var block = lines.Skip(start).SkipWhile(line => line != "```json").Skip(1).TakeWhile(line => line != "```").ToArray();
        var text = string.Join('\n', block);
        Assert.Contains("apiKeyEnv", text, StringComparison.Ordinal);
        Assert.Contains("tokenEnv", text, StringComparison.Ordinal);
        Assert.Contains("anthropic-compatible", text, StringComparison.Ordinal);

        var document = JsonNode.Parse(text)!;
        Assert.All(Strings(document), value => Assert.Matches("^<.*>$", value));
    }

    private static IEnumerable<string> Strings(JsonNode node) => node switch
    {
        JsonValue value when value.TryGetValue(out string? text) => [text],
        JsonArray array => array.SelectMany(item => Strings(item!)),
        JsonObject objectNode => objectNode.SelectMany(pair => Strings(pair.Value!)),
        _ => [],
    };

    private static IEnumerable<Type> TypesUsedBy(Type type)
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var member in type.GetMembers(All))
        {
            IEnumerable<Type> types = member switch
            {
                MethodBase method => method.GetParameters().Select(parameter => parameter.ParameterType)
                    .Concat(method is MethodInfo info && info.ReturnType != typeof(void) ? [info.ReturnType] : []),
                PropertyInfo property => [property.PropertyType],
                FieldInfo field => [field.FieldType],
                EventInfo eventInfo => [eventInfo.EventHandlerType!],
                _ => [],
            };
            foreach (var used in types.SelectMany(Expand))
            {
                yield return used;
            }
        }

        yield return type.BaseType ?? typeof(object);
    }

    private static IEnumerable<Type> Expand(Type type)
    {
        yield return type.IsArray ? type.GetElementType()! : type;
        foreach (var argument in type.GetGenericArguments())
        {
            foreach (var expanded in Expand(argument))
            {
                yield return expanded;
            }
        }
    }

    private static class Repository
    {
        public static string Root
        {
            get
            {
                for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
                {
                    if (File.Exists(Path.Combine(directory.FullName, "IC2.sln")))
                    {
                        return directory.FullName;
                    }
                }

                throw new DirectoryNotFoundException("No directory holding IC2.sln was found above the test binary.");
            }
        }
    }
}
