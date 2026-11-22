-- log-tilemap-stream.lua
-- M1 stage-layout research: how stage 1's map reaches the BG1/BG2 tilemaps while scrolling.
-- Stage 1's loader ($00:F3AC) decompresses its stage data into work RAM $7E:7000-$7E:EBBF: maps of metatile numbers
-- ($7E:7800 BG1, probably $7E:9600 BG2) and a table of 4x4-tile metatiles at $7E:AF80 (docs/stage-data-findings.md).
-- This script records:
--   "w" once: a copy of $7E:7000-$7E:EBBF (to check the decompressed blocks against real RAM), file region-<stamp>.bin
--   "r" rows: per frame, the lowest/highest address read in the map area ($7000-$AF7F) and in the metatile table
--       ($AF80-$EBBF), with the read count
--   "v" rows: every write burst into VRAM words $0000-$17FF (BG1/BG2 tilemaps): frame, start word, bytes, DMA source, PC
--   "f" rows: per frame, BG1/BG2 scroll registers as Mesen reports them at the end of the frame
--   "pc" rows at the end: histogram of the code addresses that read the stage data area (count, address range, frames)
-- Use: Script Window settings, "Allow access to I/O and OS functions" on. Load the stage 1 save state (slot 1), start the
-- script, play about 60 seconds (fly forward, move left and right a bit), stop the script.
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-tilemap-stream/tmap-<date>-<time>.csv

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local CB = emu.callbackType
local stamp = os.date("%Y%m%d-%H%M%S")
local path = folder .. "/tmap-" .. stamp .. ".csv"
local file = assert(io.open(path, "w"))
file:write("kind,frame,a,b,c,d,e\n")

local REGION_START, REGION_END, TABLE_START = 0x7E7000, 0x7EEBBF, 0x7EAF80
local GAP = 40
local frame = 0
local dumped = false
local vmadd = 0
local burst = { bytes = 0, clock = 0 }
local fr = { mapMin = nil, mapMax = nil, tabMin = nil, tabMax = nil, n = 0 }
local hist = {}

local function pc24()
  local st = emu.getState()
  return ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0), st
end

emu.addMemoryCallback(function(a, v)
  local pc = pc24()
  local h = hist[pc]
  if h == nil then h = { count = 0, min = a, max = a, first = frame, last = frame }; hist[pc] = h end
  h.count = h.count + 1
  if a < h.min then h.min = a end
  if a > h.max then h.max = a end
  h.last = frame
  fr.n = fr.n + 1
  if a < TABLE_START then
    if fr.mapMin == nil or a < fr.mapMin then fr.mapMin = a end
    if fr.mapMax == nil or a > fr.mapMax then fr.mapMax = a end
  else
    if fr.tabMin == nil or a < fr.tabMin then fr.tabMin = a end
    if fr.tabMax == nil or a > fr.tabMax then fr.tabMax = a end
  end
end, CB.read, REGION_START, REGION_END)

emu.addMemoryCallback(function(a, v)
  local reg = a & 0xFFFF
  if reg == 0x2116 then vmadd = (vmadd & 0xFF00) | v else vmadd = (vmadd & 0x00FF) | (v << 8) end
end, CB.write, 0x2116, 0x2117)

local function closeBurst()
  if burst.bytes > 0 and burst.start < 0x1800 then
    file:write(string.format("v,%d,$%04X,%d,%s,%06X,\n", burst.frame, burst.start, burst.bytes, burst.src, burst.pc))
  end
  burst.bytes = 0
end

emu.addMemoryCallback(function(a, v)
  local clock = emu.getMasterClock()
  if burst.bytes > 0 and clock - burst.clock > GAP then closeBurst() end
  if burst.bytes == 0 then
    local pc, st = pc24()
    burst.pc, burst.start, burst.frame = pc, vmadd, frame
    burst.src = "cpu"
    for n = 0, 7 do
      local p = "dmaController.channel[" .. n .. "]."
      if st[p .. "dmaActive"] and st[p .. "destAddress"] == 0x18 then
        burst.src = string.format("%02X:%04X", st[p .. "srcBank"] or 0, st[p .. "srcAddress"] or 0)
      end
    end
  end
  burst.bytes = burst.bytes + 1
  burst.clock = clock
end, CB.write, 0x2118, 0x2119)

emu.addEventCallback(function()
  if not dumped then
    local parts = {}
    for i = REGION_START & 0xFFFF, REGION_END & 0xFFFF do parts[#parts + 1] = string.char(emu.read(i, emu.memType.snesWorkRam) & 0xFF) end
    local f = assert(io.open(folder .. "/region-" .. stamp .. ".bin", "wb"))
    f:write(table.concat(parts)); f:close()
    file:write(string.format("w,%d,region-%s.bin,,,,\n", frame, stamp))
    dumped = true
  end
  if fr.n > 0 then
    file:write(string.format("r,%d,%06X,%06X,%06X,%06X,%d\n", frame, fr.mapMin or 0, fr.mapMax or 0, fr.tabMin or 0, fr.tabMax or 0, fr.n))
  end
  fr = { n = 0 }
  local st = emu.getState()
  file:write(string.format("f,%d,%d,%d,%d,%d,\n", frame, st["ppu.layers[0].hscroll"] or 0, st["ppu.layers[0].vscroll"] or 0,
    st["ppu.layers[1].hscroll"] or 0, st["ppu.layers[1].vscroll"] or 0))
  frame = frame + 1
  if frame % 60 == 0 then file:flush() end
end, emu.eventType.endFrame)

emu.addEventCallback(function()
  closeBurst()
  local rows = {}
  for pc, h in pairs(hist) do rows[#rows + 1] = { pc = pc, h = h } end
  table.sort(rows, function(x, y) return x.h.count > y.h.count end)
  for _, r in ipairs(rows) do
    file:write(string.format("pc,%06X,%d,%06X,%06X,%d,%d\n", r.pc, r.h.count, r.h.min, r.h.max, r.h.first, r.h.last))
  end
  file:close()
  emu.log("Done: " .. frame .. " frames, " .. #rows .. " reader addresses, file " .. path)
end, emu.eventType.scriptEnded)

emu.log("Logging stage-data reads and tilemap writes to " .. path .. " (stop the script when finished)")
