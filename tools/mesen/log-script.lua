-- log-script.lua
-- M1 step 4: the stage script as the game runs it. The script reader $02:BE8F compares the stage position (from $080C,
-- negated when $5C is set) with the next 5-byte record at $1C:[$6C] (docs/stage-data-findings.md section 7) and dispatches
-- it when due. This script logs each dispatch and each skipped record, and the position every frame.
--   "d" rows: frame, $6C (record address), position compared (A at $02:BEC4 is the record; position = stack), record
--       bytes $036A-$036E as copied by the reader, $0378
--   "k" rows: frame, $6C of a record skipped by the $0378 test ($02:BEEB)
--   "p" rows: frame, $080C, $5C
-- Headless (see CLAUDE.md "Mesen test runner"): Mesen.exe --testrunner "Axelay (USA).sfc" <path>/log-script.lua
-- Loads save-state slot 1, plays scripted input (fire, drifts), keeps lives at 3 ($7E:005E, capture aid), stops after
-- RUN_FRAMES. Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-script/

local RUN_FRAMES = 5400
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local stamp = os.date("%Y%m%d-%H%M%S")
local file = assert(io.open(folder .. "/script-" .. stamp .. ".csv", "w"))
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

local function w(a) return emu.read(a, WRAM) | (emu.read(a + 1, WRAM) << 8) end

-- $02:BEC4: position >= trigger, the record is about to be dispatched (X = $036A, the copy)
emu.addMemoryCallback(function()
  if start == nil then return end
  local st = emu.getState()
  local rec = {}
  for i = 0x036A, 0x036E do rec[#rec + 1] = string.format("%02X", emu.read(i, WRAM)) end
  file:write(string.format("d,%d,%04X,%s,%04X\n", frame - start, w(0x6C), table.concat(rec), w(0x0378)))
end, emu.callbackType.exec, 0x02BEC4, 0x02BEC4)

emu.addMemoryCallback(function()
  if start == nil then return end
  file:write(string.format("k,%d,%04X\n", frame - start, w(0x6C)))
end, emu.callbackType.exec, 0x02BEEB, 0x02BEEB)

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, emu.callbackType.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local t = frame - start
  emu.write(0x5E, 3, WRAM)
  file:write(string.format("p,%d,%04X,%04X\n", t, w(0x080C), w(0x5C)))
  if t % 60 == 0 then file:flush() end
  if t >= RUN_FRAMES then file:close(); emu.stop(0) end
end, emu.eventType.endFrame)
