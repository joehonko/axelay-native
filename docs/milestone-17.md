# Milestone 17: Linux AppImage and Steam Deck

Chosen by the user on 2026-11-30, after the first Windows release by tag (v1.0, `a11b0c3`). Model: Opus 5.5 (host and
packaging work, no ROM reading expected). One session per step; plan mode was done once, on 2026-11-30, in the session that
set up the Windows release.

## Goal
A `v*` tag also publishes **`Axelay-Native-x86_64.AppImage`** next to the Windows zip: a Linux build that runs on current
distributions and on a **Steam Deck**, with no game data (built from the player's own ROM on first run, as on Windows), and
playable with a pad alone (Steam's Game Mode has no keyboard). Classic play and every replay stay exact: only the host
(`Axelay.Game`), packaging and docs change.

Testing: in WSL on the user's PC (WSLg gives a window and sound). **WSL is not installed yet** (checked 2026-11-30): the user
runs `wsl --install` once in an administrator PowerShell and restarts. The user will check whether they can borrow a Steam Deck
for step 5.

## What we know from the code and the web (2026-11-30)
- Core, Sound, Assets and Convert are plain C#. Windows-only spots in `Axelay.Game`:
  - `DpiAwareness.cs`: already returns early unless `OperatingSystem.IsWindows()`.
  - `TextureUpload.cs`: `DllImport("SDL2")` for `SDL_GL_GetProcAddress`. On Linux MonoGame's library is `libSDL2-2.0.so.0`,
    so the name will likely not resolve and the code falls back to `SetData` (slow: `glFinish` per upload, see its comment).
    Fix: a `NativeLibrary.SetDllImportResolver` that maps `SDL2` to the name MonoGame loads. (Hypothesis until run.)
  - Settings and the user pack use `Environment.SpecialFolder.ApplicationData`, which .NET maps to `~/.config` on Linux.
- First run asks for the ROM on the console (`Program.cs` `ResolvePack`, `Console.ReadLine`; with no console it gives up).
  A desktop icon or Game Mode has no console.
- The options menu (`OptionsMenu.cs`; input in `GameHost.cs`, F1 to open, arrows/Enter/Space/Esc inside) already holds every
  setting the F-keys change (fullscreen, scale, vsync, bend, motion, filter, sound, game mode, rebind, reset). It cannot be
  opened or moved with a pad, and there is no Quit item.
- Pads are read through MonoGame `GamePad.GetState(PlayerIndex.One)` (`Controls.Read`, `ControlMap`); never tried with a real
  pad (README says so).
- Packaging: the "anylinux" AppImages of pkgforge-dev are made with `quick-sharun` / `sharun` (bundles the libraries a program
  uses, also those loaded at run time, so the AppImage runs on almost any distribution); their `appimagetool` makes the image
  from an AppDir. Read the current script and options in the Anylinux-AppImages repository ("HOW TO MAKE THESE") at step 4.
  Plain `appimagetool` over a self-contained .NET publish is the fallback. No MonoGame-specific AppImage recipe was found;
  MonoGame's own docs recommend a self-contained publish per platform.
- Shader compiler: whether `dotnet mgfxc` works on Linux without Wine is unknown (Hypothesis: compile the shaders on the
  Windows job and pass them to the Linux job; the OpenGL `.mgfxo` files do not depend on the platform).

## Steps (settled in plan mode 2026-11-30, approved by the user)
1. **Linux build runs** (needs WSL).
   - `TextureUpload`: resolve `SDL2` on Linux (resolver), keep the fallback.
   - `dotnet publish src/Axelay.Game -c Release -r linux-x64 --self-contained`; check `libSDL2` and `libopenal` are in the
     output; run in WSL: pack lookup, settings path, case-sensitive file names in the pack, the audio thread, vsync and
     `FramePacer`, fullscreen.
   - Fix what breaks; the Windows build is unchanged (Game tests pass).
2. **First run without a console** (also helps a Windows double-click).
   - Find the ROM by itself: the program's folder (for an AppImage the folder of `$APPIMAGE`), `~/Axelay` (Windows: the
     user's Documents\Axelay or the program folder), the user data folder; any `.sfc`/`.smc` whose SHA-1 matches
     (`PackSetup.LoadReferenceRom` already checks it).
   - None found: a screen in the window that says where to put the ROM, with "check again" and "quit" on pad and keys. The
     console prompt stays when a console exists.
   - Show the pack build's progress and result in the window.
3. **Pad-only control.**
   - Open the options menu from the pad (proposal: Select and Start together; Start alone stays the game's pause); move with
     the d-pad, A chooses, B goes back; the hints name pad buttons when a pad is connected.
   - A **Quit** item in the menu.
   - Outside the menu the pad word the Core reads is unchanged.
4. **AppImage and release.**
   - AppDir: publish output, `.desktop` file, icon, `AppRun`; boot ROM, licences and PLAY text inside; user data stays in
     `~/.config/Axelay`. Files in a new `tools/release/linux/` (whitelist it in the public export if needed).
   - Build with quick-sharun if it handles a self-contained .NET program; otherwise `appimagetool`.
   - `release.yml`: a second job on `ubuntu-latest` (shaders from the Windows job if `mgfxc` needs Wine); both files on the
     same release. README "Download" covers Linux and the Steam Deck.
   - Test the AppImage in WSL; a manual workflow run first; a tag only on the user's go-ahead.
5. **Steam Deck notes and check; milestone end.** `docs/steam-deck.md` (players' guide: copy in Desktop Mode, add as a
   non-Steam game, controller layout, where the ROM goes, the 90 Hz OLED and Smooth motion). The user tests on a Deck when
   one is available; fixes from that. Then the milestone end: results here, decision 0009 (Linux and Steam Deck support),
   roadmap, glossary, handover notes, CLAUDE.md status.

## Verification
- Every step: `dotnet test -c Release` (new `sac` build folders), with new Game tests for the ROM search and the pad menu
  logic; the Windows game still starts and plays as before.
- Steps 1-4: the Linux build (then the AppImage) in WSL: first run finds the ROM, builds the pack, plays with sound; menu and
  Quit by pad (by keyboard if WSL passes no pad through).
- Step 4: a manual run of the workflow produces both files before any tag.
- Step 5: the user on a Steam Deck in Game Mode, controls only.

## Step 1 progress (2026-11-30)
- `TextureUpload` maps `SDL2` to `libSDL2-2.0.so.0` (or the macOS name) with a `DllImportResolver` off Windows; Windows
  unchanged (Game tests 106 passing in sac1581).
- `dotnet publish src/Axelay.Game -c Release -r linux-x64 --self-contained -o <folder>` works on Windows: 215 files, 87 MB,
  `libSDL2-2.0.so.0` and `libopenal.so` at the top level, the six `.mgfxo` shaders compiled on Windows (so the release job can
  publish for Linux from the Windows runner, or pass the shaders on).
- Run in WSL (Ubuntu 26.04, WSLg), build and pack copied to `~/axelay-linux` and `~/axelay-pack` (case-sensitive file system):
  - .NET stopped at start without ICU (not in a minimal Ubuntu): Linux/macOS builds now set `InvariantGlobalization`
    (condition on the runtime identifier in `Axelay.Game.csproj`; Windows builds unchanged).
  - No library missing in `ldd`. OpenAL Soft loads its back end at run time (`libpulse.so.0`, else `libasound.so.2`,
    `libjack.so.0`, `libportaudio.so.2`); without them the game plays silent (as designed). The user installed `libpulse0`;
    then sound played. **Step 4: the AppImage must bundle `libpulse.so.0` (and its dependencies) or rely on the host's.**
  - Pack by name from the command line, settings in `~/.config/Axelay/settings.json` (saved on exit), one picture per logic
    step (`AXELAY_RECORD`), title drawn right; the user checked: sound, smooth play, F11 fullscreen, F8 vsync (works, little
    visible difference on this PC). No pad tried (WSL passes none through).
- **Step 1 done.**

## Step 2 progress (2026-11-30)
- **ROM search** (`RomSearch`, 2a): with no current pack and no `--rom`/`AXELAY_ROM`, the game checks every `.sfc`/`.smc` (any
  letter case, not in subfolders, at most 8 MB) by SHA-1 in: the program's folder (for an AppImage the folder of `$APPIMAGE`,
  since the program's own folder is inside the read-only image), `~/Axelay` (Windows: `Documents\Axelay`), and the user data
  folder (`~/.config/Axelay`, `%AppData%\Axelay`). The first file of the supported version wins; the others are listed as "not
  the supported version". `RomSearchTests` (7 tests, one with the real ROM).
- **First-run screen in the window** (`FirstRunSetup`, `GameHost` setup phase, 2b): used for a plain run (no picture check) when a
  ROM is found by itself (the build runs in the window), or when none is found and there is no console to ask on (stdin
  redirected: a desktop icon, Game Mode). It lists the folders in their real letter case (the overlay font now has lower case
  and path symbols, `DrawMenu(keepCase)`), names wrong ROMs, and takes A/Start/Enter/Space to check again and B/Back/Esc to
  quit (not during a build); F11/Alt+Enter fullscreen. The build runs on a background thread; the screen shows its lines
  ("Building...", "Checking the new pack...", "Pack ready: ...") with a seconds counter, then the game starts after 2 s. A
  failed build shows the message and "check again"/"quit". With a console and no ROM found, the console prompt stays (it now
  names the folders too). `FirstRunSetupTests` (9 tests). `AXELAY_RECORD` also records this screen (step 0).
- **Fix:** .NET returns an empty path for a special folder that does not exist yet (on a fresh Linux home without
  `~/.config`), so the pack and settings would have gone into a relative `Axelay/` folder under the current folder. All
  `GetFolderPath` calls (pack, settings, boot ROM, search) now use `SpecialFolderOption.DoNotVerify`.
- Checked in WSL (published on Windows, copied to `~/axelay-linux`, `HOME=~/axtest` for an empty home, stdin from `/dev/null`):
  no ROM: the screen with the three folders; a wrong ROM: named; the ROM in `~/Axelay`: found, built into
  `~/axtest/.config/Axelay/pack` in a few seconds with the progress on screen, then the Konami logo. Without the boot ROM the
  build fails with its message on screen: **step 4: the AppImage must keep `tools/boot-rom/spc-boot.bin` beside the program**
  (`BootRomFile` looks upward from the program's folder). Windows: with the repo pack the game starts at once as before.
- The user judged the first-run screen by eye in WSL (no ROM, then the ROM copied in and Enter: build, then the game): looks fine.
- Tests: 667 passing (Core 391, RomTools 93, Assets 12, Convert 29, Sound 16, Game 126), 3 probes skipped on purpose (sac1585).

## Step 3 progress (2026-11-30)
- **Options menu by pad** (3a, `MenuInput.cs`): Select (Back) and Start together open it, in either order (Start alone stays the
  game's pause, Select alone the game's Select; if Start is pressed first the game pauses, then the menu opens over it). Inside:
  D-pad or left stick move (Up/Down) and change (Left/Right), A chooses, B, Back or Start close (Start closes rather than chooses,
  so the opening pair never changes a setting). These are the pad's physical buttons, not the rebindable map, so the menu can
  always be reached. Keys unchanged (F1 opens; arrows, Enter/Space, Esc/F1). With a pad connected the hint reads "D-pad move and
  change  A choose  B close" and the Enter items say "A".
- **Quit item** after Close (one Up from the first item): choose it twice in a row (the first press shows "Quit: A again to
  quit"; moving away or closing disarms it; Left/Right never quit). Settings are already saved as they change.
- **Pad word outside the menu unchanged**, except that the buttons down when the menu (or rebinding) closes stay out of the game
  until let go (`PadHold`): the Enter, A or Start that closed it is not a fresh Start or shot. (Before this, Enter on "Close"
  reached the game as Start on the next frame.)
- **Rebinding by pad alone**: the D-pad or stick skips a prompt (keeping its binding), so a pad-only player gets through the four
  direction prompts (the pad's directions are fixed; only keys bind them). The on-screen prompt says so.
- `MenuInputTests` (12 tests): opening pair and its edges, pad and key commands, stick dead zone, rebind skip, Choose/Left/Right
  actions, Quit's two presses, pad hints, `PadHold`. Game tests 138 passing, 3 probes skipped (sac1586); other projects unchanged.
- Windows: the game starts and runs as before. Linux build published and started in WSL; the keyboard check of the menu there
  is the user's (the assistant cannot send keys into a WSL window), as is the pad check on Windows.
- The user checked the pad menu on Windows with a Switch Pro controller: works. In the WSL build the pad does nothing: WSL has
  no `/dev/input` at all (checked), so no Linux program there sees a pad; not a missing package or a code fault. Pad input on
  Linux is first tried on a real Linux machine or the Steam Deck (step 5; SDL2 drives Switch Pro pads itself).

## Step 4 progress (2026-11-30)
- **Packaging route: plain `appimagetool` (AppImage project, release 1.9.1, pinned in the script), not quick-sharun.** The
  current Anylinux "HOW TO MAKE THESE" and `quick-sharun.sh` want the program installed under `/usr`, prefer an Arch Linux build
  host, deploy libraries found from an ELF and a short traced run, and handle a self-contained .NET folder only partly (its own
  notes). A self-contained publish already carries the .NET runtime, `libSDL2-2.0.so.0` and `libopenal.so`; what it needs from
  the host is what every desktop and the Deck has (glibc, the GL driver, X11/Wayland, the sound server). So the AppImage is the
  publish folder plus the files below, and it relies on the host's sound: OpenAL Soft loads `libpulse.so.0` (PulseAudio, or
  PipeWire's Pulse layer on the Steam Deck and current desktops), else ALSA; with none it plays silent. Bundling `libpulse` was
  left out (it must match the host's server, and every target has it).
- `tools/release/linux/`: `AppRun` (starts `usr/lib/axelay/Axelay.Game`), `axelay-native.desktop`, `axelay-native.svg` (an own
  simple icon: the public export forbids `.png`), `PLAY.txt`, `make-appimage.sh <publish folder> <output folder>` (checks the
  publish has the program, shaders and SDL2; builds the AppDir: publish in `usr/lib/axelay/` with `tools/boot-rom/spc-boot.bin`,
  `LICENSE`, `THIRD-PARTY-NOTICES.md`, `PLAY.txt` beside it; downloads appimagetool; runs it with `APPIMAGE_EXTRACT_AND_RUN=1`, so
  no FUSE is needed to build). `.gitattributes` keeps that folder LF. The public export takes it as it is (checked with a trial
  export; it also needed a made-up Windows test path in `FirstRunSetupTests` moved to another drive letter, which the export's personal-path
  check refused since step 2).
- AppImage: 36 MB. In WSL (empty home, stdin from `/dev/null`, ROM next to the AppImage in `~/axapp`): the first-run screen
  found the ROM, built the pack into `~/.config/Axelay/pack`, and the game started (window pictures checked with
  `AXELAY_RECORD`). The image mounts with FUSE in WSL. `~/runapp.sh` repeats that first run with a cleared `~/axtest2` home.
  The user ran it: sound plays, a little delayed (Hypothesis: WSLg's sound path, PulseAudio relayed to Windows, adds latency on
  top of the game's ~50 ms; listen again on a real Linux machine in step 5).
- `release.yml` (private copy in `.github/workflows/`, exported to the public repository): jobs `windows` (win-x64 zip as
  before, plus the linux-x64 publish, since `mgfxc` runs on Windows; passed on as a one-day artifact), `linux` (ubuntu-latest:
  `make-appimage.sh`), `release` (tags only: one release with both files). A manual run keeps both files as run artifacts.
- README "Download" covers Windows, Linux and the Steam Deck (Desktop Mode copy, "Add a Non-Steam Game", pad controls).
- Tests: 679 passing (Core 391, RomTools 93, Assets 12, Convert 29, Sound 16, Game 138), 3 probes skipped on purpose (sac1587).
- **Public release pushed (user's go-ahead):** M17 steps 1-4 as commit `9317e0e` on top of `49904de` in the public repository
  (export into a scratch folder, copied into the public clone, staged list checked, `AppRun` and `make-appimage.sh` kept
  executable with `git update-index --chmod=+x`, clean build, normal push). The repository answered anonymous requests on
  2026-11-30 (it may no longer be private: the user's call). **Manual workflow run #2 (user's go-ahead) succeeded:** jobs
  `windows` and `linux` passed, artifacts `Axelay-Native-win-x64` (38 MB) and `Axelay-Native-x86_64.AppImage` (34 MB); `release`
  skipped (no tag). Started from the Actions page in the built-in browser (no GitHub command-line tool here).
- **Step 4 done.** Not done: a tag (`v1.1`), only on the user's go-ahead.

## Step 5 progress (2026-11-30)
- **v1.1 released (user's go-ahead):** annotated tag `v1.1` on `9317e0e` pushed from the public clone; release workflow run #3
  made the release "Axelay Native v1.1" with `Axelay-Native-win-x64.zip` (38 MB) and `Axelay-Native-x86_64.AppImage`
  (34.5 MB), checked on the release page in the built-in browser.
- `docs/steam-deck.md`: players' guide written from what is known (Desktop Mode copy, executable bit, first run, Add a
  Non-Steam Game, controls by position, View+Menu for the options menu, 60 Hz LCD lock, 90 Hz OLED with Smooth motion and
  vsync on, sound through PipeWire, updating). Marked as not yet tried on a real Deck.
- **Live-USB check (user, 2026-11-30):** Ubuntu 26.04.1 desktop live stick (made with Rufus in ISO mode, FAT32, so the
  AppImage and the ROM could sit on the same stick in `Axelay/`; copied into `~/Axelay` from `/cdrom/Axelay` in the live
  session) with a Switch Pro pad on USB. Everything worked: the first run found the ROM, built the pack on screen and started;
  sound; pad play with the buttons by position; the menu by pad (Select+Start) and Quit; fullscreen. One finding: the options
  menu's panel grew and shrank while moving between items.
- **Fix (5b):** the panel is as wide as its longest line, and with a pad connected the shorter pad hint left the chosen item's
  description as the longest line. `OptionsMenu.Rows` pads the first description line to the longest description of any
  item, so the width stays put. `OptionsMenuTests.TheSameWidthWhateverIsChosen` (keyboard and pad hint). Released as
  **v1.1.1** (public `98d9c3d`, 2026-11-30, user's go-ahead).
- Tests: 680 passing (Core 391, RomTools 93, Assets 12, Convert 29, Sound 16, Game 139), 3 probes skipped on purpose
  (sac1588 Game, sac1589 the others).
- **Step 5 done.** The Steam Deck check itself is left open (no Deck for a while): handover notes "Carried into Milestone 18".

## Milestone 17 results
Done 2026-11-30 (decision 0009).
- **Linux build:** the game runs on Linux x86_64 from a self-contained publish (SDL2 resolver for the texture upload path,
  invariant globalization, special folders with `DoNotVerify` so a fresh home works). Settings and the pack live in
  `~/.config/Axelay`.
- **First run without a console:** the game looks for the ROM by itself (beside the program or AppImage, `~/Axelay`,
  `~/.config/Axelay`; on Windows the matching folders) and builds the pack in the window with its progress shown; with no ROM
  found the window lists those folders and checks again on A or Enter (`FirstRunSetup`, `RomSearch`).
- **Pad alone:** Select and Start together open the options menu; D-pad, A and B work inside; Quit (choose twice) is in the
  menu; rebinding can be passed through by pad (`MenuInput`, `PadHold`).
- **AppImage:** `tools/release/linux/` (AppRun, desktop file, own icon, PLAY.txt, `make-appimage.sh` with appimagetool 1.9.1);
  relies on the host's glibc, GL and sound server (PulseAudio or PipeWire), bundles the .NET runtime, SDL2 and OpenAL Soft.
- **Release:** `.github/workflows/release.yml` makes the Windows zip and the AppImage for every `v*` tag (the Linux publish
  runs on the Windows job because the shader compiler needs Windows). **v1.1** (on public `9317e0e`) has both files.
- **Checked:** WSL (first run, sound a little delayed there), a Switch Pro pad on Windows (menu), and an Ubuntu 26.04.1 live
  USB with the Switch Pro pad (everything, by the user). Steam Deck: reported working on a real Steam Deck by someone else (2026-12-01; not checked by the user, and which Deck model, 90 Hz and Smooth motion were not reported); `docs/steam-deck.md` is otherwise written from
  what is known.

## Next session starts here
Milestone 17 is done. The next milestone is not chosen yet: ask the user (see `docs/handover-notes.md` "Carried into
Milestone 18": the older open items; the Steam Deck was reported working on 2026-12-01).
Next free build folder: sac1590.
