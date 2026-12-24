#!/usr/bin/env python3
"""goto.py <unit_id> <x> <y> <request_id>: move one unit as far toward (x,y) as this turn allows.

The player picks the destination. This only does the tile arithmetic a GUI does for a click: a
shortest-path over the public terrain map and move costs, then one move_unit to the tile that
plan_moves says is reachable and closest to the goal. A fleet uses sea tiles.
"""
import heapq, json, os, sys
import mcp

COST = {".": 1, ",": 1, '"': 1, "^": 4, "~": 1}


def terrain():
    path = os.environ["IC2_MAP_CACHE"]
    doc = json.load(open(path))
    data = json.loads(doc["contents"][0]["text"])
    costs = {}
    names = dict(e.split(" ", 1) for e in data["legend"])
    for symbol, name in names.items():
        costs[symbol] = 4 if ("river" in name or "mount" in name) else 2 if "forest" in name else 3 if "rough" in name else 1
    return data["rows"], costs, names


def main(unit, x, y, request_id):
    rows, costs, names = terrain()
    fleet = "fleet" in unit
    sea = {s for s, n in names.items() if "sea" in n}
    dist = {(x, y): 0}
    queue = [(0, x, y)]
    while queue:
        d, cx, cy = heapq.heappop(queue)
        if d > dist[(cx, cy)]:
            continue
        step = costs.get(rows[cy][cx], 1)
        for dx in (-1, 0, 1):
            for dy in (-1, 0, 1):
                nx, ny = cx + dx, cy + dy
                if (dx or dy) and 0 <= ny < len(rows) and 0 <= nx < len(rows[0]):
                    if (rows[ny][nx] in sea) != fleet:
                        continue
                    nd = d + step
                    if nd < dist.get((nx, ny), 1 << 30):
                        dist[(nx, ny)] = nd
                        heapq.heappush(queue, (nd, nx, ny))
    data, _ = mcp.call("plan_moves", {"unit_id": unit})
    if data.get("refusal") or not data["value"]["tiles"]:
        print("no moves:", json.dumps(data.get("refusal")))
        return
    best = min(data["value"]["tiles"], key=lambda t: (dist.get((t["x"], t["y"]), 1 << 30), t["cost"]))
    _, shown = mcp.order("move_unit", {"unit_id": unit, "x": best["x"], "y": best["y"], "request_id": request_id})
    print(shown.split("\n")[0], "| remaining path cost", dist.get((best["x"], best["y"])))


if __name__ == "__main__":
    main(sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4])
