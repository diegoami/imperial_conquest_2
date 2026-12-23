#!/usr/bin/env python3
"""Thin MCP client (Streamable HTTP) for a single seat. Forwards calls; decides nothing.

  mcp.py call <tool> ['<json args>']          one tool call, full structured result printed
  mcp.py read <resource uri>                  one resource read
  mcp.py list                                 tools/list
  mcp.py siege <army> <city> <request_id>     HTTP seat order besiege-city (the MCP attack tool cannot)
  mcp.py run                                  JSON lines on stdin: {"tool":..,"arguments":{..}}
Env: IC2_MCP_URL, IC2_SEAT_TOKEN_FILE, IC2_MCP_LOG (jsonl, one record per HTTP exchange).
--quiet prints only accepted/code/message for orders; --fmt prints a compact view of known reads.
Every record holds the bytes sent, received and printed, so context cost can be measured.
"""
import hashlib, json, os, sys, time, urllib.request

URL = os.environ.get("IC2_MCP_URL", "http://127.0.0.1:5173/mcp")
TOKEN = open(os.environ["IC2_SEAT_TOKEN_FILE"]).read().strip()
LOG = os.environ["IC2_MCP_LOG"]
SESSION = os.environ["IC2_SEAT_TOKEN_FILE"] + ".session"
ORDERS = {"move_unit", "attack", "army_order", "fleet_order", "supply_order", "city_order",
          "recruitment_order", "diplomacy_order", "set_tax", "end_turn", "battle_order"}


def post(payload, session=None):
    body = json.dumps(payload).encode()
    headers = {"Authorization": "Bearer " + TOKEN, "Content-Type": "application/json",
               "Accept": "application/json, text/event-stream", "MCP-Protocol-Version": "2025-06-18"}
    if session:
        headers["Mcp-Session-Id"] = session
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    for _ in range(20):
        try:
            with opener.open(urllib.request.Request(URL, body, headers), timeout=300) as r:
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


def http_order(verb, arguments, request_id):
    """The seat HTTP API's order endpoint: only for verbs the MCP tools cannot reach (#2184)."""
    body = json.dumps({"verb": verb, "arguments": arguments, "request_id": request_id}).encode()
    campaign = os.environ["IC2_CAMPAIGN"]
    url = URL.rsplit("/", 1)[0] + "/api/campaigns/" + campaign + "/orders"
    start = time.time()
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    req = urllib.request.Request(url, body, {"Authorization": "Bearer " + TOKEN, "Content-Type": "application/json"})
    with opener.open(req, timeout=300) as r:
        raw = r.read()
    data = json.loads(raw)
    shown = "%s %s %s\n  %s" % (verb, json.dumps(arguments, separators=(",", ":")),
                                "OK" if data.get("accepted") else "REFUSED %s: %s" % (data.get("code"), data.get("message")),
                                "\n  ".join(data.get("lines") or []))
    log({"method": "http/order", "tool": verb, "arguments": dict(arguments, request_id=request_id),
         "sent": len(body), "received": len(raw), "ms": round((time.time() - start) * 1000, 1),
         "result": data, "printed": len(shown)})
    return data, shown


def main():
    args = [a for a in sys.argv[1:] if a != "--fmt"]
    fmt = None
    if "--fmt" in sys.argv:
        import views
        fmt = views.render
    if args[0] == "siege":
        print(http_order("besiege-city", {"army_id": args[1], "city_id": args[2]}, args[3])[1])
    elif args[0] == "call":
        print(call(args[1], json.loads(args[2]) if len(args) > 2 else {}, fmt)[1])
    elif args[0] == "run":
        for line in sys.stdin:
            if line.strip():
                item = json.loads(line)
                print(call(item["tool"], item.get("arguments", {}), fmt)[1])
    else:
        method, params = ("tools/list", {}) if args[0] == "list" else ("resources/read", {"uri": args[1]})
        message, out, inn, ms = rpc(method, params)
        shown = json.dumps(message.get("result", message))
        log({"method": method, "params": params, "sent": out, "received": inn, "ms": ms, "printed": len(shown)})
        print(shown)


if __name__ == "__main__":
    main()
