-- trace-haze-writers.lua
-- M2 step 2 (docs/scroll-findings.md): who writes the haze table $7E:F400-$F4FF (HDMA channel 3 -> $2132, the added colour
-- per line) and the screen brightness ($2100), during the stage 1 load right after save-state slot 1 and the first
-- RUN_FRAMES frames of play.
-- Rows (written at the end): kind,pc24,count,minAddr,maxAddr,firstFrame,lastFrame,firstValue,lastValue
--   kind T = table write, B = $2100 write; then rows S,1E00,frame,value for every change of the brightness shadow $1E00
-- plus haze-<stamp>.bin: $7E:F400-$F4FF copied at frames 1, 60, 120 and RUN_FRAMES.
-- Headless: Mesen.exe --testrunner "Axelay (USA).sfc" <absolute path>/trace-haze-writers.lua
-- Output: <Mesen home>/LuaScriptData/trace-haze-writers/

local RUN_FRAMES = 600
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then emu.log("No data folder."); return end
local stamp = os.date("%Y%m%d-%H%M%S")
local f = assert(io.open(folder .. "/../../SaveStates/Axelay (USA)_1.mss", "rb"))
local state = f:read("a"); f:close()
local WRAM = emu.memType.snesWorkRam
local CB = emu.callbackType
local frame, start = 0, nil
local hist = {}
local brightRows, lastBright = {}, nil   -- changes of the brightness shadow $7E:1E00 (copied to $2100 by the NMI, $00:8DFE)

local loadRef
loadRef = emu.addMemoryCallback(function()
  if start then return end
  emu.loadSavestate(state)
  start = frame
end, CB.exec, 0x008000, 0x00FFFF)

emu.addEventCallback(function()
  if start == nil then return end
  local t = frame - start
  emu.setInput({ a = false, b = (t // 4) % 2 == 0, x = false, y = (t // 4) % 2 == 0, l = false, r = false, up = false,
    down = false, left = false, right = false, select = false, start = false }, 0)
end, emu.eventType.inputPolled)

local function record(kind)
  return function(address, value)
    if start == nil then return end
    local st = emu.getState()
    local pc = ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0)
    local key = kind .. string.format("%06X", pc)
    local h = hist[key]
    if h == nil then
      h = { kind = kind, pc = pc, count = 0, min = address, max = address, first = value, firstFrame = frame - start }
      hist[key] = h
    end
    h.count = h.count + 1
    if address < h.min then h.min = address end
    if address > h.max then h.max = address end
    h.last = value; h.lastFrame = frame - start
  end
end
emu.addMemoryCallback(record("T"), CB.write, 0x7EF400, 0x7EF4FF)
emu.addMemoryCallback(record("B"), CB.write, 0x002100, 0x002100)

local copies = assert(io.open(folder .. "/haze-" .. stamp .. ".bin", "wb"))
local function copy()
  local parts = {}
  for a = 0xF400, 0xF4FF do parts[#parts + 1] = string.char(emu.read(a, WRAM) & 0xFF) end
  copies:write(table.concat(parts))
end

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, CB.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local t = frame - start
  emu.write(0x5E, 3, WRAM)
  local b = emu.read(0x1E00, WRAM)
  if b ~= lastBright then brightRows[#brightRows + 1] = string.format("S,1E00,%d,%02X", t, b); lastBright = b end
  if t == 1 or t == 60 or t == 120 or t == RUN_FRAMES then copy() end
  if t >= RUN_FRAMES then
    copies:close()
    local rows = {}
    for _, h in pairs(hist) do rows[#rows + 1] = h end
    table.sort(rows, function(a, b) if a.kind ~= b.kind then return a.kind > b.kind end return a.firstFrame < b.firstFrame end)
    local out = assert(io.open(folder .. "/writers-" .. stamp .. ".csv", "w"))
    out:write("kind,pc24,count,minAddr,maxAddr,firstFrame,lastFrame,firstValue,lastValue\n")
    for _, h in ipairs(rows) do
      out:write(string.format("%s,%06X,%d,%06X,%06X,%d,%d,%02X,%02X\n", h.kind, h.pc, h.count, h.min, h.max, h.firstFrame,
        h.lastFrame, h.first, h.last or 0))
    end
    for _, r in ipairs(brightRows) do out:write(r .. "\n") end
    out:close()
    emu.stop(0)
  end
end, emu.eventType.endFrame)
