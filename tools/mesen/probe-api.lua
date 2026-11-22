-- probe-api.lua
-- Task 0.3: asks Mesen2 what its Lua API really calls things for the SNES (memory type names, event types,
-- callback types, memory sizes, state keys, ROM info) and writes the answer to the log and to a file.
-- Nothing is assumed: every name is listed from the emulator itself.
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions" (for the file; the log works without).
-- Output: <Mesen home>/LuaScriptData/probe-api/probe-<date>-<time>.txt (outside the repo on purpose).
-- Run it with the Axelay ROM loaded. It finishes by itself.

local lines = {}
local function out(s)
  lines[#lines + 1] = s
  emu.log(s)
end

local function sortedKeys(t)
  local keys = {}
  for k in pairs(t) do keys[#keys + 1] = k end
  table.sort(keys, function(a, b) return tostring(a) < tostring(b) end)
  return keys
end

local function dumpTable(title, t)
  out("== " .. title)
  if type(t) ~= "table" then
    out("  (not a table: " .. tostring(t) .. ")")
    return
  end
  for _, k in ipairs(sortedKeys(t)) do
    out(string.format("  %s = %s", tostring(k), tostring(t[k])))
  end
end

local function try(title, fn)
  local ok, res = pcall(fn)
  if not ok then
    out("== " .. title .. ": ERROR " .. tostring(res))
    return nil
  end
  return res
end

dumpTable("emu.memType", emu.memType)
dumpTable("emu.eventType", emu.eventType)
dumpTable("emu.callbackType", emu.callbackType)
dumpTable("emu.memCallbackType", emu.memCallbackType)

out("== memory sizes (emu.getMemorySize, if available)")
if emu.getMemorySize and emu.memType then
  for _, name in ipairs(sortedKeys(emu.memType)) do
    local ok, size = pcall(emu.getMemorySize, emu.memType[name])
    out(string.format("  %s: %s", name, ok and tostring(size) or "error"))
  end
else
  out("  emu.getMemorySize not available")
end

local rom = try("emu.getRomInfo", function() return emu.getRomInfo() end)
dumpTable("emu.getRomInfo()", rom)

local state = try("emu.getState", function() return emu.getState() end)
if type(state) == "table" then
  out("== emu.getState() keys (first 120)")
  local n = 0
  for _, k in ipairs(sortedKeys(state)) do
    n = n + 1
    if n > 120 then out("  ...") break end
    out(string.format("  %s = %s", tostring(k), tostring(state[k])))
  end
end

local input = try("emu.getInput(0)", function() return emu.getInput(0) end)
dumpTable("emu.getInput(0) (buttons, port 0)", input)

out("== functions on emu (names only)")
local names = {}
for _, k in ipairs(sortedKeys(emu)) do
  if type(emu[k]) == "function" then names[#names + 1] = k end
end
out("  " .. table.concat(names, ", "))

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  out("NO DATA FOLDER: enable 'Allow access to I/O and OS functions' in the Script Window settings, then run again.")
else
  local path = folder .. "/probe-" .. os.date("%Y%m%d-%H%M%S") .. ".txt"
  local f = assert(io.open(path, "w"))
  f:write(table.concat(lines, "\n"), "\n")
  f:close()
  out("probe file written: " .. path)
end
out("done")
