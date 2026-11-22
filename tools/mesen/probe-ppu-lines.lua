-- probe-ppu-lines.lua
-- Spike A: reads the live picture state at many scanlines instead of inferring it from register writes. The per-line
-- HDMA writes to $210E (BG1 vertical scroll) happen on every scanline from the top, so each such write is a sample point:
-- it logs ppu.scanline, which layers are on the main/sub screen, the BG mode, colour-maths settings, brightness, forced blank,
-- and the horizontal scroll of each layer, plus a note of every write to $2105-$2133 in between.
-- Why: the real picture has no cloud layers in its top 32 lines; the register-write log does not explain it.
-- Use: start the script, press F1 (load the save state), wait 3 seconds, stop. It records 3 frames after each load.
--
-- Rows: scanline,frame,tm,ts,bgmode,cgadsub,fixedcolor,bright,forcedblank,hs1,hs2,hs3,vs1,vs2,vs3  (decimal)
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/probe-ppu-lines/lines-<date>-<time>.csv

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local CB = emu.callbackType
local path = folder .. "/lines-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("scanline,frame,tm,ts,bgmode,cgadsub,fixedcolor,bright,forcedblank,hs1,hs2,hs3,vs1,vs2,vs3\n")

local frame = 0
local armed = 0          -- frames still to record
local FRAMES = 3
local lastLine = -1

local function bool(v) return v and 1 or 0 end

local function sample(tag)
  local st = emu.getState()
  file:write(string.format("%s%d,%d,%d,%d,%d,%d,%d,%d,%d,%d,%d,%d,%d,%d,%d\n", tag, st["ppu.scanline"] or -1, frame,
    st["ppu.mainScreenLayers"] or -1, st["ppu.subScreenLayers"] or -1, st["ppu.bgMode"] or -1,
    st["ppu.colorMathEnabled"] or -1, st["ppu.fixedColor"] or -1, st["ppu.screenBrightness"] or -1,
    bool(st["ppu.forcedBlank"]),
    st["ppu.layers[0].hscroll"] or 0, st["ppu.layers[1].hscroll"] or 0, st["ppu.layers[2].hscroll"] or 0,
    st["ppu.layers[0].vscroll"] or 0, st["ppu.layers[1].vscroll"] or 0, st["ppu.layers[2].vscroll"] or 0))
end

-- sample on every write to $2121 (palette address, HDMA lines 0-40) and $210E (BG1 vscroll, HDMA lines 0-224)
emu.addMemoryCallback(function(address, value)
  if armed > 0 then
    local line = emu.getState()["ppu.scanline"] or -1
    if line ~= lastLine then lastLine = line; sample("") end
  end
end, CB.write, 0x210E, 0x210E)

-- any write to a mode/layer register: log it with a "w" marker so changes between samples are visible
emu.addMemoryCallback(function(address, value)
  if armed > 0 then
    local reg = address & 0xFFFF
    if reg ~= 0x2118 and reg ~= 0x2119 and reg ~= 0x2122 and reg ~= 0x2104 and reg ~= 0x210E and reg ~= 0x2110 and reg ~= 0x2121 and reg ~= 0x2132 and reg ~= 0x2180 then
      file:write(string.format("# write %04X = %02X at scanline %d frame %d\n", reg, value, emu.getState()["ppu.scanline"] or -1, frame))
    end
  end
end, CB.write, 0x2100, 0x2133)

emu.addEventCallback(function()
  frame = frame + 1
  lastLine = -1
  if armed > 0 then
    armed = armed - 1
    if armed == 0 then file:flush(); emu.log("done: recorded to " .. path) end
  end
end, emu.eventType.endFrame)

emu.addEventCallback(function()
  armed = FRAMES
  file:write("# state loaded at frame " .. frame .. "\n")
  emu.log("state loaded: recording " .. FRAMES .. " frames")
end, emu.eventType.stateLoaded)

emu.addEventCallback(function() file:close() end, emu.eventType.scriptEnded)
armed = FRAMES
emu.log("Recording " .. FRAMES .. " frames to " .. path .. " (press F1 to record again after a state load)")
