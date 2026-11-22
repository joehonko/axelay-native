-- trace-sprite-objects.lua
-- Spike C: the routine at $02:AFC8 draws one object's sprite pieces into the sprite buffer. It is called with X = the object
-- record (direct-page addressing: record address = D + X) and Y = the sprite definition (header: piece list pointer, piece
-- count). Found by reading the ROM (docs/rom-notes.md). This script logs, for the first frames after it starts and then every
-- 10th frame, each call with the full 32-byte object record, so objects (the ship, enemies, bullets) can be told apart and
-- their fields (+06 X, +08 Y, +0A angle, the rest unknown) compared with the buttons.
-- Use: start the script, press F1 (load the save state), then do slow single moves for about 10 seconds: Left, release,
--   Right, release, Up, release, Down, release. Stop the script.
--
-- Rows: frame,D,X,Y,record (32 bytes hex)         (all hex)
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/trace-sprite-objects/objs-<date>-<time>.csv (outside the repo on purpose).

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local CB = emu.callbackType
local MEM = emu.memType.snesMemory   -- CPU bus view
local path = folder .. "/objs-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("frame,D,X,Y,record32\n")

local frame = 0
local calls = 0
local RECORD = 32

local function onEntry()
  if not (frame < 30 or frame % 10 == 0) then return end
  local st = emu.getState()
  local d, x, y = st["cpu.d"] or 0, st["cpu.x"] or 0, st["cpu.y"] or 0
  local base = (d + x) & 0xFFFF
  local parts = {}
  for i = 0, RECORD - 1 do
    parts[#parts + 1] = string.format("%02X", emu.read((base + i) & 0xFFFF, MEM))
  end
  calls = calls + 1
  file:write(string.format("%d,%04X,%04X,%04X,%s\n", frame, d, x, y, table.concat(parts)))
end

-- the routine is reached by JSL to bank $02; also watch the fast-ROM mirror in case a caller uses it
emu.addMemoryCallback(onEntry, CB.exec, 0x02AFC8, 0x02AFC8)
emu.addMemoryCallback(onEntry, CB.exec, 0x82AFC8, 0x82AFC8)

emu.addEventCallback(function()
  frame = frame + 1
  if frame % 60 == 0 then file:flush() end
end, emu.eventType.endFrame)

emu.addEventCallback(function()
  file:close()
  emu.log("Done: " .. calls .. " calls logged to " .. path)
end, emu.eventType.scriptEnded)

emu.log("Logging calls of the sprite-drawing routine to " .. path)
