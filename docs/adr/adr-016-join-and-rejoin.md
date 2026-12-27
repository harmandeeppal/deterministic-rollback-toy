# ADR-016: Join before simulating, and rejoin when out of step

- **Date:** 2026-12-25
- **Status:** Accepted. [ADR-019](adr-019-measured-round-trip.md) replaces its last two consequences, and
  [ADR-020](adr-020-trim-extra-lead.md) the one before them. [ADR-021](adr-021-no-snaps-when-latency-rises.md)
  replaces most of its jumps.
- **Code:** `ClientEntity.Connect` and `HandleWelcomePacket`

## Context

The server never waits for input. For an input to be used, it must arrive before the server simulates its tick,
so the client has to run ahead of the server by at least the one-way latency.

The welcome packet that sets this lead existed, but nothing outside the tests ever requested one. The client
started at tick 0, was never ahead, and at 50 ms latency the server used none of its inputs. The lead can also be
lost mid-session: latency rises, or the client freezes while the server carries on.

## Options

1. **Join once.** Simple, but a latency rise or a freeze breaks the session permanently.
2. **Adjust the client's clock continuously**, running slightly fast or slow to hold the lead. This is smoother and
   common in shipped games, but needs a controller to tune and changes how ticks map to frames.
3. **Join, then rejoin when the lead is lost.** Reuses the join path and needs one counter.

## Decision

Option 3.

- `Connect()` requests a welcome packet, and the client does not simulate until it arrives.
- The client starts at `startTick + max(3, ceil(RTT / tick)) + 2`. The packet spends half the RTT in flight, so the
  client ends up ahead by the one-way latency plus two spare ticks.
- It requests a new welcome when any of these happens:
  - a server state arrives for a tick the client has not reached;
  - 30 states in a row (0.5 s) were simulated without its input;
  - a correction was too old to replay and it had to hard-snap.
- A rejoin only ever moves the client forward. If it is already far enough ahead, the welcome is ignored.
- Server states from before the current session started are ignored, because the client has no history for them.

## Consequences

- The session recovers from latency rises and freezes without outside help.
- A rejoin skips ticks, so the player sees a jump. Option 2 would hide it.
- If latency falls, the client keeps its larger lead. Inputs still arrive in time, but wait longer on the server.
- Join and welcome packets are delayed but never dropped by the simulated network. Over a real one they would need
  a retry.
- RTT is taken from the configured latency. A real client would have to measure it.

## Verification

`tests/headless/EndToEndTests.cs`: joining at 0 to 1000 ms, latency raised from 50 to 300 ms, and a two-second freeze.
In Unity, `RollbackDemoTests` checks joining in the real demo scene.
