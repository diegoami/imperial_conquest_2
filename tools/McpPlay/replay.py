#!/usr/bin/env python3
"""replay.py <run dir> [--alter <seq>]: replay a recorded run from the opening in a fresh host.

Fails unless the record is complete and the replay reproduces all of it: the command count, end turns
and final hash named in campaign.json ("expected"), commands.jsonl against the orders in journal.jsonl,
every journal entry of the new campaign (opening, reply lines, checkpoints, state hashes; not times or
checkpoint file names) and turns.jsonl.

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


def rows(path):
    with open(path) as file:
        return [json.loads(line) for line in file]


def comparable(entry):
    return {key: value for key, value in entry.items() if key not in ("timeUtc", "file")}


def record_problems(record, commands, journal):
    """What is wrong with the record itself, before anything is replayed."""
    expected = record["expected"]
    ends = sum(c["verb"] == "end" and c["accepted"] for c in commands)
    got = {"commands": len(commands), "endTurns": ends,
           "finalStateHash": commands[-1]["stateHash"] if commands else None}
    problems = ["%s: expected %s, commands.jsonl has %s" % (k, expected[k], got[k]) for k in got if got[k] != expected[k]]
    fields = ("seq", "requestId", "verb", "accepted", "code", "stateHash")
    orders = [tuple(entry.get(k) for k in fields) for entry in journal if entry["kind"] == "order"]
    if orders != [tuple(c.get(k) for k in fields) for c in commands]:
        problems.append("commands.jsonl does not match the orders in journal.jsonl")
    return problems


def main():
    run = sys.argv[1]
    alter = int(sys.argv[sys.argv.index("--alter") + 1]) if "--alter" in sys.argv else None
    record = json.load(open(os.path.join(run, "campaign.json")))
    commands = rows(os.path.join(run, "commands.jsonl"))
    journal = rows(os.path.join(run, "journal.jsonl"))
    problems = record_problems(record, commands, journal)
    if problems:
        print("INCOMPLETE OR INCONSISTENT RECORD: " + "; ".join(problems))
        return 1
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
            folder = os.path.join(data, "campaigns", created["campaign"]["campaignId"])
            replayed = rows(os.path.join(folder, "journal.jsonl"))
            for index in range(max(len(journal), len(replayed))):
                want = comparable(journal[index]) if index < len(journal) else None
                got = comparable(replayed[index]) if index < len(replayed) else None
                if want != got:
                    keys = sorted(k for k in set(want or {}) | set(got or {}) if (want or {}).get(k) != (got or {}).get(k))
                    print("DIVERGED at journal entry %d: %s differ" % (index, ", ".join(keys)))
                    return 1
            if "--stats" in sys.argv:
                with open(sys.argv[sys.argv.index("--stats") + 1], "w") as out:
                    out.writelines(json.dumps(row, separators=(",", ":")) + "\n" for row in stats)
            elif stats != rows(os.path.join(run, "turns.jsonl")):
                print("DIVERGED: turns.jsonl does not match the replayed turns")
                return 1
            with open(os.path.join(folder, "campaign.json")) as file:
                engine = json.load(file)["engineHash"]
            if engine != record["engineHash"]:
                print("note: this build's engine fingerprint differs from the recorded one; the replay holds, "
                      "but the host would refuse to reopen the original campaign folder")
            print("replayed %d commands, %d accepted end turns; %d journal entries and %d turn rows match; final %s" % (
                len(commands), turns, len(replayed), len(stats), commands[-1]["stateHash"]))
            return 0
        finally:
            server.terminate()
            server.wait()


if __name__ == "__main__":
    sys.exit(main())
