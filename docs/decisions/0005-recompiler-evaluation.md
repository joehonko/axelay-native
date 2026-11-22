# 0005: Static recompiler (SNESRecomp) evaluation outcome

**Status:** Accepted (2026-10-10, user decision: skip it). Does not change decision 0003.

## Context
SNESRecomp, a static 65816-to-C recompiler with a hardware runner (alpha, PolyForm Noncommercial 1.0.0), appeared during Milestone 0. Spike F evaluated it; evidence in `docs/recomp-evaluation.md`. 0004 stays reserved for the audio decision.

## Evidence in short
- The released CLI ran on our ROM (LoROM, no coprocessor) in 2.6 s and produced a function table: about 120 functions in bank `$00`, 2 in bank `$02`, 442 call edges, with register widths per function. It follows only direct calls from the vectors; the rest of the game needs per-game dispatch configuration.
- Its output is a static library, not a program. A playable build needs a per-game frame driver and host (reference size: about 11k lines for another game). The picture (bending horizon) and audio questions (b) and most of (d) were therefore not tested.
- Its generated C is an instruction-by-instruction transcription with cycle and trace bookkeeping: not easier to read than a disassembly, and it keeps the console's RAM and hardware model, which is not what 0003 wants.
- Its own accuracy notes say HDMA timing and IRQ-timed effects are unverified, which is exactly what Axelay's signature effect may need.

## Decision
1. **Outcome: not worth pursuing for now.** No C toolchain is installed, no runner is built, nothing from the tool is committed.
2. Everything it offers for research (function discovery, M/X widths, call graph) is available from Mesen2's debugger, trace logger and Code/Data Logger, plus our own scripts, for Axelay's needs.
3. Decision 0003 is unchanged.
4. Revisit only if Spike C finds the code reader work too slow. Then the CLI (kept in `<scratch folder>`, outside the repo, hash-checked) can be re-run with addresses seeded from Mesen's Code/Data Logger.
