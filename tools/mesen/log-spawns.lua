-- log-spawns.lua
-- M1 step 4 (stage script / enemy placement): which code activates object records, and when.
-- Object records are 24 bytes apart (sprite drawing routine $02:AFC8 is called for $7E:1000, $12B8-$14C8, $15B8-$1840 in
-- stage 1: log-objects.lua). This script watches CPU writes into $7E:1000-$7E:1A00 and logs every write to a record's first
-- word (+0) that turns it from 0 to non-zero (an activation), with the code address, registers and scroll engine words.
--   "a" rows: frame, record address, value written, PC (24 bit), A, X, Y, D, DBR, stack bytes S+1..S+6 (return addresses)
--   "h" rows at the end: per PC, how many activations it did
-- Headless (see CLAUDE.md "Mesen test runner"): Mesen.exe --testrunner "Axelay (USA).sfc" <path>/log-spawns.lua
-- Loads save-state slot 1, plays scripted input (fire, drifts), keeps lives at 3 ($7E:005E, capture aid), stops after
-- RUN_FRAMES. Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-spawns/

local RUN_FRAMES = 4300
local FIRST, LAST, SIZE = 0x1000, 0x19FF, 24
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local stamp = os.date("%Y%m%d-%H%M%S")
local file = assert(io.open(folder .. "/spawns-" .. stamp .. ".csv", "w"))
file:write("kind,frame,data\n")

local f = assert(io.open(folder .. "/../../SaveStates/Axelay (USA)_1.mss", "rb"))
local state = f:read("a"); f:close()

local WRAM = emu.memType.snesWorkRam
local frame, start = 0, nil
local loadRef
loadRef = emu.addMemoryCallback(function()
  if start then return end
  emu.loadSavestate(state)
  start = frame
end, emu.callbackType.exec, 0x008000, 0x00FFFF)

local function inputFor(t)
  local i = { a = false, b = false, x = false, y = false, l = false, r = false, up = false, down = false,
              left = false, right = false, select = false, start = false }
  local p = t % 600
  i.b = (t // 4) % 2 == 0; i.y = i.b
  if p >= 300 and p < 360 then i.left = true elseif p >= 360 and p < 420 then i.right = true end
  return i
end
emu.addEventCallback(function()
  if start then emu.setInput(inputFor(frame - start), 0) end
end, emu.eventType.inputPolled)

-- shadow copy of each record's first word, kept from the writes we see
local shadow, hist = {}, {}
local function onWrite(addr, value)
  if start == nil then return end
  local a = addr & 0xFFFF
  local off = (a - FIRST) % SIZE
  if off > 1 then return end
  local rec = a - off
  local before = shadow[rec]
  if before == nil then before = emu.read(rec, WRAM) | (emu.read(rec + 1, WRAM) << 8) end
  -- value is the byte just written; Mesen calls the callback before the write lands, so build the new word
  local now = (off == 0) and ((before & 0xFF00) | value) or ((before & 0x00FF) | (value << 8))
  shadow[rec] = now
  if before == 0 and now ~= 0 then
    local st = emu.getState()
    local pc = ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0)
    local sp = st["cpu.sp"] or 0
    local stack = {}
    for i = 1, 6 do stack[#stack + 1] = string.format("%02X", emu.read((sp + i) & 0xFFFF, WRAM)) end
    file:write(string.format("a,%d,%04X,%04X,%06X,%04X,%04X,%04X,%04X,%02X,%s\n", frame - start, rec, now, pc,
      st["cpu.a"] or 0, st["cpu.x"] or 0, st["cpu.y"] or 0, st["cpu.d"] or 0, st["cpu.dbr"] or 0, table.concat(stack)))
    hist[pc] = (hist[pc] or 0) + 1
  end
end
emu.addMemoryCallback(onWrite, emu.callbackType.write, 0x7E0000 + FIRST, 0x7E0000 + LAST)
emu.addMemoryCallback(onWrite, emu.callbackType.write, 0x000000 + FIRST, 0x000000 + LAST)

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, emu.callbackType.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local t = frame - start
  emu.write(0x5E, 3, WRAM)
  if t % 60 == 0 then file:flush() end
  if t >= RUN_FRAMES then
    for pc, n in pairs(hist) do file:write(string.format("h,%06X,%d\n", pc, n)) end
    file:close(); emu.stop(0)
  end
end, emu.eventType.endFrame)
