# Tactical arena protocol (#2207)

Measure the production Computer general before trying a new player. This stage uses four
synthetic army profiles and two independent seed sets. Keep these profiles, ratios, and seeds
fixed when comparing later generals. Use development seeds for tuning and keep evaluation
results separate.

## Declared field battles

- Classical Faithful production rules, the 14 × 12 tactical board and ordinary defender-first
  copy-in and placement. Both nations are AI-controlled in every trial. This preserves the
  production computer morale bonus and unit sort for both sides.
- All 16 ordered pairs of four profiles, including like-for-like fights. Each starts with
  eight units at quality 5 and strategic morale 70. All unit sizes are a common fraction of
  their type's standard battalion size within that army.
- Mixed has two light infantry, two heavy infantry, two archer, one light cavalry and one
  heavy cavalry battalion. Heavy infantry and archer use eight of the named type.
  Mercenary uses one light infantry, three light cavalry, one heavy cavalry and three
  archer battalions, all with the mercenary marker. This profile varies composition as
  well as mercenary status. It does not isolate a mercenary effect.
- Defender starts at field power 4,200. Attacker starts at 2,100, 3,150, 4,200, 6,300
  or 8,400. These are ratios 0.50, 0.75, 1.00, 1.50 and 2.00 under the production
  instant-strength formula, before tactical copy-in changes morale.
- Development seeds are 220701–220704, for 320 paired cases. Evaluation seeds are
  220751–220758, for 640 paired cases. Each tactical case starts with a fresh pair of
  Computer generals. The instant counterpart starts from exactly the same pre-battle
  state. Each mode uses its production random stream convention.
- The watchdog stops after 400 placement or combat half-rounds. A watchdog result has
  no assigned winner and no final losses. Win rates use all starts, including watchdogs.
  Mean losses count troops absent from their starting army after write-back, among
  completed fights. They include routed or removed units as dictated by the rules.
  These are losses to the army rather than estimates of battlefield deaths.

The arena invokes battle mechanics directly. The strategic campaign does not run. The same
synthetic forces are used in both modes. Keep the two result tables separate.

## Run

From the repository root with .NET 10:

```bash
dotnet build tools/Experiments -c Release --nologo -v q
dotnet run --project tools/Experiments -c Release --no-build -- arena --out rendered/arena-baseline
```

The output directory contains the input and engine manifest, one JSON line per started case in
each mode, and a summary with separate tables. The completed rows contain a state digest.
Use `--split development` or `--split evaluation` for one seed set; `all` is the default.
The driver selects a separate `ITacticalGeneral` per side. The CLI's `computer` and `pass`
selectors support the production baseline and a no-order control for checking the watchdog.

The frozen measurements and individual records are in the [baseline report](../../artifacts/experiments/tactical-arena-baseline/README.md).

## Challenger protocol and board study

Use the same schedule with Focus attacking Computer. Report the lowest tested
attacker ratio winning at least half the starts, without interpolating. Calibrate
campaign decisions only on development cases. For the campaign comparison use
Classical Faithful Rome, Greece and Macedonia, seeds 270–277 each, through 24
rounds or earlier elimination. Compare towns held and field results at that
horizon. These are paired openings, not full conquest trials.

The development replay of mixed against mixed at 0.50 on 220701 shows the
danger of a broad advance. The heavy infantry reached (7,5) and (8,5) opposite
(7,7) and (8,7). After the reply one heavy infantry, one archer and the light
cavalry were gone. Both defending archers and the light cavalry had spent shots.
A human needs one move left to set a melee target. Adjacent archers double
their uncapped shot bound. Cavalry can cross several squares and still shoot
or join a charge. Up to four attackers sharing a target reduce their own
losses and raise the enemy's. Try a compact flank, wait for the first enemies,
then charge together. Pull exposed shooters back if they cannot shoot or join
a group. A retreat gives up contact and costs moves, so avoid it during a volley.

Freeze before evaluation. Choose development trial 2 for the most wins at or
below parity (34 vs 22 and 32). Predict a few wins at 0.75, below half at
parity and above half at 1.50. Expect no clear campaign advantage at 24 rounds.
Use pooled attacker win fractions and linear interpolation between tested
ratios for attacks and pursuit. Require 60% ordinarily or 50% against raiders.
Leave avoidance alone as this study calibrates attacks only.
