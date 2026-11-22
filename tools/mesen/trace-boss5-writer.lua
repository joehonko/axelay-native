-- trace-boss5-writer.lua (M5 step 12ac2): who writes work RAM $7F:F080-$F3FF (the boss body's second tile set) and $7E:E1C0-$E1FF?
-- Loads stage-state-<AXELAY_SEGMENT>.mss from AXELAY_CAPTURE_DIR, runs AXELAY_FRAMES frames, logs the first writes: pc, address, value, frame.
local out = os.getenv("AXELAY_CAPTURE_DIR")
local segment = tonumber(os.getenv("AXELAY_SEGMENT") or "33")
local frames = tonumber(os.getenv("AXELAY_FRAMES") or "3000")
local CB = emu.callbackType
local f = assert(io.open(string.format("%s/stage-state-%d.mss", out, segment), "rb"))
local state = f:read("a"); f:close()
local log = assert(io.open(out .. "/boss5-writer.txt", "w"))
local frame, loaded, n = 0, false, 0
local seen = {}
local loadRef
loadRef = emu.addMemoryCallback(function()
  if loaded then return end
  loaded = true
  emu.loadSavestate(state)
  emu.removeMemoryCallback(loadRef, CB.exec, 0x008000, 0x00FFFF)
end, CB.exec, 0x008000, 0x00FFFF)
local function onWrite(address, value)
  local st = emu.getState()
  local pc = ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0)
  local key = string.format("%06X", pc)
  if not seen[key] then
    seen[key] = 0
    log:write(string.format("first write: pc %s addr %06X value %02X frame %d\n", key, address, value, frame)); log:flush()
  end
  seen[key] = seen[key] + 1
end
emu.addMemoryCallback(onWrite, CB.write, 0x7FF080, 0x7FF3FF)
emu.addMemoryCallback(onWrite, CB.write, 0x7EE1C0, 0x7EE1FF)
emu.addEventCallback(function()
  if not loaded then return end
  frame = frame + 1
  if frame >= frames then
    for k, v in pairs(seen) do log:write(string.format("pc %s count %d\n", k, v)) end
    log:close(); emu.stop(0)
  end
end, emu.eventType.endFrame)
