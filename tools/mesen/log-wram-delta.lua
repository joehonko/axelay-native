-- log-wram-delta.lua
-- Spike C helper: finds the game's variables without guessing addresses. Records every work-RAM byte that
-- CHANGES, frame by frame, next to the buttons held. Offline, a small C# script correlates changes with input
-- (a byte that goes down when Left is held and up for Right is the ship's X, and so on).
-- Replaces the planned two-snapshot "ram search": the delta log holds every moment, so any question can be asked later.
--
-- Rows (text, one per frame that has changes or input):
--   first line:  "# range <from> <size>" then a "base" row with the whole range in hex
--   base,<from>,<hex of the range at script start>
--   d,<frame>,<buttons>,<offset>:<new value hex> <offset>:<new value hex> ...
--     buttons: same 12-letter string as log-player.lua (B Y s S U D L R A X l r)
-- The default range is the low 8 KB ($0000-$1FFF of work RAM), where games keep most variables. Change RANGE_SIZE
-- to 0x20000 to cover all 128 KB (slower: the script may make the emulator run below full speed).
--
-- Sprite list (OAM, 544 bytes, emu.memType.snesSpriteRam) is logged the same way, so the ship's position on screen can be
-- matched against work-RAM values:
--   obase,<hex of the 544 bytes at start>   and   o,<frame>,<index>:<new value hex> ...
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/log-wram-delta/delta-<date>-<time>.txt (outside the repo on purpose).

local RANGE_FROM = 0x0000
local RANGE_SIZE = 0x2000

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local WRAM = emu.memType.snesWorkRam
if WRAM == nil then
  emu.log("snesWorkRam is missing; run probe-api.lua and fix the name here.")
  return
end

local path = folder .. "/delta-" .. os.date("%Y%m%d-%H%M%S") .. ".txt"
local file = assert(io.open(path, "w"))

local BUTTONS = { "b", "y", "select", "start", "up", "down", "left", "right", "a", "x", "l", "r" }
local LETTERS = { "B", "Y", "s", "S", "U", "D", "L", "R", "A", "X", "l", "r" }

local OAM = emu.memType.snesSpriteRam
local OAM_SIZE = 544
local prevOam = {}
local prev = {}
local function snapshot(writeBase)
  local parts = {}
  for i = 0, RANGE_SIZE - 1 do
    local v = emu.read(RANGE_FROM + i, WRAM)
    prev[i] = v
    if writeBase then parts[#parts + 1] = string.format("%02X", v) end
  end
  if writeBase then
    file:write(string.format("base,%d,%s\n", RANGE_FROM, table.concat(parts)))
  end
end

local function buttonString()
  local input = emu.getInput(0)
  local out = {}
  for i, name in ipairs(BUTTONS) do out[i] = input[name] and LETTERS[i] or "." end
  return table.concat(out)
end

local function snapshotOam()
  local parts = {}
  for i = 0, OAM_SIZE - 1 do
    local v = emu.read(i, OAM)
    prevOam[i] = v
    parts[#parts + 1] = string.format("%02X", v)
  end
  file:write("obase," .. table.concat(parts) .. "\n")
end

file:write(string.format("# range %d %d\n", RANGE_FROM, RANGE_SIZE))
snapshot(true)
snapshotOam()

local frame = 0
emu.addEventCallback(function()
  local changes = {}
  for i = 0, RANGE_SIZE - 1 do
    local v = emu.read(RANGE_FROM + i, WRAM)
    if v ~= prev[i] then
      changes[#changes + 1] = string.format("%04X:%02X", i, v)
      prev[i] = v
    end
  end
  local oamChanges = {}
  for i = 0, OAM_SIZE - 1 do
    local v = emu.read(i, OAM)
    if v ~= prevOam[i] then
      oamChanges[#oamChanges + 1] = string.format("%03X:%02X", i, v)
      prevOam[i] = v
    end
  end
  if #oamChanges > 0 then
    file:write(string.format("o,%d,%s\n", frame, table.concat(oamChanges, " ")))
  end
  local buttons = buttonString()
  if #changes > 0 or buttons ~= "............" then
    file:write(string.format("d,%d,%s,%s\n", frame, buttons, table.concat(changes, " ")))
  end
  frame = frame + 1
  if frame % 60 == 0 then file:flush() end
end, emu.eventType.endFrame)

-- A loaded save state changes everything at once: start a fresh base so the log stays readable.
emu.addEventCallback(function()
  file:write(string.format("# state loaded at frame %d\n", frame))
  snapshot(true)
  snapshotOam()
end, emu.eventType.stateLoaded)

emu.addEventCallback(function()
  file:close()
  emu.log("Done: " .. frame .. " frames written to " .. path)
end, emu.eventType.scriptEnded)

emu.log("Logging WRAM changes to " .. path .. " (stop the script to finish)")
