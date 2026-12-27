# ADR-021: No snaps when latency rises

Date: 2026-12-27. Status: accepted.

## Problem

Measured frame by frame, raising latency from 50 to 1000 ms made the rendered cube leap twice: 29 units, then 66 units
two seconds later. The cube is 0.8 wide, so gliding through that in 0.2 seconds still looked like a snap. There were four
causes:

1. Rejoining skipped 58 ticks at once.
2. The welcome state was used as if the server would still be there 124 ticks later, and that was then corrected.
3. While inputs were late, the server applied none, so the two sides moved apart. Lost packets did this too.
4. Nothing slowed the cube down, so every disruption left it drifting faster, which made each later error larger.

## Options

1. **Glide for longer.** Hides the leap, but blue would be far from the truth for seconds.
2. **Jump, but predict the welcome state.** Fixes only the second leap.
3. **Catch up by running fast**, and make the errors smaller at their source.

## Decision

Option 3, and option 2 where a jump is still needed.

- A rejoin that is up to 90 ticks short runs the client 50% fast until it has gained them. `LeadTrimmer`, which already
  ran it slow to give lead back ([ADR-020](adr-020-trim-extra-lead.md)), became `LeadKeeper` and does both.
- Further behind than that, or when first joining, the client jumps. It first works out where the server will be.
- The server repeats the last input it knows, even one that came too late for its own tick. It stops after 1.5 seconds of
  hearing nothing, so a player who has gone does not keep moving. Late inputs are still not confirmed, because that is how
  the client learns that it must catch up.
- `SimulationMath` has drag. Speed levels off at 10 units per second.

## Consequences

- The largest correction in that test fell from 66 units to 0.3, and blue never moves faster than it plausibly could.
- At 1000 ms and 50% loss, the largest correction fell from 1.8 units to 0.1 when moving in a circle. Sudden changes of
  direction are harder to guess, and still cause corrections of up to 0.9.
- Recovering takes about 2 seconds longer than jumping did. There are many small corrections until it is done.
- The view zooms out less at high latency, because the cubes are closer together.

## Verification

`tests/headless/EndToEndTests.cs` checks every frame of the rendered cube while latency and loss rise, and that a long
freeze needs only one jump. `LeadKeeperTests`, `ServerEntityTests` and `SimulationMathTests` cover the parts.
