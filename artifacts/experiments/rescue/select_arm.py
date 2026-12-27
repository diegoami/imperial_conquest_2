from summarize import plan, runs, summary

scores = {}
for arm in plan["arms"]:
    rows = [r for r in runs if r["sample"] == "screen" and r["arm"] == arm]
    assert len(rows) == len(plan["seeds"])
    _, won, _, lost, *_ = summary(rows)
    scores[arm] = (
        -won,
        lost,
        -sum(r["cities"] for r in rows),
        6 if arm == "all" else 1,
        arm,
    )
print(min(scores, key=scores.get))
