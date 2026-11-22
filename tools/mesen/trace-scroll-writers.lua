-- trace-scroll-writers.lua
-- M2 research (docs/scroll-findings.md): which code writes the per-row scroll tables and the scroll counters.
-- Runs by itself: loads save-state slot 1 (stage 1), plays scripted input (as log-map-position.lua), stops after RUN_FRAMES.
-- Write callbacks on small ranges only (read callbacks on large ranges make Mesen crawl, M1 lesson):
--   $7E:F000-$F5FF  per-row tables, sampled at 12 byte pairs (BG1 vscroll $F000, BG2 vscroll $F200, colour constant $F400, rest unknown)
--   $0800-$0841     scroll engine state (bank $00 and $7E views)
--   $00A8-$00B1     direct-page scroll work words ($A8, $AC, $AE, $B0)
--   $0058-$005B     horizontal accumulator fed by the ship centring
-- Output rows (written at the end): pc24,count,minAddr,maxAddr,firstFrame,lastFrame,framesSeen,firstValue,lastValue
-- plus tables-<stamp>.bin: $7E:F000-$F5FF copied at frames 2, 3, 4, 60, 150 and RUN_FRAMES (6 x 1,536 bytes).
-- Headless: Mesen.exe --testrunner "Axelay (USA).sfc" <absolute path>/trace-scroll-writers.lua
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/trace-scroll-writers/

local RUN_FRAMES = 300
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local stamp = os.date("%Y%m%d-%H%M%S")
local f = assert(io.open(folder .. "/../../SaveStates/Axelay (USA)_1.mss", "rb"))
local state = f:read("a"); f:close()

local WRAM = emu.memType.snesWorkRam
local CB = emu.callbackType
local frame, start = 0, nil
local hist = {}

local loadRef
loadRef = emu.addMemoryCallback(function()
  if start then return end
  emu.loadSavestate(state)
  start = frame
end, CB.exec, 0x008000, 0x00FFFF)

local function inputFor(t)
  local i = { a = false, b = false, x = false, y = false, l = false, r = false, up = false, down = false,
              left = false, right = false, select = false, start = false }
  local p = t % 600
  i.b = (t // 4) % 2 == 0; i.y = i.b
  if p >= 300 and p < 360 then i.left = true elseif p >= 360 and p < 420 then i.right = true end
  return i
end
emu.addEventCallback(function()
  if start == nil then return end
  emu.setInput(inputFor(frame - start), 0)
end, emu.eventType.inputPolled)

local function onWrite(address, value)
  if start == nil then return end
  local st = emu.getState()
  local pc = ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0)
  local a = address & 0xFFFF            -- bank $00 and $7E views of low RAM are the same bytes
  if address >= 0x7EF000 then a = address end
  local key = string.format("%06X", pc) .. "/" .. (a >= 0x7EF000 and "T" or "V")
  local h = hist[key]
  if h == nil then
    h = { pc = pc, count = 0, min = a, max = a, first = value, firstFrame = frame - start, frames = 0, lastSeen = -1 }
    hist[key] = h
  end
  h.count = h.count + 1
  if a < h.min then h.min = a end
  if a > h.max then h.max = a end
  h.last = value
  h.lastFrame = frame - start
  if h.lastSeen ~= frame then h.frames = h.frames + 1; h.lastSeen = frame end
end
-- Tables: sample bytes only (emu.getState() on every one of ~1,500 table writes per frame made the first run too slow to
-- finish); a builder loop shows up at the sample bytes it passes.
for _, a in ipairs({ 0x7EF000, 0x7EF040, 0x7EF100, 0x7EF180, 0x7EF200, 0x7EF240, 0x7EF300, 0x7EF380, 0x7EF400, 0x7EF440,
                     0x7EF500, 0x7EF580 }) do
  emu.addMemoryCallback(onWrite, CB.write, a, a + 1)
end
emu.addMemoryCallback(onWrite, CB.write, 0x000800, 0x000841)
emu.addMemoryCallback(onWrite, CB.write, 0x7E0800, 0x7E0841)
emu.addMemoryCallback(onWrite, CB.write, 0x0000A8, 0x0000B1)
emu.addMemoryCallback(onWrite, CB.write, 0x7E00A8, 0x7E00B1)
emu.addMemoryCallback(onWrite, CB.write, 0x000058, 0x00005B)
emu.addMemoryCallback(onWrite, CB.write, 0x7E0058, 0x7E005B)

local tables = assert(io.open(folder .. "/tables-" .. stamp .. ".bin", "wb"))
local function copyTables()
  local parts = {}
  for i = 0xF000, 0xF5FF do parts[#parts + 1] = string.char(emu.read(i, WRAM) & 0xFF) end
  tables:write(table.concat(parts))
end

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, CB.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local t = frame - start
  emu.write(0x5E, 3, WRAM)               -- lives held at 3 (capture aid, as in log-map-position.lua)
  if t == 2 or t == 3 or t == 4 or t == 60 or t == 150 or t == RUN_FRAMES then copyTables() end
  if t >= RUN_FRAMES then
    tables:close()
    local rows = {}
    for _, h in pairs(hist) do rows[#rows + 1] = h end
    table.sort(rows, function(a, b) if a.min ~= b.min then return a.min < b.min end return a.pc < b.pc end)
    local out = assert(io.open(folder .. "/writers-" .. stamp .. ".csv", "w"))
    out:write("pc24,count,minAddr,maxAddr,firstFrame,lastFrame,framesSeen,firstValue,lastValue\n")
    for _, h in ipairs(rows) do
      out:write(string.format("%06X,%d,%06X,%06X,%d,%d,%d,%02X,%02X\n", h.pc, h.count, h.min, h.max, h.firstFrame,
        h.lastFrame, h.frames, h.first, h.last or 0))
    end
    out:close()
    emu.stop(0)
  end
end, emu.eventType.endFrame)

emu.log("trace-scroll-writers: loading slot 1 and playing " .. RUN_FRAMES .. " frames")
