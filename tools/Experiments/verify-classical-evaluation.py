#!/usr/bin/env python3
"""Verify the winning records in the Strategist v2 Classical evaluation."""

import argparse
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
import json
from pathlib import Path
import subprocess


ROOT = Path(__file__).resolve().parents[2]
ARTIFACTS = ROOT / "artifacts/experiments"
PUBLISHED = ARTIFACTS / "strategist-v2/evaluation.jsonl"
SEATS = (
    "gaul", "celtiberia", "media", "bithynia", "thracia", "armenia",
    "galatia", "illyria", "dacia", "numidia",
)


def manifest(folder):
    return json.loads((folder / "manifest.json").read_text())


def matches_published(record, expected):
    result = record["result"]
    return (
        record["player"]["name"] == expected["player"]
        and record["player"]["version"] == expected["version"]
        and record["engine"]["sourceHash"].startswith(expected["engine"])
        and result["outcome"] == "won"
        and result["rounds"] == expected["round"]
        and result["finalStateHash"] == expected["finalStateHash"]
    )


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("batch", type=Path)
    parser.add_argument("evidence", type=Path)
    parser.add_argument("--program", type=Path,
                        default=ROOT / "tools/Experiments/bin/Release/net10.0/IC2.Experiments.dll")
    parser.add_argument("--jobs", type=int, default=4)
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--published-only", action="store_true")
    group.add_argument("--batch-only", action="store_true")
    args = parser.parse_args()
    args.evidence.mkdir(parents=True, exist_ok=True)
    records = args.evidence / "recreated"
    records.mkdir(exist_ok=True)
    program = ["dotnet", str(args.program.resolve())]

    def verify(task):
        seat, seed, folder, expected = task
        name = f"{seat}-{seed}"
        log = args.evidence / f"{name}.log"
        if folder.parent == records and folder.exists():
            path = folder / "manifest.json"
            if not path.is_file() or manifest(folder)["status"] != "finished":
                stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%f")
                folder.rename(records / f"{name}.interrupted-{stamp}")
                transcript = args.evidence / f"{name}.recreate.log"
                if transcript.exists():
                    transcript.rename(args.evidence / f"{name}.interrupted-{stamp}.log")
        if expected and not folder.exists():
            with (args.evidence / f"{name}.recreate.log").open("w") as stream:
                subprocess.run(program + [
                    "run", "--out", str(folder), "--player", "strategist", "--seat", seat,
                    "--seed", str(seed),
                ], stdout=stream, stderr=subprocess.STDOUT, check=True)
        record = manifest(folder)
        setup = record["setup"]
        if (record["status"] != "finished" or setup["seat"] != seat or setup["seed"] != seed
                or setup["scenarioId"] != "classical-mediterranean" or setup["battles"] != "instant"
                or record["player"]["version"] != "2" or record["result"]["outcome"] != "won"
                or (expected and not matches_published(record, expected))):
            raise ValueError(f"{name}: the winning record differs from the evaluation")
        state_hash = record["result"]["finalStateHash"]
        previous = log.read_text() if log.is_file() else ""
        if previous.startswith("verified ") and f"final {state_hash} " in previous:
            print(f"{name}: previously verified {state_hash}", flush=True)
            return
        result = subprocess.run(program + ["verify", str(folder)],
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        log.write_text(result.stdout)
        result.check_returncode()
        if not result.stdout.startswith("verified ") or f"final {state_hash} " not in result.stdout:
            raise ValueError(f"{name}: verifier did not report the expected final hash")
        print(f"{name}: matched final hash {state_hash}", flush=True)

    tasks = []
    if not args.batch_only:
        for line in PUBLISHED.read_text().splitlines():
            expected = json.loads(line)
            if expected["outcome"] == "won" and expected["seat"] not in SEATS:
                seat, seed = expected["seat"], expected["seed"]
                name = f"{seat}-{seed}"
                committed = ARTIFACTS / f"strategist-{name}"
                folder = committed if committed.is_dir() else records / name
                tasks.append((seat, seed, folder, expected))
    if not args.published_only:
        for seat in SEATS:
            for seed in range(2001, 2011):
                folder = args.batch / f"{seat}-{seed}"
                info = manifest(folder)
                if info["status"] != "finished" or info["result"]["outcome"] == "incomplete":
                    raise ValueError(f"{seat}-{seed}: evaluation is incomplete")
                if info["result"]["outcome"] == "won":
                    tasks.append((seat, seed, folder, None))

    failures = []
    with ThreadPoolExecutor(max_workers=args.jobs) as pool:
        futures = [(task[:2], pool.submit(verify, task)) for task in tasks]
        for (seat, seed), future in futures:
            try:
                future.result()
            except (OSError, ValueError, subprocess.CalledProcessError) as error:
                failures.append(f"{seat}-{seed}: {error}")
    for error in failures:
        print(error, flush=True)
    print(f"{len(tasks) - len(failures)}/{len(tasks)} wins verified.", flush=True)
    return bool(failures)


if __name__ == "__main__":
    raise SystemExit(main())
