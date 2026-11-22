# Third-party notices

## Axelay (the game this is a port of)
Axelay is a game by Konami (1992, Super Nintendo). "Axelay" and "Konami" are trademarks of their owners. This project is an
**unofficial fan project**, not affiliated with or endorsed by Konami. No game data is distributed: the game's art, music and
data are read from your own Axelay (USA) ROM on your own computer the first time you run the game, and are kept only in
your user folder. There is an open question whether the project's name and the Konami logo screen (drawn from your ROM, never
shipped) are acceptable use of those trademarks; if a rights holder objects, they will be changed or removed.

## snes_spc 0.9.0
Copyright (C) 2007 Shay Green. GNU Lesser General Public License 2.1 or later.
Ported to C# in `src/Axelay.Sound` (`Spc700.cs`, `Dsp.cs`): instruction behaviour and cycle counts, the S-DSP clock-by-clock
logic, and these tables copied from it: the 512-value Gaussian interpolation table (`Dsp.Gauss`), the envelope counter rate and
offset tables (`CounterRates`, `CounterOffsets`) and the packed cycle table (`Spc700.PackedCycles`). The folder is therefore under
the LGPL 2.1 or later; see `src/Axelay.Sound/LICENSE.md`.

## SNES sound chip boot ROM (`tools/boot-rom/spc-boot.bin`)
The 64-byte boot program built into the SNES sound chip (SPC700 IPL ROM). It is part of the console hardware, not of the game, and
is included in virtually every SNES emulator (snes_spc among them). It is not our own work and is shipped only so first-run
setup does not need an emulator. Its SHA-256 is `c95f88b299030d5afa55b1031e2b5ef2dff650c4b4e6bb6f8b1359436521278f`; the
converter refuses any file that differs. You may replace it with your own dump (`tools/mesen/dump-spc-boot.lua` in Mesen2,
then `--spc-boot <file>`). The converter copies it into your generated pack.

## MonoGame
MonoGame.Framework.DesktopGL 3.8.5.1, by the MonoGame Team, Microsoft Public License (Ms-PL) (the package's declared licence).
It pulls in two native-library packages, checked against their own licence files on 2026-11-22:
- MonoGame.Library.SDL 2.32.x: SDL2, Copyright (C) 1997-2025 Sam Lantinga, zlib licence.
- MonoGame.Library.OpenAL 1.24.x: OpenAL Soft build; the package's LICENSE file is BSD 3-clause (Copyright (c) 2015 Archontis
  Politis, 2019 Anis A. Hireche, 2019 Christopher Robinson). Upstream OpenAL Soft is LGPL-licensed, so check the package's
  current notices before redistributing binaries.
Full texts ship inside the NuGet packages (`~/.nuget/packages`) and at <https://github.com/MonoGame/MonoGame/blob/develop/LICENSE.txt>.

## Development tools
`dotnet-mgfxc` (MonoGame shader compiler, same licence as MonoGame), xUnit and Xunit.SkippableFact (test projects only, Apache 2.0).
