#!/usr/bin/env python3
"""replay.py <run dir> [--alter <seq>]: replay a recorded run from the opening in a fresh host.

Starts IC2.Server on loopback with an empty data directory, creates the recorded scenario, seed and
seats, resubmits commands.jsonl through the public seat order API (with a new token; no credential
of the original run is needed) and compares accepted, code and state hash after every command.
--alter changes the order at that seq (x+1, or the tax rate) to show that divergence is detected.
Build first: dotnet build IC2.sln
"""
import json, os, re, subprocess, sys, tempfile, time, urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
URL = "http://127.0.0.1:5199"
opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def post(path, token, body):
    request = urllib.request.Request(URL + path, json.dumps(body).encode(),
                                     {"Authorization": "Bearer " + token, "Content-Type": "application/json"})
    for _ in range(100):
        try:
            with opener.open(request, timeout=300) as response:
                return json.load(response)
        except urllib.error.HTTPError as error:
            if error.code != 429:
                raise
            time.sleep(float(error.headers.get("Retry-After", "1")))
    raise RuntimeError("rate limited for too long")


def main():
    run = sys.argv[1]
    alter = int(sys.argv[sys.argv.index("--alter") + 1]) if "--alter" in sys.argv else None
    record = json.load(open(os.path.join(run, "campaign.json")))
    commands = [json.loads(line) for line in open(os.path.join(run, "commands.jsonl"))]
    with tempfile.TemporaryDirectory() as data:
        server = subprocess.Popen(
            ["dotnet", os.path.join(ROOT, "src/IC2.Server/bin/Debug/net10.0/IC2.Server.dll"), "serve",
             "--data-dir", data, "--urls", URL, "--no-clock", "--requests-per-minute", "100000", "--burst", "1000"],
            stdout=subprocess.PIPE, text=True)
        try:
            admin = None
            for line in server.stdout:
                found = re.search(r"admin:(\w+)", line)
                if found:
                    admin = found.group(1)
                if "spectator:" in line:
                    break
            time.sleep(3)
            created = post("/api/admin/campaigns", admin, {
                "scenarioId": record["resolvedScenarioId"], "seed": record["seed"], "battles": record["battles"],
                "seats": {n: k for n, k in record["seats"].items() if k != "computer"} if isinstance(record["seats"], dict)
                else {s["nationId"]: s["kind"] for s in record["seats"] if s["kind"] != "computer"},
                "llmTurnTimeoutSeconds": record.get("llmTurnTimeoutSeconds")})
            tokens = created["seatTokens"]
            token = tokens["seleucid"] if isinstance(tokens, dict) else tokens[0]["token"]
            path = "/api/campaigns/%s/orders" % created["campaign"]["campaignId"]
            turns = 0
            stats = []

            def view(name):
                request = urllib.request.Request(URL + "/api/campaigns/%s/views/%s" % (created["campaign"]["campaignId"], name),
                                                 headers={"Authorization": "Bearer " + token})
                with opener.open(request, timeout=300) as response:
                    return json.load(response)

            def snapshot(state_hash):
                status, own, armies = view("status"), view("nation?nation=seleucid"), view("armies?nation=seleucid")
                you = status["you"]
                stats.append({"turnIndex": status["calendar"]["turnIndex"], "stateHash": state_hash,
                              "cities": you["cities"], "treasury": you["treasury"], "unity": you["unity"],
                              "taxRate": you["taxRatePercent"], "taxIncome": own["taxIncome"],
                              "tradeIncome": own["tradeIncome"], "armies": len(armies),
                              "troops": sum(a["troops"] for a in armies),
                              "trainingTroops": sum(t["troops"] for t in own["training"])})

            snapshot(None)
            for command in commands:
                arguments = command["arguments"]
                if command["seq"] == alter:
                    arguments = dict(arguments)
                    key = "x" if "x" in arguments else "rate"
                    arguments[key] += 1
                body = {"verb": command["verb"], "request_id": command["requestId"]}
                if arguments:
                    body["arguments"] = arguments
                outcome = post(path, token, body)
                got = (outcome["accepted"], outcome.get("code"), outcome.get("stateHash"))
                want = (command["accepted"], command["code"], command["stateHash"])
                if got != want:
                    print("DIVERGED at seq %d (turn %d, %s): recorded %s, replayed %s" % (
                        command["seq"], command["turn"], command["verb"], want, got))
                    return 1
                if command["verb"] == "end" and command["accepted"]:
                    turns += 1
                    snapshot(outcome["stateHash"])
            if "--stats" in sys.argv:
                with open(sys.argv[sys.argv.index("--stats") + 1], "w") as out:
                    out.writelines(json.dumps(row, separators=(",", ":")) + "\n" for row in stats)
            print("replayed %d commands, %d accepted end turns, all hashes match; final %s" % (
                len(commands), turns, commands[-1]["stateHash"]))
            return 0
        finally:
            server.terminate()
            server.wait()


if __name__ == "__main__":
    sys.exit(main())
