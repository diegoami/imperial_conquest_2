using System.Text.Json.Nodes;
using IC2.Host.Rules;
using IC2.Server.Agents;
using IC2.Server.Tests.Mcp;
using Xunit;

namespace IC2.Server.Tests.Agents;

public sealed class AgentRunnerTests
{
    private const ulong Seed = 5UL;

    private static readonly string[] Documented = File.ReadAllLines(Path.Combine(HttpApiTests.GameData(), "..", "docs", "mcp-tools.md"))
        .SkipWhile(line => !line.StartsWith("| Tool |", StringComparison.Ordinal)).Skip(2)
        .TakeWhile(line => line.StartsWith("| `", StringComparison.Ordinal))
        .Select(line => line.Split('|')[1].Trim().Trim('`'))
        .ToArray();

    [Fact]
    public async Task A_fake_provider_plays_a_full_turn_inside_its_budgets_and_the_runner_closes_a_turn_the_model_leaves_open()
    {
        using var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(Seed, 60, "computer");
        await using var provider = await FakeProvider.StartAsync();
        var key = McpAgent.NewKey();
        provider.Answer = request => (request.Conversation, request.Round) switch
        {
            (1, 1) => provider.Call(("get_status", "{}")),
            (1, 2) => provider.Call(("set_tax", """{"rate":20}""")),
            (1, 3) => provider.Call(("end_turn", "{}")),
            (2, 1) => provider.Text("Nothing to change this turn."),
            _ => provider.Failure(400, "scripted failure"),
        };
        var directory = Directory.CreateTempSubdirectory("ic2-agent-");
        using var agent = McpAgent.Start(host, "north-realm", provider, key, directory, "--tool-calls", "10", "--tokens", "2000");

        var stdout = await agent.AllLinesAsync();
        Assert.Equal(1, await agent.Completion);
        var stderr = await agent.Stderr;
        Assert.Contains("The provider failed and the turn is left un-ended: The provider answered 400", stderr, StringComparison.Ordinal);
        Assert.Contains(stdout, line => line.Contains("\"ended\":\"end_turn\"", StringComparison.Ordinal) && line.Contains("\"turnEndedBy\":\"model\"", StringComparison.Ordinal));
        Assert.Contains(stdout, line => line.Contains("\"ended\":\"final_answer\"", StringComparison.Ordinal) && line.Contains("\"turnEndedBy\":\"runner\"", StringComparison.Ordinal));

        var first = provider.Requests.Where(request => request.Conversation == 1).ToArray();
        Assert.Equal(3, first.Length);
        Assert.All(first, request => Assert.Equal("Bearer " + key, request.Headers["Authorization"]));
        var opening = first[0].Body;
        var rules = opening["messages"]![0]!["content"]!.GetValue<string>();
        Assert.StartsWith(Primer.Text.TrimEnd(), rules, StringComparison.Ordinal);
        Assert.Contains($"You are north-realm in campaign {host.CampaignId}, and this conversation is one turn of yours.", rules, StringComparison.Ordinal);
        Assert.Contains("at most 10 tool calls and 2000 tokens", rules, StringComparison.Ordinal);
        Assert.Equal("Turn 0 has started and it is your move. Call get_status first.", opening["messages"]![1]!["content"]!.GetValue<string>());
        Assert.Equal(Documented, opening["tools"]!.AsArray().Select(tool => tool!["function"]!["name"]!.GetValue<string>()));
        var third = first[2].Body["messages"]!.AsArray();
        Assert.True(
            third.Select(message => message!["role"]!.GetValue<string>()).SequenceEqual(["system", "user", "assistant", "tool", "assistant", "tool"]),
            Dump(provider));
        Assert.Equal("set_tax", third[4]!["tool_calls"]![0]!["function"]!["name"]!.GetValue<string>());
        var tax = JsonNode.Parse(third[5]!["content"]!.GetValue<string>())!;
        Assert.True(tax["accepted"]!.GetValue<bool>(), tax.ToJsonString());

        var transcripts = McpAgent.Transcripts(directory);
        Assert.Equal(["turn-0", "turn-1", "turn-2"], transcripts.Select(file => string.Join('-', Path.GetFileNameWithoutExtension(file).Split('-')[..2])));
        var played = Read(transcripts[0]);
        Assert.Equal(("turn", 0, "end_turn", "model", 3, 330), (Kind(played), played["turn"]!.GetValue<int>(), played["ended"]!.GetValue<string>(), played["turnEndedBy"]!.GetValue<string>(), played["toolCalls"]!.GetValue<int>(), played["tokens"]!.GetValue<int>()));
        Assert.InRange(played["toolCalls"]!.GetValue<int>(), 1, 10);
        Assert.InRange(played["tokens"]!.GetValue<int>(), 1, 2000);
        Assert.Equal(3, played["steps"]!.AsArray().Count(step => step!["round"] is not null));
        Assert.All(played["steps"]!.AsArray().Where(step => step!["by"] is not null), step => Assert.False(step!["isError"]!.GetValue<bool>(), step.ToJsonString()));

        var left = Read(transcripts[1]);
        Assert.Equal(("turn", 1, "final_answer", "runner"), (Kind(left), left["turn"]!.GetValue<int>(), left["ended"]!.GetValue<string>(), left["turnEndedBy"]!.GetValue<string>()));
        Assert.Contains(left["steps"]!.AsArray(), step => step is not null && step["by"] is not null && step["tool"]!.GetValue<string>() == "end_turn");

        var failed = Read(transcripts[2]);
        Assert.Equal(("turn", 2, "provider_error"), (Kind(failed), failed["turn"]!.GetValue<int>(), failed["ended"]!.GetValue<string>()));
        Assert.Contains("400", failed["failure"]!.GetValue<string>(), StringComparison.Ordinal);

        var mine = Journal(host).Where(entry => entry["actor"]?.GetValue<string>() == "north-realm").ToArray();
        Assert.Equal(
            ["set-tax 20", "end", "end"],
            mine.Where(entry => entry["kind"]!.GetValue<string>() == "order").Select(entry => entry["line"]!.GetValue<string>()));
        Assert.DoesNotContain(mine, entry => entry["kind"]!.GetValue<string>() == "auto_pass");
    }

