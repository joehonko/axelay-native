-- dump-state-keys.lua
-- Spike A: writes every key and value of emu.getState() to a text file, so we learn the real names of the PPU registers,
-- scanline and cycle counters, window and colour-maths settings instead of guessing them.
-- Run it with the game showing the stage 1 picture (load the save state first). It finishes by itself.
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/dump-state-keys/state-<date>-<time>.txt (outside the repo on purpose).

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local st = emu.getState()
local keys = {}
for k in pairs(st) do keys[#keys + 1] = k end
table.sort(keys, function(a, b) return tostring(a) < tostring(b) end)

local path = folder .. "/state-" .. os.date("%Y%m%d-%H%M%S") .. ".txt"
local f = assert(io.open(path, "w"))
for _, k in ipairs(keys) do
  f:write(string.format("%s = %s\n", tostring(k), tostring(st[k])))
end
f:close()
emu.log(string.format("done: %d keys written to %s", #keys, path))
