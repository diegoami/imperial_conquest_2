using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using IC2.Engine.Core;
using IC2.Engine.Model;
using IC2.Engine.Presentation;
using IC2.Engine.Serialization;
using Xunit;

namespace IC2.Server.Tests.Mcp;

public sealed class ScriptedPlayerTests
{
    private const ulong Seed = 5UL;

    [Fact]
    public async Task Two_runs_of_two_scripted_players_give_the_same_journal_and_it_replays_in_a_plain_session()
    {
        var first = await PlayAsync();
        var second = await PlayAsync();

        Assert.Equal(first.Journal, second.Journal);
        Assert.Equal(22, first.Journal.Count(line => JsonNode.Parse(line)!["kind"]!.GetValue<string>() == "order"));

        foreach (var lines in new[] { first.North, first.South })
        {
            var printed = lines.Select(line => JsonNode.Parse(line)!).ToArray();
            var orders = printed.Where(line => line["tool"]!.GetValue<string>() is "set_tax" or "move_unit").ToArray();
            var ends = printed.Where(line => line["tool"]!.GetValue<string>() == "end_turn").ToArray();
            Assert.Equal(6, orders.Length);
            Assert.Equal(5, ends.Length);
            Assert.All(printed, line => Assert.False(line["isError"]!.GetValue<bool>()));
            Assert.All(orders.Concat(ends), line => Assert.True(line["result"]!["accepted"]!.GetValue<bool>(), line.ToJsonString()));
            Assert.Equal(
                ["0:0", "0:1", "0:end"],
                orders.Take(2).Concat(ends.Take(1)).Select(line => line["arguments"]!["request_id"]!.GetValue<string>()));
        }

        var resolved = GameDataRepository.Load(HttpApiTests.GameData()).Resolve("example-tiny-duel");
        var session = new GameSession(
            resolved.World,
            resolved.Ruleset,
            resolved.Scenario with { Seats = ValueList.From(resolved.Scenario.Seats.Select(seat => seat with { Control = SeatControl.Human })) },
            seedOverride: Seed);
        var submitted = first.Journal.Select(line => JsonNode.Parse(line)!).Where(node => node["line"] is not null).ToArray();
        Assert.Equal(22, submitted.Length);
        foreach (var entry in submitted)
        {
            session.Submit(entry["line"]!.GetValue<string>());
            Assert.Equal(entry["stateHash"]!.GetValue<string>(), GameStateHash.Compute(session.State));
        }
    }

