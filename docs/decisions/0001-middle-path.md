# 0001: Middle-path approach

**Status:** Superseded (2026-10-10) by `0003-native-port.md`. Kept for history; it was drafted before any evidence and before the project became a native, personal port.

## Context
Goal is a native Windows port of Axelay in C#. A fully faithful port would require disassembling and translating the whole 65816 game code before anything is playable. A pure recreation would not match the original's feel or visuals. No complete public disassembly is known to us (to be verified, task 0.4).

## Decision
- Render faithfully using a C# PPU model (layers, sprites, per-scanline tables) verified against Mesen2.
- Implement gameplay as readable C# derived from observed behavior and ROM data tables.
- Promote individual routines to faithful disassembly-based ports where observation proves insufficient.

## Consequences
- A playable Stage 1 slice is reachable much sooner than with a full disassembly.
- Rare edge cases may be missed; replay tests against emulator traces are required.
- Two reference models to maintain (PPU rules and game rules).
- Revisit if Spike A fails (renderer cannot be modeled) or Spike B shows the original logic is clean enough to port wholesale.
