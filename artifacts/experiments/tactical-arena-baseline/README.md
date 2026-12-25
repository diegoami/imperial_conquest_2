# Classical Faithful tactical baseline

The production Computer general played both sides of 960 tactical battles. The production
instant resolver ran the same 960 starting states separately. Each mode covers all 16
ordered profile pairings at five exact power ratios, with 320 development and 640
evaluation cases. No case reached the tactical watchdog. The longest fight took 39
half-rounds in development and 37 in evaluation, including placement.

On evaluation seeds, the tactical attacker won 0/128 at 0.50 power, 11/128 at 0.75,
49/128 at 1.00, 119/128 at 1.50 and 127/128 at 2.00. The instant attacker lost every
case at or below 1.00 and won every case above it. The weaker side won 21 of the 512
unequal-power tactical cases. At equal power, 49 of 128 attacker wins includes 7 of 32
like-for-like fights. These rates are specific to the declared board, seeds and army mixes.

| Evaluation profile at equal power | Attacker wins against all four defenders | Attacker wins against same profile |
| --- | ---: | ---: |
| Mixed | 14/32 | 2/8 |
| Heavy infantry | 16/32 | 5/8 |
| Archer | 0/32 | 0/8 |
| Mercenary | 19/32 | 0/8 |

Mean troop losses by ratio, split and mode are in the [separate results tables](summary.md).
Every row in the two JSONL files records the same case key, starting strengths and
headcounts, with the mode's winner, losses and state digest. Tactical rows also count
played half-rounds. The [manifest](arena.json) records the source commit, engine identity
and input digests.

Reproduce with SDK 10.0.405. The setup and commands are in the [arena protocol](../../../docs/strategy/tactical-arena.md).

- [Tactical individual records](tactical.jsonl)
- [Instant individual records](instant.jsonl)
