# Design notes

The reasoning behind the demo, moved out of the [README](../README.md) to keep that short. Later decisions are in
[`adr/`](adr/), numbered from 16 because the earlier ones are described here instead.

## Decisions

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

**Server Prediction:** When client input is missing, server repeats the last input it knows, even one that came too late for its own tick, and stops after 1.5 seconds of silence. Client reconciles when state arrives.

---

### Why Interpolate Behind the Simulation?

**Decision:** Render between the last two simulated ticks rather than guessing ahead. The blue cube blends from `CurrentTick - 1` to `CurrentTick`, so it trails the prediction by one tick (17 ms).

**Rationale:**
- **Smooth motion:** Hides the mismatch between 60Hz ticks and the display's frame rate.
- **Corrections glide:** Blue starts each correction from where it was already drawn and closes 95% of the gap within 0.2 seconds. The simulation itself is corrected at once ([ADR-018](adr/adr-018-smooth-corrections.md)).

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
1. **Staying in step:** After 30 states in a row without its input, the client asks for a new welcome ([ADR-016](adr/adr-016-join-and-rejoin.md)), then runs fast to catch up, or jumps if far behind ([ADR-021](adr/adr-021-no-snaps-when-latency-rises.md))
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
float angle = 36f * currentTick * FixedDeltaTime * Mathf.Deg2Rad;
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

## Bandwidth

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

## Trade-offs Table

| Decision | Benefit | Cost |
|----------|---------|------|
| Redundant Inputs (3x) | Survives two lost packets in a row, low latency | 1.44 KB/s more input traffic |
| Unreliable States | Low latency, no HOL blocking | Occasional stale corrections |
| Interpolation | Smooth visuals | 17ms display lag |
| Independent Server | Never stalls waiting for a client | Client resim CPU cost |
| Optimistic Prediction | Responsive input feel, hides latency | Visible corrections on packet loss |
| Piggybacked Input ACK | Zero bandwidth overhead | Slight ACK staleness (16.6ms) |
| Direct Time APIs | Simple, fast EditMode tests | Less flexible than DI |
| Tick-Based Auto-Move | Deterministic replay, framerate-independent | Slightly more complex than deltaTime |

## How This Differs From Lockstep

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

## For Production Use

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
- `BufferSize` (4096 ticks, 68 seconds) is far more than the 5 seconds that can be replayed; size it to what you need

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
