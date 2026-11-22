-- log-flow.lua (M6 step 1): the game flow from power-on. Logs the mode word $32 and sub-state $34 per frame, the
-- decompressor calls (which graphics each screen loads), and screenshots at every mode/sub-state change.
-- No save state: starts at reset. Input from AXELAY_INPUT, a comma-separated list of "frame:buttons:length"
-- (buttons joined with +, e.g. "start", "right+a"; frames count from power-on), held for length frames (default 2).
-- AXELAY_FRAMES = frames to run (default 6000). AXELAY_SAVE_AT = frames (comma-separated) at which to write
-- flow-state-<frame>.mss save states. Output in AXELAY_CAPTURE_DIR (else the script data folder): flow.csv, shots.
-- Rows:
--   m,frame,mode,sub,$36           whenever $32 or $34 changes (hex words)
--   z,frame,source,dest,return     each call of the decompressor (24-bit source and destination; return = after the JSL)
--   i,frame,buttons                each frame input changes
--   p,frame                        screenshot shot-<frame>.png (8 frames after each m row, and every 240 frames)
--   w,frame,hex $0000-$003F,$0290-$02AF   every 60 frames: direct page and the option/menu area (research)
--   d,frame                        AXELAY_DUMP_AT: video memory, palette, sprites, work RAM and PPU state dumped (see dump())
--   s,frame,$36,$32,$34,$D6,$56,$F0,$F4,$1E60,$1E62,$0E00,$0E02,$0E10,$0326,$0E04
--                                  (M6 step 3) at each entry of the logic step $00:9E06, before it runs: the state the
--                                  previous step left ($36 not yet counted), the pad $F0 and its new presses $F4 (hex words)
--                                  (M6 step 5) then $0E06,$0E08,$1E00,$1E20,$1E22,$1E24,$1E26,$0E60,$0E62,$0E64,$0E66,$0E68,$0E6A,$1E36,$1E34,$1E64,
--                                  $1E50-$1E5E (8 words), $1006,$1008 (ship X/Y), $5E (lives), hex $0420-$042F (scores)
--   x,c,t,b,o (M6 step 7) with AXELAY_INTRO_ROWS=1: per step $0E0A,$0E0C,$0E0E,$6A,$1E04,$0E12; when changed the shown palette (c),
--                                  the target (t), the sprite buffer (b) and the intro's object slots (o): see the s-row callback
local folder = emu.getScriptDataFolder()
local out = os.getenv("AXELAY_CAPTURE_DIR")
if out == nil or out == "" then out = folder end
local frames = tonumber(os.getenv("AXELAY_FRAMES") or "6000") or 6000
-- (M7 step 3) AXELAY_LIGHT=1: no w rows and no screenshots (long runs end early in Mesen less often with less logging)
local light = os.getenv("AXELAY_LIGHT") == "1"
local WRAM = emu.memType.snesWorkRam
local file = assert(io.open(out .. "/flow.csv", "w"))
file:write("kind,frame,data\n")
local function w(a) return emu.read(a, WRAM) | (emu.read(a + 1, WRAM) << 8) end
introRows = os.getenv("AXELAY_INTRO_ROWS") == "1" or os.getenv("AXELAY_ENDING_ROWS") == "1"
endingRows = os.getenv("AXELAY_ENDING_ROWS") == "1"
endingLevel = tonumber(os.getenv("AXELAY_ENDING_LEVEL") or "")
endingPoked = false
-- (M6 step 9) AXELAY_LEVEL_SET=n: while the weapon select runs (mode 3 or 4) the level $1E3A is written as n, the way the
-- ending's hand-over ($04:9A4A) leaves it for the next loop (3 = beyond hard: only a hard clear reaches it; $00:DC1C then
-- makes the script's skip word $0378 from it at the stage start). AXELAY_SAVE_ON_MODE=m: a save state flow-state-<frame>.mss
-- at the first frame whose mode word is m (e.g. 5: the stage start).
levelSet = tonumber(os.getenv("AXELAY_LEVEL_SET") or "")
saveOnMode = tonumber(os.getenv("AXELAY_SAVE_ON_MODE") or "")
introLast = {}
local function hex(from, to)
  local p = {}
  for a = from, to do p[#p + 1] = string.format("%02X", emu.read(a, WRAM)) end
  return table.concat(p)
end

local presses = {}
for item in string.gmatch(os.getenv("AXELAY_INPUT") or "", "[^,]+") do
  local f, btn, len = string.match(item, "^(%d+):([%a%+]+):?(%d*)$")
  if f then presses[#presses + 1] = { from = tonumber(f), to = tonumber(f) + (tonumber(len) or 2) - 1, btn = btn } end
end
-- AXELAY_REPLAY = log-stage CSV files (separated by ;) whose f rows give the buttons sent per frame (the bot's input):
-- replayed from a save state of the same capture, so the run follows the capture past what the bot did.
local replay = {}
local short = { up = "up", ["do"] = "down", le = "left", ri = "right", b = "b", a = "a", y = "y", x = "x", l = "l", r = "r", st = "start" }
for path in string.gmatch(os.getenv("AXELAY_REPLAY") or "", "[^;]+") do
  for line in io.lines(path) do
    local tt, rest = string.match(line, "^f,(%d+),[^,]*,[^,]*,[^,]*,[^,]*,(.*)$")
    if tt then
      local set = {}
      for k in string.gmatch(rest, "%S+") do if short[k] then set[short[k]] = true end end
      replay[tonumber(tt)] = set
    end
  end
end
local saveAt = {}
for s in string.gmatch(os.getenv("AXELAY_SAVE_AT") or "", "%d+") do saveAt[tonumber(s)] = true end

-- AXELAY_LOAD = a flow-state-<n>.mss written by an earlier run: continue from it (frames then count on from n).
local frame = 0
local loadRef = nil
local loadPath = os.getenv("AXELAY_LOAD")
if loadPath and loadPath ~= "" then
  local fh = assert(io.open(loadPath, "rb")); local state = fh:read("a"); fh:close()
  local loaded = false
  loadRef = emu.addMemoryCallback(function()
    if loaded then return end
    loaded = true
    emu.loadSavestate(state)
    frame = tonumber(string.match(loadPath, "flow%-state%-(%d+)%.mss$") or "0")
  end, emu.callbackType.exec, 0x008000, 0x00FFFF)
end
local lastInput = ""
emu.addEventCallback(function()
  local i, names = {}, {}
  for k in pairs(replay[frame + 1] or {}) do i[k] = true end
  for _, p in ipairs(presses) do
    if frame >= p.from and frame <= p.to then
      for k in string.gmatch(p.btn, "%a+") do i[k] = true end
    end
  end
  for _, k in ipairs({ "up", "down", "left", "right", "b", "a", "y", "x", "l", "r", "select", "start" }) do
    if i[k] then names[#names + 1] = k end
  end
  emu.setInput(i, 0)
  local s = table.concat(names, "+")
  if s ~= lastInput then file:write(string.format("i,%d,%s\n", frame, s)); lastInput = s end
end, emu.eventType.inputPolled)

-- Hooked at $00:892B, past the register entry $00:8922 (which stores A/X/Y into $E0-$E5): callers that set $E0-$E5
-- themselves and JSL $00:892B (the continue screen, the demo inputs) are logged too.
emu.addMemoryCallback(function()
  local st = emu.getState()
  local sp = st["cpu.sp"] or 0
  -- return address of the JSL (3 bytes above the stack pointer)
  local r = emu.read(sp + 1, WRAM) | (emu.read(sp + 2, WRAM) << 8) | (emu.read(sp + 3, WRAM) << 16)
  local src = emu.read(0xE0, WRAM) | (emu.read(0xE1, WRAM) << 8) | (emu.read(0xE2, WRAM) << 16)
  local dst = emu.read(0xE3, WRAM) | (emu.read(0xE4, WRAM) << 8) | (emu.read(0xE5, WRAM) << 16)
  file:write(string.format("z,%d,%06X,%06X,%06X\n", frame, src, dst, r))
end, emu.callbackType.exec, 0x00892B, 0x00892B)

-- s rows: one per logic step, at its entry (the values the step starts from).
emu.addMemoryCallback(function()
  if frame == 0 then return end
  if endingLevel and not endingPoked and w(0x32) == 0x0C then
    -- (M6 step 8) AXELAY_ENDING_LEVEL=n: the level $1E3A and the LEVEL setting $1E5A set to n at the ending's first step (its branches)
    emu.write(0x1E3A, endingLevel, WRAM); emu.write(0x1E3B, 0, WRAM); emu.write(0x1E5A, math.min(endingLevel, 2), WRAM); emu.write(0x1E5B, 0, WRAM)
    endingPoked = true
  end
  file:write(string.format("s,%d,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X", frame,
    w(0x36), w(0x32), w(0x34), w(0xD6), w(0x56), w(0xF0), w(0xF4), w(0x1E60), w(0x1E62), w(0x0E00), w(0x0E02), w(0x0E10),
    w(0x0326), w(0x0E04)))
  file:write(string.format(",%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X",
    w(0x0E06), w(0x0E08), w(0x1E00), w(0x1E20), w(0x1E22), w(0x1E24), w(0x1E26), w(0x0E60), w(0x0E62), w(0x0E64), w(0x0E66),
    w(0x0E68), w(0x0E6A), w(0x1E36), w(0x1E34), w(0x1E64)))
  for a = 0x1E50, 0x1E5E, 2 do file:write(string.format(",%04X", w(a))) end
  file:write(string.format(",%04X,%04X,%04X,%s\n", w(0x1006), w(0x1008), w(0x5E), hex(0x420, 0x42F)))
  if introRows then
    -- (M6 step 7) AXELAY_INTRO_ROWS=1: x rows with the intro's other variables and, when they changed since the last step, the
    -- palette (c: $7E:2200-$23FF, the copy sent to CGRAM; t: $7E:2000-$21FF, the fades' target) and the sprite buffer (b: $1A00-$1BFF,
    -- $1D80-$1D9F) and the intro's object slots (o: $15B8-$1737), all as the previous step left them
    file:write(string.format("x,%d,%04X,%04X,%04X,%04X,%04X,%04X\n", frame, w(0x0E0A), w(0x0E0C), w(0x0E0E), w(0x6A), w(0x1E04), w(0x0E12)))
    for _, r in ipairs({ { "c", 0x7E2200, 0x7E23FF }, { "t", 0x7E2000, 0x7E21FF }, { "b", 0x1A00, 0x1BFF }, { "o", 0x15B8, 0x1737 } }) do
      local v = hex(r[2] & 0x1FFFF, r[3] & 0x1FFFF)
      if r[1] == "b" then v = v .. "," .. hex(0x1D80, 0x1D9F) end
      if introLast[r[1]] ~= v then file:write(string.format("%s,%d,%s\n", r[1], frame, v)); introLast[r[1]] = v end
    end
    if endingRows then
      -- (M6 step 8) AXELAY_ENDING_ROWS=1: e rows $0E12-$0E20 (the matrix scales, angle, A B C D), $1E3A, $1E5A; q: the ending's
      -- object slots $1018-$15E7 (debris, letters, ship) when changed
      local e = {}
      for a = 0x0E12, 0x0E20, 2 do e[#e + 1] = string.format("%04X", w(a)) end
      file:write(string.format("e,%d,%s,%04X,%04X\n", frame, table.concat(e, ","), w(0x1E3A), w(0x1E5A)))
      local q = hex(0x1018, 0x15E7)
      if introLast.q ~= q then file:write(string.format("q,%d,%s\n", frame, q)); introLast.q = q end
    end
  end
end, emu.callbackType.exec, 0x009E06, 0x009E06)

-- Save states can only be made inside an exec callback (empty file from an end-of-frame callback): the state is written
-- at the next pass through the NMI tail $00:8E16 after the frame asked for (the same point log-stage.lua uses).
pendingSave = nil
emu.addMemoryCallback(function()
  if pendingSave == nil then return end
  local o = assert(io.open(string.format("%s/flow-state-%d.mss", out, pendingSave), "wb")); o:write(emu.createSavestate()); o:close()
  pendingSave = nil
end, emu.callbackType.exec, 0x008E16, 0x008E16)

-- AXELAY_DUMP_AT = frames (comma-separated) at whose end video memory, palette, sprite memory, work RAM and the emulator
-- state (PPU registers, as text) are written: dump-<frame>-vram.bin (64 KB), -cgram.bin (512), -oam.bin (544),
-- -wram.bin (128 KB), -state.txt, -shot.png (M6 step 2: placing the menu screens' blocks).
local dumpAt = {}
for s in string.gmatch(os.getenv("AXELAY_DUMP_AT") or "", "%d+") do dumpAt[tonumber(s)] = true end
function dump(f)
  local function bin(suffix, memType, size)
    local p = {}
    for i = 0, size - 1 do p[#p + 1] = string.char(emu.read(i, memType) & 0xFF) end
    local o = assert(io.open(string.format("%s/dump-%d-%s", out, f, suffix), "wb")); o:write(table.concat(p)); o:close()
  end
  bin("vram.bin", emu.memType.snesVideoRam, 65536)
  bin("cgram.bin", emu.memType.snesCgRam, 512)
  bin("oam.bin", emu.memType.snesSpriteRam, 544)
  bin("wram.bin", WRAM, 131072)
  local st, keys, lines = emu.getState(), {}, {}
  for k in pairs(st) do if string.find(tostring(k), "^ppu") then keys[#keys + 1] = k end end
  table.sort(keys, function(a, b) return tostring(a) < tostring(b) end)
  for _, k in ipairs(keys) do lines[#lines + 1] = tostring(k) .. " = " .. tostring(st[k]) end
  local o = assert(io.open(string.format("%s/dump-%d-state.txt", out, f), "w")); o:write(table.concat(lines, "\n") .. "\n"); o:close()
  local png = emu.takeScreenshot()
  o = assert(io.open(string.format("%s/dump-%d-shot.png", out, f), "wb")); o:write(png); o:close()
  file:write(string.format("d,%d\n", f))
end

local lastMode, lastSub, shotAt = -1, -1, {}
emu.addEventCallback(function()
  if loadRef then emu.removeMemoryCallback(loadRef, emu.callbackType.exec, 0x008000, 0x00FFFF); loadRef = nil end
  frame = frame + 1
  local mode, sub = w(0x32), w(0x34)
  if mode ~= lastMode or sub ~= lastSub then
    file:write(string.format("m,%d,%04X,%04X,%04X\n", frame, mode, sub, w(0x36)))
    lastMode, lastSub = mode, sub
    shotAt[frame + 8] = true
  end
  if not light and frame % 60 == 0 then file:write(string.format("w,%d,%s,%s\n", frame, hex(0, 0x3F), hex(0x290, 0x2AF))) end
  if not light and (shotAt[frame] or frame % 240 == 0) then
    local png = emu.takeScreenshot()
    local o = assert(io.open(string.format("%s/shot-%d.png", out, frame), "wb")); o:write(png); o:close()
    file:write(string.format("p,%d\n", frame))
  end
  if saveAt[frame] then pendingSave = frame end
  if levelSet and (mode == 3 or mode == 4) then emu.write(0x1E3A, levelSet, WRAM); emu.write(0x1E3B, 0, WRAM) end
  -- (M9 step 2) AXELAY_NOCONT=1: in the continue screen's sub-states 0-1 the continues $1E60 is set to 1, so 7/2's decrement leaves none (game over without continues)
  if os.getenv("AXELAY_NOCONT") == "1" and mode == 7 and sub <= 1 then emu.write(0x1E60, 1, WRAM); emu.write(0x1E61, 0, WRAM) end
  if saveOnMode and mode == saveOnMode then
    pendingSave = frame; saveOnMode = nil
    file:write(string.format("S,%d,%04X,%04X,%04X\n", frame, w(0x1E3A), w(0x1E5A), w(0x0378)))
  end
  if dumpAt[frame] then dump(frame) end
  if frame % 120 == 0 then file:flush() end
  if frame >= frames then file:close(); emu.stop(0) end
end, emu.eventType.endFrame)

-- (M7 step 3) snd rows, what the game asks of the sound side, in the order it happens (sound-findings.md sections 2-3);
-- a row belongs to the logic step of the s row before it (rows before the first s row: before any step):
--   snd,frame,push,<A>,<caller>      each call of the queue push $00:9C0E with A (before its same-frame repeat check)
--   snd,frame,reset,,<caller>        the queue reset $00:9BD2 (the ring then holds $78 alone)
--   snd,frame,load,<list>,<caller>   a set load at once ($00:809A, X = list in bank $01)
--   snd,frame,defer,<list>,<caller>  a set load for the idle loop ($00:8115: stores X in $02AC)
--   snd,frame,upload,<list>,         the receiver $00:80A8 starts (both kinds of load; the idle loop's at $00:812C)
-- <caller> = the JSL's return address (24-bit), read from the stack at the routine's entry.
local function sndCaller()
  local sp = emu.getState()["cpu.sp"] or 0
  local r = emu.read(sp + 1, WRAM) | (emu.read(sp + 2, WRAM) << 8) | (emu.read(sp + 3, WRAM) << 16)
  return string.format("%06X", r + 1)
end
local function sndRow(kind, value, caller)
  if frame == 0 then return end
  file:write(string.format("snd,%d,%s,%s,%s\n", frame, kind, value, caller))
end
for _, bank in ipairs({ 0x000000, 0x800000 }) do
  local CBx = emu.callbackType.exec
  emu.addMemoryCallback(function() sndRow("push", string.format("%02X", (emu.getState()["cpu.a"] or 0) & 0xFF), sndCaller()) end, CBx, bank + 0x9C0E, bank + 0x9C0E)
  emu.addMemoryCallback(function() sndRow("reset", "", sndCaller()) end, CBx, bank + 0x9BD2, bank + 0x9BD2)
  emu.addMemoryCallback(function() sndRow("load", string.format("%04X", emu.getState()["cpu.x"] or 0), sndCaller()) end, CBx, bank + 0x809A, bank + 0x809A)
  emu.addMemoryCallback(function() sndRow("defer", string.format("%04X", emu.getState()["cpu.x"] or 0), sndCaller()) end, CBx, bank + 0x8115, bank + 0x8115)
  emu.addMemoryCallback(function() sndRow("upload", string.format("%04X", emu.getState()["cpu.x"] or 0), "") end, CBx, bank + 0x80A8, bank + 0x80A8)
end
emu.log("log-flow: " .. #presses .. " presses, " .. frames .. " frames")