    [Fact]
    public async Task A_dropped_connection_exits_non_zero_and_leaves_the_turn_to_the_host_clock()
    {
        using var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(Seed, 8);
        using var cutter = new ConnectionCutter(host.Url);
        using var bot = McpBot.Start($"http://127.0.0.1:{cutter.Port}/mcp", host.Seat("north-realm"), McpProcesses.Script("many-orders.jsonl"));

        Assert.Equal(1, await bot.Completion);
        Assert.Contains("un-ended", await bot.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(await bot.AllLinesAsync(), line => line.Contains("\"tool\":\"set_tax\"", StringComparison.Ordinal));

        string[] journal;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        do
        {
            await Task.Delay(250, deadline.Token);
            journal = File.ReadAllLines(host.Journal);
        }
        while (!journal.Any(entry => entry.Contains("\"auto_pass\"", StringComparison.Ordinal)));
        var entries = journal.Select(entry => JsonNode.Parse(entry)!).ToArray();
        var autoPass = Assert.Single(entries, entry => entry["kind"]!.GetValue<string>() == "auto_pass");
        Assert.Equal(("north-realm", "auto-pass:0:north-realm"), (autoPass["actor"]!.GetValue<string>(), autoPass["requestId"]!.GetValue<string>()));
        Assert.DoesNotContain(entries, entry => entry["kind"]!.GetValue<string>() == "order" && entry["actor"]!.GetValue<string>() == "north-realm" && entry["verb"]!.GetValue<string>() == "end");
    }

    [Fact]
    public async Task A_turn_the_seat_never_reaches_is_skipped_not_an_error()
    {
        using var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(Seed, null, "computer");
        using var bot = host.StartBot("north-realm", McpProcesses.Script("sparse.jsonl"));

        Assert.Equal(0, await bot.Completion);
        Assert.Contains("nothing for turn 1", await bot.Stderr, StringComparison.Ordinal);
        var journal = File.ReadAllLines(host.Journal).Select(entry => JsonNode.Parse(entry)!).ToArray();
        Assert.Equal(
            ["set-tax", "end"],
            journal.Where(entry => entry["kind"]!.GetValue<string>() == "order").Select(entry => entry["verb"]!.GetValue<string>()));
    }

    [Fact]
    public async Task The_scripted_players_fight_a_battle_from_their_scripts()
    {
        using var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(Seed, null, battles: "tactical");
        using var north = host.StartBot("north-realm", McpProcesses.Script("battle-north.jsonl"));
        using var south = host.StartBot("south-realm", McpProcesses.Script("battle-south.jsonl"));

        var exits = await Task.WhenAll(north.Completion, south.Completion);
        var stderr = "north: " + await north.Stderr + " south: " + await south.Stderr;
        var journal = File.ReadAllLines(host.Journal).Select(line => JsonNode.Parse(line)!).ToArray();
        Assert.True(exits.All(code => code == 0), stderr);

        var board = journal.Where(entry => entry["verb"]?.GetValue<string>() == "battle").Select(entry => entry["line"]!.GetValue<string>()).ToArray();
        Assert.Contains("battle attack 0 20", board);
        Assert.Contains("battle attack 20 0", board);
        Assert.Contains(journal, entry => entry["battleReport"] is not null);
        Assert.Equal(
            ["move north-army-1 3 2", "attack-army north-army-1 south-army-1", "end", "set-tax 20", "end"],
            journal.Where(entry => entry["kind"]!.GetValue<string>() == "order" && entry["verb"]?.GetValue<string>() != "battle").Select(entry => entry["line"]!.GetValue<string>()));
        Assert.Contains(await north.AllLinesAsync(), line => line.Contains("\"tool\":\"battle_order\"", StringComparison.Ordinal) && line.Contains("\"accepted\":true", StringComparison.Ordinal));
    }
    private static async Task<Played> PlayAsync()
    {
        using var host = await McpHost.StartAsync();
        await host.CreateCampaignAsync(Seed, null);
        using var north = host.StartBot("north-realm", McpProcesses.Script("duel-north.jsonl"));
        using var south = host.StartBot("south-realm", McpProcesses.Script("duel-south.jsonl"));
        var exits = await Task.WhenAll(north.Completion, south.Completion);
        var played = new Played(
            McpHost.JournalWithoutTimes(host.Journal),
            (await north.AllLinesAsync()).ToArray(),
            (await south.AllLinesAsync()).ToArray());
        Assert.True(exits.All(code => code == 0), "north: " + await north.Stderr + " south: " + await south.Stderr);
        return played;
    }

    private sealed record Played(string[] Journal, string[] North, string[] South);

    private sealed class ConnectionCutter : IDisposable
    {
        private static readonly byte[] FirstOrder = "\"set_tax\""u8.ToArray();
        private readonly TcpListener listener;

        private readonly CancellationTokenSource stop = new();

        private readonly Task pump;

        private readonly List<TcpClient> clients = [];

        public ConnectionCutter(string hostUrl)
        {
            var address = new Uri(hostUrl);
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            pump = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    var fromBot = await listener.AcceptTcpClientAsync(stop.Token);
                    var toHost = new TcpClient();
                    await toHost.ConnectAsync(address.Host, address.Port, stop.Token);
                    clients.Add(fromBot);
                    clients.Add(toHost);
                    _ = Task.WhenAll(PumpAsync(fromBot, toHost, requests: true), PumpAsync(toHost, fromBot, requests: false));
                }
            });
        }

        public int Port { get; }

        public void Cut()
        {
            foreach (var client in clients)
            {
                client.Dispose();
            }

            listener.Stop();
        }

        public void Dispose()
        {
            Cut();
            stop.Cancel();
            pump.ContinueWith(_ => { }, TaskContinuationOptions.OnlyOnFaulted);
        }

        private async Task PumpAsync(TcpClient from, TcpClient to, bool requests)
        {
            var buffer = new byte[16 * 1024];
            var seen = new MemoryStream();
            try
            {
                while (true)
                {
                    var read = await from.GetStream().ReadAsync(buffer);
                    if (read == 0)
                    {
                        break;
                    }

                    if (requests)
                    {
                        seen.Write(buffer, 0, read);
                        if (seen.ToArray().AsSpan().IndexOf(FirstOrder) >= 0)
                        {
                            Cut();
                            break;
                        }
                    }

                    await to.GetStream().WriteAsync(buffer.AsMemory(0, read));
                }
            }
            catch (IOException)
            {
            }
            catch (SocketException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }
}
