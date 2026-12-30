# Strategist v2 across all sixteen Classical nations

Ten seeds per nation, 2001–2010, on Classical Faithful with instant battles, the same frozen player settings, and production AI opponents. These are 160 finished attempts. The original 60 produced 22 wins. The additional 100 produced two Media wins, 29 deadline endings, and 69 lost seats. After an interruption, 92 completed attempts were retained, four were rerun from their openings, and four queued attempts were started. All 160 attempts in the final matrix completed.

A win is the engine's total-conquest verdict. A nation with zero wins has no observed win in these ten attempts. The best peak and best final columns can come from different attempts. A lost seat can retain holdings in the world when its leader is deposed.

| Nation | Wins / attempts | Best peak | Best final | Winning seeds (round) | Records |
| --- | ---: | ---: | ---: | --- | --- |
| Ptolemaic | 9/10 | 334 | 334 | 2001 (394), 2002 (388), 2003 (321), 2004 (375), 2005 (375), 2006 (335), 2008 (373), 2009 (400), 2010 (351) | [Seeds 2001–2010](evaluation.jsonl#L1-L10) |
| Seleucid | 5/10 | 334 | 334 | 2002 (419), 2003 (448), 2006 (330), 2007 (339), 2008 (434) | [Seeds 2001–2010](evaluation.jsonl#L11-L20) |
| Carthage | 3/10 | 334 | 334 | 2001 (376), 2005 (405), 2009 (440) | [Seeds 2001–2010](evaluation.jsonl#L21-L30) |
| Rome | 2/10 | 334 | 334 | 2006 (422), 2009 (477) | [Seeds 2001–2010](evaluation.jsonl#L31-L40) |
| Greece | 0/10 | 325 | 325 | — | [Seeds 2001–2010](evaluation.jsonl#L41-L50) |
| Macedonia | 3/10 | 334 | 334 | 2002 (389), 2006 (427), 2008 (476) | [Seeds 2001–2010](evaluation.jsonl#L51-L60) |
| Gaul | 0/10 | 35 | 27 | — | [Seeds 2001–2010](evaluation.jsonl#L61-L70) |
| Celtiberia | 0/10 | 309 | 309 | — | [Seeds 2001–2010](evaluation.jsonl#L71-L80) |
| Media | 2/10 | 334 | 334 | 2004 (445), 2010 (452) | [Seeds 2001–2010](evaluation.jsonl#L81-L90) |
| Bithynia | 0/10 | 326 | 326 | — | [Seeds 2001–2010](evaluation.jsonl#L91-L100) |
| Thracia | 0/10 | 282 | 282 | — | [Seeds 2001–2010](evaluation.jsonl#L101-L110) |
| Armenia | 0/10 | 321 | 319 | — | [Seeds 2001–2010](evaluation.jsonl#L111-L120) |
| Galatia | 0/10 | 10 | 9 | — | [Seeds 2001–2010](evaluation.jsonl#L121-L130) |
| Illyria | 0/10 | 12 | 6 | — | [Seeds 2001–2010](evaluation.jsonl#L131-L140) |
| Dacia | 0/10 | 10 | 9 | — | [Seeds 2001–2010](evaluation.jsonl#L141-L150) |
| Numidia | 0/10 | 176 | 175 | — | [Seeds 2001–2010](evaluation.jsonl#L151-L160) |

Both additions to the win count passed replay verification from the recorded opening.

| Seat and seed | Victory round | Verified final hash |
| --- | ---: | --- |
| Media 2004 | 445 | `8ef24def91881bec4a6e8cf412cc1c9732feca4b8b9b3a5f3f9f39b1aa497d00` |
| Media 2010 | 452 | `51373f07ac23e3f75ba36fc87ad461099464caeaead203f31bc42f32518e88c6` |

All 24 winning records passed the verifier. For the earlier 22 wins, the committed Macedonia record was replayed directly. The other 21 journals were regenerated with the frozen player, matched their published final hashes and victory rounds, and then passed replay verification. [Verification receipts](victory-verification.jsonl) · [Original 60-run evaluation](https://github.com/diegoami/imperial_conquest_2/pull/2208)

## Reproduce the additional 100

Run from the repository root with .NET 10. The batch used SDK 10.0.405 and build commit `c84abd48b3a5b5e87c693c3938f1c0a08376c11c`, with engine source hash `16ac3513bc6ced0a3fae61b35791b1c2a0144b057607825a617a603e6087a1c9`. The previous 60 used the same engine source hash and Strategist v2.

```bash
: "${IC2_EVAL_OUT:?Set the evaluation output directory}"
: "${IC2_VERIFY_OUT:?Set the verification output directory}"
dotnet build tools/Experiments -c Release --nologo -v q
python3 tools/Experiments/batch.py "$IC2_EVAL_OUT" \
  --seats gaul,celtiberia,media,bithynia,thracia,armenia,galatia,illyria,dacia,numidia \
  --seeds 2001-2010 --jobs 4
python3 tools/Experiments/verify-classical-evaluation.py "$IC2_EVAL_OUT" "$IC2_VERIFY_OUT" --batch-only
```

Set `IC2_EVAL_OUT` and `IC2_VERIFY_OUT` to output directories outside the checkout. The first command prepares the binary. The batch writes a manifest, round rows, journal and trace for each attempt, and skips completed attempts in the same output directory. The verification command creates a receipt for each additional win. With `--published-only` it instead checks the previous wins, regenerating missing journals from the unchanged player and checking those runs against the prior ledger before replay.

## Watch the recorded Macedonia win

This is a historical Classical Faithful **quick battle** journal. The Strategist's
orders were recorded at `036f5122`, but other nations play their turns again.
On `f5d62714` the state hash diverged at round 12 despite matching displayed
metrics ([#2305](https://github.com/diegoami/imperial_conquest_2/issues/2305)).
Use the [evaluation revision](https://github.com/diegoami/imperial_conquest_2/commit/61c8ea10583cf8d6566f6abbc5b3351719e3afab)
that includes the HTML exporter. Keep the published journal and hashes unchanged.

From the repository root with .NET 10, run these commands in PowerShell or Bash.
Use a fresh sibling directory and an unused output filename. The worktree leaves
your current branch and uncommitted changes alone.

```sh
git worktree add --detach ../ic2-macedonia-v2 61c8ea10583cf8d6566f6abbc5b3351719e3afab
cd ../ic2-macedonia-v2
dotnet run --project tools/Experiments -c Release -- verify artifacts/experiments/strategist-macedonia-2002 --visual-out ../macedonia-2002.html
```

The expected result is round 389 with all 334 cities. The export is beside the
two checkouts. Return to your original checkout. After a successful run, use `git worktree remove ../ic2-macedonia-v2`
from your original checkout to remove the temporary worktree.

Open the HTML in a browser. Pause, step through the recorded orders, change speed or focus, or jump to one of these rounds.

| Round | Change |
| ---: | --- |
| 0 | Macedonia opens with 16 towns and 15 rivals. |
| 13 | Macedonia reaches 25 towns as Illyria falls. |
| 185 | Macedonia passes half the map with 168 of 334 towns and six rivals left. |
| 255 | Media falls as Macedonia reaches 250 towns. |
| 356 | Ptolemaic falls. Macedonia holds 302 towns. |
| 388–389 | Numidia holds the six remaining rival towns at the start of the final turn. The journal includes sieges against Gemellae and Cirta. Total conquest completes at 334 towns in 254 BC. |

The HTML comes from replaying the recorded orders and matching the order outcomes, state hashes, every round row and the final result. The terminal hash is `37e2153f323b4284b787e956bd2dcec6c7071e10c147615fc9596d599540be1a`. [Macedonia replay input](../strategist-macedonia-2002/manifest.json)
