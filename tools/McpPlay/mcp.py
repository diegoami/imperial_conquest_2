#!/usr/bin/env python3
"""Thin MCP client (Streamable HTTP) for a single seat. Forwards calls; decides nothing.

  mcp.py call <tool> ['<json args>']          one tool call, full structured result printed
  mcp.py read <resource uri>                  one resource read
  mcp.py list                                 tools/list
  mcp.py run                                  JSON lines on stdin: {"tool":..,"arguments":{..}}
  mcp.py resume                               where am I: orders without an answer, status, this turn's orders, the digest
Env: IC2_MCP_URL, IC2_SEAT_TOKEN_FILE, IC2_MCP_LOG (jsonl, one record per HTTP exchange); play.py writes them to env.sh.
--fmt prints a compact view of known reads. Every record holds the bytes sent, received and printed.

Exactly once: an order is written to the log with its request_id before it is sent (one is made up when it has none). When the
connection breaks, the same call is sent again with the same request_id, so the host executes it at most once. When the host stays
away the order is left open (exit code 3), and `resume` asks the host what became of it; it never sends an order itself.
A request_id used before for another order is refused here, because the host would answer with the old order's result.
"""
import hashlib, http.client, json, os, sys, time, urllib.error, urllib.request, uuid

URL = os.environ.get("IC2_MCP_URL", "http://127.0.0.1:5173/mcp")
TOKEN = open(os.environ["IC2_SEAT_TOKEN_FILE"]).read().strip()
LOG = os.environ["IC2_MCP_LOG"]
RETRY_SECONDS = float(os.environ.get("IC2_MCP_RETRY_SECONDS", "20"))
SESSION = os.environ["IC2_SEAT_TOKEN_FILE"] + ".session"
ORDERS = {"move_unit", "attack", "army_order", "fleet_order", "supply_order", "city_order",
          "recruitment_order", "diplomacy_order", "set_tax", "end_turn", "battle_order"}


class NoAnswer(Exception):
    """The host did not answer, so whether it executed the call is unknown."""


def post(payload, session=None):
    """Sends one message; on a broken connection sends the very same message again until RETRY_SECONDS have passed."""
    deadline = time.time() + RETRY_SECONDS
    while True:
        try:
            return post_once(payload, session)
        except urllib.error.HTTPError:
            raise
        except (urllib.error.URLError, http.client.HTTPException, ConnectionError, TimeoutError) as error:
            log({"method": "no-answer", "error": type(error).__name__})
            if time.time() >= deadline:
                raise NoAnswer(str(error))
            time.sleep(0.5)


OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def post_once(payload, session):
    body = json.dumps(payload).encode()
    headers = {"Authorization": "Bearer " + TOKEN, "Content-Type": "application/json",
               "Accept": "application/json, text/event-stream", "MCP-Protocol-Version": "2025-06-18"}
    if session:
        headers["Mcp-Session-Id"] = session
    for _ in range(20):
        try:
            with OPENER.open(urllib.request.Request(URL, body, headers), timeout=300) as r:
                raw, sid = r.read(), r.headers.get("Mcp-Session-Id")
            break
        except urllib.error.HTTPError as e:
            if e.code != 429:
                raise
            log({"method": "http429"})
            time.sleep(float(e.headers.get("Retry-After", "1")))
    text = raw.decode()
    message = None
    if text.lstrip().startswith(("event:", "data:", "id:")):
        for line in text.splitlines():
            if line.startswith("data:") and line[5:].strip():
                message = json.loads(line[5:])
    elif text.strip():
        message = json.loads(text)
    return message, sid, len(body), len(raw)


def log(record):
    record["t"] = round(time.time(), 3)
    with open(LOG, "a") as f:
        f.write(json.dumps(record, separators=(",", ":")) + "\n")


def session():
    if os.path.exists(SESSION):
        return open(SESSION).read()
    _, sid, out, inn = post({"jsonrpc": "2.0", "id": 0, "method": "initialize", "params": {
        "protocolVersion": "2025-06-18", "capabilities": {},
        "clientInfo": {"name": "thin-client", "version": "1"}}})
    log({"method": "initialize", "sent": out, "received": inn})
    post({"jsonrpc": "2.0", "method": "notifications/initialized"}, sid)
    open(SESSION, "w").write(sid or "")
    return sid


def rpc(method, params):
    start = time.time()
    try:
        message, _, out, inn = post({"jsonrpc": "2.0", "id": 1, "method": method, "params": params}, session())
    except urllib.error.HTTPError as e:
        if e.code not in (400, 404):
            raise
        os.remove(SESSION)
        message, _, out, inn = post({"jsonrpc": "2.0", "id": 1, "method": method, "params": params}, session())
    return message, out, inn, round((time.time() - start) * 1000, 1)


def call(tool, arguments, fmt=None):
    message, out, inn, ms = rpc("tools/call", {"name": tool, "arguments": arguments})
    record = {"method": "tools/call", "tool": tool, "arguments": arguments, "sent": out,
              "received": inn, "ms": ms}
    if "error" in message:
        record["rpcError"] = message["error"]
        data, shown = message["error"], json.dumps(message["error"])
    else:
        result = message["result"]
        data = result.get("structuredContent")
        if data is None:
            data = result.get("content")
        record["isError"] = bool(result.get("isError"))
        blob = json.dumps(data, separators=(",", ":"))
        record["structuredBytes"] = len(blob)
        if tool in ORDERS:
            record["result"] = data
        elif result.get("isError"):
            record["result"] = data
        else:
            record["sha256"] = hashlib.sha256(blob.encode()).hexdigest()[:16]
        shown = None
        if tool in ORDERS and not result.get("isError"):
            shown = "%s %s %s%s" % (tool, json.dumps(arguments, separators=(",", ":")),
                                    "OK" if data.get("accepted") else "REFUSED " + str(data.get("code")),
                                    "" if data.get("accepted") else ": " + str(data.get("message")))
            lines = data.get("lines") or []
            if lines:
                shown += "\n  " + "\n  ".join(lines)
        elif fmt:
            shown = fmt(tool, data)
        if shown is None:
            shown = blob
    record["printed"] = len(shown)
    log(record)
    return data, shown


