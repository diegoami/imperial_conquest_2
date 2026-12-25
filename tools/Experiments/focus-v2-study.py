"""Audit Focus v2 field records and collect the two campaign batches."""
import argparse
import json
import re
from pathlib import Path
from statistics import mean


def read(path):
    with path.open() as stream:
        return list(map(json.loads, stream))


def check(ok, where):
    if not ok:
        raise ValueError(f"Inconsistent study record: {where}")


def field(folder):
    pairs = []
    for version in ("focus", "focus-v2"):
        path = folder / f"eval-{version}.jsonl"
        rows = read(path)
        keys = set()
        for row, original in zip(rows, read(folder / "over-cap" / path.name), strict=True):
            result = row["result"]
            role = row["role"]
            c = result["conditions"]
            m = c["match"]
            keys.add((role, m["attacker"], m["defender"], m["seed"]))
            check(m["split"] == "evaluation" and 2208151 <= m["seed"] <= 2208156 and
                  row["general"] == version and max(c["attackerStart"], c["defenderStart"]) <= 100000, m)
            if "levy" not in (m["attacker"], m["defender"]):
                check(all(row[k] == v for k, v in original.items()), m)
            check(sum(row["start"].values()) == c[role + "Start"], m)
            if result["outcome"] != "watchdog":
                check(sum(row["finish"].values()) == c[role + "Start"] - result[role + "Lost"], m)
        check(len(rows) == len(keys) == 432, path)
        pairs.append(rows)
    games = list(zip(*pairs, strict=True))
    for a, b in games:
        check(a["result"]["conditions"] == b["result"]["conditions"] and a["role"] == b["role"]
              and a["start"] == b["start"], a["result"]["conditions"])

    def won(row):
        return row["result"]["outcome"] == row["role"]

    def group(pair):
        a, b = pair
        role = a["role"]
        c = a["result"]["conditions"]
        other = "defender" if role == "attacker" else "attacker"
        yield "all"
        yield role
        yield c["match"][role]
        if role == "defender" and c["defenderPower"] < c["attackerPower"]:
            yield "weaker defence"
        if c[role + "Start"] > c[other + "Start"]:
            yield "more troops"
        if won(a) and won(b):
            yield "both won"

    groups = {}
    for pair in games:
        for name in group(pair):
            groups.setdefault(name, []).append(pair)
    for name, subset in groups.items():
        print(name, len(subset))
        for rows in zip(*subset):
            retention = mean(sum(r["finish"].values()) / sum(r["start"].values()) for r in rows)
            print("  ", sum(map(won, rows)), "wins", f"{retention:.1%} retained")
    for types in (["archers"], ["heavy_cavalry", "light_cavalry"]):
        def count(row, key):
            return sum(row[key].get(t, 0) for t in types)
        subset = [p for p in groups["both won"] if count(p[0], "start")]
        print(types, len(subset), [f'{mean(count(r, "finish") / count(r, "start") for r in rows):.1%}'
                                  for rows in zip(*subset)])


def campaign(folder, mode, seat, seed):
    run = folder / f"{seat}-{seed}"
    manifest = json.loads((run / "manifest.json").read_text())
    setup, result = manifest["setup"], manifest["result"]
    rounds = read(run / "rounds.jsonl")
    check(setup["seat"] == seat and setup["seed"] == seed and setup["battles"] == mode
          and setup["scenarioId"] == "classical-mediterranean" and setup["roundCap"] == 24
          and manifest["status"] == "finished" and len(rounds) == result["rounds"] + 1
          and rounds[-1]["stateHash"] == result["finalStateHash"], run)
    role = "defender"
    fights = []
    for e in read(run / "journal.jsonl"):
        if e["verb"] != "battle":
            if e["battleOpen"]:
                role = "attacker" if e["verb"] == "attack-army" else "defender"
            continue
        check(e["accepted"], (run, e["seq"]))
        report = e["battleReport"]
        if not report:
            continue
        winner, loser = report[1].removesuffix("'s army.").split("'s army defeats ")
        check(seat in (winner.lower(), loser.lower()), run)
        won = winner.lower() == seat
        start, finish = map(int, re.findall(r'\d+', report[2 if won else 3]))
        fights.append(dict(seq=e["seq"], role=role, won=won, start=start, finish=finish))
        role = "defender"
    battles = result["battles"]
    check(sum(f["won"] for f in fights) == battles["fieldWon"]
          and len(fights) == battles["fieldWon"] + battles["fieldLost"], run)
    return dict(setup=setup, opening=rounds[0]["stateHash"], fights=fights, result=result)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("study", type=Path)
    parser.add_argument("--collect", nargs=2, type=Path, metavar=("V1", "V2"))
    args = parser.parse_args()
    field(args.study)
    batches = []
    for index, mode in enumerate(("tactical", "focus-v2")):
        path = args.study / f"campaigns-v{index+1}.jsonl"
        if args.collect:
            rows = [campaign(args.collect[index], mode, seat, seed)
                    for seat in ("rome", "greece", "macedonia") for seed in range(280, 288)]
            with path.open("x") as out:
                for row in rows:
                    print(json.dumps(row, separators=(",", ":")), file=out)
        rows = read(path)
        check(len(rows) == 24, path)
        batches.append(rows)
        print(mode)
        for nation in ("rome", "greece", "macedonia", "all"):
            runs = [r for r in rows if nation in (r["setup"]["seat"], "all")]
            fights = [f for r in runs for f in r["fights"]]
            print(nation, "towns", mean(r["result"]["citiesAtEnd"] for r in runs))
            for role in ("attacker", "defender", "all"):
                subset = [f for f in fights if role in ("all", f["role"])]
                wins = [f for f in subset if f["won"]]
                print(role, len(wins), "/", len(subset),
                      [round(mean(f["finish"] / f["start"] for f in group), 4) if group else None
                       for group in (subset, wins)])
    deltas = []
    for a, b in zip(*batches, strict=True):
        check(a["opening"] == b["opening"] and a["setup"]["seed"] == b["setup"]["seed"]
              and a["setup"]["seat"] == b["setup"]["seat"], a["setup"])
        deltas.append(b["result"]["citiesAtEnd"] - a["result"]["citiesAtEnd"])
    print("Paired town differences", deltas)


if __name__ == "__main__":
    main()
