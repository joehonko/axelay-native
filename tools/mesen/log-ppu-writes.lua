-- log-ppu-writes.lua
-- Spike A: records every write to the picture registers ($2100-$213F) during a few frames, with the master clock, so the
-- position in the frame (scanline and cycle) can be computed offline: scanline = (clock at the write - clock at the frame
-- start) / 1364. Shows which registers change per line (HDMA writes appear here too) and whether anything changes at fixed
-- positions that look IRQ-timed. Also logs, once per frame, the DMA/HDMA channel records (tables, modes, destinations).
-- Use: start the script, press F1 (load the save state), wait. It records FRAMES frames after the load, then says "done".
-- It also starts by itself FRAMES frames after the script starts, so a state load is optional.
--
-- Rows (CSV): kind,frame,clock,a,b
--   w: a = register address, b = value written
--   f: end of frame: clock when the frame ended
--   c: channel record: a = channel number, b = text of the record
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-ppu-writes/ppu-<date>-<time>.csv

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local CB = emu.callbackType
local FRAMES = 5

local path = folder .. "/ppu-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("kind,frame,clock,a,b\n")

local frame = 0
local remaining = FRAMES     -- frames still to record (starts armed)
local finished = false

emu.addMemoryCallback(function(address, value)
  if remaining > 0 then
    file:write(string.format("w,%d,%d,%04X,%02X\n", frame, emu.getMasterClock(), address & 0xFFFF, value))
  end
end, CB.write, 0x2100, 0x213F)

local function channels()
  local st = emu.getState()
  for n = 0, 7 do
    local p = "dmaController.channel[" .. n .. "]."
    file:write(string.format("c,%d,%d,%d,\"dest=$21%02X src=%02X:%04X mode=%d indirect=%s hdmaTable=%02X:%04X lineCounter=%d finished=%s\"\n",
      frame, emu.getMasterClock(), n, st[p .. "destAddress"] or 0, st[p .. "srcBank"] or 0, st[p .. "srcAddress"] or 0,
      st[p .. "transferMode"] or 0, tostring(st[p .. "hdmaIndirectAddressing"]), st[p .. "hdmaBank"] or 0,
      st[p .. "hdmaTableAddress"] or 0, st[p .. "hdmaLineCounterAndRepeat"] or 0, tostring(st[p .. "hdmaFinished"])))
  end
end

emu.addEventCallback(function()
  if remaining > 0 then
    file:write(string.format("f,%d,%d,,\n", frame, emu.getMasterClock()))
    channels()
    remaining = remaining - 1
    if remaining == 0 and not finished then
      finished = true
      file:flush()
      emu.log("done: " .. FRAMES .. " frames recorded to " .. path)
    end
  end
  frame = frame + 1
end, emu.eventType.endFrame)

emu.addEventCallback(function()
  remaining = FRAMES
  finished = false
  file:write(string.format("# state loaded at frame %d\n", frame))
  emu.log("state loaded: recording " .. FRAMES .. " frames")
end, emu.eventType.stateLoaded)

emu.addEventCallback(function() file:close() end, emu.eventType.scriptEnded)
emu.log("Recording " .. FRAMES .. " frames to " .. path .. " (press F1 for a fresh recording after loading the state)")