    [Fact]
    public async Task The_tool_call_budget_and_the_token_budget_each_end_the_turn()
    {
        using var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(Seed, 60, "computer");
        await using var provider = await FakeProvider.StartAsync();
        provider.Answer = request => request.Conversation is 1 or 3 ? provider.Call(("get_status", "{}")) : provider.Failure(400, "scripted failure");
        JsonNode spent;
        using (var agent = McpAgent.Start(host, "north-realm", provider, McpAgent.NewKey(), Directory.CreateTempSubdirectory("ic2-agent-"), "--tool-calls", "3"))
        {
            Assert.Equal(1, await agent.Completion);
            spent = Read(McpAgent.Transcripts(agent.Folder!)[0]);
        }

        Assert.Equal(("tool_budget", "runner", 3, 3, 330), (spent["ended"]!.GetValue<string>(), spent["turnEndedBy"]!.GetValue<string>(), spent["toolCalls"]!.GetValue<int>(), spent["steps"]!.AsArray().Count(step => step!["round"] is not null), spent["tokens"]!.GetValue<int>()));

        await host.CreateCampaignAsync(Seed, 60, "computer");
        provider.Wire = FakeProvider.Anthropic;
        provider.Usage = (400, 100);
        var key = McpAgent.NewKey();
        JsonNode budget;
        using (var agent = McpAgent.Start(host, "north-realm", provider, key, Directory.CreateTempSubdirectory("ic2-agent-"), "--tokens", "2500"))
        {
            Assert.Equal(1, await agent.Completion);
            budget = Read(McpAgent.Transcripts(agent.Folder!)[0]);
        }

        var request = provider.Requests.First(request => request.Conversation == 3);
        Assert.Equal(("/v1/messages", key, ""), (request.Path, request.Headers["x-api-key"], request.Headers.GetValueOrDefault("Authorization") ?? ""));
        Assert.Equal(("token_budget", "runner", 5, 5, 2500), (budget["ended"]!.GetValue<string>(), budget["turnEndedBy"]!.GetValue<string>(), budget["toolCalls"]!.GetValue<int>(), budget["steps"]!.AsArray().Count(step => step!["round"] is not null), budget["tokens"]!.GetValue<int>()));
    }

