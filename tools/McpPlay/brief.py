#!/usr/bin/env python3
"""brief.py: the start-of-turn reads (status, armies, nations, cities, own nation, events), printed
as what changed since the last briefing. The reads are ordinary seat tools; the diff is local."""
import json, os
import mcp

CACHE = os.environ["IC2_SEAT_TOKEN_FILE"] + ".brief.json"


def read(tool, args=None):
    return mcp.call(tool, args or {}, fmt=lambda t, d: "")[0]


def main():
    old = json.load(open(CACHE)) if os.path.exists(CACHE) else {"cities": {}, "armies": {}, "nations": {}, "seq": 0}
    status = read("get_status")
    you, cal = status["you"], status["calendar"]
    nations = {n["id"]: n for n in read("list_nations")["nations"]}
    cities = {c["id"]: c for c in read("list_cities")["cities"]}
    armies = {a["id"]: a for a in read("list_armies")["armies"]}
    fleets = read("list_fleets")["fleets"]
    own = read("get_nation", {"nation": you["nationId"]})
    events = read("get_events", {"since_seq": old["seq"]})
    me = you["nationId"]
    print("== turn %d  wk%d season%d %dBC  $%d unity %d tax %d%% cities %d seq %d" % (
        cal["turnIndex"], cal["week"], cal["season"], cal["yearBc"], you["treasury"], you["unity"],
        you["taxRatePercent"], you["cities"], status["seq"]))
    print("income tax %d trade %d | upkeep city %d slots %d regulars %d mercs %d ships %d" % (
        own["taxIncome"], own["tradeIncome"], own["cityAndWealthUpkeep"], own["recruitmentSlotUpkeep"],
        own["regularsUpkeep"], own["mercenariesPay"], own["shipUpkeep"]))
    print("relations: " + " ".join("%s=%s" % (r["nationId"], r["relation"]) for r in own["relations"] if r["relation"] != "peace"))
    print("training: " + " ".join("%d:%s:%d(%d)" % (s["slotIndex"], s["unitTypeId"][:2] if s["unitTypeId"] != "archers" else "ar", s["troops"], s["stateCode"]) for s in own["training"]))
    if status["decisions"]:
        print("DECISIONS:", json.dumps(status["decisions"]))
    for c in cities.values():
        before = old["cities"].get(c["id"])
        if before and before != c["owner"]:
            print("city %s %s -> %s (%d,%d)" % (c["id"], before, c["owner"], c["x"], c["y"]))
    print("nations: " + " ".join("%s:%dc/%da/u%d%s" % (n["id"], n["cities"], n["armies"], n["unity"], "X" if n["eliminated"] else "") for n in nations.values()))
    mine = [a for a in armies.values() if a["nation"] == me]
    for a in armies.values():
        near = min((max(abs(a["x"] - m["x"]), abs(a["y"] - m["y"])) for m in mine), default=999)
        if a["nation"] == me or near <= 25:
            print("%s %s %d,%d mv%d mor%d tr%d u%d sup%d $%d%s" % (
                a["id"], a["nation"], a["x"], a["y"], a["moves"], a["morale"], a["troops"], a["units"],
                a["supplyTons"], a["money"], "" if a["nation"] == me else " (%d away)" % near))
    for f in fleets:
        if f.get("nation") == me:
            print("fleet", json.dumps(f, separators=(",", ":")))
    for e in events.get("events", []):
        if e.get("kind") in ("news", "ai.turn-decided", "calendar.seat-handoff-requested", "movement.army-moved", "economy.army-supply-purchased", "recruitment.recruit-mobilized"):
            continue  # what I did myself, or repeated in news
        print("event", json.dumps(e, separators=(",", ":"))[:300])
    texts = [n if isinstance(n, str) else n.get("text", json.dumps(n)) for n in events.get("news", [])]
    seen = list(old.get("news", []))
    for text in texts:  # get_events repeats the whole news log; show only unseen lines
        if text in seen:
            seen.remove(text)
        elif text.strip():
            print("news", text)
    json.dump({"cities": {k: c["owner"] for k, c in cities.items()}, "seq": events.get("nextSeq", status["seq"]), "news": texts}, open(CACHE, "w"))
    old_path = os.path.join(os.path.dirname(CACHE), "cities.json")
    json.dump({"cities": list(cities.values())}, open(old_path, "w"))


if __name__ == "__main__":
    main()
