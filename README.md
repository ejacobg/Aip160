# AIP-160

A parser for Google's [AIP-160](https://google.aip.dev/160) filter string format.

Decisions:
- `!` outside of `!=` or quoted strings is invalid (e.g. `!active`). Use `NOT active` or `-active` for negation.
- Dashes (`-`) inside of a text literal are treated as part of the literal (e.g. `2024-01-01`).

Note: Windows interactive terminals use Ctrl+Z then Enter to signal EOF.
