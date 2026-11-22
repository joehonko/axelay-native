-- log-obj-vram.lua
-- M1 step 6: what fills the first sprite tile page (VRAM words $6000-$6FFF = bytes $C000-$DFFF) in stage 1. Sprite tiles
-- 0-255 live there; tiles 256-511 are the fixed page $0C:8000 at word $7000 (rom-notes). This script logs every write burst
-- into words $6000-$6FFF with its DMA source, and every call of the decompressor $00:8922, so the sources can be traced to
-- ROM blocks. It also copies bytes $C000-$DFFF every 120 frames.
--   "v" rows: frame, VRAM word at the burst start (Mesen's ppu.vramAddress), bytes, DMA source bank:address, PC
--   "z" rows: frame, decompressor call: source bank:address (A high byte : X), destination bank:address (A low : Y)
--   "c" rows: frame, copy number (file objvram-<stamp>-<n>.bin)
-- Headless (see CLAUDE.md "Mesen test runner"): Mesen.exe --testrunner "Axelay (USA).sfc" <path>/log-obj-vram.lua
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-obj-vram/

local RUN_FRAMES = 2400
local GAP = 40
local folder = emu.getScriptDataFolder()
local stamp = os.date("%Y%m%d-%H%M%S")
local file = assert(io.open(folder .. "/objvram-" .. stamp .. ".csv", "w"))
file:write("kind,frame,data\n")
local f = assert(io.open(folder .. "/../../SaveStates/Axelay (USA)_1.mss", "rb"))
local state = f:read("a"); f:close()

local WRAM = emu.memType.snesWorkRam
local frame, start, copies = 0, nil, 0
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

local burst = { bytes = 0, clock = 0 }
local function close()
  if burst.bytes > 0 and burst.word >= 0x6000 and burst.word < 0x7000 then
    file:write(string.format("v,%d,%04X,%d,%s,%06X\n", burst.frame, burst.word, burst.bytes, burst.src, burst.pc))
  end
  burst.bytes = 0
end
emu.addMemoryCallback(function()
  if start == nil then return end
  local clock = emu.getMasterClock()
  if burst.bytes > 0 and clock - burst.clock > GAP then close() end
  if burst.bytes == 0 then
    local st = emu.getState()
    burst.word, burst.frame = st["ppu.vramAddress"] or 0, frame - start
    burst.pc = ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0)
    burst.src = "cpu"
    for n = 0, 7 do
      local p = "dmaController.channel[" .. n .. "]."
      if st[p .. "dmaActive"] and st[p .. "destAddress"] == 0x18 then
        burst.src = string.format("%02X:%04X", st[p .. "srcBank"] or 0, st[p .. "srcAddress"] or 0)
      end
    end
  end
  burst.bytes = burst.bytes + 1
  burst.clock = clock
end, emu.callbackType.write, 0x2118, 0x2119)

emu.addMemoryCallback(function()
  if start == nil then return end
  local st = emu.getState()
  local a, x, y = st["cpu.a"] or 0, st["cpu.x"] or 0, st["cpu.y"] or 0
  file:write(string.format("z,%d,%02X:%04X,%02X:%04X\n", frame - start, (a >> 8) & 0xFF, x, a & 0xFF, y))
end, emu.callbackType.exec, 0x008922, 0x008922)

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, emu.callbackType.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local t = frame - start
  emu.write(0x5E, 3, WRAM)
  if t % 120 == 0 then
    copies = copies + 1
    local parts = {}
    for i = 0xC000, 0xDFFF do parts[#parts + 1] = string.char(emu.read(i, emu.memType.snesVideoRam) & 0xFF) end
    local out = assert(io.open(string.format("%s/objvram-%s-%d.bin", folder, stamp, copies), "wb"))
    out:write(table.concat(parts)); out:close()
    file:write(string.format("c,%d,%d\n", t, copies))
  end
  if t % 60 == 0 then file:flush() end
  if t >= RUN_FRAMES then close(); file:close(); emu.stop(0) end
end, emu.eventType.endFrame)
