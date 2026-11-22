# 0007: Publication as a code-only repository

Status: Accepted 2026-11-22 (M10 step 6, user decision). Replaces the "personal project, not for publication" part of decision 0003 (point 1); the rest of 0003 stands.

## Context
Decision 0003 made the port a personal project whose generated base pack was committed so the game ran without the ROM. The user now wants to publish the code. The pack holds the original's art, stage data and sound driver programs, which are not ours to publish.

## Decision
- **Code-only public repository `axelay-native`**, made by `tools/public/export-public.ps1` from this repository: whitelisted tracked files, a scrub of local paths and names, one commit with a clean history and a neutral author. Nothing from `assets/`, `captures/`, `Mesen/`, ROMs, saves or pictures goes in.
- **The pack is never shipped.** On first run the game asks for the player's own Axelay (USA) ROM (SHA-1 checked, other versions refused), builds the pack into `%AppData%/Axelay/pack` and plays from it (`PackSetup`, M10 step 1). A failed build leaves nothing.
- **Licence:** MIT, with `src/Axelay.Sound` under LGPL 2.1 or later because it is derived from snes_spc (full text in that folder). Notices in `THIRD-PARTY-NOTICES.md`.
- **Boot ROM: the 64-byte sound-processor boot ROM is shipped** (`tools/boot-rom/spc-boot.bin`, option C). It is not game data; emulators and snes_spc ship the same bytes, it is needed to start the sound chip, and a player may substitute their own dump. Options considered: keep it in code (rejected in step 3: the pack is cleaner), make the player dump it from an emulator (rejected: a hurdle for 64 bytes that are not Konami's game).
- **The Konami logo screen stays** in public builds. It is drawn from the player's own ROM, like all art.
- **Open trademark question.** The name "Axelay" and the Konami logo belong to Konami. No clearance is sought. The README says this is an unofficial fan project. A takedown request would be honoured by renaming the project or removing the repository.
- **Made with AI,** stated in the README.
- **This private repository stays the archive** and the only source of exports: it keeps the committed `assets/base`, the full history, `CLAUDE.md`, the porting kit, captures and the planning logs. Releases are new exports (handover notes, "Carried into Milestone 11"). The local ROM-less game keeps working from here (`docs/personal-romless.md`).

## Consequences
- Public tests skip without a pack or ROM; none fail (step 2).
- Docs in the public tree describe the original in prose; no disassembly or copied tables (step 3).
- Gameplay is unchanged; nothing in the port depends on publication.
