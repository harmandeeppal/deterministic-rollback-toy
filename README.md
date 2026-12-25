# Deterministic Rollback Toy

**A reference implementation of Client-Side Prediction and Server Reconciliation for low-latency multiplayer games.**

[![Headless tests](https://github.com/harmandeeppal/deterministic-rollback-toy/actions/workflows/headless-tests.yml/badge.svg?branch=dev)](https://github.com/harmandeeppal/deterministic-rollback-toy/actions/workflows/headless-tests.yml)
[![Unity](https://img.shields.io/badge/Unity-6000.3.2f1-blue)](https://unity.com/)

---

## 🎯 The Problem

In Mixed Reality and competitive multiplayer games, **Round-Trip Time (RTT) destroys presence and responsiveness**. Consider a player at 150ms ping (the round trip):

1. **Player presses "Jump"** → Input sent to server
2. **75ms later** → Server receives input, simulates jump, sends state back
3. **75ms later** → Client receives state, player finally sees jump
4. **Total delay: 150ms**, plus up to a tick at each end → Game feels sluggish and unresponsive

Traditional lockstep synchronization compounds this problem:
- All clients must wait for the slowest client (Head-of-Line blocking)
- One disconnected player stalls the entire simulation
- No graceful degradation under packet loss

**This destroys the illusion of shared presence.**

---

## 💡 The Solution: Server Authority with Client-Side Prediction

This project implements server authority with client-side prediction, the approach used by many competitive games:

### Core Principles

1. **Server is the Single Source of Truth**
   - Server runs an independent 60Hz simulation
   - Server never rolls back (authoritative physics)
   - Clients reconcile to server state, not vice versa

2. **Client Predicts Optimistically**
   - Client immediately simulates player input locally (0ms visual feedback)
   - Client stores prediction history in ring buffers
   - When server state arrives, client rewinds and replays if prediction was wrong

3. **Graceful Degradation Under Packet Loss**
   - Each input is sent three times, so losing up to two packets in a row costs nothing
   - States sent unreliably (interpolation tolerates drops)
   - No Head-of-Line blocking (UDP semantics)

### Result

- **Input lag hidden:** Players see immediate response (0ms)
- **Server authority maintained:** Physics corrections override client predictions
- **Packet loss resilient:** System continues functioning under network stress
- **Independent:** Server clock does not depend on client framerates

---

## ▶️ Run the Demo

Open the project in Unity 6000.3.2f1, open `Assets/Scenes/MainScene.unity` and press Play.

- **Red** is the server's truth, **green** is the client's prediction, **blue** is what the player would see.
- Drag the latency and packet loss sliders, or turn off Auto-Move and steer with WASD.
- **Force Desync** teleports the server by 1 unit. The graph along the bottom shows the prediction error jump,
  then return to zero once the correction has crossed the network.

---

## 🏗️ Architecture Decision Records

### Why Redundant Unreliable Inputs?

**Decision:** Send inputs unreliably with 3-tick redundancy instead of TCP reliable delivery.

**Rationale:**
- **Survives short bursts:** An input is lost only if three packets in a row are lost. A repeat arrives one or two ticks later, which the client's two spare ticks of lead allow for.
- **Cuts input loss sharply:** With independent loss, an input goes missing with probability loss³:

  | Packet loss | One send | Three sends |
  |---|---|---|
  | 10% | 10% | 0.1% |
  | 33% | 33% | 3.6% |
  | 50% | 50% | 12.5% |

- **Lower latency than TCP:** No retransmission delays. Packet arrives immediately or gets dropped.
- **Bandwidth trade-off acceptable:** input traffic rises from 2.40 to 3.84 KB/s including headers, which is small compared to avoiding TCP overhead.

**Example:**
```
Tick 100: Send [Input100, Input99, Input98]
Tick 101: Send [Input101, Input100, Input99]
Tick 102: Send [Input102, Input101, Input100]
```
If packet at Tick 100 is lost, server still receives Input100 in Tick 101 or 102 packets.

---

### Why Independent Server Clock?

**Decision:** Server runs its own 60Hz time accumulator, independent of client inputs.

**Rationale:**
- **Graceful degradation:** If the client disconnects or lags, the server continues simulating.
- **Room to grow:** Nothing in the clock waits for a client. The demo itself supports one client.
- **Lockstep comparison:** In lockstep, one laggy client blocks everyone. Here, only the laggy client experiences corrections.

**Server Prediction:** When client input is missing, server repeats the previous tick's input, or uses zero if that is missing too. Client reconciles when state arrives.

---

### Why Interpolate Behind the Simulation?

**Decision:** Render between two completed ticks rather than guessing ahead. The blue cube blends from `CurrentTick - 2` to `CurrentTick - 1`, so it trails the prediction by two ticks (33 ms).

**Rationale:**
- **Smooth motion:** Hides the mismatch between 60Hz ticks and the display's frame rate.
- **Corrections still show:** Blue follows the client's prediction, not server-confirmed states, so a large correction is a visible jump.
- **Could be tighter:** Blending up to `CurrentTick` would need only one tick of delay.

**Alternative (0-tick extrapolation):**
```csharp
renderPos = StateBuffer[currentTick-1].position + StateBuffer[currentTick-1].velocity * timer;
```
This eliminates lag but causes visible jitter when rollbacks occur.

---

### Why Optimistic Client Prediction?

**Decision:** Client always trusts its own InputBuffer first during reconciliation (not server's confirmedInputTick).

**Rationale:**
- **Hides latency:** Player sees immediate response to input (0ms).
- **Responsive feel:** Game feels "offline" despite network round-trip.
- **Corrections preserve authority:** If server truly missed an input, the resulting mismatch triggers a rollback to the server's state.

**confirmedInputTick Purpose:**
1. **Staying in step:** After 30 states in a row without its input, the client rejoins the server ([ADR-016](Docs/adr/adr-016-join-and-rejoin.md))
2. **Possible bandwidth saving (not implemented):** Stop repeating inputs that are already confirmed

**Not used as a gate:** Client does NOT discard unconfirmed inputs during reconciliation. This would cause perceived input lag and defeat client-side prediction.

**Desync Example:**
```
Client sends Input100 → All three packets carrying it are lost
Server repeats Input99 = Zero (stationary)
Client predicts Input100 = Forward (movement)
→ Position mismatch
→ Server state arrives with correct position
→ Client reconciles (rewinds to the server's Tick100, replays its own inputs from Tick101)
→ Client's current position is corrected (visible if the error was large)
```

---

### Why Piggybacked Input ACK?

**Decision:** Server includes `confirmedInputTick` in `StatePayload` instead of separate ACK packets.

**Rationale:**
- **Zero bandwidth overhead:** StatePayload already sent every tick. Adding a uint (4 bytes) costs nothing vs separate ACK packets.
- **Slight staleness acceptable:** ACK arrives with next state packet (16.6ms delay) rather than immediately. That is soon enough for its use here.

**Bandwidth comparison:**
- Separate ACKs: 60 packets/sec × (4B payload + 28B overhead) = 1.92 KB/sec
- Piggybacked: 0 additional packets, +4B to existing state = negligible

---

### Why Tick-Based Auto-Move?

**Decision:** Auto-Move derives input from `currentTick`, not `Time.deltaTime`.

**Formula:**
```csharp
float angle = 36f * currentTick * FIXED_DELTA_TIME * Mathf.Deg2Rad;
inputVector = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
```

**Rationale:**
- **Deterministic replay:** Tick N always generates identical input regardless of framerate.
- **Framerate-independent:** Running at 10fps or 1000fps produces same circular path.
- **Debugging:** Replay logs can perfectly reproduce behavior by storing tick sequence.

**Non-deterministic alternative (forbidden):**
```csharp
angle += 36f * Time.deltaTime; // WRONG: cumulative float error, framerate-dependent
```

---

### Time Abstraction Trade-off

**Current Implementation:** Direct Unity time APIs with EditMode/PlayMode handling.

```csharp
private static float GetCurrentTime() => 
    Application.isPlaying ? Time.unscaledTime : Time.realtimeSinceStartup;
```

**Rationale:**
- **Focus on networking concepts:** This is a reference implementation for prediction/rollback, not dependency injection patterns.
- **Fast EditMode tests:** `Time.unscaledTime` is frozen in EditMode. Using `Time.realtimeSinceStartup` enables 0.2s test execution vs 3-5s PlayMode tests.
- **Simplicity for learning:** Avoids DI framework complexity in educational context.

**Production Alternative:** An `ITimeProvider` abstraction.

```csharp
interface ITimeProvider { float CurrentTime { get; } }

class FakeNetworkPipe {
    private readonly ITimeProvider _time;
    FakeNetworkPipe(ITimeProvider time) { _time = time; }
    void SendPacket() { deliveryTime = _time.CurrentTime + latency; }
}
```

**Benefits of ITimeProvider pattern:**
- Pure C# tests (no Unity runtime required)
- Deterministic time control (MockTimeProvider for precise timing tests)
- Swappable implementations (production/test/replay)

**When to use DI pattern:**
- Team projects with multiple network implementations
- Systems requiring pure C# unit tests
- Production games with swappable network backends
- Projects using VContainer, Zenject, or similar DI frameworks

**Framework References:**
- [VContainer](https://vcontainer.hadashikick.jp/)
- [Zenject](https://github.com/modesttree/Zenject)

---

## 📊 Performance Profile

### Allocations

**Hot paths allocate 0 bytes.** `HeadlessTests` asserts this over 1,000 frames of a connected session at 50% packet loss, and separately for interpolation. That is measured on .NET 10. The matching test in Unity (`Phase10GCVerificationTests`) has not been run yet.

---

### Replay Cost

When a prediction was wrong, the client rolls back and replays every tick since. Time for one correction:

| Ticks replayed | P50 | P95 |
|---|---|---|
| 10 | 0.1 µs | 0.2 µs |
| 60 (1 second) | 0.5 µs | 0.7 µs |
| 300 (the limit) | 2.1 µs | 2.8 µs |

Measured on an AMD Ryzen 7 7730U with .NET 10 in Release, 5,000 samples each. Unity's runtime will differ, and real game physics would cost far more than this point mass. To reproduce:

```
dotnet test HeadlessTests -c Release --filter "FullyQualifiedName~ReplayBenchmark" --logger "console;verbosity=detailed"
```

Two limits keep the client from falling into a spiral: it simulates at most 10 ticks per frame, and a correction older than `MAX_RESIM_STEPS` (300 ticks) snaps to the server's state instead of replaying.

---

### Bandwidth Calculation

Calculated from the struct sizes, not measured: nothing is sent over a real network.

**Payload sizes:**
- `InputPayload`: 12 bytes (uint tick=4B, Vector2=8B)
- `StatePayload`: 24 bytes (uint tick=4B, Vector2 pos=8B, Vector2 vel=8B, uint confirmedInputTick=4B)

**Per client (60Hz):**
- **Input packets:** 60/sec × (3 inputs × 12B) = 2.16 KB/sec payload
- **State packets:** 60/sec × 24B = 1.44 KB/sec payload
- **Total payload:** 3.60 KB/sec

**Protocol overhead (UDP + IP headers):**
- UDP header: 8 bytes
- IP header: 20 bytes
- Total overhead: 28 bytes per packet

**Total bandwidth:**
- Input packets: 60 × (36B + 28B) = 3.84 KB/sec
- State packets: 60 × (24B + 28B) = 3.12 KB/sec
- **Total: 6.96 KB/sec per client**

**With 50% packet loss:**
- 6.96 KB sent
- 87.5% of inputs still arrive (12.5% are lost, against 50% if sent once)
- State packets suffer 50% loss but tolerated (each newer state replaces the ones before it)

---

## ⚖️ Trade-offs Table

| Decision | Benefit | Cost |
|----------|---------|------|
| Redundant Inputs (3x) | Survives two lost packets in a row, low latency | 1.44 KB/s more input traffic |
| Unreliable States | Low latency, no HOL blocking | Occasional stale corrections |
| Interpolation | Smooth visuals | 33ms display lag |
| Independent Server | Never stalls waiting for a client | Client resim CPU cost |
| Optimistic Prediction | Responsive input feel, hides latency | Visible corrections on packet loss |
| Piggybacked Input ACK | Zero bandwidth overhead | Slight ACK staleness (16.6ms) |
| Direct Time APIs | Simple, fast EditMode tests | Less flexible than DI |
| Tick-Based Auto-Move | Deterministic replay, framerate-independent | Slightly more complex than deltaTime |

---

## 🎮 How This Differs From Lockstep

**Lockstep Synchronization:**
- All clients advance in sync
- Simulation waits for all inputs before progressing
- One slow/disconnected client blocks everyone
- Deterministic by design (all clients simulate identically)

**This System (Server Authority + Prediction):**
- Server advances independently at 60Hz
- Packet loss affects only the losing client
- Client predicts and corrects locally
- Server is single source of truth
- Graceful degradation (laggy clients don't block others)

**Use Lockstep When:**
- Deterministic replay required (RTS games, fighting games)
- Small player counts (2-4 players)
- Low simulation complexity

**Use Server Authority When:**
- Large player counts (FPS, battle royale)
- Complex server-authoritative physics
- Competitive integrity (anti-cheat)

---

## ⚠️ Known Limitations

1. **Single-platform float determinism only**
   - IEEE 754 float behavior guaranteed within platform (x64 Windows)
   - Cross-platform determinism requires fixed-point math

2. **One client**
   - The simulated network has no client IDs, so every state reaches every listener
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

6. **No prediction smoothing**
   - Large corrections and rejoins are visible jumps
   - Production: Add position/velocity smoothing over 2-3 frames

7. **Not yet verified in Unity**
   - The rollback fixes and the demo scene have been tested without Unity, but not run in the editor

---

## 🚀 For Production Use

**Upgrade Checklist:**

### 1. Time Abstraction
```csharp
// Replace direct Unity API calls
interface ITimeProvider { float CurrentTime { get; } }
```
Use VContainer or Zenject for dependency injection.

### 2. Compression
```csharp
// Delta compression for states
struct StatePayloadDelta {
    uint tick;
    short deltaX;  // 16-bit delta vs full 32-bit float
    short deltaY;
    // ... reduces 24B → 12B per state
}
```

### 3. Jitter Buffer
```csharp
// Adaptive buffering for unstable connections
const uint JITTER_BUFFER_SIZE = 3; // buffer 3 ticks (50ms)
```

### 4. Buffer Management
- `BUFFER_SIZE` (4096 ticks, 68 seconds) is far more than the 5 seconds that can be replayed; size it to what you need

### 5. Cross-Platform Determinism
```csharp
// Replace float with fixed-point math
struct FixedPoint { int value; } // 16.16 fixed-point
```

### 6. Bandwidth Throttling
- Adaptive send rates based on network conditions
- Send states only when position/velocity changes exceed threshold
- Compress input batches (bit packing)

### 7. Security
- Input validation (rate limiting, range clamping)
- Server-side physics verification (detect speed hacks)
- Encrypted transport layer (DTLS over UDP)

---

## 📁 Project Structure

```
/Assets
├── /Scripts
│   ├── /Core
│   │   ├── SimulationMath.cs          # Deterministic Integrate()
│   │   ├── Slot.cs                    # Ghost data protection wrapper
│   │   ├── RingBuffer.cs              # History storage with tick validation
│   │   ├── InputPayload.cs            # Client input (tick, Vector2)
│   │   ├── StatePayload.cs            # Server state (tick, pos, vel, confirmedInputTick)
│   │   └── WelcomePacket.cs           # Handshake (startTick, startState)
│   ├── /Networking
│   │   ├── FakeNetworkPipe.cs         # Latency + loss simulation
│   │   ├── Packet.cs                  # Generic packet wrapper
│   │   └── InputBatch.cs              # 3-tick redundancy container
│   ├── /Entities
│   │   ├── ClientEntity.cs            # Client prediction + reconciliation
│   │   ├── ServerEntity.cs            # Authoritative simulation
│   │   └── InterpolatedEntity.cs      # Smooth render (2 ticks behind)
│   └── /DebugTools
│       ├── DebugCubes.cs              # Gizmo visualization
│       ├── RollbackDemo.cs            # Builds the demo scene: cubes, camera, UI
│       ├── PredictionErrorHistory.cs  # Measures how wrong each prediction was
│       ├── PredictionErrorGraph.cs    # Live graph of that error
│       ├── SimulationUI.cs            # Runtime controls (latency/loss/auto-move)
│       └── GCVerificationUI.cs        # Real-time GC status display
├── /Tests
│   ├── /Editor                        # 65 EditMode tests
│   └── /PlayMode                      # 19 PlayMode tests
└── /Scenes
    └── MainScene.unity                # Demo scene
/HeadlessTests                         # Runs the simulation without Unity
/Docs/adr                              # Decision records
```

---

## 🧪 Testing

| Suite | Tests | Where it runs | Status |
|---|---|---|---|
| `HeadlessTests` | 91 | GitHub Actions, or any machine with .NET | See the badge at the top |
| EditMode and PlayMode | 84 | Unity 6000.3.2f1 | Not run since the rollback fixes |

`HeadlessTests` includes 61 of the 84 Unity tests, plus regression and end-to-end tests of its own.

**Run without Unity** (needs the .NET 10 SDK):
```
dotnet test HeadlessTests
```
Compiles the real simulation source against a small `UnityEngine` stand-in, then runs most of the Unity tests plus
end-to-end client/server tests with seeded packet loss. CI runs this on every push.

**Run in Unity:**
```
Window → General → Test Runner → EditMode and PlayMode → Run All
```

---

## 🎓 Learning Resources

**Recommended Reading:**
- [Gabriel Gambetta: Fast-Paced Multiplayer](https://www.gabrielgambetta.com/client-server-game-architecture.html)
- [Valve: Source Engine Networking](https://developer.valvesoftware.com/wiki/Source_Multiplayer_Networking)
- [Glenn Fiedler: Networked Physics](https://gafferongames.com/post/introduction_to_networked_physics/)

**Professional References:**
- Overwatch: [GDC 2017 - Gameplay Architecture and Netcode](https://www.youtube.com/watch?v=W3aieHjyNvw)
- Rocket League: [GDC 2018 - It IS Rocket Science!](https://www.youtube.com/watch?v=ueEmiDM94IE)
- VALORANT: [Riot Games - Netcode Analysis](https://technology.riotgames.com/news/valorants-128-tick-servers)

---

## 📝 License

MIT License. See [LICENSE](LICENSE).

---

## 🙏 Acknowledgments

Built as a reference implementation for **Pillar I: High-Performance Systems** demonstrating:
- Client-side prediction
- Server reconciliation
- Deterministic simulation
- Zero-GC hot paths
- Strict testing discipline

**Target Audience:** Game developers learning multiplayer networking architecture.

**Not Production-Ready:** This is an educational reference. See "For Production Use" section for upgrade path.

---

**Questions?** Open an issue or discussion in the repository.
