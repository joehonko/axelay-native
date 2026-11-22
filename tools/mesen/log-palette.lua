-- log-palette.lua
-- M1 step 3: where stage 1's palette comes from. The whole palette is copied to CGRAM every frame from the work-RAM buffer
-- $7E:2200-$23FF (rom-notes). The save state in slot 1 sits just before stage 1 loads, so this script sees the stage set up
-- its palette. It logs the first write of every code address into the buffer (with registers, to find the source), a
-- per-code-address count, and copies of the buffer.
--   "w" rows: frame, address written, value, PC (24 bit), A, X, Y, D, DBR (first write per PC and per 32-byte palette row)
--   "b" rows: frame, the 512-byte buffer (hex), every 30 frames for the first 900 frames
--   "h" rows at the end: PC, writes
-- Headless (see CLAUDE.md "Mesen test runner"): Mesen.exe --testrunner "Axelay (USA).sfc" <path>/log-palette.lua
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-palette/

local RUN_FRAMES = 900
local folder = emu.getScriptDataFolder()
local stamp = os.date("%Y%m%d-%H%M%S")
local file = assert(io.open(folder .. "/palette-" .. stamp .. ".csv", "w"))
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

local seen, hist = {}, {}
local function onWrite(addr, value)
  if start == nil then return end
  local st = emu.getState()
  local pc = ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0)
  hist[pc] = (hist[pc] or 0) + 1
  local a = addr & 0xFFFF
  local key = pc .. ":" .. ((a - 0x2200) // 32)
  if not seen[key] then
    seen[key] = true
    file:write(string.format("w,%d,%04X,%02X,%06X,%04X,%04X,%04X,%04X,%02X\n", frame - start, a, value, pc,
      st["cpu.a"] or 0, st["cpu.x"] or 0, st["cpu.y"] or 0, st["cpu.d"] or 0, st["cpu.dbr"] or 0))
  end
end
for b = 0, 0x3F do emu.addMemoryCallback(onWrite, emu.callbackType.write, (b << 16) | 0x2200, (b << 16) | 0x23FF) end
emu.addMemoryCallback(onWrite, emu.callbackType.write, 0x7E2200, 0x7E23FF)

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, emu.callbackType.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local t = frame - start
  if t % 30 == 0 then
    local parts = {}
    for i = 0x2200, 0x23FF do parts[#parts + 1] = string.format("%02X", emu.read(i, WRAM)) end
    file:write(string.format("b,%d,%s\n", t, table.concat(parts)))
  end
  if t >= RUN_FRAMES then
    for pc, n in pairs(hist) do file:write(string.format("h,%06X,%d\n", pc, n)) end
    file:close(); emu.stop(0)
  end
end, emu.eventType.endFrame)
