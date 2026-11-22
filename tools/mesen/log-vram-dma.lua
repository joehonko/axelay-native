-- log-vram-dma.lua
-- Spike B: finds where the graphics come from. Every burst of writes to VRAM ($2118/$2119), palette memory ($2122) and
-- the work-RAM port ($2180) is attributed to the DMA channel aimed at that register (source bank:address, size, mode) and
-- logged once per distinct transfer with a count. A source in ROM (banks $00-$7D outside work RAM, or $80-$FF) means the data
-- is stored as is or decompressed on the fly; a source in work RAM ($7E/$7F, or $00-$1F:0000-$1FFF) means it was decompressed
-- or assembled in RAM first (then the writer of that buffer is the next thing to trace).
-- Mesen reports DMA writes to callbacks like CPU writes, one callback per byte; $42xx register callbacks do not fire, so
-- bursts are recognised by the gap in master clock between writes.
-- Use: start the script, then start a new game from the title screen (or press F1) and play the stage 1 intro plus about
-- 30 seconds. Stop the script.
--
-- Rows: kind,frame,reg,source,size,mode,vmadd_or_cgadd,callerPC,count   (distinct transfers; count is filled in at the end:
-- see the "total" rows). Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-vram-dma/dma-<date>-<time>.csv

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local CB = emu.callbackType
local path = folder .. "/dma-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("kind,frame,reg,source,size,mode,addr,callerPC,count\n")

local GAP = 40                       -- master clocks; DMA writes come every 8-16, CPU writes much further apart
local frame = 0
local last = {}                      -- per register: { clock, bytes, startClock }
local lastVmadd, lastCgadd = 0, 0
local seen = {}                      -- key -> { count, bytes }
local order = {}

emu.addMemoryCallback(function(a, v)
  local reg = a & 0xFFFF
  if reg == 0x2116 then lastVmadd = (lastVmadd & 0xFF00) | v
  elseif reg == 0x2117 then lastVmadd = (lastVmadd & 0x00FF) | (v << 8)
  elseif reg == 0x2121 then lastCgadd = v end
end, CB.write, 0x2116, 0x2121)

local function channelFor(destLow)
  local st = emu.getState()
  local best
  for n = 0, 7 do
    local p = "dmaController.channel[" .. n .. "]."
    if st[p .. "destAddress"] == destLow then
      local info = string.format("%02X:%04X", st[p .. "srcBank"] or 0, st[p .. "srcAddress"] or 0)
      local size = st[p .. "transferSize"] or 0
      local mode = st[p .. "transferMode"] or 0
      if st[p .. "dmaActive"] then return info, size, mode, st end
      best = best or { info, size, mode, st }
    end
  end
  if best then return best[1], best[2], best[3], best[4] end
  return "?", 0, 0, st
end

local function closeBurst(reg)
  local b = last[reg]
  if b == nil or b.bytes == 0 then return end
  if b.bytes > 3 then      -- longer than a few CPU writes: treat as a DMA burst
    local src, size, mode = b.src, b.size, b.mode
    local addr = (reg == 0x2118) and lastVmadd or ((reg == 0x2122) and lastCgadd or 0)
    local key = string.format("%04X|%s|%d|%d", reg, src, size, b.bytes)
    local e = seen[key]
    if e == nil then
      e = { count = 0, bytes = b.bytes }
      seen[key] = e
      order[#order + 1] = key
      file:write(string.format("new,%d,$%04X,%s,%d,%d,$%04X,%06X,\n", frame, reg, src, b.bytes, mode, addr,
        b.pc24 or 0))
    end
    e.count = e.count + 1
  end
  b.bytes = 0
end

local function onWrite(address, value)
  local reg = address & 0xFFFF
  if reg == 0x2119 then reg = 0x2118 end       -- the high byte belongs to the same transfer
  local clock = emu.getMasterClock()
  local b = last[reg]
  if b == nil then b = { clock = clock, bytes = 0 }; last[reg] = b end
  if clock - b.clock > GAP then closeBurst(reg) end
  if b.bytes == 0 then
    local st = emu.getState()
    b.pc24 = ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0)
    b.src, b.size, b.mode = channelFor(reg & 0xFF)
  end
  b.bytes = b.bytes + 1
  b.clock = clock
end

emu.addMemoryCallback(onWrite, CB.write, 0x2118, 0x2119)
emu.addMemoryCallback(onWrite, CB.write, 0x2122, 0x2122)
emu.addMemoryCallback(onWrite, CB.write, 0x2180, 0x2180)

emu.addEventCallback(function()
  frame = frame + 1
  for _, reg in ipairs({ 0x2118, 0x2122, 0x2180 }) do
    local b = last[reg]
    if b and b.bytes > 0 and emu.getMasterClock() - b.clock > GAP then closeBurst(reg) end
  end
  if frame % 60 == 0 then file:flush() end
end, emu.eventType.endFrame)

emu.addEventCallback(function()
  for _, reg in ipairs({ 0x2118, 0x2122, 0x2180 }) do closeBurst(reg) end
  for _, key in ipairs(order) do
    local e = seen[key]
    file:write(string.format("total,,%s,,%d,,,,%d\n", key, e.bytes, e.count))
  end
  file:close()
  emu.log("Done: " .. #order .. " distinct transfers, file " .. path)
end, emu.eventType.scriptEnded)

emu.log("Logging VRAM/palette/work-RAM-port transfers to " .. path .. " (stop the script when finished)")
