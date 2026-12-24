#!/usr/bin/env python3
"""smoke.py: checks launch, resume and exactly-once play against a real host, in under a minute. Needs only the build:

  dotnet build IC2.sln --nologo -v q && python3 tools/McpPlay/smoke.py

It uses a temporary directory and a free port, stops only its own host, and exits non-zero at the first failed check.
"""
import json, os, shutil, signal, socket, subprocess, sys, tempfile, time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = tempfile.mkdtemp(prefix="ic2-smoke-")
PLAY = os.path.join(ROOT, "play")
with socket.socket() as free:
    free.bind(("127.0.0.1", 0))
    PORT = free.getsockname()[1]


def tool(script, *args, code=0, env=None):
    done = subprocess.run([sys.executable, os.path.join(HERE, script), *args], capture_output=True, text=True, env=env)
    assert done.returncode == code, "%s %s: exit %d\n%s%s" % (script, args, done.returncode, done.stdout, done.stderr)
    return done.stdout


def check(name, true, detail=""):
    print(("ok    " if true else "FAIL  ") + name, detail if not true else "")
    if not true:
        raise SystemExit(1)


def raw(name, arguments):
    """Sends a tool call as the client does and returns the open socket without reading any answer."""
    body = json.dumps({"jsonrpc": "2.0", "id": 9, "method": "tools/call", "params": {"name": name, "arguments": arguments}})
    line = socket.create_connection(("127.0.0.1", PORT))
    line.sendall(("POST /mcp HTTP/1.1\r\nHost: 127.0.0.1\r\nAuthorization: Bearer %s\r\nContent-Type: application/json\r\n"
                  "Accept: application/json, text/event-stream\r\nMCP-Protocol-Version: 2025-06-18\r\nMcp-Session-Id: %s\r\n"
                  "Content-Length: %d\r\n\r\n%s" % (mcp.TOKEN, mcp.session(), len(body), body)).encode())
    return line


def journal(folder=None):
    path = os.path.join(folder or PLAY, "host", "campaigns", config["campaignId"], "journal.jsonl")
    return [json.loads(line) for line in open(path) if line.endswith("\n")]


def given(key):
    return [entry for entry in journal() if entry["requestId"] == key and entry["kind"] == "order"]


def until(what, condition):
    for _ in range(400):
        if condition():
            return
        time.sleep(0.02)
    check(what, False, "timed out")


def kill_host():
    os.kill(play.running(PLAY), signal.SIGKILL)
    until("the host is gone", lambda: play.running(PLAY) is None)


def read(name, **arguments):
    return mcp.call(name, arguments)[0]


def order(name, **arguments):
    return mcp.order(name, arguments)[0]


def exactly_once():
    opening = read("get_status")
    refused = order("attack", attacker_id="army-4", target_id="antioch", request_id="r1")
    after = read("get_status")
    check("a refused order says why and changes nothing", not refused["accepted"] and refused["code"].startswith("battle.")
          and opening["you"] == after["you"], refused)
    check("an unknown id is refused before the journal", order("attack", attacker_id="army-4", target_id="nowhere", request_id="r2")["code"] == "invalid_arguments"
          and not read("get_my_orders", request_id="r2")["orders"])

    # 1. The client disconnects before it reads the answer.
    raw("set_tax", {"rate": 11, "request_id": "cut"}).close()
    time.sleep(0.5)
    first = order("set_tax", rate=11, request_id="cut")
    check("client disconnect: sent again with the same request_id, the order exists once", first["accepted"] and len(given("cut")) == 1, first)
    check("a key used for another order is not sent", order("set_tax", rate=12, request_id="cut")["code"] == "request_id_reused")

    # 2. The host dies after it executed the end of the turn and before anyone read the answer.
    turn = read("get_status")["calendar"]["turnIndex"]
    mcp.log({"method": "intent", "tool": "end_turn", "arguments": {"request_id": "end-0"}})
    line = raw("end_turn", {"request_id": "end-0"})
    until("the end of the turn is in the journal", lambda: given("end-0"))
    kill_host()
    line.close()
    env = dict(os.environ, IC2_MCP_RETRY_SECONDS="0.5")
    tool("mcp.py", "call", "set_tax", '{"rate":12,"request_id":"down"}', code=3, env=env)
    check("up after a kill", "recovery issues: none" in tool("play.py", "up", PLAY))
    told = tool("mcp.py", "resume")
    check("ambiguous answer: resume says the lost end_turn was executed", "the host executed it once" in told and "end-0" in told, told)
    check("ambiguous answer: resume says the order sent to a dead host was not", "has not executed it: set_tax" in told, told)
    check("resume itself gives no order", not given("down"))
    again = order("end_turn", request_id="end-0")
    check("the lost end_turn sent again returns the first answer and ends no second turn",
          again["accepted"] and len(given("end-0")) == 1 and read("get_status")["calendar"]["turnIndex"] == turn + 1, again)
    check("the order the host never received executes once when sent", order("set_tax", rate=12, request_id="down")["accepted"]
          and order("set_tax", rate=12, request_id="down")["seq"] == given("down")[0]["seq"] and len(given("down")) == 1)


