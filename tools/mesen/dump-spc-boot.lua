-- dump-spc-boot.lua (M10 step 3b)
-- Writes the sound chip's 64-byte boot ROM (Mesen2's SPC ROM memory, $FFC0-$FFFF) to <Mesen home>/LuaScriptData/dump-spc-boot/spc-boot.bin.
-- The boot ROM is part of the console's sound chip, not of the game ROM, so the converter cannot read it from the game: it takes
-- this file (see Axelay.Convert BootRomFile for where it looks: --spc-boot, AXELAY_SPC_BOOT, next to the ROM, Mesen/, %AppData%/Axelay/)
-- and stores it in the pack as sound/boot.bin.
-- Use: load any game in Mesen2, run this script once (Script Window settings: "Allow access to I/O and OS functions"), copy the file
-- next to the game ROM as spc-boot.bin.
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local parts = {}
for i = 0, 63 do parts[#parts + 1] = string.char(emu.read(i, emu.memType.spcRom) & 0xFF) end
local f = assert(io.open(folder .. "/spc-boot.bin", "wb"))
f:write(table.concat(parts))
f:close()
emu.log("wrote " .. folder .. "/spc-boot.bin (64 bytes)")
