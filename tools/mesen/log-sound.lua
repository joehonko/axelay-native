-- log-sound.lua
-- Spike E: records how the game drives the sound chip, so a sound-chip emulator can be fed the same input.
--   * every sound-set load: entry $00:80A8 with X = index of the block list in bank $01, plus the JSL return address
--   * every finished upload: at $00:8652 (A = SPC address the driver is started at, just before the "jump" handshake) the
--     whole sound RAM (64 KB), the 128 DSP registers and the sound CPU state are saved; the sound CPU is still in its
--     boot ROM at that moment, so the RAM image is exactly what was uploaded
--   * every command byte sent to port $2140 by the per-frame sender $00:9B82 (first send at $9BAC, resends at $9BCE)
--   * resets (the sound chip is reset with the console)
-- Static reading of these routines: docs/rom-notes.md (Spike E). Code is in bank $00; the $80 mirror is hooked too.
--
-- Use: load the game, start this script, then Game > Reset (so the boot upload is captured). Stop the script when done.
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-sound/
--   sound-<stamp>.csv                      kind,frame,clock,a,b,c
--     load    a = block list index (X), b = return address of the caller (24-bit)
--     upload  a = start address in sound RAM, b = image number (files below)
--     cmd     a = command byte (first send), resend: a = byte resent
--     reset   (console reset)
--   sound-<stamp>-<n>-spcram.bin (65,536)   sound-<stamp>-<n>-dsp.bin (128)   sound-<stamp>-<n>-spc.txt (sound CPU state)

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local CB = emu.callbackType
local stamp = os.date("%Y%m%d-%H%M%S")
local path = folder .. "/sound-" .. stamp .. ".csv"
local file = assert(io.open(path, "w"))
file:write("kind,frame,clock,a,b,c\n")

local frame = 0
local images = 0
local commands = 0

local function row(kind, a, b, c)
  file:write(string.format("%s,%d,%d,%s,%s,%s\n", kind, frame, emu.getMasterClock(), a or "", b or "", c or ""))
  file:flush()
end

local function dumpBinary(suffix, memType, size)
  local parts = {}
  for i = 0, size - 1 do parts[#parts + 1] = string.char(emu.read(i, memType) & 0xFF) end
  local f = assert(io.open(folder .. "/sound-" .. stamp .. "-" .. images .. "-" .. suffix, "wb"))
  f:write(table.concat(parts))
  f:close()
end

local function dumpSoundChip()
  images = images + 1
  dumpBinary("spcram.bin", emu.memType.spcRam, 65536)
  dumpBinary("dsp.bin", emu.memType.spcDspRegisters, 128)
  local st = emu.getState()
  local keys = {}
  for k in pairs(st) do
    if tostring(k):sub(1, 4) == "spc." then keys[#keys + 1] = k end
  end
  table.sort(keys)
  local lines = {}
  for _, k in ipairs(keys) do lines[#lines + 1] = k .. " = " .. tostring(st[k]) end
  local f = assert(io.open(folder .. "/sound-" .. stamp .. "-" .. images .. "-spc.txt", "w"))
  f:write(table.concat(lines, "\n") .. "\n")
  f:close()
end

local function cpu() return emu.getState() end

local function returnAddress(st)
  -- JSL pushes the return address minus one: bank at SP+3, high at SP+2, low at SP+1
  local sp = st["cpu.sp"] or 0
  local lo = emu.read(sp + 1, emu.memType.snesMemory)
  local hi = emu.read(sp + 2, emu.memType.snesMemory)
  local bank = emu.read(sp + 3, emu.memType.snesMemory)
  return string.format("%02X%04X", bank, ((hi << 8) | lo) + 1)
end

local function onLoad()
  local st = cpu()
  row("load", string.format("%04X", st["cpu.x"] or 0), returnAddress(st))
end

local function onUpload()
  local st = cpu()
  dumpSoundChip()
  row("upload", string.format("%04X", st["cpu.a"] or 0), images)
  emu.displayMessage("Sound log", "Upload " .. images .. " saved")
end

local function onCommand()
  commands = commands + 1
  row("cmd", string.format("%02X", (cpu()["cpu.a"] or 0) & 0xFF))
end

local function onResend()
  row("resend", string.format("%02X", (cpu()["cpu.a"] or 0) & 0xFF))
end

for _, bank in ipairs({ 0x000000, 0x800000 }) do
  emu.addMemoryCallback(onLoad, CB.exec, bank + 0x80A8, bank + 0x80A8)
  emu.addMemoryCallback(onUpload, CB.exec, bank + 0x8652, bank + 0x8652)
  emu.addMemoryCallback(onCommand, CB.exec, bank + 0x9BAC, bank + 0x9BAC)
  emu.addMemoryCallback(onResend, CB.exec, bank + 0x9BCE, bank + 0x9BCE)
end

emu.addEventCallback(function() frame = frame + 1 end, emu.eventType.endFrame)
emu.addEventCallback(function() row("reset") end, emu.eventType.reset)
emu.addEventCallback(function()
  file:close()
  emu.log("Done: " .. frame .. " frames, " .. images .. " uploads, " .. commands .. " commands, " .. path)
end, emu.eventType.scriptEnded)

emu.log("Logging to " .. path .. " (now use Game > Reset; stop the script to finish)")
emu.displayMessage("Sound log", "Recording: use Game > Reset now")
