-- log-scroll.lua
-- M2 research (docs/scroll-findings.md): scroll counters, per-row scroll tables and the top-of-screen split over stage 1.
-- Runs by itself: loads save-state slot 1 (stage 1), plays the scripted input of log-map-position.lua, stops after RUN_FRAMES.
-- Rows (CSV "kind,frame,..."):
--   s  every frame: $0036, $003E, $1E22, $1E26, $1E30, words $7E:0800-$0841 (34, hex), BG1/BG2/BG3 h/v scroll,
--      ship X/Y ($1006/$1008), checksums of the tables $F000-$F185, $F200-$F385 and of the curves $EC00-$EDFF, $EE00-$EFFF
--   t  every 60 frames and on the first frame a curve checksum changes: hex bytes of $F000-$F185 and $F200-$F385
--   c  on the first frame and whenever a curve checksum changes: hex bytes of $EC00-$ED85 and $EE00-$EF85
--   m  each metatile fetch ($00:F0E4 BG1, $00:EE4E BG2): layer, X (map offset), $AC
--   r  in the probe frames only: picture-register writes $2100-$210D and $2123-$2133 except the HDMA targets
--      ($210E, $2110, $2121, $2122, $2132): register, value, scanline, pc24
--   i  in the probe frames only: IRQ dispatch ($00:8E37): scanline, $1E30, $1E32
--   p  probe frames: a screenshot shot-<stamp>-<frame>.png is written at the end of the frame
-- Headless: Mesen.exe --testrunner "Axelay (USA).sfc" <absolute path>/log-scroll.lua
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-scroll/

local RUN_FRAMES = 5400
local PROBE = { [300] = true, [301] = true, [1500] = true, [3000] = true, [4000] = true }
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local stamp = os.date("%Y%m%d-%H%M%S")
local file = assert(io.open(folder .. "/scroll-" .. stamp .. ".csv", "w"))
file:write("kind,frame,data\n")
local f = assert(io.open(folder .. "/../../SaveStates/Axelay (USA)_1.mss", "rb"))
local state = f:read("a"); f:close()

local WRAM = emu.memType.snesWorkRam
local CB = emu.callbackType
local frame, start = 0, nil

local loadRef
loadRef = emu.addMemoryCallback(function()
  if start then return end
  emu.loadSavestate(state)
  start = frame
end, CB.exec, 0x008000, 0x00FFFF)

local function inputFor(t)
  local i = { a = false, b = false, x = false, y = false, l = false, r = false, up = false, down = false,
              left = false, right = false, select = false, start = false }
  local p = t % 600
  i.b = (t // 4) % 2 == 0; i.y = i.b
  if p >= 300 and p < 360 then i.left = true elseif p >= 360 and p < 420 then i.right = true end
  return i
end
emu.addEventCallback(function()
  if start == nil then return end
  emu.setInput(inputFor(frame - start), 0)
end, emu.eventType.inputPolled)

local function w(a) return emu.read(a, WRAM) | (emu.read(a + 1, WRAM) << 8) end
local function t() return start and (frame - start) or -1 end

local function fetcher(layer)
  return function()
    if start == nil then return end
    local st = emu.getState()
    file:write(string.format("m,%d,%d,%04X,%04X\n", t(), layer, st["cpu.x"] or 0, w(0xAC)))
  end
end
emu.addMemoryCallback(fetcher(1), CB.exec, 0x00F0E4, 0x00F0E4)
emu.addMemoryCallback(fetcher(2), CB.exec, 0x00EE4E, 0x00EE4E)

local function probing() return start ~= nil and PROBE[t()] end
local skip = { [0x0E] = true, [0x10] = true, [0x21] = true, [0x22] = true, [0x32] = true }
emu.addMemoryCallback(function(address, value)
  if not probing() then return end
  local reg = address & 0xFF
  if skip[reg] then return end
  local st = emu.getState()
  file:write(string.format("r,%d,21%02X,%02X,%d,%02X%04X\n", t(), reg, value, st["ppu.scanline"] or -1,
    st["cpu.k"] or 0, st["cpu.pc"] or 0))
end, CB.write, 0x002100, 0x002133)
emu.addMemoryCallback(function()
  if not probing() then return end
  local st = emu.getState()
  file:write(string.format("i,%d,%d,%04X,%04X\n", t(), st["ppu.scanline"] or -1, w(0x1E30), w(0x1E32)))
end, CB.exec, 0x008E37, 0x008E37)

local function sum(from, to)
  local s = 0
  for a = from, to do s = (s * 31 + emu.read(a, WRAM)) % 4294967291 end
  return s
end
local function hex(from, to)
  local parts = {}
  for a = from, to do parts[#parts + 1] = string.format("%02X", emu.read(a, WRAM)) end
  return table.concat(parts)
end

local lastCurve = nil
emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, CB.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local tt = t()
  emu.write(0x5E, 3, WRAM)               -- lives held at 3 (capture aid, as in log-map-position.lua)
  local words = {}
  for a = 0x0800, 0x0842, 2 do words[#words + 1] = string.format("%04X", w(a)) end
  local st = emu.getState()
  local c1, c2 = sum(0xEC00, 0xED85), sum(0xEE00, 0xEF85)
  local curveKey = c1 .. "/" .. c2
  file:write(string.format("s,%d,%04X,%04X,%04X,%04X,%04X,%s,%d,%d,%d,%d,%d,%d,%04X,%04X,%d,%d,%s\n", tt,
    w(0x36), w(0x3E), w(0x1E22), w(0x1E26), w(0x1E30), table.concat(words, " "),
    st["ppu.layers[0].hscroll"] or 0, st["ppu.layers[0].vscroll"] or 0, st["ppu.layers[1].hscroll"] or 0,
    st["ppu.layers[1].vscroll"] or 0, st["ppu.layers[2].hscroll"] or 0, st["ppu.layers[2].vscroll"] or 0,
    w(0x1006), w(0x1008), sum(0xF000, 0xF185), sum(0xF200, 0xF385), curveKey))
  if curveKey ~= lastCurve then
    file:write(string.format("c,%d,%s,%s\n", tt, hex(0xEC00, 0xED85), hex(0xEE00, 0xEF85)))
  end
  if tt % 60 == 0 or curveKey ~= lastCurve then
    file:write(string.format("t,%d,%s,%s\n", tt, hex(0xF000, 0xF185), hex(0xF200, 0xF385)))
  end
  lastCurve = curveKey
  if PROBE[tt] then
    local png = emu.takeScreenshot()
    local out = assert(io.open(string.format("%s/shot-%s-%d.png", folder, stamp, tt), "wb")); out:write(png); out:close()
    file:write(string.format("p,%d\n", tt))
  end
  if tt % 60 == 0 then file:flush() end
  if tt >= RUN_FRAMES then
    file:close()
    emu.stop(0)
  end
end, emu.eventType.endFrame)

emu.log("log-scroll: loading slot 1 and playing " .. RUN_FRAMES .. " frames")
