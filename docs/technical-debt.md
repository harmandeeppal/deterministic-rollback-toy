# Technical debt

Known shortcuts, most important first. Remove an entry when it is fixed.

| Debt | Effect | Fix |
|---|---|---|
| Join and welcome packets are never dropped by the simulated network | Joining is untested under packet loss | Drop them too, and retry the request |
| RTT is read from the configured latency | A real client could not do this | Measure it from input confirmations |
| Packets carry no client ID | One client per simulated network | Address packets, and keep an input buffer per client |
