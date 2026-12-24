#!/usr/bin/env python3
"""brief.py: the start-of-turn reads, printed. Facts only: the digest of what happened since the last turn, the seat's own
position, and the armies near it. The city table is kept beside the token file and refreshed with changed_since_seq, so a turn
costs a few rows and not the whole list; it is read whole when the file is missing. The supply in kept rows can be old."""
import json, os
import mcp

CACHE = os.environ["IC2_SEAT_TOKEN_FILE"] + ".cities.json"


def read(tool, args=None):
    return mcp.call(tool, args or {}, fmt=lambda t, d: "")[0]


def cities():
    kept = json.load(open(CACHE)) if os.path.exists(CACHE) else {"rows": {}}
    since = {"changed_since_seq": kept["seq"]} if "seq" in kept else {}
    table = read("list_cities", dict(compact=True, **since))
    changed = {row.split(",", 1)[0]: row for row in table["rows"]}
    kept = {"seq": table["seq"], "columns": table["columns"], "rows": {**kept["rows"], **changed}}
    with open(CACHE + ".tmp", "w") as file:
        json.dump(kept, file)
    os.replace(CACHE + ".tmp", CACHE)
    return kept, changed


def main():
    status = read("get_status")
    you, cal = status["you"], status["calendar"]
    me = you["nationId"]
    digest = read("get_turn_digest")
    table, changed = cities()
    nations = read("list_nations")["nations"]
    armies = read("list_armies")["armies"]
    fleets = read("list_fleets")["fleets"]
    own = read("get_nation", {"nation": me, "include_mercenaries": False})
    print("== turn %d  wk%d season%d %dBC  $%d unity %d tax %d%% cities %d seq %d" % (
        cal["turnIndex"], cal["week"], cal["season"], cal["yearBc"], you["treasury"], you["unity"],
        you["taxRatePercent"], you["cities"], status["seq"]))
    print("since your last turn: $%+d unity %+d cities %+d" % tuple(digest[k]["to"] - digest[k]["from"] for k in ("treasury", "unity", "citiesHeld")))
    for city in digest["cityOwners"]:
        print("city %(cityId)s %(from)s -> %(to)s" % city)
    for battle in digest["battles"]:
        print("battle %(kind)s %(attackerId)s (%(attackerNationId)s) %(attackerPower)d against %(defenderId)s (%(defenderNationId)s) %(defenderPower)d: %(winnerNationId)s won" % battle)
    for kind in ("armies", "fleets"):
        for change in digest[kind]:
            shown = ["%(x)d,%(y)d size%(size)d condition%(condition)d" % side if side else "none" for side in (change["from"], change["to"])]
            print("%s %s: %s -> %s" % (kind, change["id"], *shown))
    for relation in digest["relations"]:
        print("relation %(nationId)s %(from)s -> %(to)s" % relation)
    for text in digest["news"]:
        print("news", text)
    print("income tax %d trade %d | upkeep city %d slots %d regulars %d mercs %d ships %d" % (
        own["taxIncome"], own["tradeIncome"], own["cityAndWealthUpkeep"], own["recruitmentSlotUpkeep"],
        own["regularsUpkeep"], own["mercenariesPay"], own["shipUpkeep"]))
    print("relations: " + " ".join("%s=%s" % (r["nationId"], r["relation"]) for r in own["relations"] if r["relation"] != "peace"))
    for s in own["training"]:
        print("slot %d %s %d at %s: %s" % (
            s["slotIndex"], s["unitTypeId"], s["troops"], s["cityId"],
            ("ready, joins " + s["joinsArmyId"] if s["joinsArmyId"] else "ready, needs an unused new_army_id") if s["ready"]
            else "%d of %d" % (s["stateCode"], s["readyAtStateCode"])))
    if status["decisions"]:
        print("DECISIONS:", json.dumps(status["decisions"]))
    print("nations: " + " ".join("%s:%dc/%da/u%d%s" % (n["id"], n["cities"], n["armies"], n["unity"], "X" if n["eliminated"] else "") for n in nations))
    mine = [a for a in armies if a["nation"] == me]
    for a in armies:
        near = min((max(abs(a["x"] - m["x"]), abs(a["y"] - m["y"])) for m in mine), default=999)
        if a["nation"] == me or near <= 25:
            print("%s %s %d,%d mv%d mor%d tr%d u%d field%d siege%s sup%d $%d%s" % (
                a["id"], a["nation"], a["x"], a["y"], a["moves"], a["morale"], a["troops"], a["units"], a["fieldStrength"], a["siegeStrength"],
                a["supplyTons"], a["money"], "" if a["nation"] == me else " (%d away)" % near))
    for f in fleets:
        if f["nation"] == me:
            print("fleet", json.dumps(f, separators=(",", ":")))
    if len(changed) < len(table["rows"]):
        print("changed cities: " + table["columns"])
        for row in changed.values():
            print(" ", row)
    print("%d cities kept in %s" % (len(table["rows"]), CACHE))


if __name__ == "__main__":
    main()
