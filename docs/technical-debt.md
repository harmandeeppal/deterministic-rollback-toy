# Technical debt

Known shortcuts, most important first. Remove an entry when it is fixed.

| Debt | Effect | Fix |
|---|---|---|
| Packets carry no client ID | One client per simulated network | Address packets, and keep an input buffer per client |
