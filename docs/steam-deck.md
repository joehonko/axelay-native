# Playing on the Steam Deck

The Linux build (`Axelay-Native-x86_64.AppImage`, under **Releases** on the repository page) runs on the Steam Deck as it is.
It contains no game data: on first run it builds the data from your own Axelay (USA) SNES ROM, as on Windows.

**Status:** written from what is known (the AppImage tried on a Linux PC and in WSL, the pad menu tried with a Switch Pro pad).
Reported working on a real Deck; corrections welcome.

## Install (once, in Desktop Mode)
1. Hold the power button and choose **Switch to Desktop**.
2. Download `Axelay-Native-x86_64.AppImage` with the browser (Firefox or Chrome from the Discover store).
3. Make a folder `Axelay` in your home folder (Dolphin, the file manager: Home, right-click, Create New, Folder), so
   `/home/deck/Axelay`.
4. Move the AppImage into it and copy your ROM there too, named `Axelay (USA).sfc` (`.smc` also works). A USB stick or the
   microSD card is the easiest way to bring the ROM over.
5. Right-click the AppImage, **Properties**, **Permissions**, tick **Is executable**, OK.
6. Double-click it once. The first-run screen finds the ROM, checks it, builds the game data into `~/.config/Axelay/pack` (a
   few seconds, shown on screen) and starts at the Konami logo. Later runs need no ROM. If it says no ROM was found, it lists
   the folders it looks in (beside the AppImage, `~/Axelay`, `~/.config/Axelay`): put the ROM in one and press A or Enter.
7. Add it to Steam: open Steam (desktop), **Games**, **Add a Non-Steam Game to My Library**, **Browse**, pick the AppImage
   (set the file type filter to All Files if it is not listed), **Add Selected Programs**. You can rename the entry to
   "Axelay Native" in its Properties.
8. Return to Gaming Mode (the desktop icon **Return to Gaming Mode**). The game is in the library under Non-Steam.

## Controls
The Deck's controls arrive as an ordinary pad (Steam Input's default gamepad layout).

| Deck | Game |
|---|---|
| D-pad or left stick | move |
| A (bottom) | fire (the original's B, by position) |
| B (right) | second fire (the original's A) |
| L1 / R1 | change weapon |
| Menu (right of the screen, three lines) | Start: pause |
| View (left of the screen, two squares) | Select |
| View and Menu together | options menu: D-pad moves and changes, A chooses, B closes |

Quit is the first item above Close in the options menu: choose it twice. The Steam button's **Exit game** works too. Settings
are saved as you change them in `~/.config/Axelay/settings.json`. The buttons are mapped by position, as on a SNES pad; they
can be changed in the options menu (rebind) or with Steam Input.

## Screen and smooth motion
- The game starts in a window on the desktop and fills the screen in Gaming Mode; the options menu (or F11 with a keyboard)
  switches fullscreen.
- The Deck LCD runs at 60 Hz: the game locks to it, one game step per refresh, as on the console.
- The **Deck OLED** can run at up to 90 Hz (Quick Access menu, Performance, Refresh rate). At 90 Hz, turn on **Smooth motion**
  in the options menu: it draws the moments between game steps, so scrolling and sprites move smoothly; the game itself still
  runs at the SNES rate. Keep vsync on. Alternatively set the refresh rate to 60 Hz and leave Smooth motion off for the
  original's exact frame pacing.
- Display filters (CRT looks and others) are in the options menu as well.

## Sound
Sound plays through the Deck's PipeWire (its PulseAudio layer), with no setup.

## Updating
Download the new AppImage and replace the old one (keep the same name, or point the Steam entry at the new file). The game
data in `~/.config/Axelay/pack` is kept. Leave the ROM in `~/Axelay`: if a later version needs the data built again, the
first-run screen finds it there.

## If the game data is damaged
The game says so on its first screen and offers to build the data again: press A (B quits). It needs the ROM in `~/Axelay`. Settings are kept.
