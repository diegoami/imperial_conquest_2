# Rescue experiment files

[Interpretation and results](../../../docs/strategy/rescue.md) · [Registered plan](plan.json)

These patches are for a **disposable checkout**. The first adds logging, an experiment worker and candidate decisions. The second is an independent payment check. Neither is linked into the game. The measurements used a logging-only build for diagnosis, then the same logging with experimental branches for the screen and confirmation. Running the latter with arm `base` leaves those branches off.

From a clean checkout of 6b0b6e13, copy this directory to the same location and run from the repository root with the repository .NET SDK and Python 3.11+. Use a fresh output directory with no spaces. The worker keeps four processes warm, skips finished games and refuses to overwrite an existing journal. Move incomplete runs aside before restarting.

```sh
study=artifacts/experiments/rescue
git apply "$study/research.patch"
dotnet build tools/Experiments -c Release -o rendered/experiment
python "$study/drive.py" check
python "$study/drive.py" diagnose
python "$study/drive.py" screen
candidate=$(python "$study/select_arm.py" | tail -1)
python "$study/drive.py" confirm "$candidate"
python "$study/analyze.py"
```

The check seed 2003116928 should give Ptolemaic 334 cities on round 421 with hash `9be3cd2075908f34aa81a5f22bc4fda22ffc91734d87b011dbc9c22e7ec01997`. It is excluded from all tables. The analysis regenerates CSVs in this directory. Raw events, terminal reports and order journals stay under `rendered/rescue-runs` (or `OUTPUT`). Only the primary run contributes losses. For confirmation wins, `verifiedSteps` counts the checked journal entries. Each confirmed winner also has a separately generated journal with a second session replaying recorded commands and checking every observer step.

## Reading the files

- [Campaigns](campaigns.csv) has one row per arm, nation and seed. The 22 diagnostic games are the base rows of screen and diagnosis. Only screen rows enter nomination. Confirmation uses three further seeds per nation. `near` means 300–333 cities at expiry. `caughtMen` counts only final defensive blows and is part of `field`. Event triggers are counts of decisions, including repeated vetoes. A risk predicate can change a plan without issuing a new command.
- [Army deaths](destroyed.csv) includes every observed combat destruction and any complete desertions. `caught` is an incoming field loss. `offensive` is a loss on our attack, with the **previous** turn's snapshot for context. An army lost before its first end has no snapshot. `chain` lists incoming attackers in order as id@men since the last own turn, including the killing attack. `men` is the loss on the final event. `turn` and `endTurn` use the game's zero-based calendar. Enemy seats can act on either side of the round boundary.
- The snapshot gives troop count, moves, money, danger, safe alternative destinations, and Chebyshev distance to the nearest other unembarked own army fitting both caps (−1 if none). This is a geometric lower bound, independent of terrain and assignments. A distance of one allows immediate joining. Role hire means current recruiter membership, mission means other reserved, ordinary means neither. `action` is the March tally or the role when there was no tally. `lastOrder` is the last accepted order keyed by army or unit ID, which can be a purchase after a siege. `nearby` counts hostiles within 11. `openingMoves` is blank for armies absent at opening. Aboard armies have no land reach or threat evaluation.
- [Desertions](desertions.csv) gives actual men removed by quarterly billing, purse and troop count before billing and nearby hostiles at the last own end. Absorptions and administrative removals are never inferred to be casualties.

## Independent transfer check

After the above, apply the second probe in the disposable checkout only. It measures distance to the nearest city or fleet of **any** owner. It adds payment events to a separate file outside the primary data.

```sh
git apply "$study/transfer.patch"
dotnet build tools/Experiments -c Release -o rendered/transfer
echo 'media base rendered/payment.log observe-strategist --seat media --seed 908538363 --information player --computer-battles formula --repeat-turn on --battles focus-v3 --out rendered/payment.jsonl' | dotnet rendered/transfer/IC2.Experiments.dll study
grep '^payment,' rendered/payment.log
```
