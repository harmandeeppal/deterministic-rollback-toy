# ADR-017: Pass the network to the client and server

Date: 2026-12-26. Status: accepted.

## Problem

`FakeNetworkPipe` was a static singleton. Every client and server in the process shared one set of packets, listeners,
latency and loss. Two sessions could not run together, tests had to clear it between runs, and nothing in the code
showed which classes used the network.

## Options

1. **Keep it static.** No work, but all of the problems stay.
2. **Pass in the concrete class.** Removes the shared state. The client could still send server states by mistake.
3. **Pass in one interface per side.** Two small extra types, and each side can only do what a real one could.
4. **Use a dependency injection framework.** Solves the same problem with an extra package and more to learn.

## Decision

Option 3. `FakeNetworkPipe` is a plain class that implements `IClientConnection` and `IServerConnection`.

- `ClientEntity` and `ServerEntity` take their connection in the constructor, so neither can exist without one.
- `FakeNetworkBehaviour` owns the network in a scene and delivers its packets before anything simulates.
- `RollbackDemo` creates all three and connects them. It is the only place that knows the network is simulated, apart
  from the controls that change latency and loss.
- `ServerEntity` became a plain class, because Unity creates a `MonoBehaviour` itself and gives it no constructor
  arguments.

## Consequences

- Several sessions can run side by side, and tests start clean by creating a new network.
- A real transport could replace the simulated one by implementing the two interfaces.
- One network still connects one client to one server, because packets carry no client ID.
- The clock and random numbers still come straight from Unity.

## Verification

`tests/headless/EndToEndTests.cs` runs two sessions with different latency at once. `FakeNetworkPipeTests` checks that
two networks share neither packets nor settings. The allocation tests confirm the interfaces add no garbage.
