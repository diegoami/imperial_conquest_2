# Focus v2 study plan (#2207)

Compare v1 with v2 in the external seat under Classical Faithful. Keep the
strategist's attack decisions and the opposing Computer general unchanged.
Do not tune on evaluation results. Retain every trial, including timeouts.

* Field study uses all 36 ordered pairs of six synthetic campaign formations,
  including mirrors. Play each as attacker and defender. Quality varies
  within each army. The seat uses human copy-in, morale and movement.
  Development seeds 2208101–2208103. Evaluation seeds 2208151–2208156,
  with different unit sizes, quality and morale. Freeze the roster generator
  before the first development run. Use the same board, copy-in and battle
  random stream per pair. Stop at 400 half-rounds. A timeout counts as
  no win and no credited survivors.
* Primary measures are the mean fraction of initial troops retained after
  write-back across all starts and on the same battles won by both versions.
  Also report wins, defences, defences at lower instant power, and starts
  with more troops. Report equal weight per start. In Faithful defeat
  destroys the army. Survival therefore requires winning.
* Campaigns use 24 paired Classical openings, Rome, Greece and Macedonia,
  seeds 280–287, through 24 rounds. Report field wins by role, troop
  retention and towns. Check Greece 277 separately as a known failure.
  These short runs do not establish conquest odds.

## Freeze

Select trial E before playing evaluation seeds. It retained the most troops
over all development starts (28.3%) and won 9/45 weaker defences. Predict
improved retention overall and on shared wins, with more defensive wins.
The campaign effect is uncertain because the armies and match-ups change.

## Input correction after freeze

The first evaluation levy had 101,360 troops. Keep both first runs under
`over-cap/` for audit only. Scale every over-limit formation proportionally
to the ruleset cap, rounding each unit down. Repeat the identical evaluation
schedule for both policies. Check all unaffected cases for exact equality.
No tactical parameters change. This repeat is a correction on the same
seeds, not an independent second evaluation.
