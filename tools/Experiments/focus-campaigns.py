"""Collect the declared #2207 campaign pairs from two batch.py directories."""
import argparse
import json
from pathlib import Path


def game(folder, mode, seat, seed):
    run = folder / f"{seat}-{seed}"
    manifest = json.loads((run / "manifest.json").read_text())
    setup = manifest["setup"]
    if (manifest["status"] != "finished" or setup["battles"] != mode
            or setup["seat"] != seat or setup["seed"] != seed or setup["roundCap"] != 24
            or setup["scenarioId"] != "classical-mediterranean"
            or manifest["player"]["name"] != "strategist"):
        raise ValueError(f"{run}: unexpected setup or unfinished game")
    result = manifest["result"]
    rounds = list(map(json.loads, (run / "rounds.jsonl").read_text().splitlines()))
    if (len(rounds) != result["rounds"] + 1 or rounds[-1]["stateHash"] != result["finalStateHash"]
            or result["rounds"] < 24 and result["outcome"] == "incomplete"):
        raise ValueError(f"{run}: inconsistent or incomplete rounds")
    with (run / "journal.jsonl").open() as journal:
        orders = []
        reports = []
        role = "defender"
        for entry in map(json.loads, journal):
            if entry["verb"] == "battle":
                orders.append(entry)
                if entry["battleReport"]:
                    reports.append(dict(seq=entry["seq"], role=role, report=entry["battleReport"][1:4]))
                    # An AI lap may resume directly into another defence.
                    role = "defender"
            elif entry["battleOpen"]:
                role = "attacker" if entry["verb"] == "attack-army" else "defender"
    if any(not e["accepted"] for e in orders) or mode == "instant" and orders:
        raise ValueError(f"{run}: unexpected or refused board order")
    battles = result["battles"]
    if mode == "tactical" and len(reports) != battles["fieldWon"] + battles["fieldLost"]:
        raise ValueError(f"{run}: report count differs from field count")
    return dict(setup=setup, opening=rounds[0]["stateHash"], boardOrders=len(orders), reports=reports, result=result)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("instant", "tactical", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    modes = {"instant": [], "tactical": []}
    for seat in ("rome", "greece", "macedonia"):
        for seed in range(270, 278):
            for mode, rows in modes.items():
                rows.append(game(getattr(args, mode), mode, seat, seed))
            if modes["instant"][-1]["opening"] != modes["tactical"][-1]["opening"]:
                raise ValueError(f"{seat}-{seed}: different opening states")
    args.out.mkdir(parents=True, exist_ok=False)
    for mode, rows in modes.items():
        with (args.out / (mode + ".jsonl")).open("w") as out:
            for row in rows:
                print(json.dumps(row, separators=(",", ":")), file=out)
        print(f"## {mode.title()} campaigns\n")
        print("| Nation | Towns at end by seed, 270–277 | Mean towns | Field wins | Field losses |")
        print("| --- | --- | ---: | ---: | ---: |")
        for seat in ("rome", "greece", "macedonia", "all"):
            results = [r["result"] for r in rows if seat in ("all", r["setup"]["seat"])]
            towns = [r["citiesAtEnd"] for r in results]
            cells = ", ".join(map(str, towns)) if seat != "all" else ""
            wins = sum(r["battles"]["fieldWon"] for r in results)
            losses = sum(r["battles"]["fieldLost"] for r in results)
            print(f"| {seat.title()} | {cells} | {sum(towns)/len(towns):.2f} | {wins} | {losses} |")
        print()


if __name__ == "__main__":
    main()