    [Fact]
    public async Task A_key_never_reaches_a_journal_a_transcript_or_a_log_line_even_on_a_provider_error()
    {
        using var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(Seed, 60, "computer");
        await using var provider = await FakeProvider.StartAsync();
        var key = McpAgent.NewKey();
        var token = host.Seat("north-realm");
        provider.Answer = request => (request.Conversation, request.Round) switch
        {
            (1, 1) => provider.Call(("army_order", Rename(key))),
            (1, 2) => provider.Text("Renamed with " + key + ". Done."),
            _ => provider.Failure(400, "the key " + key + " was refused"),
        };
        var directory = Directory.CreateTempSubdirectory("ic2-agent-");
        using var agent = McpAgent.Start(host, "north-realm", provider, key, directory);

        var stdout = string.Join('\n', await agent.AllLinesAsync());
        Assert.Equal(1, await agent.Completion);
        var stderr = await agent.Stderr;

        Assert.Contains(Redactor.Mark, stderr, StringComparison.Ordinal);
        Assert.Contains("The provider answered 400", stderr, StringComparison.Ordinal);
        var lines = stdout.Split('\n');
        Assert.Contains(lines, line => line.Contains("\"tool\":\"army_order\"", StringComparison.Ordinal));
        var renamed = JsonNode.Parse(lines.Single(line => line.Contains("\"tool\":\"army_order\"", StringComparison.Ordinal)))!;
        Assert.Equal(Redactor.Mark, renamed["arguments"]!["arguments"]!["name"]!.GetValue<string>());

        var journal = File.ReadAllLines(host.Journal);
        var renamedLine = journal.Select(line => JsonNode.Parse(line)!).Single(entry => entry["verb"]?.GetValue<string>() == "rename-unit");
        Assert.True(renamedLine["code"]?.GetValue<string>() is null, renamedLine.ToJsonString());
        Assert.Equal($"rename-unit north-army-1 0 {Redactor.Mark}", renamedLine["line"]!.GetValue<string>());

        var places = lines.Concat([stderr])
            .Concat(journal)
            .Concat(McpAgent.Transcripts(directory).SelectMany(File.ReadAllLines))
            .Concat(Directory.GetFiles(host.DataDirectory, "*", SearchOption.AllDirectories).SelectMany(File.ReadAllLines))
            .ToArray();
        Assert.Contains(places, line => line.Contains(Redactor.Mark, StringComparison.Ordinal) && line.Contains("Renamed with", StringComparison.Ordinal));
        Assert.Contains(places, line => line.Contains(Redactor.Mark, StringComparison.Ordinal) && line.Contains("was refused", StringComparison.Ordinal));
        foreach (var secret in new[] { key, token })
        {
            Assert.DoesNotContain(places, line => line.Contains(secret, StringComparison.Ordinal));
        }

        var repository = Repo();
        AssertKeyIsInNoFile(Path.Combine(repository, "src"), key);
        AssertKeyIsInNoFile(Path.Combine(repository, "tests"), key);
        AssertKeyIsInNoFile(Path.Combine(repository, "docs"), key);
    }

