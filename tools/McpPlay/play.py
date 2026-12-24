#!/usr/bin/env python3
"""play.py: start a local host for one MCP seat, stop it, bring it back, and move the campaign to another machine.

  play.py new <play dir> --seat seleucid [--scenario classical-mediterranean] [--seed 270] [--battles instant] [--port 5173]
  play.py up <play dir>                 start the host again on the same data and report what it recovered
  play.py down <play dir>               stop the host (nothing is lost: every order is in the journal before it is answered)
  play.py status <play dir>             is the host up, whose turn is it, what does it say about recovery
  play.py save <play dir> <run dir>     copy the record without any token: safe to commit, do it after every turn
  play.py restore <run dir> <play dir>  rebuild a play directory from such a record, with new tokens

The play directory holds the tokens (mode 0600) and must be outside any git checkout. `new`, `up` and `restore` print the
line that sets the client's environment; then use mcp.py. Build first: dotnet build IC2.sln
"""
import argparse, hashlib, json, os, re, secrets, shlex, shutil, signal, subprocess, sys, time, urllib.error, urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.environ.get("IC2_SERVER_DLL") or os.path.join(os.path.dirname(os.path.dirname(HERE)), "src/IC2.Server/bin/Debug/net10.0/IC2.Server.dll")
opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def fail(message):
    sys.exit("play.py: " + message)


def private(path, text):
    with os.fdopen(os.open(path, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600), "w") as file:
        file.write(text)


def request(config, path, token, body=None, method=None):
    data = None if body is None else json.dumps(body).encode()
    call = urllib.request.Request("http://127.0.0.1:%d%s" % (config["port"], path), data,
                                  {"Authorization": "Bearer " + token, "Content-Type": "application/json"}, method=method)
    with opener.open(call, timeout=120) as response:
        raw = response.read()
        return json.loads(raw) if raw else None


def load(play):
    path = os.path.join(play, "play.json")
    if not os.path.exists(path):
        fail("%s is not a play directory; make one with new or restore." % play)
    return json.load(open(path))


def store(play, config):
    private(os.path.join(play, "play.json"), json.dumps(config, indent=1))


def make(play, port):
    if os.path.exists(play) and os.listdir(play):
        fail("%s is not empty; use up to continue a campaign." % play)
    parent = os.path.abspath(play)
    while parent != os.path.dirname(parent):
        if os.path.exists(os.path.join(parent, ".git")):
            fail("a play directory holds tokens and must be outside a git checkout (%s)." % parent)
        parent = os.path.dirname(parent)
    os.makedirs(play, exist_ok=True)
    os.chmod(play, 0o700)
    return {"port": port}


def running(play):
    """The host's process id, if the process recorded there is this play directory's host."""
    try:
        pid = int(open(os.path.join(play, "host.pid")).read())
        command = open("/proc/%d/cmdline" % pid, "rb").read().split(b"\0")
        return pid if os.path.join(play, "host").encode() in command else None
    except (OSError, ValueError):
        return None


def start(play, config):
    if running(play):
        return
    if not os.path.exists(SERVER):
        fail("the server is not built (%s); run: dotnet build IC2.sln" % SERVER)
    log = os.path.join(play, "host.log")
    private(log, "")
    with open(log, "a") as out:
        process = subprocess.Popen(
            ["dotnet", SERVER, "serve", "--data-dir", os.path.join(play, "host"), "--urls", "http://127.0.0.1:%d" % config["port"],
             "--no-clock", "--requests-per-minute", "100000", "--burst", "1000"],
            stdout=out, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL, start_new_session=True)
    private(os.path.join(play, "host.pid"), str(process.pid))
    for _ in range(600):
        if process.poll() is not None:
            fail("the host stopped at once; see %s (is port %d taken?)" % (log, config["port"]))
        for role in ("admin", "spectator"):
            found = re.search(role + r":(\w+)", open(log).read())
            if found:
                config[role] = found.group(1)
        if "admin" in config:
            try:
                request(config, "/api/admin/campaigns", config["admin"])
                break
            except (urllib.error.URLError, ConnectionError):
                pass
        time.sleep(0.1)
    else:
        fail("the host did not answer within a minute; see " + log)
    store(play, config)


def stop(play):
    pid = running(play)
    if pid:
        os.kill(pid, signal.SIGTERM)
        for _ in range(100):
            if not running(play):
                break
            time.sleep(0.1)
        else:
            os.kill(pid, signal.SIGKILL)
    return pid


def environment(play, config):
    seat = os.path.join(play, "seat.token")
    private(seat, config["seatToken"])
    values = {"IC2_MCP_URL": "http://127.0.0.1:%d/mcp" % config["port"], "IC2_SEAT_TOKEN_FILE": seat,
              "IC2_MCP_LOG": os.path.join(play, "calls.jsonl"), "IC2_CAMPAIGN": config["campaignId"],
              "IC2_MAP_CACHE": os.path.join(play, "map.json")}
    path = os.path.join(play, "env.sh")
    private(path, "".join("export %s=%s\n" % (name, shlex.quote(value)) for name, value in values.items()))
    if not os.path.exists(values["IC2_MAP_CACHE"]):
        shown = subprocess.run([sys.executable, os.path.join(HERE, "mcp.py"), "read", "ic2://campaign/%s/map" % config["campaignId"]],
                               env=dict(os.environ, **values), capture_output=True, text=True, check=True).stdout
        private(values["IC2_MAP_CACHE"], shown)
    print("source %s && python3 %s resume" % (shlex.quote(path), shlex.quote(os.path.join(HERE, "mcp.py"))))


