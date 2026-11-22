-- log-objects.lua
-- M1 step 4 (stage script / enemy placement): which object records exist in stage 1 and when each one appears.
-- The sprite-piece drawing routine $02:AFC8 is called with X = object record (direct-page addressing, record = D + X) and
-- Y = sprite definition (docs/rom-notes.md). This script logs a record each time a record address is drawn with a sprite
-- definition different from the last one drawn for that address (a new object in that slot, or an animation change), with
-- the record's first 64 bytes, and per frame the scroll engine words and the number of records drawn.
--   "o" rows: frame, record address (D+X), sprite definition Y, data bank, 64 record bytes (hex)
--   "s" rows: frame, records drawn this frame, scroll engine words $7E:0800-$0833 (hex)
-- Headless (see CLAUDE.md "Mesen test runner"): Mesen.exe --testrunner "Axelay (USA).sfc" <path>/log-objects.lua
-- Loads save-state slot 1, plays scripted input (fire, drifts), keeps lives at 3 ($7E:005E, capture aid), stops after
-- RUN_FRAMES. Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-objects/

local RUN_FRAMES = 4300            -- stage 1 scrolls until about frame 4,086 after the load (log-map-position capture)
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local stamp = os.date("%Y%m%d-%H%M%S")
local file = assert(io.open(folder .. "/objs-" .. stamp .. ".csv", "w"))
file:write("kind,frame,data\n")

local f = assert(io.open(folder .. "/../../SaveStates/Axelay (USA)_1.mss", "rb"))
local state = f:read("a"); f:close()

local WRAM = emu.memType.snesWorkRam
local frame, start = 0, nil
local loadRef
loadRef = emu.addMemoryCallback(function()
  if start then return end
  emu.loadSavestate(state)
  start = frame
end, emu.callbackType.exec, 0x008000, 0x00FFFF)

local function inputFor(t)
  local i = { a = false, b = false, x = false, y = false, l = false, r = false, up = false, down = false,
              left = false, right = false, select = false, start = false }
  local p = t % 600
  i.b = (t // 4) % 2 == 0; i.y = i.b
  if p >= 300 and p < 360 then i.left = true elseif p >= 360 and p < 420 then i.right = true end
  return i
end
emu.addEventCallback(function()
  if start then emu.setInput(inputFor(frame - start), 0) end
end, emu.eventType.inputPolled)

local lastDef, drawn = {}, 0
emu.addMemoryCallback(function()
  if start == nil then return end
  local st = emu.getState()
  local rec = ((st["cpu.d"] or 0) + (st["cpu.x"] or 0)) & 0xFFFF
  local def = st["cpu.y"] or 0
  drawn = drawn + 1
  if lastDef[rec] ~= def then
    lastDef[rec] = def
    local bytes = {}
    for i = 0, 63 do bytes[#bytes + 1] = string.format("%02X", emu.read(rec + i, WRAM)) end
    file:write(string.format("o,%d,%04X,%04X,%02X,%s\n", frame - start, rec, def, st["cpu.dbr"] or 0, table.concat(bytes)))
  end
end, emu.callbackType.exec, 0x02AFC8, 0x02AFC8)

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, emu.callbackType.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local t = frame - start
  emu.write(0x5E, 3, WRAM)
  local words = {}
  for a = 0x0800, 0x0832, 2 do words[#words + 1] = string.format("%04X", emu.read(a, WRAM) | (emu.read(a + 1, WRAM) << 8)) end
  file:write(string.format("s,%d,%d,%s\n", t, drawn, table.concat(words, " ")))
  drawn = 0
  if t % 60 == 0 then file:flush() end
  if t >= RUN_FRAMES then file:close(); emu.stop(0) end
end, emu.eventType.endFrame)