def turn_boundary():
    order("end_turn", request_id="end-1")
    views = lambda: [read("get_status"), read("get_turn_digest"), read("list_cities", compact=True), read("list_armies"), read("get_my_orders")]
    before = views()
    kill_host()
    tool("play.py", "up", PLAY)
    check("host restart at a turn boundary: status, digest, cities, armies and orders are the same", views() == before)
    check("the old MCP session was replaced without the player noticing", order("set_tax", rate=13, request_id="t2-1")["accepted"])


def another_machine():
    run, other = os.path.join(ROOT, "run"), os.path.join(ROOT, "other")
    tool("play.py", "save", PLAY, run)
    text = "".join(open(os.path.join(run, name)).read() for name in os.listdir(run))
    check("the saved record holds no token", not any(config[name] in text for name in ("admin", "spectator", "seatToken")) and "tokenHashes" not in text)
    before = [read("get_status"), read("get_turn_digest"), read("get_my_orders")]
    tool("play.py", "down", PLAY)
    said = tool("play.py", "restore", run, other, "--port", str(PORT))
    seat(open(os.path.join(other, "seat.token")).read(), os.path.join(other, "s"))
    check("a record restored elsewhere stands where it was saved", "issues: none" in said
          and [read("get_status"), read("get_turn_digest"), read("get_my_orders")] == before, said)
    check("and plays on", order("end_turn", request_id="end-2")["accepted"])
    tool("play.py", "down", other)
    tool("play.py", "up", PLAY)


def seat(token, session):
    mcp.TOKEN, mcp.SESSION = token, session


def create(scenario, **seats):
    made = play.request(config, "/api/admin/campaigns", config["admin"], {
        "scenarioId": scenario, "seed": 1, "battles": "instant", "seats": seats, "llmTurnTimeoutSeconds": None})
    return made["campaign"]["campaignId"], {nation: (made["seatTokens"][nation], os.path.join(ROOT, nation + ".session")) for nation in seats}


def go(army, x, y):
    """One move toward a tile, as far as the compact plan reaches."""
    tiles = [(int(tile.split("/")[0]), int(row.split(": ")[0])) for row in read("plan_moves", unit_id=army["id"], compact=True)["value"]["rows"]
             for tile in row.split(": ")[1].split(" ")]
    if tiles:
        at = min(tiles, key=lambda t: max(abs(t[0] - x), abs(t[1] - y)))
        order("move_unit", unit_id=army["id"], x=at[0], y=at[1])


