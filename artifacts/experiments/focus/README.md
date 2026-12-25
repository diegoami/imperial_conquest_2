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

## Paired Classical openings

Each mode used Rome, Greece and Macedonia on seeds 270–277. All 48 games
reached the 24-round cap. The comparison measures early expansion. It
does not measure conquest rates or isolate the general from the new
attack decisions. The two modes share starting states and can diverge
from the first attack onward.

The tactical seat won 46/64 attacks and 12/25 defences. All 10,508 board
orders were accepted. Some attacks failed despite large apparent advantages.
In the [Greece 277 replay](greece-277/manifest.json), orders 259 and 661
close two losses to Macedonia. In the second, Greece's 73,331 troops lost
to 11,095. Army power alone misses match-ups like this. A future study
should include campaign-sized armies, unit counts and quality before
treating the small arena estimates as calibrated campaign odds.

Focus ended ahead in towns in 3 pairs, tied in 4 and behind in 17. The gap
averaged 9.875 towns in favour of instant play. Rome and Greece account
for most of the difference. Keep instant as the default.

## Instant campaigns

| Nation | Towns at end by seed, 270–277 | Mean towns | Field wins | Field losses |
| --- | --- | ---: | ---: | ---: |
| Rome | 53, 57, 57, 53, 58, 56, 57, 57 | 56.00 | 32 | 1 |
| Greece | 41, 39, 39, 48, 42, 35, 38, 47 | 41.12 | 14 | 2 |
| Macedonia | 24, 20, 22, 35, 24, 28, 27, 24 | 25.50 | 29 | 1 |
| All |  | 40.88 | 75 | 4 |

## Tactical campaigns

| Nation | Towns at end by seed, 270–277 | Mean towns | Field wins | Field losses |
| --- | --- | ---: | ---: | ---: |
| Rome | 32, 36, 31, 57, 30, 33, 55, 56 | 41.25 | 26 | 11 |
| Greece | 26, 22, 39, 28, 26, 26, 22, 26 | 26.88 | 14 | 14 |
| Macedonia | 24, 16, 23, 34, 24, 28, 22, 28 | 24.88 | 18 | 6 |
| All |  | 31.00 | 58 | 31 |

## Reproduce

From the checkout root with .NET 10 and Python 3, use fresh directories.
The campaign collector checks the opening hashes, the terminal rows,
the tactical report counts and whether any board order was refused.
The [tactical](campaigns/tactical.jsonl) and [instant](campaigns/instant.jsonl)
files keep each campaign result and the final state hash. The full local
records can be replayed with the experiments CLI.

```bash
dotnet build tools/Experiments -c Release --nologo -v q
dotnet run --project tools/Experiments -c Release --no-build -- arena --attacker focus --split evaluation --out rendered/focus-evaluation
for mode in tactical instant; do
  python3 tools/Experiments/batch.py "../issue-2207-$mode" --battles "$mode" \
    --seats rome,greece,macedonia --seeds 270-277 --rounds 24 --jobs 4
done
python3 tools/Experiments/focus-campaigns.py --instant ../issue-2207-instant \
  --tactical ../issue-2207-tactical --out rendered/focus-campaigns
dotnet run --project tools/Experiments -c Release --no-build -- verify ../issue-2207-tactical/rome-270
```
