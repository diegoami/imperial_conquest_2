# Multi-civilization campaign planning (#2175)

Reserve before tuning on main `1625304e`, including #2250 and #2251.
Development uses 58101–58103. Hold out 58151 and 58152 for paired
campaigns as Ptolemaic, Seleucid, Carthage, Rome and Greece. These
are the five largest mean final city counts in the historical v3 table.
This tests finishing conquests and does not represent every start.

Use Classical Faithful, human-seat Focus v2, 480 rounds, unchanged
opponents and the external host. Compare against v3. Freeze the candidate
before reading holdout results. Report paired wins, seat losses and final
city counts by civilization. Verify each win from the journal.

## Selection

Freeze the opt-in v4 policy at `7aec060d` before inspecting either holdout
arm. Development used 58101. The v3 control runs from a separate build
of the merged baseline. Both builds use the same engine, data and settings.
The external journal is the source for replay verification.

For additional evidence of play in the desktop observer path, separately
reserve 58171 and 58172 as live demonstrations with the same five seats.
These use tactical AI vs AI battles and have no paired control. Repeat any
wins and compare the complete output including the final state hash.