    [Fact]
    public async Task The_runner_fights_its_battle_moves_and_returns_to_its_turn()
    {
        using var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(Seed, 60, "computer", "tactical");
        await using var provider = await FakeProvider.StartAsync();
        provider.Answer = request => (request.Conversation, request.Round) switch
        {
            (1, 1) => provider.Call(("move_unit", """{"unit_id":"north-army-1","x":3,"y":2}""")),
            (1, 2) => provider.Call(("attack", """{"attacker_id":"north-army-1","target_id":"south-army-1"}""")),
            (1, _) => provider.Text("The battle is open."),
            (2, 1) => provider.Call(("get_battle", "{}")),
            (2, 2) => provider.Call(("battle_order", """{"action":"end"}""")),
            (2, _) => provider.Call(("battle_order", """{"action":"surrender"}""")),
            _ => provider.Failure(400, "scripted failure"),
        };
        var directory = Directory.CreateTempSubdirectory("ic2-agent-");
        using var agent = McpAgent.Start(host, "north-realm", provider, McpAgent.NewKey(), directory);

        var stdout = await agent.AllLinesAsync();
        Assert.Equal(1, await agent.Completion);
        var transcript = string.Join("", stdout) + Environment.NewLine + await agent.Stderr + Environment.NewLine + Dump(provider) + Environment.NewLine + File.ReadAllText(host.Journal);
        Assert.Contains("\"ended\":\"move_over\"", transcript, StringComparison.Ordinal);

        var journal = Journal(host);
        var board = journal
            .Where(entry => entry["actor"]?.GetValue<string>() == "north-realm" && entry["line"]?.GetValue<string>() is { } line && line.StartsWith("battle ", StringComparison.Ordinal))
            .Select(entry => (entry["line"]!.GetValue<string>(), entry["code"]?.GetValue<string>()))
            .ToArray();
        Assert.Contains(("battle end", (string?)null), board);
        Assert.Contains(("battle surrender yes", (string?)null), board);
        Assert.Contains(journal, entry => entry["battleReport"] is not null);

        var transcripts = McpAgent.Transcripts(directory).Select(Read)
            .OrderBy(transcript => transcript["startedUtc"]!.GetValue<DateTimeOffset>()).ToArray();
        Assert.Equal("turn", Kind(transcripts[0]));
        Assert.Equal("turn", Kind(transcripts[^1]));
        Assert.All(transcripts[1..^1], transcript => Assert.Equal("battle", Kind(transcript)));
        Assert.All(transcripts, transcript => Assert.Equal(0, transcript["turn"]!.GetValue<int>()));
        var fought = transcripts.Where(transcript => Kind(transcript) == "battle").ToArray();
        Assert.InRange(fought.Length, 1, 2);
        Assert.All(fought, move => Assert.Equal("move_over", move["ended"]!.GetValue<string>()));
        Assert.Contains(stdout, line => line.Contains("\"tool\":\"battle_order\"", StringComparison.Ordinal) && line.Contains("\"accepted\":true", StringComparison.Ordinal));
        Assert.Equal("provider_error", transcripts[^1]["ended"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_token_of_another_seat_a_missing_variable_or_a_missing_config_is_a_usage_error()
    {
        using var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(Seed, 8);
        await using var provider = await FakeProvider.StartAsync();
        var key = McpAgent.NewKey();

        var swapped = McpAgent.StartInfo(host, "south-realm", provider, Directory.CreateTempSubdirectory("ic2-agent-"));
        swapped.Environment[McpAgent.TokenVariable] = host.Seat("north-realm");
        swapped.Environment[McpAgent.KeyVariable] = key;
        using (var agent = McpBot.From(swapped))
        {
            Assert.Equal(2, await agent.Completion);
            Assert.Contains($"The seat token is for north-realm in campaign {host.CampaignId}, not for south-realm in campaign {host.CampaignId}; nothing was played.", await agent.Stderr, StringComparison.Ordinal);
        }

        var absent = McpAgent.StartInfo(host, "north-realm", provider, Directory.CreateTempSubdirectory("ic2-agent-"));
        using (var agent = McpBot.From(absent))
        {
            Assert.Equal(2, await agent.Completion);
            var stderr = await agent.Stderr;
            Assert.Contains($"The environment variable {McpAgent.KeyVariable}, named in", stderr, StringComparison.Ordinal);
            Assert.DoesNotContain(host.Seat("north-realm"), stderr, StringComparison.Ordinal);
        }

        foreach (var (arguments, expected) in new[]
        {
            (new[] { "--config", Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "agents.json") }, "There is no agent config at"),
            (new[] { "--provider", "other" }, "--provider is one of:"),
        })
        {
            var info = McpProcesses.Start([
                "agent", "run", "--url", host.Url + "/mcp", "--campaign", host.CampaignId, "--seat", "north-realm", "--provider", "openai", "--model", "test-model", .. arguments]);
            using var agent = McpBot.From(info);
            Assert.Equal(2, await agent.Completion);
            Assert.Contains(expected, await agent.Stderr, StringComparison.Ordinal);
        }

        Assert.Empty(provider.Requests);
        Assert.DoesNotContain(Journal(host), entry => entry["kind"]!.GetValue<string>() == "order");
    }

    private static string Kind(JsonNode transcript) => transcript["kind"]!.GetValue<string>();

    private static string Rename(string name) =>
        new JsonObject
        {
            ["verb"] = "rename-unit",
            ["arguments"] = new JsonObject { ["army_id"] = "north-army-1", ["unit_index"] = 0, ["name"] = name },
        }.ToJsonString();

    private static JsonNode Read(string file) => JsonNode.Parse(File.ReadAllText(file))!;

    private static string Dump(FakeProvider provider) => string.Join(
        Environment.NewLine,
        provider.Requests.Select(request =>
            $"{request.Conversation}.{request.Round}: " + string.Join(
                ", ",
                request.Body["messages"]!.AsArray().Select(message => message!["role"]!.GetValue<string>()))));

    private static JsonNode[] Journal(McpHost host) =>
        File.Exists(host.Journal) ? File.ReadAllLines(host.Journal).Select(line => JsonNode.Parse(line)!).ToArray() : [];

    private static void AssertKeyIsInNoFile(string root, string key)
    {
        foreach (var file in Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
        {
            var path = file[(root.Length + 1)..].Split(Path.DirectorySeparatorChar);
            if (path.Any(part => part is "bin" or "obj" or ".godot") || new FileInfo(file) is not { Length: > 0 and <= 2_000_000 })
            {
                continue;
            }

            Assert.False(File.ReadAllText(file).Contains(key, StringComparison.Ordinal), file);
        }
    }

    private static string Repo()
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
