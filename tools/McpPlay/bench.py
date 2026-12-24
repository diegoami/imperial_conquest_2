#!/usr/bin/env python3
"""bench.py <run dir> --reads recorded|compact [--server <IC2.Server.dll>] [--out <file.json>]

Plays a recorded run's decisions again in a fresh host and measures calls, bytes and time. `recorded` sends every recorded call as
it was (sieges over HTTP, as in #2184). `compact` gives the same orders with the same keys and replaces only the reads:
  list_cities   compact, whole once, then changed_since_seq
  get_events    get_turn_digest
  plan_moves    compact
  get_nation    without the mercenaries for hire (the pilot never hired any)
  a siege       the attack tool
Every order's seq, result and state hash must equal the record's, so both ways took the same decisions. One recorded call is
left out both ways: an attack on a city that the pilot's host refused before its journal and that #2190 has since made work. In `compact` the city table a player keeps
from the changed rows is compared with the whole list at every briefing (outside the measurement; supply left out, as documented).
"""
import argparse, collections, json, os, shutil, sys, tempfile, time


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("run")
    parser.add_argument("--reads", choices=("recorded", "compact"), required=True)
    parser.add_argument("--server")
    parser.add_argument("--port", type=int, default=5198)
    parser.add_argument("--out")
    args = parser.parse_args()
    if args.server:
        os.environ["IC2_SERVER_DLL"] = os.path.abspath(args.server)
    import play
    record = json.load(open(os.path.join(args.run, "campaign.json")))
    calls = [json.loads(line) for line in open(os.path.join(args.run, "calls.jsonl"))]
    wanted = {c["requestId"]: tuple(c[k] for k in ("accepted", "code", "seq", "stateHash"))
              for c in map(json.loads, open(os.path.join(args.run, "commands.jsonl")))}
    folder = tempfile.mkdtemp(prefix="ic2-bench-")
    config = play.make(folder, args.port)
    try:
        play.start(folder, config)
        seat = next(iter(record["seats"]))
        created = play.request(config, "/api/admin/campaigns", config["admin"], {
            "scenarioId": record["resolvedScenarioId"], "seed": record["seed"], "battles": record["battles"],
            "seats": record["seats"], "llmTurnTimeoutSeconds": record["llmTurnTimeoutSeconds"]})
        campaign, token = created["campaign"]["campaignId"], created["seatTokens"][seat]
        play.private(os.path.join(folder, "seat.token"), token)
        os.environ.update(IC2_MCP_URL="http://127.0.0.1:%d/mcp" % args.port, IC2_SEAT_TOKEN_FILE=os.path.join(folder, "seat.token"),
                          IC2_MCP_LOG=os.path.join(folder, "calls.jsonl"), IC2_CAMPAIGN=campaign)
        import mcp
        rows, since, checked, orders = {}, None, 0, 0
        total = collections.defaultdict(lambda: [0, 0, 0, 0, 0.0])

        def count(name, sent, received, data, ms):
            for key in (name, "all"):
                for index, value in enumerate((1, sent, received, data, ms)):
                    total[key][index] += value

        def same(key, data):
            got = tuple(data.get(k) for k in ("accepted", "code", "seq", "stateHash"))
            assert got == wanted[key], "%s: recorded %s, now %s" % (key, wanted[key], got)

        for item in calls:
            if item.get("tool") == "attack" and (item["result"].get("code"), item["result"].get("stateHash")) == ("invalid_arguments", None):
                continue
            if item["method"] == "http/order":
                arguments = dict(item["arguments"])
                key = arguments.pop("request_id")
                if args.reads == "recorded":
                    body = {"verb": "besiege-city", "arguments": arguments, "request_id": key}
                    start = time.time()
                    data = play.request(config, "/api/campaigns/%s/orders" % campaign, token, body)
                    size = len(json.dumps(data, separators=(",", ":"), ensure_ascii=False).encode())
                    count("siege", len(json.dumps(body)), size, size, (time.time() - start) * 1000)
                    orders += 1
                    same(key, data)
                    continue
                tool, arguments = "attack", {"attacker_id": arguments["army_id"], "target_id": arguments["city_id"], "request_id": key}
            elif item["method"] == "tools/call":
                tool, arguments = item["tool"], item["arguments"]
            else:
                if item["method"] == "resources/read":
                    params = {"uri": "ic2://campaign/%s/%s" % (campaign, item["params"]["uri"].rsplit("/", 1)[1])}
                elif item["method"] == "tools/list":
                    params = {}
                else:
                    continue
                message, sent, received, ms = mcp.rpc(item["method"], params)
                count(item["method"], sent, received, len(json.dumps(message["result"])), ms)
                continue
            if args.reads == "compact":
                if tool == "list_cities" and not arguments:
                    arguments = {"compact": True} if since is None else {"compact": True, "changed_since_seq": since}
                elif tool == "get_events":
                    tool, arguments = "get_turn_digest", {}
                elif tool == "get_nation":
                    arguments = dict(arguments, include_mercenaries=False)
                elif tool == "plan_moves":
                    arguments = dict(arguments, compact=True)
            data, _ = mcp.call(tool, arguments)
            with open(mcp.LOG, "rb") as log:
                log.seek(max(0, log.seek(0, 2) - 200000))
                last = json.loads(log.read().splitlines()[-1])
            count("siege" if item["method"] == "http/order" else tool, last["sent"], last["received"], last["structuredBytes"], last["ms"])
            if arguments.get("request_id") in wanted:
                orders += 1
                same(arguments["request_id"], data)
            if args.reads == "compact" and tool == "list_cities" and "compact" in arguments:
                since = data["seq"]
                rows.update((row.split(",", 1)[0], row) for row in data["rows"])
                whole = play.request(config, "/api/campaigns/%s/views/city_table" % campaign, token)["rows"]
                plain = lambda row: [v for i, v in enumerate(row.split(",")) if i != data["columns"].split(",").index("supplyTons")]
                assert sorted(map(plain, whole)) == sorted(map(plain, rows.values())), "the kept city table differs at seq %d" % since
                checked += 1
        assert orders == len(wanted), "%d of %d recorded orders were given" % (orders, len(wanted))
        result = {"reads": args.reads, "orders": orders, "cityTablesChecked": checked, "finalStateHash": record["expected"]["finalStateHash"],
                  "tools": {name: dict(zip(("calls", "sent", "received", "data", "ms"), (*v[:4], round(v[4], 1))))
                            for name, v in sorted(total.items(), key=lambda pair: -pair[1][2])}}
        for name, row in result["tools"].items():
            print("%-18s %4d calls %8d sent %9d received %9d data %8.1f ms" % (name, *row.values()))
        print("all %d recorded orders reached the recorded state; %d city tables checked" % (orders, checked))
        if args.out:
            with open(args.out, "w") as file:
                json.dump(result, file, indent=1)
                file.write("\n")
    finally:
        play.stop(folder)
        if os.environ.get("IC2_BENCH_KEEP_LOG"):
            shutil.copyfile(os.path.join(folder, "calls.jsonl"), os.environ["IC2_BENCH_KEEP_LOG"])
        shutil.rmtree(folder)


if __name__ == "__main__":
    main()
