#!/usr/bin/env python3
"""batch.py <out folder> --seats rome,greece --seeds 281-286 [--rounds 480] [--battles instant|computer-generals|tactical|focus-v2|human-seat-general] [--player strategist|strategist-v2|strategist-v3|strategist-v4] [--tune Name=value,...] [--jobs 4]: many strategist games at once.

One record a game in <out>/<seat>-<seed>, with its trace beside it. A game that is there and finished is not played again, so a stopped
batch goes on where it was. Prints a line a nation and a score: 334 and a fifth of the rounds left for a win, 0 for a lost seat, else the
towns at the end. Build first: dotnet build tools/Experiments -c Release. The build is copied into the batch, so the sources may change
while it runs. Keep <out> outside the repository; only small tables are committed (docs/artifacts.md).
"""
import argparse, concurrent.futures, json, pathlib, shutil, subprocess

ROOT = pathlib.Path(__file__).resolve().parents[2]


def seeds(text):
    for part in text.split(","):
        low, _, high = part.partition("-")
        yield from range(int(low), int(high or low) + 1)


def result(folder, battles, player):
    manifest = folder / "manifest.json"
    if not manifest.exists():
        return None
    record = json.loads(manifest.read_text())
    if record["setup"]["battles"] != battles:
        raise ValueError(f"{folder} was recorded with {record['setup']['battles']} battles")
    v3 = player == "strategist-v3" or (player == "strategist" and battles == "focus-v2")
    version = record["player"]["version"]
    if (version == "3-focus-v2") != v3 or (version == "4-focus-v2") != (player == "strategist-v4"):
        raise ValueError(f"{folder} was recorded with a different strategist")
    return record.get("result")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("out", type=pathlib.Path)
    parser.add_argument("--seats", required=True)
    parser.add_argument("--seeds", required=True)
    parser.add_argument("--rounds", default="480")
    parser.add_argument("--battles", choices=("instant", "computer-generals", "tactical", "focus-v2", "human-seat-general"), default="instant")
    parser.add_argument("--player", choices=("strategist", "strategist-v2", "strategist-v3", "strategist-v4"), default="strategist")
    parser.add_argument("--tune")
    parser.add_argument("--jobs", type=int, default=4)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    # The program finds the repository from where it lies, so its copy stays under the ignored bin folder.
    program = ROOT / "tools/Experiments/bin" / ("batch-" + args.out.resolve().name)
    if not program.exists():
        shutil.copytree(ROOT / "tools/Experiments/bin/Release/net10.0", program)

    def play(game):
        seat, seed = game
        folder = args.out / f"{seat}-{seed}"
        if result(folder, args.battles, args.player) is None:
            shutil.rmtree(folder, ignore_errors=True)
            command = ["dotnet", str(program / "IC2.Experiments.dll"), "run", "--out", str(folder), "--player", args.player, "--seat", seat,
                       "--seed", str(seed), "--rounds", args.rounds, "--battles", args.battles, "--trace", str(folder) + ".log"]
            done = subprocess.run(command + (["--tune", args.tune] if args.tune else []), capture_output=True, text=True)
            if done.returncode:
                print(f"{seat}-{seed} FAILED: {done.stderr[-400:]}", flush=True)
        return game, result(folder, args.battles, args.player)

    games = [(seat, seed) for seed in seeds(args.seeds) for seat in args.seats.split(",")]
    with concurrent.futures.ThreadPoolExecutor(args.jobs) as pool:
        results = dict(pool.map(play, games))
    total = []
    for seat in args.seats.split(","):
        cells = []
        for (nation, seed), r in results.items():
            if nation == seat and r:
                won, lost = r["outcome"] == "won", r["outcome"] == "seat-lost"
                total.append(334 + (480 - r["rounds"]) / 5 if won else 0 if lost else r["citiesAtEnd"])
                cells.append(f"{seed}:{'WON' if won else 'lost' if lost else r['citiesAtEnd']}@{r['rounds']}")
        print(f"{seat:11}", "  ".join(cells))
    print(f"{len(total)} games, score {sum(total) / max(1, len(total)):.0f}, {sum(1 for x in results.values() if x and x['outcome'] == 'won')} won")


if __name__ == "__main__":
    main()
