-- log-ship.lua
-- M3 research (docs/ship-findings.md): the logic step, the ship in all its states, input, weapons and the horizontal scroll.
-- Runs by itself: loads save-state slot 1 (stage 1), plays a scripted input sequence (below), stops after RUN_FRAMES.
-- Light on purpose: three single-address exec callbacks and end-of-frame reads; no register callbacks.
-- Rows (CSV "kind,frame,..."; frame = video frames since the state load):
--   h  once, first step: settings $5C, $1E62, $1E38, $1E3A, $1E5E, button map $0E74 $0E76 $0E78 $0E7A
--   l  once per completed logic step, written when the NMI reaches $00:8E16 after the game logic ($00:9E06) ran:
--      $32 $34 $36 $38 $D6 $F0 $F4 $0E70 $0E72 $0E7C $4E $5E $60 $D2 $081E $1014 $0358 $0376 $1E20 $1E24 $0602,
--      hex: ship record $1000-$1017, $0322-$032B, $0330-$0339, $0362-$0369, accumulator $58-$5B; then $0056 (random state);
--      then words $0600 $84 $86 $74 $76 $7A $7C $80 $B8 $1E22 $0370 (object offsets, M3 step 5)
--   o  same moment: live object records $1018-$1857 (24 bytes each, word +0 nonzero): index and hex bytes
--   b  same moment: the whole sprite buffer $1A00-$1BFF (128 sprites) and its high table $1D80-$1D9F, hex
--   f  every video frame (end of frame): $36, BG1/BG2/BG3 h-scroll, buttons sent
--   p  every 300 frames: screenshot shot-<stamp>-<frame>.png
--   w  writes to watched words ($100E, $D2) (the ground table $7E:FC00 is filled before slot 1, by stage setup $00:DD90),
--   (files) every 150 frames shipvram-<stamp>-<frame>.bin: VRAM $C000-$C3FF (sprite tiles 0-31: the ship's streamed frame)
--   d  frames 120 and 3000: dumps ground-<stamp>-<frame>.bin ($7E:FC00-$FFFF) and bg1buf-<stamp>-<frame>.bin ($7E:4000-$4FFF)
-- Headless: Mesen.exe --testrunner "Axelay (USA).sfc" <absolute path>/log-ship.lua
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-ship/

local RUN_FRAMES = 6000
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local stamp = os.date("%Y%m%d-%H%M%S")
-- Output goes to $AXELAY_CAPTURE_DIR when set (e.g. the repo's git-ignored captures/ folder), else to the
-- script data folder. The save state is always read from Mesen's own folder.
local out = os.getenv("AXELAY_CAPTURE_DIR")
if out == nil or out == "" then out = folder end
local file = assert(io.open(out .. "/ship-" .. stamp .. ".csv", "w"))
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

-- Scripted input by frames since the load (t). Phases:
--   0-399 nothing (fly-in and entry); 400-879 each direction set for 40 frames; 880-999 nothing;
--   1000-1299 B held (auto-fire) while drifting; 1300-1499 B tapped 4 on / 4 off; 1500-1699 A held, then tapped;
--   1700-2299 weapon changes: R pressed at 1700, 1900, 2100 (4 frames) and L at 2200, B held between;
--   2400 Start (pause) for 4 frames, Start again at 2520; 2600-5399 play: weave with B held, R every 400 frames;
--   5400-5999 (M3 step 5a): R at 5400 (to slot 2, weapon 7), A held 5420-5699 (second fire, type $0C), A and B tapped
--   5700-5799, then nothing.
local DIRS = { "right", "left", "up", "down", "up right", "up left", "down right", "down left",
               "left right", "up down", "", "" }
local function inputFor(t)
  local i = { a = false, b = false, x = false, y = false, l = false, r = false, up = false, down = false,
              left = false, right = false, select = false, start = false }
  local function press(names) for n in names:gmatch("%a+") do i[n] = true end end
  if t >= 400 and t < 880 then
    press(DIRS[(t - 400) // 40 + 1])
  elseif t >= 1000 and t < 1300 then
    i.b = true; press(((t // 60) % 2 == 0) and "left" or "right")
  elseif t >= 1300 and t < 1500 then
    i.b = (t // 4) % 2 == 0
  elseif t >= 1500 and t < 1700 then
    i.a = t < 1600 or (t // 4) % 2 == 0
  elseif t >= 1700 and t < 2300 then
    local p = t - 1700
    if p % 200 < 4 and t < 2200 then i.r = true elseif t >= 2200 and t < 2204 then i.l = true end
    i.b = p % 200 >= 20
  elseif (t >= 2400 and t < 2404) or (t >= 2520 and t < 2524) then
    i.start = true
  elseif t >= 5400 then
    i.r = t < 5404
    i.a = (t >= 5420 and t < 5700) or (t >= 5700 and t < 5800 and (t // 4) % 2 == 0)
    i.b = t >= 5700 and t < 5800 and (t // 4) % 2 == 1
  elseif t >= 2600 then
    i.b = true
    local p = t % 480
    if p < 120 then press("left") elseif p < 240 then press("up right") elseif p < 360 then press("right")
    else press("down left") end
    if t % 400 < 4 then i.r = true end
  end
  return i
end
local sent = ""
emu.addEventCallback(function()
  if start == nil then return end
  local i = inputFor(frame - start)
  emu.setInput(i, 0)
  local s = ""
  for _, k in ipairs({ "up", "down", "left", "right", "b", "a", "y", "x", "l", "r", "start" }) do
    if i[k] then s = s .. k:sub(1, 2) .. " " end
  end
  sent = s
end, emu.eventType.inputPolled)

local function b(a) return emu.read(a, WRAM) end
local function w(a) return emu.read(a, WRAM) | (emu.read(a + 1, WRAM) << 8) end
local function hex(from, to)
  local parts = {}
  for a = from, to do parts[#parts + 1] = string.format("%02X", emu.read(a, WRAM)) end
  return table.concat(parts)
end
local function t() return start and (frame - start) or -1 end

-- One row per completed logic step: the game logic entry marks the step, the NMI's tail writes it.
local stepRan, header = false, false
emu.addMemoryCallback(function() if start then stepRan = true end end, CB.exec, 0x009E06, 0x009E06)
emu.addMemoryCallback(function()
  if not stepRan then return end
  stepRan = false
  local tt = t()
  if not header then
    header = true
    file:write(string.format("h,%d,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X\n", tt, w(0x5C), w(0x1E62), w(0x1E38),
      w(0x1E3A), w(0x1E5E), w(0x0E74), w(0x0E76), w(0x0E78), w(0x0E7A)))
  end
  file:write(string.format(
    "l,%d,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%s,%s,%s,%s,%s,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X\n",
    tt, w(0x32), w(0x34), w(0x36), w(0x38), w(0xD6), w(0xF0), w(0xF4), w(0x0E70), w(0x0E72), w(0x0E7C), w(0x4E), w(0x5E),
    w(0x60), w(0xD2), w(0x081E), w(0x1014), w(0x0358), w(0x0376), w(0x1E20), w(0x1E24), w(0x0602),
    hex(0x1000, 0x1017), hex(0x0322, 0x032B), hex(0x0330, 0x0339), hex(0x0362, 0x0369), hex(0x58, 0x5B), w(0x56),
    w(0x0600), w(0x84), w(0x86), w(0x74), w(0x76), w(0x7A), w(0x7C), w(0x80), w(0xB8), w(0x1E22), w(0x0370)))
  local objs = {}
  for n = 1, 88 do
    local a = 0x1000 + n * 24
    if w(a) ~= 0 then objs[#objs + 1] = string.format("%d:%s", n, hex(a, a + 23)) end
  end
  file:write(string.format("o,%d,%s\n", tt, table.concat(objs, " ")))
  file:write(string.format("b,%d,%s,%s\n", tt, hex(0x1A00, 0x1BFF), hex(0x1D80, 0x1D9F)))
end, CB.exec, 0x008E16, 0x008E16)

-- w rows: writes to watched work-RAM words (CPU address in banks $00, $01 and $7E; the game writes through data bank $01): frame, address, value, pc24
-- (Mesen reports the PC one byte past the next instruction; rom-notes "Mesen2 scripting facts")
local WATCH = { 0x100E, 0x00D2 }
for _, a in ipairs(WATCH) do
  for _, bank in ipairs({ 0x000000, 0x010000, 0x7E0000 }) do
    emu.addMemoryCallback(function(address, value)
      if start == nil then return end
      local st = emu.getState()
      file:write(string.format("w,%d,%04X,%02X,%02X%04X\n", t(), address & 0xFFFF, value, st["cpu.k"] or 0, st["cpu.pc"] or 0))
    end, CB.write, bank + a, bank + a)
  end
end


-- k rows (M3 step 5b, stand-ins for the enemies' effects): one per step, written when the player-object loop starts
-- ($02:98E9): frame, random state $0056 when the ship's code started ($00:BB1A, after the enemy loop), $0056 now,
-- and the hit bytes (+05) of the 28 player-pool records as the loop sees them (hex);
-- then, at $00:BB1A, the enemy allocator pointer $72 and a mask of the free enemy records (bit n = record $12B8 + 24n)
local rngAtShip, ptr72, enemyFree = 0, 0, 0
emu.addMemoryCallback(function()
  if start == nil then return end
  rngAtShip = w(0x56)
  ptr72 = w(0x72)                         -- the enemy allocator ($02:AE71) searches from here
  enemyFree = 0
  for n = 0, 31 do if w(0x12B8 + n * 24) == 0 then enemyFree = enemyFree | (1 << n) end end
end, CB.exec, 0x00BB1A, 0x00BB1A)
emu.addMemoryCallback(function()
  if start == nil then return end
  local hits = {}
  for n = 1, 28 do hits[#hits + 1] = string.format("%02X", b(0x1000 + n * 24 + 5)) end
  file:write(string.format("k,%d,%04X,%04X,%s,%04X,%08X\n", t(), rngAtShip, w(0x56), table.concat(hits), ptr72, enemyFree))
end, CB.exec, 0x0298E9, 0x0298E9)

-- d rows: dumps ground-<stamp>-<frame>.bin ($7E:FC00-$FFFF) and bg1buf-<stamp>-<frame>.bin ($7E:4000-$4FFF)
local function dumpBinary(name, from, to)
  local parts = {}
  for a = from, to do parts[#parts + 1] = string.char(emu.read(a, WRAM) & 0xFF) end
  local o = assert(io.open(out .. "/" .. name, "wb"))
  o:write(table.concat(parts)); o:close()
end
local DUMPS = { [120] = true, [3000] = true }

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, CB.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local tt = t()
  emu.write(0x5E, 3, WRAM)               -- lives held at 3 (capture aid, as in log-map-position.lua)
  local st = emu.getState()
  file:write(string.format("f,%d,%04X,%d,%d,%d,%s\n", tt, w(0x36), st["ppu.layers[0].hscroll"] or 0,
    st["ppu.layers[1].hscroll"] or 0, st["ppu.layers[2].hscroll"] or 0, sent))
  if DUMPS[tt] then
    dumpBinary(string.format("ground-%s-%d.bin", stamp, tt), 0xFC00, 0xFFFF)
    dumpBinary(string.format("bg1buf-%s-%d.bin", stamp, tt), 0x4000, 0x4FFF)
    file:write(string.format("d,%d\n", tt))
  end
  if tt % 150 == 0 then
    -- sprite tiles 0-31 (VRAM $C000-$C3FF): the ship's streamed frame (M3 step 6)
    local parts = {}
    for a = 0xC000, 0xC3FF do parts[#parts + 1] = string.char(emu.read(a, emu.memType.snesVideoRam) & 0xFF) end
    local o = assert(io.open(string.format("%s/shipvram-%s-%d.bin", out, stamp, tt), "wb"))
    o:write(table.concat(parts)); o:close()
  end
  if tt % 300 == 0 then
    local png = emu.takeScreenshot()
    local o = assert(io.open(string.format("%s/shot-%s-%d.png", out, stamp, tt), "wb")); o:write(png); o:close()
    file:write(string.format("p,%d\n", tt))
  end
  if tt % 60 == 0 then file:flush() end
  if tt >= RUN_FRAMES then
    file:close()
    emu.stop(0)
  end
end, emu.eventType.endFrame)

emu.log("log-ship: loading slot 1 and playing " .. RUN_FRAMES .. " frames")
