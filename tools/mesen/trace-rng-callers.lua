-- trace-rng-callers.lua (M9 step 2): every call of the random routine $02:BC15 between AXELAY_FROM and AXELAY_TO (frames from
-- power-on): frame, return address (24-bit, from the stack), the state before ($7E:0056) and the A register. Output
-- AXELAY_CAPTURE_DIR/rng.csv. Use: AXELAY_FRAMES=8700 AXELAY_FROM=8560 AXELAY_TO=8620 tools/mesen/run-headless.sh tools/mesen/trace-rng-callers.lua <folder>
local out = os.getenv("AXELAY_CAPTURE_DIR") or emu.getScriptDataFolder()
local from = tonumber(os.getenv("AXELAY_FROM") or "8560")
local to = tonumber(os.getenv("AXELAY_TO") or "8620")
local frames = tonumber(os.getenv("AXELAY_FRAMES") or "8700")
local file = assert(io.open(out .. "/rng.csv", "w"))
file:write("frame,return24,state,a\n")
local frame = 0
local WRAM = emu.memType.snesWorkRam
local SNES = emu.memType.snesMemory
emu.addMemoryCallback(function()
  if frame < from or frame > to then return end
  local st = emu.getState()
  local sp = st["cpu.sp"]
  local ret = emu.read(sp + 1, SNES) | (emu.read(sp + 2, SNES) << 8) | (emu.read(sp + 3, SNES) << 16)
  local state = emu.read(0x56, WRAM) | (emu.read(0x57, WRAM) << 8)
  file:write(string.format("%d,%06X,%04X,%04X\n", frame, ret + 1, state, st["cpu.a"] or 0))
end, emu.callbackType.exec, 0x02BC15)
emu.addEventCallback(function()
  frame = frame + 1
  if frame >= frames then file:close(); emu.stop(0) end
end, emu.eventType.endFrame)