_seen = {"log": None, "at": 0, "orders": {}}


def orders_in_log():
    """request_id -> (tool, arguments, answered) of every order this log holds. Reads only what was added since the last call."""
    if _seen["log"] != LOG or not os.path.exists(LOG) or os.path.getsize(LOG) < _seen["at"]:
        _seen.update(log=LOG, at=0, orders={})
    found = _seen["orders"]
    if os.path.exists(LOG):
        with open(LOG, "rb") as file:
            file.seek(_seen["at"])
            data = file.read()
        data = data[:data.rfind(b"\n") + 1]
        _seen["at"] += len(data)
        for line in data.splitlines():
            try:
                record = json.loads(line)
            except ValueError:
                continue  # a line cut short by a crash
            arguments = record.get("arguments") or {}
            key = arguments.get("request_id")
            if not key or record.get("tool") not in ORDERS:
                continue
            answered = record["method"] in ("tools/call", "resolved") or found.get(key, (0, 0, False))[2]
            found[key] = (record["tool"], arguments, answered)
    return found


def order(tool, arguments, fmt=None):
    arguments = dict(arguments)
    key = arguments.setdefault("request_id", uuid.uuid4().hex[:12])
    before = orders_in_log().get(key)
    if before and before[:2] != (tool, arguments):
        shown = "NOT SENT: request_id %s was already used for %s %s" % (key, before[0], json.dumps(before[1], separators=(",", ":")))
        return {"accepted": False, "code": "request_id_reused", "message": shown}, shown
    log({"method": "intent", "tool": tool, "arguments": arguments})
    return call(tool, arguments, fmt)


def ask(tool, arguments, fmt=None):
    return order(tool, arguments, fmt) if tool in ORDERS else call(tool, arguments, fmt)


def resume():
    """Reads only. What the host knows decides; the log only says which answers never arrived."""
    for key, (tool, arguments, answered) in orders_in_log().items():
        if answered:
            continue
        found = call("get_my_orders", {"request_id": key})[0]["orders"]
        executed = [entry for entry in found if entry["executed"]]
        text = "%s %s" % (tool, json.dumps(arguments, separators=(",", ":")))
        if executed:
            entry = executed[-1]
            log({"method": "resolved", "tool": tool, "arguments": arguments, "result": entry})
            print("NO ANSWER ARRIVED, but the host executed it once (seq %d, %s): %s" % (
                entry["seq"], "accepted" if entry["accepted"] else "refused " + str(entry["code"]), text))
        else:
            print("NO ANSWER ARRIVED and the host has not executed it: %s\n  Send the same call with the same request_id if you still want it." % text)
    status = call("get_status", {})[0]
    you, calendar = status["you"], status["calendar"]
    fallen = any(seat["fallen"] for seat in status["seats"] if seat["nationId"] == you["nationId"])
    print("turn %d, seq %d: %s; %d cities, %d armies, treasury %d, unity %d" % (
        calendar["turnIndex"], status["seq"],
        "the game is over" if status["isGameOver"] else "your seat has fallen" if fallen else "a battle is open: get_battle" if status["battleOpen"]
        else "it is your turn" if status["activeNationId"] == you["nationId"] else "%s is active: await_turn" % status["activeNationId"],
        you["cities"], you["armies"], you["treasury"], you["unity"]))
    for decision in status["decisions"]:
        print("decision waiting:", json.dumps(decision))
    for entry in call("get_my_orders", {})[0]["orders"]:
        print("  given: seq %d %s %s [%s]" % (
            entry["seq"], "OK" if entry["accepted"] else "REFUSED " + str(entry["code"]), entry["line"] or entry["verb"], entry["requestId"]))
    print("digest:", call("get_turn_digest", {})[1])


def main():
    args = [a for a in sys.argv[1:] if a != "--fmt"]
    fmt = None
    if "--fmt" in sys.argv:
        import views
        fmt = views.render
    if args[0] == "resume":
        resume()
    elif args[0] == "call":
        print(ask(args[1], json.loads(args[2]) if len(args) > 2 else {}, fmt)[1])
    elif args[0] == "run":
        for line in sys.stdin:
            if line.strip():
                item = json.loads(line)
                print(ask(item["tool"], item.get("arguments", {}), fmt)[1])
    else:
        method, params = ("tools/list", {}) if args[0] == "list" else ("resources/read", {"uri": args[1]})
        message, out, inn, ms = rpc(method, params)
        shown = json.dumps(message.get("result", message))
        log({"method": method, "params": params, "sent": out, "received": inn, "ms": ms, "printed": len(shown)})
        print(shown)


if __name__ == "__main__":
    try:
        main()
    except NoAnswer as error:
        print("NO ANSWER from the host (%s). Bring it back (play.py up), then: mcp.py resume" % error, file=sys.stderr)
        sys.exit(3)
