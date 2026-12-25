"""Recompute the matched comparisons from the JSONL records with Python 3."""
import json
import sys
from itertools import product
from pathlib import Path
from statistics import mean

HERE = Path(__file__).resolve().parent
ROOT = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE
POLICIES = ("computer", "focus-v2", "focus-v3")
FORMATIONS = "remnant guard horse bows line levy".split()
ROLES = ("attacker", "defender")


def read(path):
    with (ROOT / path).open() as source:
        return [json.loads(line) for line in source]


def field(policy):
    data = {}
    for row in read(f"eval-{policy}.jsonl"):
        result = row["result"]
        match = result["conditions"]["match"]
        key = match["attacker"], match["defender"], row["role"], match["seed"]
        assert row["general"] == policy and match["split"] == "evaluation-v3"
        assert key not in data and result["outcome"] in (*ROLES, "watchdog")
        data[key] = row
    assert data.keys() == set(product(FORMATIONS, FORMATIONS, ROLES, range(2209301, 2209316)))
    return data


def won(row):
    return row["result"]["outcome"] == row["role"]


def retained(row):
    return sum(row["finish"].values()) / sum(row["start"].values())


def more(row):
    other = "defender" if row["role"] == "attacker" else "attacker"
    c = row["result"]["conditions"]
    return c[row["role"] + "Start"] > c[other + "Start"]


def weaker_defence(row):
    c = row["result"]["conditions"]
    return row["role"] == "defender" and c["defenderPower"] < c["attackerPower"]


def tactical():
    datasets = [field(p) for p in POLICIES]
    for key in datasets[0]:
        rows = [data[key] for data in datasets]
        for r in rows[1:]:
            assert rows[0]["result"]["conditions"] == r["result"]["conditions"]
            assert rows[0]["start"] == r["start"]
    for title, include in [
        ("All", lambda r: True), ("Attack", lambda r: r["role"] == "attacker"),
        ("Defence", lambda r: r["role"] == "defender"),
        ("Weaker defence", weaker_defence), ("More troops", more),
    ]:
        keys = [k for k, row in datasets[0].items() if include(row)]
        print(title, len(keys))
        for name, data in zip(POLICIES, datasets):
            rows = [data[k] for k in keys]
            print(name, sum(map(won, rows)), f"{mean(map(retained, rows)):.2%}",
                  "timeouts", sum(r["result"]["outcome"] == "watchdog" for r in rows))
    for lo, hi in [(0, .5), (.5, .75), (.75, 1), (1, 1.25), (1.25, 2), (2, float("inf"))]:
        keys = []
        for key, row in datasets[0].items():
            c = row["result"]["conditions"]
            if row["role"] == "attacker" and lo <= c["attackerPower"] / c["defenderPower"] < hi:
                keys.append(key)
        print("Attack ratio", lo, hi, len(keys), [sum(won(d[k]) for k in keys) for d in datasets])
    for name, data in zip(POLICIES[:2], datasets):
        v3 = datasets[-1]
        both = [k for k in data if won(data[k]) and won(v3[k])]
        print(name, "vs v3 shared wins", len(both),
              *(f"{mean(retained(d[k]) for k in both):.2%}" for d in (data, v3)))
        print("unique wins", *(sum(map(won, d.values())) - len(both) for d in (data, v3)))


def campaigns():
    nations = [s["nation"] for s in json.loads(
        (HERE.parents[2] / "data/scenarios/classical-mediterranean.json").read_text())["seats"]]
    assert len(set(nations)) == 16
    for policy in ("computer-generals", *POLICIES[1:]):
        wins, peaks, final, battles = [], [], [], []
        for nation in nations:
            header, *rounds, result = read(f"campaigns/{nation}-{policy}.jsonl")
            assert (header["nation"], header["seed"], header["battles"]) == (nation, 3101, policy)
            assert result["round"] == rounds[-1]["round"] and result["finalStateHash"]
            if result["winner"] == nation:
                wins.append((nation, result["round"]))
            peaks.append(max(r["cities"] for r in rounds))
            final.append(result["cities"])
            battles.append(result["fieldBattles"])
            print(nation, policy, peaks[-1], final[-1], result["round"], result["victoryStatus"])
        print(policy, wins, "mean peak", mean(peaks), "mean final", mean(final), "battles", sum(battles))


if __name__ == "__main__":
    tactical()
    campaigns()
