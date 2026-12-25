# The strategist: a programmed player for any nation

`tools/Experiments/Strategist` ([#2188](https://github.com/diegoami/imperial_conquest_2/issues/2188)). It plays a Classical campaign alone, for whichever nation it is given, through
the same reads and orders as the MCP seat. Nothing in it names a nation, a town or a coast. The production AI is unchanged and plays every other nation.

## Frozen version 1: prediction before the evaluation

Tuned on development seeds 270 to 276. Seeds 1001 to 1010 were reserved in #2187 and had not been played by anything when this was committed.

| Nation (towns at start) | On development seeds | Predicted wins of 10 |
| --- | --- | --- |
| Seleucid (62) | 4 of 6 won, the others 303 and 316 towns | 5 to 8 |
| Ptolemaic (46) | 5 of 6 won, the other 297 towns | 6 to 9 |
| Rome (25) | 0 of 6 won, best 268 towns | 0 to 2 |
| Macedonia (16) | 0 of 6 won, best 320 towns; three seats lost before round 120 | 0 to 1 |
