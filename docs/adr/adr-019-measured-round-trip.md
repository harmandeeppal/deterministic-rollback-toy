# ADR-019: Measure the round trip while joining, and retry

Date: 2026-12-26. Status: accepted.

## Problem

The client must know the round trip to start far enough ahead of the server ([ADR-016](adr-016-join-and-rejoin.md)).
It read the latency from the simulated network's settings, which a real client cannot do. The simulated network also
never lost join or welcome packets, because losing one would have left the client waiting forever.

## Options

1. **Measure from input confirmations.** Gives a running estimate, but there are no inputs to confirm before joining.
2. **Time the join, using when the last request was sent.** Wrong after a retry: a slow answer to the first request
   would be timed from the second.
3. **Time the join with a stamp the server sends back.** Each answer says which request it belongs to.

## Decision

Option 3. `JoinRequest.sentAt` holds the client's clock, and the server copies it into the welcome. The round trip is the
client's clock now, minus that stamp. The two clocks are never compared, so they need not agree.

- While unanswered, the client asks again every 0.5 seconds. Extra answers are ignored.
- A measurement that includes a frame longer than 0.05 seconds is thrown away, and the client asks again at once.
  In a browser, slow frames and a jump in Unity's clock (about 2.3 seconds) come just as the client is joining. Counting
  the jump started the client 140 ticks too far ahead, and a rejoin never moves it back. Hiding the tab does the same.
- After 1 second without a clean measurement the client accepts any answer, so a slow machine can still join. One frame
  then adds at most 0.1 seconds.

## Consequences

- Joining works under packet loss, and the client uses only what a real one could know.
- The measurement includes time spent waiting for the next frame, so the client may start a tick or two further ahead.
- The round trip is measured only when joining or rejoining. If latency falls,
  [ADR-020](adr-020-trim-extra-lead.md) gives the extra lead back.
- Below 20 frames per second, joining takes about a second longer and the lead is less exact. If inputs then arrive
  late, the client rejoins.

## Verification

`JoiningTests` controls the clock and the answers through `IClientConnection`: timing, retries, a slow answer after a
retry, slow frames, and a machine that is always slow.
`tests/headless/EndToEndTests.cs` loses each packet in turn, and jumps the clock while joining. The jump was found by
measuring a trial browser build: no test had covered it.
