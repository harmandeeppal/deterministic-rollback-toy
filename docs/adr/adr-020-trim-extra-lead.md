# ADR-020: Give back extra lead by running slightly slow

Date: 2026-12-26. Status: accepted. `LeadTrimmer` became `LeadKeeper` in [ADR-021](adr-021-no-snaps-when-latency-rises.md).

## Problem

A rejoin only ever moves the client forward ([ADR-016](adr-016-join-and-rejoin.md)). After latency went from 50 to
1000 ms and back, the client stayed 63 ticks ahead instead of 5, for good. Its inputs waited a second on the server, and
in the demo the server's cube trailed far behind until the page was reloaded.

## Options

1. **Jump back.** Instant, but the server already holds the inputs for the ticks the client would repeat, and ignores
   new ones. Steering by hand would be mispredicted.
2. **Stop until the server catches up.** Simple, but the player's cube would freeze for up to a second.
3. **Run slightly slow until the extra is gone.** Nothing jumps or freezes, but it takes a few seconds.
4. **Adjust the speed all the time, both ways.** Also replaces rejoining, but is harder to tune and to follow.

## Decision

Option 3, in `LeadTrimmer`.

- Each server state names the newest input received when its tick was simulated. The difference is how many ticks early
  inputs arrive, so nothing new is sent.
- The client looks at 60 states and takes the tightest. If even that one had more than four spare ticks, it runs 10% slow
  until two are left, which is what joining aims for.
- States from before the trim ended still show the old lead, so they are not counted again.
- Joining or rejoining cancels a trim.

Ticks are still exactly 1/60 s. Only how often they run changes, so the simulation stays deterministic.

## Consequences

- Trimming 58 ticks takes about 10 seconds, plus a second to notice.
- Lost packets make inputs look later than they are, so under heavy loss the client may keep more lead than it needs.
- A lead that is too large by one or two ticks is left alone.

## Verification

`LeadKeeperTests` covers the decision by itself. `tests/headless/EndToEndTests.cs` raises and lowers latency, raises it
again during a trim, and checks that steady loss does not shrink the lead.
