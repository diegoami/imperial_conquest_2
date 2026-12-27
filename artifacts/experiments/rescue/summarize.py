import os, csv, json, pathlib, statistics as st, collections as co

P = pathlib.Path
root = P(os.environ.get("OUTPUT", "rendered/rescue-runs"))
out = P("artifacts/experiments/rescue")
plan = json.loads((out / "plan.json").read_text())
runs = []
deaths = []
deserts = []
for path in sorted(root.glob("*.done")):
    a, n, s = path.stem.split("-")
    if int(s) not in plan["seeds"][n]:
        continue
    i = plan["seeds"][n].index(int(s))
    key = dict(
        sample=["screen", "diagnosis", "confirmation", "confirmation", "confirmation"][
            i
        ],
        nation=n,
        seed=s,
        arm=a,
    )
    v = json.loads(path.read_text())
    verified = ""
    if i >= 2 and v["winner"] == n:
        journal = path.with_name(path.stem + "-verify.orders")
        header, *steps, result = map(json.loads, journal.read_text().splitlines())
        assert (header["nation"], header["seed"]) == (n, int(s))
        assert json.loads(path.with_suffix(".jsonl").read_text().splitlines()[0]) == header
        assert result == v and steps[-1]["hash"] == v["finalStateHash"]
        verified = len(steps)
    end = {}
    start = {}
    attacks = co.defaultdict(list)
    counts = co.Counter()
    events = co.Counter()
    with path.with_suffix(".log").open() as f:
        for row in csv.reader(f):
            k, t, u, *r = row
            if k == "trial":
                events[u] += 1
                continue
            if k == "start":
                start[u] = r[1]
                continue
            if k == "end":
                assert len(r) == 11
                end[u] = [t, *r, start.get(u, "")]
                attacks[u] = []
                continue
            amt = int(r[0])
            assert amt >= 0
            counts[k] += amt
            counts[k + "Events"] += 1
            snap = end.get(u, [""] * 13)
            if k == "desert":
                deserts.append(
                    dict(
                        **key,
                        turn=t,
                        army=u,
                        men=amt,
                        money=r[1],
                        before=r[2],
                        lastEnd=snap[0],
                        nearby=snap[10],
                    )
                )
                if amt != int(r[2]):
                    continue
            elif k == "field":
                if r[3] == "False":
                    attacks[u].append(r[2] + "@" + r[5])
                if r[1] != "True":
                    continue
            elif k in ["siege", "naval"]:
                if r[1] != "True":
                    continue
            else:
                raise ValueError(row)
            reason = (
                "offensive"
                if k == "field" and r[3] == "True"
                else "caught" if k == "field" else k
            )
            chain = attacks[u] if reason == "caught" else []
            bucket = reason
            if reason == "caught":
                bucket = (
                    "unknown"
                    if not snap[0]
                    else (
                        "unflagged"
                        if snap[4] == "False"
                        else (
                            "spent"
                            if int(snap[2]) <= 0
                            else "trapped" if int(snap[5]) == 0 else "escape"
                        )
                    )
                )
                counts["caughtMen"] += amt
            counts[reason + "Deaths"] += 1
            deaths.append(
                dict(
                    **key,
                    turn=t,
                    army=u,
                    cause=reason,
                    group=bucket,
                    men=amt,
                    attacks=len(chain),
                    chain="|".join(chain),
                    **dict(
                        zip(
                            "endTurn endMen moves money danger safe nearest role action lastOrder nearby tile openingMoves".split(),
                            snap,
                        )
                    ),
                )
            )
            end.pop(u, None)
    assert counts["fieldEvents"] == v["fieldBattles"], (path, counts, v)
    runs.append(
        dict(
            **key,
            turn=v["round"],
            won=int(v["winner"] == n),
            near=int(v["victoryStatus"] == "Expired" and 300 <= v["cities"] <= 333),
            lost=int(v["ending"].startswith("The Strategist lost control")),
            cities=v["cities"],
            **{
                k: counts[k]
                for k in "caughtDeaths offensiveDeaths siegeDeaths navalDeaths desertDeaths caughtMen field siege naval desert fieldEvents".split()
            },
            triggers="|".join(f"{k}={v}" for k, v in sorted(events.items())),
            verifiedSteps=verified,
            hash=v["finalStateHash"],
        )
    )
for name, data in [("campaigns", runs), ("destroyed", deaths), ("desertions", deserts)]:
    if not data:
        continue
    with (out / (name + ".csv")).open("w") as f:
        w = csv.DictWriter(f, fieldnames=data[0], lineterminator="\n")
        w.writeheader()
        w.writerows(data)


def summary(rows):
    return [
        len(rows),
        *(sum(r[k] for r in rows) for k in ["won", "near", "lost"]),
        round(st.mean(r["cities"] for r in rows), 2),
        *(
            sum(r[k] for r in rows)
            for k in "caughtDeaths offensiveDeaths siegeDeaths navalDeaths desertDeaths caughtMen field siege naval desert fieldEvents".split()
        ),
    ]


def diag(d):
    return d["arm"] == "base" and d["sample"] != "confirmation"


baseline = list(filter(diag, runs))
print("diagnosis", summary(baseline))
for n in plan["seeds"]:
    q = [r for r in baseline if r["nation"] == n]
    if q:
        print(n, *summary(q))
for g in ["unknown", "trapped", "spent", "unflagged", "escape"]:
    d = [r for r in deaths if diag(r) and r["group"] == g]
    if d:
        print(
            g,
            len(d),
            sum(r["role"] == "hire" for r in d),
            round(st.mean(r["men"] for r in d)),
            co.Counter(r["action"] for r in d),
            co.Counter(r["attacks"] for r in d),
            sum(r["nearest"] == "1" for r in d),
        )
for stage in ["screen", "confirmation"]:
    for a in ["base", *plan["arms"]]:
        rows = [r for r in runs if r["sample"] == stage and r["arm"] == a]
        if rows:
            print(stage, a, *summary(rows))
