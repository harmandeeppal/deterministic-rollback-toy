# Changelog

Notable changes, newest first. The project has no numbered releases yet.

## Unreleased

### Added
- Corrections and rejoins glide on screen instead of jumping ([ADR-018](docs/adr/adr-018-smooth-corrections.md)).
- `AGENTS.md` and `CLAUDE.md`: one guide to the project for coding agents.
- Playable demo scene with controls and a live prediction-error graph.
- The demo can be [played in a browser](https://harmandeeppal.github.io/deterministic-rollback-toy/), and is republished whenever `main` changes.
- Unity's EditMode and PlayMode suites run on GitHub Actions for every pull request into `dev` or `main`.
- `tests/headless`: runs the simulation without Unity, on GitHub Actions for every pull request.
- Joining the server through a request and welcome packet, and rejoining when the client falls out of step
  ([ADR-016](docs/adr/adr-016-join-and-rejoin.md)).
- Replay benchmark, MIT licence, and rule files for the `dev` and `main` branches.
- Stress test: 40 sessions with random latency, loss, clock jumps and desyncs must each settle.

### Changed
- When latency rises, the client runs fast to catch up instead of jumping, and the server repeats the last input it
  knows until inputs are on time again ([ADR-021](docs/adr/adr-021-no-snaps-when-latency-rises.md)).
- Cubes have drag, so they have a top speed and slow down when you let go.
- Join requests and welcomes can be lost like any other packet, and the client asks again every half second.
- The client measures its delay to the server instead of reading it from the network settings
  ([ADR-019](docs/adr/adr-019-measured-round-trip.md)).
- The rendered cube trails the prediction by one tick instead of two, so it is 17 ms more up to date.
- Tests check results instead of only checking that nothing crashed. Some never called the project's code, and one packet
  loss test could not fail. Duplicates, and allocation checks that measured the whole editor, are gone.
- The simulated network is an ordinary object passed to the client and server, not a global one, so several sessions can
  run side by side. Each side sees only its own connection ([ADR-017](docs/adr/adr-017-network-passed-in.md)).
- `ServerEntity` is a plain class with a `ServerEntityBehaviour` wrapper, matching the client.
- Folders outside Unity's control are lowercase: `docs` and `tests/headless`.
- Tests are named after the behaviour they cover, not the development phase that added them.
- Client and server share one `FixedStepClock` instead of each counting ticks. The server no longer warns when a frame
  needs exactly the maximum number of ticks.
- Constants use C#'s PascalCase. The headless build rejects constants that start in lowercase and private fields without
  an underscore, though it cannot detect all-capitals names. Counters other code only reads can no longer be set.
- `ClientEntityBehaviour` and `InterpolatedEntity` moved to the `DeterministicRollback.Entities` namespace.
- Removed code the demo never used: velocity extrapolation, its toggle, and `RingBuffer.ClearRange`.
- The browser page is titled "Deterministic Rollback Toy".
- Removed Unity's unused AI and multiplayer-centre packages.
- Removed `DebugCubes` and its 8 tests, `GCVerificationUI`, and the January planning notes. The demo used none of them.
- Pull requests need the Unity suites to pass, as well as the simulation tests. Pull requests
  into `main` must also build the browser demo, so it can be tried before a release.
- Latency and packet loss are set only on `FakeNetworkPipe`. The `latencyMs` and `lossChance` fields on
  `ClientEntity`, `ClientEntityBehaviour` and `ServerEntity` are gone.
- The 300-tick stress test asserts zero allocations. It used to pass whatever happened.
- README: replaced unsourced timings with measured ones, and corrected the packet-loss, latency and
  interpolation-delay figures.

### Fixed
- After latency rose and fell, the client stayed too far ahead for good. It now runs 10% slow until its lead is right
  ([ADR-020](docs/adr/adr-020-trim-extra-lead.md)).
- A server state overtaken on the way could undo a newer correction.
- Rollback corrections stopped one tick short and never reached the live prediction.
- Hard snaps were overwritten by old predictions.
- The first update after a welcome packet threw an exception.
- The latency, packet loss and Auto-Move controls had no effect.
- Controls and graph text were tiny on high-density laptops and phones.
- Steering diagonally with WASD pushed 41% harder than steering straight.
- The browser console showed four collider errors.
- Built versions of the demo rendered bright pink, and Auto-Move had no visible checkbox.
- The interpolation memory test failed at random, because it measured the whole editor's memory.
- The client allocated memory on every update, and the server left a network subscription behind when destroyed.

## 2026-01-13

- Phases 1 to 10: simulation core, simulated network, client prediction, server, reconciliation, interpolation,
  debug drawing and controls.
