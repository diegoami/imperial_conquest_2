# Focus against the Computer general

Focus won 12 of 128 attacks at three quarters of its opponent's strength and
44 of 128 at equal strength. Instant resolution loses all of these fights.
**1.50 was the lowest tested ratio with at least half the attacks won.**
The experiment does not locate the crossing between 1.00 and 1.50.
Keep Focus experimental. The existing Computer general won more often overall.

## Tactical evaluation

Each row covers the same 128 starts per general. The last two columns count
where switching the attacker changed the winner.

| Power ratio | Focus wins | Computer wins | Only Focus won | Only Computer won |
| ---: | ---: | ---: | ---: | ---: |
| 0.50 | 0 | 0 | 0 | 0 |
| 0.75 | 12 | 11 | 6 | 5 |
| 1.00 | 44 | 49 | 16 | 21 |
| 1.50 | 114 | 119 | 2 | 7 |
| 2.00 | 127 | 127 | 0 | 0 |

At parity, heavy infantry won 18/32, mixed 12/32, mercenary 9/32 and archers
5/32. The heavy infantry result suggests testing separate estimates by army
composition. Even winning can cost the army. In development, the mixed attack
against archers on seed 220702 at 0.75 lost 7,171 of 7,525 troops and won.

## Instant evaluation

| Power ratio | Attacker wins |
| ---: | ---: |
| 0.50 | 0/128 |
| 0.75 | 0/128 |
| 1.00 | 0/128 |
| 1.50 | 128/128 |
| 2.00 | 128/128 |

Every instant result matched the [baseline](../tactical-arena-baseline/README.md).
The [loss tables](evaluation/summary.md), [tactical](evaluation/tactical.jsonl)
and [instant](evaluation/instant.jsonl) records and [manifest](evaluation/arena.json)
include all evaluation cases. No watchdog fired.

## Development and play

The [protocol](../../../docs/strategy/tactical-arena.md) fixes the armies and seeds.
Each development trial has 64 starts per ratio. All three share the baseline
instant rows for those seeds.

| Trial and raw tactical rows | 0.50 | 0.75 | 1.00 | 1.50 | 2.00 |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Left front, use every shot](development-1.jsonl) | 0 | 4 | 22 | 61 | 64 |
| [Left rear, reserve melee](development-2.jsonl) | 0 | 6 | 28 | 56 | 64 |
| [Right rear, shooters first](development-3.jsonl) | 0 | 4 | 28 | 56 | 64 |

Trial 2 won most at or below parity. These changes were tested together, so
the results cannot isolate the effect of placement. Focus packs the left rear
and waits for enemies to come within a three-square charge with enough moves
to attack. Cavalry can then reinforce an infantry target. Up to four attackers
benefit from focusing on one enemy. Archers shoot within two squares and
prefer close, low-morale targets. A unit in contact saves its final move to
set a melee target. From half-round 22 it pursues stragglers. It avoids steps
exposed to multiple enemies when possible. It never orders surrender or a
withdrawal. No retreat advantage has been established.

In the arena both sides retain Computer copy-in and slow advance. Focus uses
human order validation during its half-round and restores control before
the driver ends it. In campaigns the seat has normal human rules, including
different starting morale and movement. Focus reads the seat's battle view
and submits place, move, shoot, attack and end orders through the host.
Its attack odds are estimates from the development table. Size, quality,
morale and composition vary more in campaigns.
