# Changelog

Notable changes, newest first. The project has no numbered releases yet.

## Unreleased

### Added
- Playable demo scene with controls and a live prediction-error graph. Not yet run in Unity.
- `HeadlessTests`: runs the simulation without Unity, on GitHub Actions for every push and pull request.
- Joining the server through a request and welcome packet, and rejoining when the client falls out of step
  ([ADR-016](Docs/adr/adr-016-join-and-rejoin.md)).
- Replay benchmark, MIT licence, and rule files for the `dev` and `main` branches.

### Changed
- Latency and packet loss are set only on `FakeNetworkPipe`. The `latencyMs` and `lossChance` fields on
  `ClientEntity`, `ClientEntityBehaviour` and `ServerEntity` are gone.
- The 300-tick stress test asserts zero allocations. It used to pass whatever happened.
- README: replaced unsourced timings with measured ones, and corrected the packet-loss, latency and
  interpolation-delay figures.

### Fixed
- Rollback corrections stopped one tick short and never reached the live prediction.
- Hard snaps were overwritten by old predictions.
- The first update after a welcome packet threw an exception.
- The latency, packet loss and Auto-Move controls had no effect.
- The client allocated memory on every update, and the server left a network subscription behind when destroyed.

## 2026-01-13

- Phases 1 to 10: simulation core, simulated network, client prediction, server, reconciliation, interpolation,
  debug drawing and controls.
