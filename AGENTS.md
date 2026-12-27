# Guide for coding agents

A Unity 6 / C# demo of client-side prediction and server reconciliation (rollback). It is a portfolio project, so
clear code and honest documentation matter as much as features. Start with [README.md](README.md).

## Where things are

| Path | Contents |
|---|---|
| `Assets/Scripts/Core` | Payload structs, `RingBuffer`, and `SimulationMath` (the one physics step) |
| `Assets/Scripts/Networking` | `FakeNetworkPipe`: in-process network, and the only place latency and loss are set. Client and server see only `IClientConnection` and `IServerConnection` |
| `Assets/Scripts/Entities` | `ServerEntity`, `ClientEntity` (prediction, rollback), `ClientSession` (joining), `LeadKeeper` (staying the right distance ahead), `InterpolatedEntity` |
| `Assets/Scripts/DebugTools` | `RollbackDemo` builds the whole demo scene in code; controls and error graph |
| `Assets/Tests` | Unity EditMode and PlayMode suites |
| `tests/headless` | Compiles the real source against `UnityStubs.cs`, so most tests run without Unity |
| `docs` | [Design notes](docs/design-notes.md), [decisions](docs/adr/), [known debt](docs/technical-debt.md), [Unity CI](docs/unity-ci-setup.md) |

## Commands

Both need the .NET 10 SDK, not Unity:

```
dotnet test tests/headless
dotnet format whitespace . --folder --include Assets/Scripts/ Assets/Tests/ tests/headless/ --verify-no-changes
```

Keep the trailing slashes in the second command. Without them it checks nothing and passes.

Unity's own suites run on GitHub for every pull request. To run them locally, use Unity 6000.3.2f1 exactly.

## Rules the code depends on

- `ClientEntity.CurrentTick` is the last simulated tick, and `StateBuffer` always holds its state. A correction must
  replay up to and including `CurrentTick`. Stopping one tick short was the project's worst bug.
- The simulation advances only in fixed 1/60 s ticks. Never use `Time.deltaTime` or random values inside a tick.
- Client and server must both step through `SimulationMath`, or predictions will never match.
- Both count time with `FixedStepClock`. Do not add a second accumulator.
- Nothing is global: pass the network in ([ADR-017](docs/adr/adr-017-network-passed-in.md)). Do not add static state.
- Hot paths allocate no memory: no LINQ, closures, boxing or new collections per tick or frame. Tests enforce this.
- The client runs ahead of the server so inputs arrive in time. Read
  [ADR-016](docs/adr/adr-016-join-and-rejoin.md), [ADR-019](docs/adr/adr-019-measured-round-trip.md),
  [ADR-020](docs/adr/adr-020-trim-extra-lead.md) and [ADR-021](docs/adr/adr-021-no-snaps-when-latency-rises.md) before changing how it joins or keeps its lead.

## Pitfalls

- Shapes made in code do not bring their shader into a build and render bright pink. `MainScene` references
  `DemoSurface.mat` for this reason.
- `tests/headless` can pass while Unity fails. A new `UnityEngine` call may need adding to `UnityStubs.cs`.
- Every file under `Assets` needs its `.meta` file. Move and rename them together.
- `Time.unscaledTime` stands still in EditMode, so `FakeNetworkPipe` uses another clock there.
- A few rollbacks at 0% loss while the browser demo loads come from slow frames. They should stop once it settles.
- Unity test runs on GitHub usually take 4 minutes. One that passes 8 is probably frozen: read its log before rerunning.
- Build shapes from Unity's built-in meshes, not `CreatePrimitive`: it adds colliders that web builds leave out, and logs
  an error for each.
- Call `GuiScale.Apply()` first in every `OnGUI`, or text is tiny on high-density screens.

## Making a change

1. Branch from `dev`. Never push to `dev` or `main`, and never force-push.
2. For a bug, write a test that fails first.
3. One logical change per commit, with a Conventional Commits message (`fix: ...`, `docs: ...`) of up to 72 characters.
4. Update `CHANGELOG.md`, and `docs/technical-debt.md` if you add or pay off debt. Record design decisions in `docs/adr/`.
5. Open a pull request into `dev` (squash merge). Releases go from `dev` to `main` with a merge commit.
6. "Simulation tests (no Unity)" and "Run Unity Tests" must pass. **A skipped check was not run.** Say so, and never
   report it as passed.

Merging into `main` rebuilds and publishes the [browser demo](https://harmandeeppal.github.io/deterministic-rollback-toy/),
so ask the owner first. The release pull request builds it before the merge: download `browser-demo` from its run and try
it in a browser, as bugs have passed every test and shown up only there.

The repository is public. Never commit passwords, Unity licence files (`.ulf`, `.alf`) or personal details. The Unity
login exists only as GitHub secrets.
