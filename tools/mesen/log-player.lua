-- log-player.lua
-- Spike D: the main capture. One row per frame with the buttons and the watched work-RAM locations (the probe values),
-- plus a full work-RAM row at the start and after every save-state load so a replay can begin there.
-- Written fresh for the SNES (the the earlier NES port version is NES-only); same CSV idea as docs/porting-kit/03-tools.md.
--
-- Rows (CSV, header below):
--   frame,kind,a,b
--     kind "s": end-of-frame state. a = buttons from emu.getInput(0), 12 letters in the order
--               B Y s S U D L R A X l r (select = s, start = S, shoulders = l r); "." = not held.
--               b = the joypad auto-read value the game last read from $4218/$4219 this frame (hex, 4 digits,
--               "----" if the game did not read it), then ";" and the watched values (see WATCH), "name=hex" joined by ";".
--     kind "v": full work RAM (128 KB, 262144 hex characters) in b; a = "-". Written when the script starts and
--               after every save-state load, before the next "s" row.
--
-- WATCH: fill in as Spike C finds the ship, frame counter, stage position, etc. { name, work-RAM offset, size in bytes }.
-- Work-RAM offset = address - $7E0000 (so $7E0010 is offset $10; low RAM $0000-$1FFF mirrors it).
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-player/player-<date>-<time>.csv (outside the repo on purpose).
-- Runs until you stop the script. Stop it before you close Mesen.

-- Verified/observed in Spike C (docs/rom-notes.md): the ship object record at $1000 (X word at +06 = $1006, Y word at +08 =
-- $1008), the frame/logic-step counter at $0036, the joypad word the game uses at $0E70 (hypothesis), the 24-bit scroll
-- accumulator at $58-$5A.
-- Note: Mesen 2.2.1 does not fire memory callbacks on $42xx registers, so the "pad" column below stays "----"; the buttons
-- column comes from emu.getInput and is the one to use.
local WATCH = {
  { "ship_obj", 0x1000, 32 },
  { "frame_counter", 0x0036, 2 },
  { "joy", 0x0E70, 2 },
  { "scroll", 0x0058, 3 },
}

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local WRAM = emu.memType.snesWorkRam
local CB = emu.callbackType or emu.memCallbackType
if WRAM == nil or CB == nil then
  emu.log("snesWorkRam or the callback type table is missing; run probe-api.lua and fix the names here.")
  return
end

local path = folder .. "/player-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("frame,kind,a,b\n")

local BUTTONS = { "b", "y", "select", "start", "up", "down", "left", "right", "a", "x", "l", "r" }
local LETTERS = { "B", "Y", "s", "S", "U", "D", "L", "R", "A", "X", "l", "r" }

local frame = 0
local pad = { lo = nil, hi = nil }   -- last values the game read from $4218 / $4219 (pad 1 auto-read)

emu.addMemoryCallback(function(addr, value) pad.lo = value end, CB.read, 0x4218, 0x4218)
emu.addMemoryCallback(function(addr, value) pad.hi = value end, CB.read, 0x4219, 0x4219)

local function buttonString()
  local input = emu.getInput(0)
  local out = {}
  for i, name in ipairs(BUTTONS) do
    out[i] = input[name] and LETTERS[i] or "."
  end
  return table.concat(out)
end

local function hexRange(from, size)
  local parts = {}
  for i = 0, size - 1 do
    parts[i + 1] = string.format("%02X", emu.read(from + i, WRAM))
  end
  return table.concat(parts)
end

local function padString()
  if pad.lo == nil or pad.hi == nil then return "----" end
  return string.format("%02X%02X", pad.hi, pad.lo)
end

local function onEndFrame()
  local parts = { padString() }
  for _, w in ipairs(WATCH) do
    parts[#parts + 1] = w[1] .. "=" .. hexRange(w[2], w[3])
  end
  file:write(string.format("%d,s,%s,%s\n", frame, buttonString(), table.concat(parts, ";")))
  pad.lo, pad.hi = nil, nil
  frame = frame + 1
  if frame % 60 == 0 then file:flush() end
end

local function writeFullState()
  file:write(string.format("%d,v,-,%s\n", frame, hexRange(0, 0x20000)))
end

writeFullState()
emu.addEventCallback(onEndFrame, emu.eventType.endFrame)
emu.addEventCallback(function()
  writeFullState()
  emu.displayMessage("Player log", "Save state loaded: recording goes on")
end, emu.eventType.stateLoaded)
emu.addEventCallback(function()
  file:close()
  emu.log("Done: " .. frame .. " frames written to " .. path)
end, emu.eventType.scriptEnded)

emu.log("Logging to " .. path .. " (stop the script to finish)")
emu.displayMessage("Player log", "Recording")
