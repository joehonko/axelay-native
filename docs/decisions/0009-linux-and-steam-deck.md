# 0009: Linux and Steam Deck support

Status: Accepted 2026-11-30 (M17, plan approved by the user; closed at the end of M17).

## Context
After the first Windows release by tag (v1.0), the user asked for a Linux build that also runs on a Steam Deck. Players build
the game data from their own ROM on first run (decision 0007), but that first run asked for the ROM on the console, and the
options menu and quitting needed a keyboard. Steam's Game Mode has neither a console nor a keyboard. Research and steps:
`docs/milestone-17.md`.

## Decision
- **One Linux file: an AppImage** (`Axelay-Native-x86_64.AppImage`), made with plain appimagetool from a self-contained .NET
  publish. It bundles the .NET runtime, SDL2 and OpenAL Soft. It uses the host's glibc, GL driver, X11 or Wayland, and sound
  server (PulseAudio or PipeWire's Pulse layer), which every desktop and the Steam Deck have. The quick-sharun "anylinux"
  route was not taken: it expects a program installed under `/usr` and handles a self-contained .NET folder only partly.
  Without a sound server the game plays silent.
- **Built by the release workflow** for each `v*` tag, beside the Windows zip, in one release. The Linux publish runs on the
  Windows job because the shader compiler needs Windows; the AppImage is made on Linux from that publish.
- **First run in the window:** the game looks for the ROM in fixed folders (beside the program or AppImage, `~/Axelay`,
  `~/.config/Axelay`) and builds the pack in the window. With no ROM found it lists those folders and checks again on a button.
  The console prompt stays only when there is a console.
- **Pad alone is enough:** Select and Start together open the options menu, which holds every setting and Quit. These are
  the pad's physical buttons, not the rebindable map, so the menu can always be reached.
- **Steam Deck by "Add a Non-Steam Game"**, as players' guide `docs/steam-deck.md`. No Steam store page and no Flatpak.
- **No game logic change.** Classic play and every replay stay exact. Only the host, packaging and docs change.

## Consequences
- Linux players need an x86_64 system with a current glibc. ARM Linux is not built.
- The Linux build was checked in WSL and on an Ubuntu 26.04.1 live USB with a Switch Pro pad (everything worked after one menu
  fix). The Steam Deck: reported working on a real Steam Deck by someone else (2026-12-01; not checked by the user, and which Deck model, 90 Hz and Smooth motion were not reported).
- Settings and the pack live in `~/.config/Axelay` on Linux, the same files as `%AppData%/Axelay` on Windows.
