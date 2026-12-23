"""Compact one-line-per-item rendering of seat read results. Drops nothing a decision needs."""


def render(tool, d):
    if not isinstance(d, dict):
        return None
    if tool == "list_cities":
        rows = ["id owner x,y pop fort sup loy [C=capital] [g=garrison]"]
        for c in d["cities"]:
            rows.append("%s %s %d,%d p%d f%d s%d l%d%s%s" % (
                c["id"], c["owner"], c["x"], c["y"], c["populationThousands"], c["fortificationCode"],
                c["supplyTons"], c["loyalty"], " C" if c["capital"] else "",
                " g%d" % c["garrison"] if c["garrison"] else ""))
        return "\n".join(rows)
    if tool == "list_armies":
        return "\n".join("%s %s %d,%d mv%d mor%d tr%d u%d sup%d $%d%s" % (
            a["id"], a["nation"], a["x"], a["y"], a["moves"], a["morale"], a["troops"], a["units"],
            a["supplyTons"], a["money"], " aboard " + str(a["aboardFleetId"]) if a["aboard"] else "")
            for a in d["armies"]) or "(no armies)"
    if tool == "list_nations":
        return "\n".join("%s c%d a%d f%d $%d u%d %s%s" % (
            n["id"], n["cities"], n["armies"], n["fleets"], n["treasury"], n["unity"], n["relationToYou"],
            " ELIMINATED" if n["eliminated"] else "") for n in d["nations"])
    return None
