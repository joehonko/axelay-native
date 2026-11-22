-- trace-lz-calls.lua (M5 step 12ac2): logs every call of the decompressor entry $00:8922 (registers A, X, Y and the stack's return
-- address) from stage-state-<AXELAY_SEGMENT>.mss for AXELAY_FRAMES frames; output captures/.../lz-calls.txt
local out = os.getenv("AXELAY_CAPTURE_DIR")
local segment = tonumber(os.getenv("AXELAY_SEGMENT") or "36")
local frames = tonumber(os.getenv("AXELAY_FRAMES") or "800")
local CB = emu.callbackType
local f = assert(io.open(string.format("%s/stage-state-%d.mss", out, segment), "rb"))
local state = f:read("a"); f:close()
local log = assert(io.open(out .. "/lz-calls.txt", "w"))
local frame, loaded = 0, false
local loadRef
loadRef = emu.addMemoryCallback(function()
  if loaded then return end
  loaded = true
  emu.loadSavestate(state)
  emu.removeMemoryCallback(loadRef, CB.exec, 0x008000, 0x00FFFF)
end, CB.exec, 0x008000, 0x00FFFF)
local firstHit = true
emu.addMemoryCallback(function()
  if not firstHit then return end
  firstHit = false
  local t = {}
  for a = 0xE0, 0xEF do t[#t + 1] = string.format("%02X", emu.read(a, emu.memType.snesWorkRam)) end
  log:write("frame " .. frame .. " DP E0-EF: " .. table.concat(t, " ") .. "\n"); log:flush()
end, CB.exec, 0x008993, 0x008993)
emu.addEventCallback(function()
  if not loaded then return end
  frame = frame + 1
  if frame >= frames then log:close(); emu.stop(0) end
end, emu.eventType.endFrame)
