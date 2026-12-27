from summarize import *
import math

d = [r for r in deaths if diag(r) and r["cause"] == "caught"]
print(
    "adjacent, no partner, within11, fresh0",
    sum(r["nearest"] == "1" for r in d),
    sum(r["nearest"] == "-1" for r in d),
    sum(0 < int(r["nearest"] or -1) <= 11 for r in d),
    sum(r["openingMoves"] == "0" for r in d),
)
print(
    "unflagged enemy counts",
    co.Counter(r["nearby"] for r in d if r["group"] == "unflagged"),
)
print(
    "desert no threat",
    sum(r["men"] for r in deserts if diag(r) and r["nearby"] == "0"),
    sum(diag(r) for r in deserts),
)
print(
    "unique attackers",
    all(
        r["attacks"] == len(set(x.split("@")[0] for x in r["chain"].split("|")))
        for r in d
    ),
)
print(
    "offensive missing snapshot",
    sum(diag(r) and r["cause"] == "offensive" and not r["endTurn"] for r in deaths),
)
keys = ["won", "near", "lost", "cities", "caughtDeaths"]
c = {
    (r["nation"], r["seed"], r["arm"]): r for r in runs if r["sample"] == "confirmation"
}
if c:
    a = next((x for x in plan["arms"] if any(k[2] == x for k in c)), None)
    diffs = []
    pairs = co.Counter()
    for n, seeds in plan["seeds"].items():
        q = [
            (c[n, str(s), "base"], c[n, str(s), a])
            for s in seeds[2:]
            if (n, str(s), "base") in c and (n, str(s), a) in c
        ]
        if not q:
            continue
        for x, y in q:
            diffs.append(y["cities"] - x["cities"])
            pairs[x["won"], y["won"]] += 1
        print(
            n,
            *[f"{sum(x[k] for x,y in q)}/{sum(y[k] for x,y in q)}" for k in keys],
            *[f"{x['cities']}/{y['cities']}" for x, y in q],
        )
    if len(diffs) > 1:
        print(
            "pairs",
            pairs,
            "mean",
            st.mean(diffs),
            "margin",
            2.04 * st.stdev(diffs) / math.sqrt(len(diffs)),
            co.Counter((x > 0) - (x < 0) for x in diffs),
        )