def report(play, config):
    recovery = request(config, "/api/admin/recovery", config["admin"])
    turns = request(config, "/api/admin/campaigns/%s/turns" % config["campaignId"], config["admin"])
    issues = [issue["message"] for issue in recovery["issues"] if issue["campaignId"] == config["campaignId"]]
    seat = next(seat for seat in turns["seats"] if seat["nationId"] == config["seat"])
    info = next(c for c in request(config, "/api/admin/campaigns", config["admin"]) if c["campaignId"] == config["campaignId"])
    print("host up, campaign %s: turn %d, seq %d, %s is %s%s; recovery issues: %s" % (
        config["campaignId"], info["turnIndex"], turns["seq"], config["seat"],
        seat["phase"], ", game over" if turns["isGameOver"] else "", "; ".join(issues) or "none"))


def new(args):
    config = make(args.play, args.port)
    start(args.play, config)
    created = request(config, "/api/admin/campaigns", config["admin"], {
        "scenarioId": args.scenario, "seed": args.seed, "battles": args.battles, "seats": {args.seat: "llm"}, "llmTurnTimeoutSeconds": None})
    config.update(seat=args.seat, campaignId=created["campaign"]["campaignId"], seatToken=created["seatTokens"][args.seat])
    store(args.play, config)
    report(args.play, config)
    environment(args.play, config)


def up(args):
    config = load(args.play)
    start(args.play, config)
    if config["campaignId"] not in [c["campaignId"] for c in request(config, "/api/admin/campaigns", config["admin"])]:
        fail("the host could not reopen the campaign: %s" % json.dumps(request(config, "/api/admin/recovery", config["admin"])["issues"]))
    report(args.play, config)
    environment(args.play, config)


def down(args):
    print("host stopped" if stop(args.play) else "no host was running")


def status(args):
    config = load(args.play)
    if not running(args.play):
        sys.exit("host down; start it with: play.py up " + args.play)
    report(args.play, config)


def save(args):
    config = load(args.play)
    folder = os.path.join(args.play, "host", "campaigns", config["campaignId"])
    record = json.load(open(os.path.join(folder, "campaign.json")))
    if record.get("openingSavePath"):
        fail("this campaign was opened from a save file; its record alone does not hold the opening.")
    del record["tokenHashes"]
    record["seat"] = config["seat"]
    journal = open(os.path.join(folder, "journal.jsonl"), "rb").read()
    journal = journal[:journal.rfind(b"\n") + 1]
    os.makedirs(args.run, exist_ok=True)
    for name, data in (("journal.jsonl", journal), ("campaign.json", (json.dumps(record, indent=1) + "\n").encode())):
        path = os.path.join(args.run, name)
        with open(path + ".tmp", "wb") as file:
            file.write(data)
        os.replace(path + ".tmp", path)
    if os.path.exists(os.path.join(args.play, "calls.jsonl")):
        shutil.copyfile(os.path.join(args.play, "calls.jsonl"), os.path.join(args.run, "calls.jsonl"))
    last = json.loads(journal.splitlines()[-1])
    print("saved %d journal entries to %s; last seq %d, state %s" % (len(journal.splitlines()), args.run, last["seq"], last["stateHash"]))


def restore(args):
    record = json.load(open(os.path.join(args.run, "campaign.json")))
    config = make(args.play, args.port)
    seat = record.pop("seat")
    config.update(seat=seat, campaignId=record["campaignId"], seatToken=secrets.token_hex(32))
    folder = os.path.join(args.play, "host", "campaigns", record["campaignId"])
    os.makedirs(os.path.join(folder, "checkpoints"))
    engine = hashlib.sha256(open(os.path.join(os.path.dirname(SERVER), "IC2.Engine.dll"), "rb").read()).hexdigest()
    if engine != record["engineHash"]:
        print("note: another build of the engine wrote this record. The host replays the whole journal and opens the campaign only if "
              "every state hash matches.")
        record["engineHash"] = engine
    record["tokenHashes"] = {seat: hashlib.sha256(config["seatToken"].encode()).hexdigest()}
    private(os.path.join(folder, "campaign.json"), json.dumps(record))
    shutil.copyfile(os.path.join(args.run, "journal.jsonl"), os.path.join(folder, "journal.jsonl"))
    if os.path.exists(os.path.join(args.run, "calls.jsonl")):
        shutil.copyfile(os.path.join(args.run, "calls.jsonl"), os.path.join(args.play, "calls.jsonl"))
    store(args.play, config)
    up(args)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    for name, action, places in (("new", new, ["play"]), ("up", up, ["play"]), ("down", down, ["play"]), ("status", status, ["play"]),
                                 ("save", save, ["play", "run"]), ("restore", restore, ["run", "play"])):
        command = commands.add_parser(name)
        command.set_defaults(action=action)
        for place in places:
            command.add_argument(place, type=os.path.abspath)
        if name in ("new", "restore"):
            command.add_argument("--port", type=int, default=5173)
        if name == "new":
            command.add_argument("--seat", required=True)
            command.add_argument("--scenario", default="classical-mediterranean")
            command.add_argument("--seed", type=int, default=270)
            command.add_argument("--battles", choices=("instant", "tactical"), default="instant")
    args = parser.parse_args()
    args.action(args)


if __name__ == "__main__":
    main()
