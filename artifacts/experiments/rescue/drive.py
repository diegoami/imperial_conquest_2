import os, subprocess, pathlib, queue, sys, json, time, concurrent.futures as cf

P = pathlib.Path
plan = json.load(open("artifacts/experiments/rescue/plan.json"))
stage = sys.argv[1]
tasks = queue.Queue()
root = P(os.environ.get("OUTPUT", "rendered/rescue-runs"))
root.mkdir(exist_ok=True)
arms = {
    "diagnose": ["base"],
    "screen": plan["arms"],
    "confirm": ["base", *sys.argv[2:]],
    "check": ["base"],
}[stage]
for i in {"diagnose": [0, 1], "screen": [0], "confirm": [2, 3, 4], "check": [0]}[stage]:
    for n in sorted(plan["seeds"], key=lambda x: x != "media"):
        for a in arms:
            seed = plan["seeds"][n][i]
            if stage == "check":
                if n != "ptolemaic":
                    continue
                seed = 2003116928
            path = str(root / f"{a}-{n}-{seed}")
            if not P(path + ".done").exists():
                tasks.put((a, n, seed, path))


def worker(ix):
    exe = "rendered/experiment/IC2.Experiments.dll"
    with subprocess.Popen(
        ["dotnet", exe, "study"],
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        text=True,
    ) as proc:
        try:
            while True:
                try:
                    a, n, s, p = tasks.get_nowait()
                except queue.Empty:
                    return
                t = time.time()

                def run(suffix, verify):
                    prefix = p + suffix
                    args = f"{n} {a} {prefix}.log observe-strategist --seat {n} --seed {s} --information player --computer-battles formula --repeat-turn on --battles focus-v3 --out {prefix}.jsonl"
                    if verify:
                        args += f" --verify-orders {prefix}.orders"
                    print(args, file=proc.stdin, flush=True)
                    for line in proc.stdout:
                        if line.startswith("END "):
                            break
                    else:
                        raise RuntimeError(f"Worker exited during {p}")
                    if line.strip() != "END 0":
                        raise RuntimeError(p, P(prefix + ".log").read_text()[-500:])
                    return json.loads(P(prefix + ".jsonl").read_text().splitlines()[-1])

                v = run("", False)
                if stage == "confirm" and v["winner"] == n:
                    if run("-verify", True) != v:
                        raise RuntimeError(f"Replay mismatch for {p}")
                P(p + ".done").write_text(json.dumps(v))
                print(
                    n,
                    s,
                    a,
                    v["round"],
                    v["cities"],
                    round(time.time() - t, 1),
                    flush=True,
                )
        finally:
            proc.stdin.close()


with cf.ThreadPoolExecutor(4) as pool:
    list(pool.map(worker, range(4)))
