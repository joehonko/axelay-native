# Licence of this folder

The files in `src/Axelay.Sound` (the emulated SNES sound chip: `Spc700.cs`, `Dsp.cs`, `SoundChip.cs`, `SoundPort.cs`) are
licensed under the **GNU Lesser General Public License, version 2.1 or (at your option) any later version**.

`Spc700.cs` and `Dsp.cs` are C# ports of parts of **snes_spc 0.9.0**, Copyright (C) 2007 Shay Green, also under the LGPL 2.1
or later. The rest of the folder follows the same licence so the folder stays under one licence.

The full licence text is in `LGPL-2.1.txt` in this folder (from <https://www.gnu.org/licenses/old-licenses/lgpl-2.1.txt>).

What this means in practice: you may use this folder in your own program, including a non-LGPL one, but changes to the
files in this folder must stay under the LGPL, and a user must be able to replace this part of the program with their own
version (the folder is a separate assembly, `Axelay.Sound.dll`, so this holds).