def conquer(seats, winner, loser, city):
    """`winner` trains recruits into its army until the reads say it is stronger than the only city of `loser`, marches there and
    takes it; `loser` only ends its turns. Returns whether the city fell and whether recruits joined."""
    strong, weak = seats[winner], seats[loser]
    fell = marching = joined = False
    for turn in range(40):
        seat(*strong)
        status = read("get_status")
        if status["activeNationId"] == winner:
            army = max(read("list_armies", nation=winner)["armies"], key=lambda a: a["siegeStrength"])
            home = read("get_city", city_id=status["you"]["capitalCityId"])["city"]
            target = read("get_city", city_id=city)
            x, y = target["city"]["x"], target["city"]["y"]
            marching = marching or army["siegeStrength"] > target["defenceStrength"] * 1.2
            if not marching:
                if max(abs(army["x"] - home["x"]), abs(army["y"] - home["y"])) > 1:
                    go(army, home["x"], home["y"])
                else:
                    order("supply_order", verb="buy", arguments={"army_id": army["id"], "city_id": home["id"], "tons": 100})
                while True:
                    ready = [slot for slot in read("get_nation", nation=winner, include_mercenaries=False)["training"]
                             if slot["ready"] and slot["joinsArmyId"] == army["id"]]
                    if not ready or not order("recruitment_order", verb="mobilize", arguments={"slot": ready[0]["slotIndex"], "new_army_id": "unused"})["accepted"]:
                        break
                    joined = True
                quote = next(q for q in read("get_city_orders", city_id=home["id"])["value"]["recruit"] if q["unitTypeId"] == "light_infantry")
                if not quote["refusal"] and quote["costForMax"] < status["you"]["treasury"]:
                    order("city_order", verb="recruit-standing", arguments={"city_id": home["id"], "unit_type_id": "light_infantry", "troops": quote["maxTroops"]})
            elif max(abs(army["x"] - x), abs(army["y"] - y)) > 1:
                go(army, x, y)
            else:
                shown = next(o for o in read("check_attack", attacker_id=army["id"])["value"]["options"] if o["targetId"] == city)
                result = order("attack", attacker_id=army["id"], target_id=city)
                if result["accepted"]:
                    fell = read("get_city", city_id=city)["city"]["owner"] == winner
                    check("the siege ended as the shown strengths said (%d against %d)" % (shown["attackerStrength"], shown["defenderStrength"]),
                          fell == (shown["attackerStrength"] > shown["defenderStrength"]))
                    break
            order("end_turn")
        seat(*weak)
        if read("get_status")["activeNationId"] == loser:
            order("end_turn")
    return fell, joined


def fallen_seat():
    campaign, seats = create("india-185bc", indo_greek="llm", audumbara="llm")
    fell, joined = conquer(seats, "indo_greek", "audumbara", "audumbara")
    check("recruits joined the army that get_nation named", joined)
    seat(*seats["audumbara"])
    digest = read("get_turn_digest")
    check("a fallen seat: await_turn and orders say so", fell and read("await_turn", seconds=1)["state"] == "fallen"
          and order("end_turn")["code"] == "seat_fallen", (fell, read("await_turn", seconds=1)))
    check("a fallen seat's digest shows how", digest["citiesHeld"]["to"] == 0 and not digest["complete"]
          and any(c["cityId"] == "audumbara" and c["to"] == "indo_greek" for c in digest["cityOwners"]) and digest["battles"], digest)
    seat(*seats["indo_greek"])
    check("the other seat plays on", order("end_turn")["accepted"])


def finished_game():
    """A small duel to its last year: the game ends for a seat that only ends its turns."""
    campaign, seats = create("example-tiny-duel", **{"north-realm": "llm"})
    seat(*seats["north-realm"])
    key, last = 0, {"accepted": True}
    while last["accepted"] and key < 600:
        key += 1
        last = read("end_turn", request_id="y%d" % key)
    status = read("get_status")
    check("a finished game (turn %d): status, await_turn and orders say so" % status["calendar"]["turnIndex"], status["isGameOver"]
          and read("await_turn", seconds=1)["state"] == "game_over" and last["code"] == "game_over", last)
    check("a finished game still answers reads and earlier keys", read("get_turn_digest") is not None
          and read("list_cities", compact=True)["rows"] and read("end_turn", request_id="y1")["accepted"])


try:
    started = time.time()
    tool("play.py", "new", PLAY, "--seat", "seleucid", "--port", str(PORT))
    for line in open(os.path.join(PLAY, "env.sh")):
        name, value = line.removeprefix("export ").strip().split("=", 1)
        os.environ[name] = value
    sys.path.insert(0, HERE)
    import mcp, play
    config = play.load(PLAY)
    main_seat = (mcp.TOKEN, mcp.SESSION)
    exactly_once()
    turn_boundary()
    another_machine()
    fallen_seat()
    finished_game()
    print("all checks passed in %.0f s" % (time.time() - started))
finally:
    for name in ("play", "other"):
        if os.path.exists(os.path.join(ROOT, name)):
            subprocess.run([sys.executable, os.path.join(HERE, "play.py"), "down", os.path.join(ROOT, name)], stdout=subprocess.DEVNULL)
    shutil.rmtree(ROOT, ignore_errors=True)
