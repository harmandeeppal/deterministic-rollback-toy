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
- An answer slower than 3 seconds is ignored too. It means the game was frozen, as in a hidden browser tab. Using it
  would start the client hundreds of ticks ahead, and a rejoin never moves it back.

## Consequences

- Joining works under packet loss, and the client uses only what a real one could know.
- The measurement includes time spent waiting for the next frame, so the client may start a tick or two further ahead.
- The round trip is measured only when joining or rejoining. If latency falls, the client keeps its larger lead.
- One-way latency above 1.5 seconds prevents joining. The demo's slider stops at 1 second.

## Verification

`JoiningTests` controls the clock and the answers through `IClientConnection`: timing, retries, a slow answer after a
retry, and a freeze. `tests/headless/EndToEndTests.cs` loses each packet in turn.
