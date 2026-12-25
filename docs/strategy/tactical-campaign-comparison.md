# Strategist v2 with two computer generals

The campaign comparison uses the same Strategist v2 policy, Classical Faithful scenario, opponents, and sixteen nations on seeds 2001–2010 as the [quick-battle benchmark](../../artifacts/experiments/strategist-v2/classical-evaluation.md). The tactical run plays eligible army-versus-army encounters on the board with the existing Computer general on both sides. The Strategist keeps control of the campaign orders for its seat. Sieges and naval battles use their campaign rules.

The tactical baseline measures the effect of changing field battle resolution. Work on a stronger general is tracked in [#2207](https://github.com/diegoami/imperial_conquest_2/issues/2207).

## Reproduce the tactical batch

From the repository root, build the experiment tool and set `IC2_TACTICAL_OUT` to a directory outside the checkout.

```bash
dotnet build tools/Experiments -c Release
python3 tools/Experiments/batch.py "$IC2_TACTICAL_OUT" \
  --seats ptolemaic,seleucid,carthage,rome,greece,macedonia,gaul,celtiberia,media,bithynia,thracia,armenia,galatia,illyria,dacia,numidia \
  --seeds 2001-2010 --battles computer-generals --jobs 4
dotnet run --project tools/Experiments -c Release --no-build -- verify "$IC2_TACTICAL_OUT/macedonia-2002"
```

The experiment manifest records the battle mode, the final outcome, and the final state hash. The verifier replays the recorded campaign orders through the same battle mode and checks every recorded round and state hash.
