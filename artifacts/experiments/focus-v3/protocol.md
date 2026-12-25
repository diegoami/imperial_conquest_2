# Focus v3 protocol for #2207

Frozen before development. Use the same engine for every policy (dd9a1462 with #2243 e5f3327c), no original-general or combat rule changes.

- Development uses the existing field-study development set, all ordered pairs of remnant, guard, horse, bows, line and levy on both sides, seeds 2208101–2208103. Keep development runs separate.
- Evaluation uses the six evaluation formations, the same 36 ordered pairs and both roles, new seeds 2209301–2209315. Each policy plays the human side against the original Computer general on 1,080 starts. Keep copy-in, movement rules, 400 half-round watchdog and write-back identical. Report wins, per-battle mean fraction retained (zero for annihilation), retention on paired wins, weaker defence, numerical superiority and watchdogs.
- Full live Classical Mediterranean campaigns use each of the 16 playable nations as Strategist v2, seed 3101, with each of Original, Focus v2 and Focus v3. Both sides use observer copy-in. Other seats always use Original. Run to the engine verdict. Record wins, peak and final cities, rounds, all field battles, orders and final hashes. One seed per nation is a paired smoke test, insufficient to establish campaign superiority.
- Freeze v3 before inspecting evaluation results. Keep every result and document failures. Leave the live default unchanged.
