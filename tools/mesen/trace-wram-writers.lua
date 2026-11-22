-- trace-wram-writers.lua
-- Spike B: the graphics reach video memory by DMA from work RAM bank $7F (log-vram-dma.lua), so they are decompressed or
-- assembled there first. This script finds the code that fills that area: a histogram of the program counters of all CPU writes
-- into $7F:0000-$7F:FFFF, with the first value, last value, count, and the address range written by each writer. The few
-- program counters with huge counts are the decompression loops; I read them in the ROM.
-- Mesen reports DMA writes with the starting instruction's PC; those show up too (large counts at one PC) and are told apart by
-- the address pattern.
-- Use: start the script, then start a new game from the title screen and play until the stage 1 landscape appears (about 20
-- seconds from the Konami logo, it was slow with the other logger; this one is lighter). Stop the script.
--
-- Rows: pc24,count,minAddr,maxAddr,firstValue,lastValue,firstFrame   (hex addresses; written when the script stops)
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/trace-wram-writers/wramw-<date>-<time>.csv

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local CB = emu.callbackType
local path = folder .. "/wramw-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"

local frame = 0
local hist = {}

emu.addMemoryCallback(function(address, value)
  local st = emu.getState()
  local pc = ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0)
  local h = hist[pc]
  if h == nil then
    h = { count = 0, min = address, max = address, first = value, firstFrame = frame }
    hist[pc] = h
  end
  h.count = h.count + 1
  if address < h.min then h.min = address end
  if address > h.max then h.max = address end
  h.last = value
end, CB.write, 0x7F0000, 0x7FFFFF)

emu.addEventCallback(function() frame = frame + 1 end, emu.eventType.endFrame)

emu.addEventCallback(function()
  local rows = {}
  for pc, h in pairs(hist) do rows[#rows + 1] = { pc = pc, h = h } end
  table.sort(rows, function(a, b) return a.h.count > b.h.count end)
  local f = assert(io.open(path, "w"))
  f:write("pc24,count,minAddr,maxAddr,firstValue,lastValue,firstFrame\n")
  for _, r in ipairs(rows) do
    f:write(string.format("%06X,%d,%06X,%06X,%02X,%02X,%d\n", r.pc, r.h.count, r.h.min, r.h.max, r.h.first, r.h.last or 0, r.h.firstFrame))
  end
  f:close()
  emu.log("Done: " .. #rows .. " distinct writer addresses, file " .. path)
end, emu.eventType.scriptEnded)

emu.log("Collecting writers of $7F:0000-$7FFFFF; stop the script when finished (it writes the file then)")
