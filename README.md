# Deterministic Rollback Toy

**A reference implementation of Client-Side Prediction and Server Reconciliation for low-latency multiplayer games.**

[![Headless tests](https://github.com/harmandeeppal/deterministic-rollback-toy/actions/workflows/headless-tests.yml/badge.svg?branch=main)](https://github.com/harmandeeppal/deterministic-rollback-toy/actions/workflows/headless-tests.yml)
[![Unity tests](https://github.com/harmandeeppal/deterministic-rollback-toy/actions/workflows/unity-tests.yml/badge.svg?branch=main)](https://github.com/harmandeeppal/deterministic-rollback-toy/actions/workflows/unity-tests.yml)
[![Unity](https://img.shields.io/badge/Unity-6000.3.2f1-blue)](https://unity.com/)

**[Play the demo in your browser](https://harmandeeppal.github.io/deterministic-rollback-toy/)** (best on a computer, about 10 MB)

![The demo: two forced desyncs are corrected, then latency rises to 306 ms and packet loss to 30% without a snap](docs/images/rollback-demo.gif)

## What it shows

In an online game, waiting for the server before showing your own movement feels slow: at 150 ms ping, every key press
would take at least 150 ms to appear. This demo hides that delay the way many competitive games do:

1. **Predict:** the client moves immediately and sends its input to the server.
2. **Decide:** the server runs its own 60Hz simulation, and its result is final.
3. **Correct:** when the server disagrees, the client rolls back to the server's state and replays its inputs since then.

Each input is sent three times, so losing two packets in a row costs nothing. The client allocates no memory while
running, and rejoins by itself when it falls out of step.

The network is simulated in-process, with adjustable latency and packet loss.

## Run the demo

[Play it in your browser](https://harmandeeppal.github.io/deterministic-rollback-toy/), or open the project in Unity 6000.3.2f1,
open `Assets/Scenes/MainScene.unity` and press Play.

- **Red** is the server's truth, **green** is the client's prediction, **blue** is what the player would see: it
  glides through corrections instead of jumping.
- Drag the latency and packet loss sliders, or turn off Auto-Move and steer with WASD. The cube
  slows down when you let go. The view widens with latency, to keep the server and the prediction both in sight.
- **Force Desync** teleports the server by 1 unit. The graph along the bottom shows the prediction error jump,
  then return to zero once the correction has crossed the network.

## How it works

```
Client                                       Server
  sample input, predict tick N
  send inputs N, N-1, N-2  ---- latency ---->  simulate tick N with the input
  compare with own tick N  <--- and loss ----  send state N
  if different: roll back to N, replay to now
```

The client runs a few ticks ahead of the server, so its inputs arrive before they are needed.

| Decision | Benefit | Cost |
|---|---|---|
| Each input sent three times | Survives two lost packets in a row | 1.44 KB/s more traffic |
| Server never waits for clients | One slow client cannot stall the game | Late inputs cause corrections |
| Client always predicts | Movement feels instant | Wrong predictions need correcting |
| Corrections glide on screen | No visible jumps | The drawn position is briefly wrong |
| Rejoin when out of step | Recovers from freezes and latency rises | The client skips ahead |
| Run 10% slow when too far ahead | Recovers when latency falls, with no jump | Takes a few seconds |

More detail: [design notes](docs/design-notes.md), [how joining works](docs/adr/adr-016-join-and-rejoin.md), [how it measures delay](docs/adr/adr-019-measured-round-trip.md), [how it gives back extra lead](docs/adr/adr-020-trim-extra-lead.md), [how it avoids snaps when latency rises](docs/adr/adr-021-no-snaps-when-latency-rises.md) and [known debt](docs/technical-debt.md).

## Performance

### Allocations

**Hot paths allocate 0 bytes.** `tests/headless` asserts this over 1,000 frames of a connected session at 50% packet loss, and separately for interpolation. That is measured on .NET 10. In Unity, `AllocationTests` and `InterpolatedEntityTests` check the same with Unity's own allocation recorder.

### Replay Cost

When a prediction was wrong, the client rolls back and replays every tick since. Time for one correction:

| Ticks replayed | P50 | P95 |
|---|---|---|
| 10 | 0.1 µs | 0.2 µs |
| 60 (1 second) | 0.5 µs | 0.7 µs |
| 300 (the limit) | 2.1 µs | 2.8 µs |

Measured on an AMD Ryzen 7 7730U with .NET 10 in Release, 5,000 samples each. Unity's runtime will differ, and real game physics would cost far more than this point mass. To reproduce:

```
dotnet test tests/headless -c Release --filter "FullyQualifiedName~ReplayBenchmark" --logger "console;verbosity=detailed"
```

Two limits keep the client from falling into a spiral: it simulates at most 10 ticks per frame, and a correction older than `MaxResimulationTicks` (300 ticks) snaps to the server's state instead of replaying.

## Testing

| Suite | Tests | Where it runs | Status |
|---|---|---|---|
| `tests/headless` | 181 | GitHub Actions, or any machine with .NET | See the badge at the top |
| EditMode and PlayMode | 96 | Unity 6000.3.2f1 on GitHub Actions | See the badge at the top |

`tests/headless` includes 86 of the 96 Unity tests, plus regression and end-to-end tests of its own.

**Run without Unity** (needs the .NET 10 SDK):
```
dotnet test tests/headless
```
Compiles the real simulation source against a small `UnityEngine` stand-in, then runs most of the Unity tests plus
end-to-end client/server tests with seeded packet loss. CI runs this on every pull request.

**Run in Unity:**
```
Window → General → Test Runner → EditMode and PlayMode → Run All
```

## Project layout

| Folder | Contents |
|---|---|
| `Assets/Scripts` | The simulation, simulated network, client, server and demo tools |
| `Assets/Tests` | Tests that run inside Unity |
| `tests/headless` | Tests that run without Unity |
| `docs` | Design notes, decisions and known debt |
| `Packages`, `ProjectSettings` | Unity's own configuration |

Unity fixes the names `Assets`, `Packages` and `ProjectSettings`, and C# folders match their namespaces, so those are
capitalised. Everything else is lowercase.

## Known limitations

1. **Single-platform float determinism only**
   - Client and server match because both run the same build in one process
   - Cross-platform determinism requires fixed-point math

2. **One client**
   - Each simulated network connects one client to one server, because packets carry no client ID
   - Production: Address packets and keep an input buffer per client

3. **No jitter buffer**
   - Assumes stable frame timing
   - Production: Add adaptive jitter buffer for unstable connections

4. **No compression**
   - Raw struct serialization (24 bytes per state)
   - Production: Delta compression (send position diff, not absolute)

5. **Direct Unity time APIs**
   - EditMode/PlayMode conditional branch
   - Production: Use ITimeProvider abstraction for testability

## Learning resources

**Recommended Reading:**
- [Gabriel Gambetta: Fast-Paced Multiplayer](https://www.gabrielgambetta.com/client-server-game-architecture.html)
- [Valve: Source Engine Networking](https://developer.valvesoftware.com/wiki/Source_Multiplayer_Networking)
- [Glenn Fiedler: Networked Physics](https://gafferongames.com/post/introduction_to_networked_physics/)

**Professional References:**
- Overwatch: [GDC 2017 - Gameplay Architecture and Netcode](https://www.youtube.com/watch?v=W3aieHjyNvw)
- Rocket League: [GDC 2018 - It IS Rocket Science!](https://www.youtube.com/watch?v=ueEmiDM94IE)
- VALORANT: [Riot Games - Netcode Analysis](https://technology.riotgames.com/news/valorants-128-tick-servers)

## License

MIT License. See [LICENSE](LICENSE).
