# ADR-018: Smooth corrections in the drawing, not the simulation

Date: 2026-12-26. Status: accepted.

## Problem

When the server corrected the client, the rendered cube jumped to the new position in one frame. Rejoining did the same.

## Options

1. **Blend the simulation towards the server.** The client would keep simulating from positions it knows are wrong, so
   later predictions would be wrong too.
2. **Keep drawing the old path and fade to the new one.** Accurate, but needs a second history to be simulated.
3. **Draw with an offset that shrinks to zero.** The simulation is corrected at once, and only the drawing lags.

## Decision

Option 3. `ClientEntity.TotalCorrection` adds up how far corrections have moved the position to draw.
`InterpolatedEntity` compares it with the last value it saw, starts from where it already was, and removes 95% of the
difference within 0.2 seconds. The decay is exponential, so the speed is the same at any frame rate.

The view reads a running total instead of listening to an event, so several corrections in one frame need no special
handling, and there is nothing to unsubscribe.

## Consequences

- The drawn position is wrong for a moment after a correction. Anything that needs accuracy, such as hit detection, must
  use the simulation's state.
- There is no size limit: a very large correction also glides. A game with walls would jump straight there instead.
- The first position is never smoothed, because nothing has been shown yet.

## Verification

`InterpolatedEntityTests` checks that a rollback never jumps or overshoots, that hard snaps and rejoins start from where
the cube was drawn, and that the result does not depend on the frame rate.
