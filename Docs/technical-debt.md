# Technical debt

Known shortcuts, most important first. Remove an entry when it is fixed.

| Debt | Effect | Fix |
|---|---|---|
| Unity suites and demo scene not run since the rollback fixes | Unity-only faults could be hidden | Set up the Unity licence for CI |
| Join and welcome packets are never dropped by the simulated network | Joining is untested under packet loss | Drop them too, and retry the request |
| RTT is read from the configured latency | A real client could not do this | Measure it from input confirmations |
| Rendering trails the prediction by two ticks | 17 ms more delay than needed | Interpolate up to `CurrentTick` |
| Corrections and rejoins are not smoothed | Visible jumps | Blend the rendered position over a few frames |
| Simulated network is static and shared | One client only, and tests must clear it | Make it an instance passed to client and server |
| Test files are named after phases, not behaviour | Hard to find the test for a feature | Rename them, keeping the `.meta` files |
| Unused AI packages in `Packages/manifest.json` | Slower import and build | Remove them once the project opens in Unity |
