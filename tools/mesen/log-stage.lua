-- log-stage.lua
-- M4 research (docs/enemy-findings.md): the whole of stage 1 with enemies, bullets, collisions, score, rank, bosses.
-- Based on log-ship.lua (same l, o, b, f, k, w rows, so the M3 replay readers work on it), plus the rows below.
-- Runs by itself in segments: each run loads a state, plays SEGMENT_FRAMES frames, saves a state and stops, so a run
-- that Mesen ends early (exit 127, see run-headless.sh) only costs one segment.
--   AXELAY_SEGMENT = n (default 0). Segment 0 loads save-state slot 1 (stage 1); segment n loads stage-state-<n>.mss
--   from the output folder (written by segment n - 1) and writes its rows to stage-<n>.csv.
-- Input: the ship steers sideways toward the nearest shootable enemy (pool $15B8, hitbox byte +02 non-zero) above it,
-- keeps low on the screen, holds B (auto-fire), taps A every 256 frames, changes weapon (R) every 1,200 frames.
-- On side-view stages ($5C = 0, M5) it steers up/down toward the nearest shootable enemy ahead and keeps near the left.
-- Lives are held at 3 (written each frame), so the run never ends in game over. With AXELAY_LIVES=free they are not held
-- (M4 step 11: deaths, game over, continue): outside play the script then presses Start for 2 frames every 64 on the
-- continue screen (mode 7, once its last sub-state 8 runs) and the weapon select (modes 3 and 4), and nothing else.
-- Extra rows:
--   e  per step, after l/o/b: score $0300-$0307, hi score $1E4C-$1E4F, words $0374 $0376 $0378 (rank), $62 (enemy
--      stream cycle), $70 $72 (allocator pointers), $6C (script pointer), $0326 $0328 $5E $D2 $0600 $1E22 $1E26 $080C,
--      then hex $0D00-$0DFF (effect list)
--   a  per step (M6 step 9): $BA (bit 3 flips each play step: the phase of the every-other-step checks; it runs on from before a stage)
--   c  per step, palette buffer $7E:2200-$23FF entries that changed since the previous step: index:value (BGR555 hex)
--   v  every 600 frames (and at each segment's start): file vram-<frame>.bin, all of VRAM (64 KB), plus the BG3 map base
--   p  every 300 frames (and at the AXELAY_SHOTS frames): screenshot shot-<frame>.png
--   x  at each segment's start: words $5C, $1E62 (stage index), $32 (mode)
--   Y, y, z, s  (optional) the picture setup per frame, the HDMA tables in work RAM, the vertical scroll of BG1-BG3 per
--      frame: AXELAY_PPU_FROM, AXELAY_PPU_TO
--   m  (optional) work RAM $7E:<from>-<to> at the given frames: AXELAY_DUMP=from-to (hex, e.g. 6F00-70FF),
--      AXELAY_DUMP_AT=frames (comma-separated); row: frame, from, hex
-- Headless: tools/mesen/run-headless.sh tools/mesen/log-stage.lua <folder>  (with AXELAY_SEGMENT set per run)
-- AXELAY_WATCH = extra w-row addresses (hex, comma-separated), e.g. "009A,009B", logged only from frame AXELAY_WATCH_FROM on
-- AXELAY_VRAM_FROM, AXELAY_VRAM_TO = frames for the optional d rows (VRAM and palette-memory write bursts)
-- AXELAY_REGS_FROM, AXELAY_REGS_TO = frames for the optional r rows (writes to the layer and colour-maths registers $212C-$2133)

local ramDumpAt = tonumber(os.getenv("AXELAY_DUMP_FRAME") or "")   -- optional: work RAM $4000-$5FFF (BG1 tilemap), $6000-$7FFF (BG2 tilemap, stage 6) and $FC00-$FFFF (ground table) at this frame
local SEGMENT_FRAMES = tonumber(os.getenv("AXELAY_SEGMENT_FRAMES") or "2500") or 2500
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local out = os.getenv("AXELAY_CAPTURE_DIR")
if out == nil or out == "" then out = folder end
local segment = tonumber(os.getenv("AXELAY_SEGMENT") or "0") or 0
local livesFree = os.getenv("AXELAY_LIVES") == "free"
-- (M7 step 3) AXELAY_SOUND_ONLY=1: only the h, l, f, x rows and the sound rows (snd, below), no dumps or pictures, no next state;
-- AXELAY_STATE_DIR = the folder whose stage-state-<n>.mss/.txt the segment starts from (default: the output folder);
-- AXELAY_REPLAY = log-stage CSV files (separated by ;) whose f rows give the buttons per frame instead of the bot (as log-flow.lua)
local soundOnly = os.getenv("AXELAY_SOUND_ONLY") == "1"
local stateDir = os.getenv("AXELAY_STATE_DIR") or ""
if stateDir == "" then stateDir = out end
local bossY = tonumber(os.getenv("AXELAY_BOSS_Y") or "", 16)
local file = assert(io.open(string.format("%s/stage-%d.csv", out, segment), "w"))
if segment == 0 then file:write("kind,frame,data\n") end

local stateFile, firstFrame = nil, 0
if segment == 0 then
  -- AXELAY_START_STATE (M6 step 9) = a save state to start segment 0 from instead of slot 1 (e.g. a level capture's stage 1 start)
  stateFile = os.getenv("AXELAY_START_STATE") or (folder .. "/../../SaveStates/Axelay (USA)_1.mss")
  if stateFile == "" then stateFile = folder .. "/../../SaveStates/Axelay (USA)_1.mss" end
else
  stateFile = string.format("%s/stage-state-%d.mss", stateDir, segment)
  local m = assert(io.open(string.format("%s/stage-state-%d.txt", stateDir, segment), "r"))
  firstFrame = tonumber(m:read("l")); m:close()
end
local f = assert(io.open(stateFile, "rb"))
local state = f:read("a"); f:close()

local WRAM = emu.memType.snesWorkRam
local CB = emu.callbackType
local frame, start = 0, nil
local function b(a) return emu.read(a, WRAM) end
local function w(a) return emu.read(a, WRAM) | (emu.read(a + 1, WRAM) << 8) end
local function hex(from, to)
  local parts = {}
  for a = from, to do parts[#parts + 1] = string.format("%02X", emu.read(a, WRAM)) end
  return table.concat(parts)
end
local function t() return start and (frame - start + firstFrame) or -1 end

local loadRef
loadRef = emu.addMemoryCallback(function()
  if start then return end
  emu.loadSavestate(state)
  start = frame
end, CB.exec, 0x008000, 0x00FFFF)

-- AXELAY_LOADOUT (M6 step 6) = three weapon ids, e.g. "5,10,9": written into the slots $0330-$0334 each time the stage start
-- loads the weapons' graphics ($00:DCB1), with each weapon's tile offset $033A + 2 x (id - 1) = 32 x (slot + 1) as the
-- weapon screen ($05:9AB9) leaves it, so the stage starts with that loadout as if it had been chosen (a W row notes each time).
-- AXELAY_WEAPON_TEST=1: the weapon-test input (see inputFor); AXELAY_NO_SWITCH=1 with it: no weapon changes (slot 0 throughout).
local loadout = {}
for n in string.gmatch(os.getenv("AXELAY_LOADOUT") or "", "%d+") do loadout[#loadout + 1] = tonumber(n) end
local weaponTest = os.getenv("AXELAY_WEAPON_TEST") == "1"
if #loadout > 0 then
  emu.addMemoryCallback(function()
    if start == nil then return end
    for slot, id in ipairs(loadout) do
      emu.write(0x0330 + 2 * (slot - 1), id, WRAM); emu.write(0x0331 + 2 * (slot - 1), 0, WRAM)
      emu.write(0x033A + 2 * (id - 1), 32 * slot, WRAM); emu.write(0x033B + 2 * (id - 1), 0, WRAM)
    end
    file:write(string.format("W,%d,%s\n", t(), hex(0x0330, 0x0351)))
  end, CB.exec, 0x00DCB1, 0x00DCB1)
end

-- Side-view stage: $5C = 0 (the script reader negates the position when $5C is set, i.e. on the vertical stages;
-- stage-data-findings section 7). Which stages are side view is logged in the x rows.
local function sideView() return b(0x5C) == 0 end

-- Input from the game state (deterministic: the same state gives the same buttons).
local function inputFor(tt)
  local i = { a = false, b = true, x = false, y = false, l = false, r = false, up = false, down = false,
              left = false, right = false, select = false, start = false }
  local sx, sy = b(0x1007), b(0x1009)
  local best, bestD = nil, 999
  if sideView() then
    -- side-view stages (M5): steer up/down toward the nearest shootable enemy ahead (to the right), keep near the left
    for n = 0, 27 do
      local a = 0x15B8 + n * 24
      if w(a) ~= 0 and b(a + 2) ~= 0 then
        local ex, ey = b(a + 7), b(a + 9)
        if ex > sx + 4 and ex < 0x7C and ey >= 0x18 and ey < 0xD8 then
          local d = math.abs(ey - sy)
          if d < bestD then best, bestD = ey, d end
        end
      end
    end
    best = best or 0x70
    -- AXELAY_BOSS_Y (hex, M5 step 10): while stage 2's boss ($71) is in pool B, keep at that height instead (above the boss,
    -- so it walks and attacks rather than chasing the ship)
    if bossY then
      for n = 0, 27 do if w(0x15B8 + n * 24) == 0x71 then best = bossY end end
    end
    -- M5 step 12af: the stage 6 boss ($BA) has hittable parts $BF at the screen's right whose X is outside the filter above;
    -- while it is in pool B, aim at the nearest $BF's height (the $BE rocks otherwise draw the bot's shots)
    local hasBA, bfY, bfD = false, nil, 999
    for n = 0, 27 do
      local a = 0x15B8 + n * 24
      if w(a) == 0xBA then hasBA = true end
      if w(a) == 0xBF and b(a + 2) ~= 0 then
        local d = math.abs(b(a + 9) - sy)
        if d < bfD then bfY, bfD = b(a + 9), d end
      end
    end
    if hasBA and bfY then best = bfY end
    if best < sy - 1 then i.up = true elseif best > sy + 1 then i.down = true end
    if sx < 0x18 then i.right = true elseif sx > 0x20 then i.left = true end
  else
  for n = 0, 27 do
    local a = 0x15B8 + n * 24
    if w(a) ~= 0 and b(a + 2) ~= 0 then
      local ex, ey = b(a + 7), b(a + 9)
      if ey < sy and ex >= 0x08 and ex < 0x78 then
        local d = math.abs(ex - sx)
        if d < bestD then best, bestD = ex, d end
      end
    end
  end
  if best then
    if best < sx - 1 then i.left = true elseif best > sx + 1 then i.right = true end
  end
  if sy < 0xB0 then i.down = true elseif sy > 0xB8 then i.up = true end
  end
  if weaponTest and w(0x32) == 6 then
    -- M6 step 6: fire held in pulses (48 frames on, 16 off: weapon $0A's orbs fly off when it is let go), the second fire
    -- tapped every 40 frames, the next weapon every 800 frames
    i.b = tt % 64 < 48
    if tt % 40 < 3 then i.a = true end
    if tt % 800 < 4 and os.getenv("AXELAY_NO_SWITCH") ~= "1" then i.r = true end
  else
  if tt % 256 < 6 then i.a = true; i.b = false end
  if tt % 1200 < 4 then i.r = true end
  end
  local mode = w(0x32)
  if livesFree and mode ~= 5 and mode ~= 6 then
    i = { a = false, b = false, x = false, y = false, l = false, r = false, up = false, down = false,
          left = false, right = false, select = false, start = false }
    if (mode == 3 or mode == 4 or (mode == 7 and w(0x34) == 8)) and tt % 64 < 2 then i.start = true end
  end
  return i
end
local sent = ""
-- (M7 step 3) AXELAY_REPLAY: the buttons of the f rows (an f row at frame F holds what was polled during frame F, while t() = F - 1)
local replay = nil
for path in string.gmatch(os.getenv("AXELAY_REPLAY") or "", "[^;]+") do
  replay = replay or {}
  local names = { up = "up", ["do"] = "down", le = "left", ri = "right", b = "b", a = "a", y = "y", x = "x", l = "l", r = "r", st = "start" }
  for line in io.lines(path) do
    local tt, rest = string.match(line, "^f,(%d+),[^,]*,[^,]*,[^,]*,[^,]*,(.*)$")
    if tt then
      local set = { a = false, b = false, x = false, y = false, l = false, r = false, up = false, down = false, left = false,
                    right = false, select = false, start = false }
      for k in string.gmatch(rest, "%S+") do if names[k] then set[names[k]] = true end end
      replay[tonumber(tt)] = set
    end
  end
end
emu.addEventCallback(function()
  if start == nil then return end
  local i = replay and (replay[t() + 1] or {}) or inputFor(t())
  emu.setInput(i, 0)
  local s = ""
  for _, k in ipairs({ "up", "down", "left", "right", "b", "a", "y", "x", "l", "r", "start" }) do
    if i[k] then s = s .. k:sub(1, 2) .. " " end
  end
  sent = s
end, emu.eventType.inputPolled)

-- One row set per completed logic step: the game logic entry marks the step, the NMI's tail writes it.
local stepRan, header = false, (segment ~= 0)
local palette = {}
local stopAfter = nil
if soundOnly then   -- (M7 step 3) end where the original segment ended (its next state)
  local m = io.open(string.format("%s/stage-state-%d.txt", stateDir, segment + 1), "r")
  if m then stopAfter = tonumber(m:read("l")); m:close() end
end
local dumpFrom, dumpTo = string.match(os.getenv("AXELAY_DUMP") or "", "(%x+)-(%x+)")
dumpFrom, dumpTo = tonumber(dumpFrom or "0", 16), tonumber(dumpTo or "-1", 16)
local dumpAt = {}
for n in string.gmatch(os.getenv("AXELAY_DUMP_AT") or "", "%d+") do dumpAt[tonumber(n)] = true end
-- AXELAY_SHOTS = extra screenshot frames (comma-separated), besides every 300th
local shotAt = {}
for n in string.gmatch(os.getenv("AXELAY_SHOTS") or "", "%d+") do shotAt[tonumber(n)] = true end
-- AXELAY_VRAM_AT = extra video-memory dump frames (comma-separated), besides every 600th
local vramAt = {}
for n in string.gmatch(os.getenv("AXELAY_VRAM_AT") or "", "%d+") do vramAt[tonumber(n)] = true end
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
  if not soundOnly then
  local objs = {}
  for n = 1, 88 do
    local a = 0x1000 + n * 24
    if w(a) ~= 0 then objs[#objs + 1] = string.format("%d:%s", n, hex(a, a + 23)) end
  end
  file:write(string.format("o,%d,%s\n", tt, table.concat(objs, " ")))
  file:write(string.format("b,%d,%s,%s\n", tt, hex(0x1A00, 0x1BFF), hex(0x1D80, 0x1D9F)))
  file:write(string.format("e,%d,%s,%s,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%04X,%s\n",
    tt, hex(0x0300, 0x0307), hex(0x1E4C, 0x1E4F), w(0x0374), w(0x0376), w(0x0378), w(0x62), w(0x70), w(0x72), w(0x6C),
    w(0x0326), w(0x0328), w(0x5E), w(0xD2), w(0x0600), w(0x1E22), w(0x1E26), w(0x080C), hex(0x0D00, 0x0DFF)))
  file:write(string.format("a,%d,%04X\n", tt, w(0xBA)))   -- (M6 step 9) $BA: the phase of the every-other-step ground checks, which runs on from before the stage
  local changed = {}
  for n = 0, 255 do
    local v = w(0x2200 + n * 2)
    if palette[n] ~= v then palette[n] = v; changed[#changed + 1] = string.format("%d:%04X", n, v) end
  end
  if #changed > 0 then file:write(string.format("c,%d,%s\n", tt, table.concat(changed, " "))) end
  if dumpAt[tt] then file:write(string.format("m,%d,%04X,%s\n", tt, dumpFrom, hex(dumpFrom, dumpTo))) end
  end
  if stopAfter and tt >= stopAfter then
    -- end of the segment: save the state right here (the next segment resumes after this step's rows)
    if not soundOnly then
    local s = emu.createSavestate()
    local o = assert(io.open(string.format("%s/stage-state-%d.mss", out, segment + 1), "wb")); o:write(s); o:close()
    local m = assert(io.open(string.format("%s/stage-state-%d.txt", out, segment + 1), "w"))
    m:write(tostring(tt) .. "\n"); m:close()
    end
    file:close()
    emu.stop(0)
  end
end, CB.exec, 0x008E16, 0x008E16)

-- w rows: writes to watched work-RAM words (banks $00, $01 and $7E): frame, address, value, pc24
-- AXELAY_WATCH (optional): more addresses, hex, comma-separated (e.g. "009A,009B" for a scratch word's writers)
local WATCH = { 0x100E, 0x00D2, 0x0600, 0x0326, 0x0378 }
local extra, watchFrom = #WATCH, tonumber(os.getenv("AXELAY_WATCH_FROM") or "0") or 0
for a in string.gmatch(os.getenv("AXELAY_WATCH") or "", "%x+") do WATCH[#WATCH + 1] = tonumber(a, 16) end
for i, a in ipairs(WATCH) do
  for _, bank in ipairs({ 0x000000, 0x010000, 0x7E0000 }) do
    emu.addMemoryCallback(function(address, value)
      if start == nil or (i > extra and t() < watchFrom) then return end
      local st = emu.getState()
      file:write(string.format("w,%d,%04X,%02X,%02X%04X\n", t(), address & 0xFFFF, value, st["cpu.k"] or 0, st["cpu.pc"] or 0))
    end, CB.write, bank + a, bank + a)
  end
end

-- k rows (as log-ship.lua): random state at $00:BB1A and at $02:98E9, player-pool hit bytes, $72, free pool-A mask
local rngAtShip, ptr72, enemyFree = 0, 0, 0
emu.addMemoryCallback(function()
  if start == nil then return end
  rngAtShip = w(0x56)
  ptr72 = w(0x72)
  enemyFree = 0
  for n = 0, 31 do if w(0x12B8 + n * 24) == 0 then enemyFree = enemyFree | (1 << n) end end
end, CB.exec, 0x00BB1A, 0x00BB1A)
emu.addMemoryCallback(function()
  if start == nil then return end
  local hits = {}
  for n = 1, 28 do hits[#hits + 1] = string.format("%02X", b(0x1000 + n * 24 + 5)) end
  file:write(string.format("k,%d,%04X,%04X,%s,%04X,%08X\n", t(), rngAtShip, w(0x56), table.concat(hits), ptr72, enemyFree))
end, CB.exec, 0x0298E9, 0x0298E9)


-- r rows (optional, AXELAY_REGS_FROM..AXELAY_REGS_TO frames): writes to $212C-$2133 (main/sub screen layers, windows, colour
-- maths; AXELAY_REGS_RANGE = another range, hex, e.g. 2105-2133): frame, register, value, scan line, pc24
local regsFrom = tonumber(os.getenv("AXELAY_REGS_FROM") or "-1") or -1
local regsTo = tonumber(os.getenv("AXELAY_REGS_TO") or "-1") or -1
local regsLow, regsHigh = string.match(os.getenv("AXELAY_REGS_RANGE") or "", "(%x+)-(%x+)")
regsLow, regsHigh = tonumber(regsLow or "212C", 16), tonumber(regsHigh or "2133", 16)
if regsFrom >= 0 then
  emu.addMemoryCallback(function(a, v)
    if start == nil then return end
    local tt = t()
    if tt < regsFrom or tt > regsTo then return end
    local st = emu.getState()
    file:write(string.format("r,%d,%04X,%02X,%d,%02X%04X\n", tt, a & 0xFFFF, v, st["ppu.scanline"] or -1, st["cpu.k"] or 0, st["cpu.pc"] or 0))
  end, CB.write, regsLow, regsHigh)
end

-- d rows (optional, AXELAY_VRAM_FROM..AXELAY_VRAM_TO frames): bursts of writes to VRAM ($2118/9) and palette memory
-- ($2122): frame, register, start address (VRAM word / CGRAM entry), bytes, DMA source (channel aimed at the register,
-- "cpu" when no channel is), caller pc24. A burst ends at a gap of more than 40 master clocks; palette bursts under 4
-- bytes (the interrupt's per-line colours) are left out.
local vramFrom = tonumber(os.getenv("AXELAY_VRAM_FROM") or "-1") or -1
local vramTo = tonumber(os.getenv("AXELAY_VRAM_TO") or "-1") or -1
if vramFrom >= 0 then
  local vmadd, cgadd, bursts = 0, 0, {}
  emu.addMemoryCallback(function(a, v)
    local reg = a & 0xFFFF
    if reg == 0x2116 then vmadd = (vmadd & 0xFF00) | v
    elseif reg == 0x2117 then vmadd = (vmadd & 0x00FF) | (v << 8)
    elseif reg == 0x2121 then cgadd = v end
  end, CB.write, 0x2116, 0x2121)
  local function close(reg)
    local bu = bursts[reg]
    if bu == nil or bu.bytes == 0 then return end
    if reg == 0x2122 and bu.bytes < 4 then bu.bytes = 0; return end   -- the per-line colour writes of the interrupt
    file:write(string.format("d,%d,%04X,%04X,%d,%s,%06X\n", bu.frame, reg, bu.addr, bu.bytes, bu.src, bu.pc))
    bu.bytes = 0
  end
  local function onWrite(address)
    if start == nil then return end
    local tt = t()
    if tt < vramFrom or tt > vramTo then return end
    local reg = address & 0xFFFF
    if reg == 0x2119 then reg = 0x2118 end
    local clock = emu.getMasterClock()
    local bu = bursts[reg]
    if bu == nil then bu = { bytes = 0, clock = clock }; bursts[reg] = bu end
    if clock - bu.clock > 40 then close(reg) end
    if bu.bytes == 0 then
      local st = emu.getState()
      bu.frame, bu.pc = tt, ((st["cpu.k"] or 0) << 16) | (st["cpu.pc"] or 0)
      bu.addr = (reg == 0x2118) and (st["ppu.vramAddress"] or vmadd) or (st["ppu.cgramAddress"] or cgadd)
      bu.src = "cpu"
      for n = 0, 7 do
        local p = "dmaController.channel[" .. n .. "]."
        if st[p .. "destAddress"] == (reg & 0xFF) and st[p .. "dmaActive"] then
          bu.src = string.format("%02X:%04X", st[p .. "srcBank"] or 0, st[p .. "srcAddress"] or 0)
        end
      end
    end
    bu.bytes = bu.bytes + 1
    bu.clock = clock
  end
  emu.addMemoryCallback(onWrite, CB.write, 0x2118, 0x2119)
  emu.addMemoryCallback(onWrite, CB.write, 0x2122, 0x2122)
  emu.addEventCallback(function() close(0x2118); close(0x2122) end, emu.eventType.endFrame)
end
local function dumpVram(tt)
  local parts = {}
  for a = 0, 0xFFFF do parts[#parts + 1] = string.char(emu.read(a, emu.memType.snesVideoRam) & 0xFF) end
  local o = assert(io.open(string.format("%s/vram-%d.bin", out, tt), "wb"))
  o:write(table.concat(parts)); o:close()
  local st = emu.getState()
  file:write(string.format("v,%d,%04X\n", tt, st["ppu.layers[2].tilemapAddress"] or 0))
end

-- y rows (optional, AXELAY_PPU_FROM..AXELAY_PPU_TO frames): the picture setup at the end of each frame, written when it
-- changes: the PPU's scalar state (key names in one Y row first), the IRQ settings, enabled HDMA channels with their
-- target, mode, table address and indirect flag. z rows every 60 frames in that range: 512 bytes of each HDMA table that
-- lies in work RAM (frame, channel, bank:address, hex).
local ppuFrom = tonumber(os.getenv("AXELAY_PPU_FROM") or "-1") or -1
local ppuTo = tonumber(os.getenv("AXELAY_PPU_TO") or "-1") or -1
local ppuKeys, lastPicture = nil, ""
local function logPicture(tt, st)
  if ppuKeys == nil then
    ppuKeys = {}
    for k, v in pairs(st) do
      local noise = k:find("Latch") or k:find("Buffer") or k:find("OpenBus") or k:find("vram") or k:find("oamRam")
        or k:find("internal") or k:find("frameCount") or k:find("scanline") or k:find("cgramAddress")
        or k:find("croll") or k:find("rangeOver") or k:find("timeOver")
      if type(v) ~= "table" and ((k:sub(1, 4) == "ppu." and not noise) or k:find("Irq") or k:find("Timer")
          or k == "dmaController.hdmaChannels") then
        ppuKeys[#ppuKeys + 1] = k
      end
    end
    table.sort(ppuKeys)
    file:write("Y," .. tt .. "," .. table.concat(ppuKeys, ";") .. "\n")
  end
  local parts = {}
  for _, k in ipairs(ppuKeys) do parts[#parts + 1] = tostring(st[k]) end
  local hdma = st["dmaController.hdmaChannels"] or 0
  local tables = {}
  for n = 0, 7 do
    if (hdma >> n) & 1 == 1 then
      local p = "dmaController.channel[" .. n .. "]."
      local bank, addr = st[p .. "srcBank"] or 0, st[p .. "srcAddress"] or 0
      parts[#parts + 1] = string.format("ch%d:%02X:m%d:%02X%04X:%s", n, st[p .. "destAddress"] or 0,
        st[p .. "transferMode"] or 0, bank, addr, tostring(st[p .. "hdmaIndirectAddressing"]))
      if bank == 0x7E or bank == 0x7F then tables[#tables + 1] = { n, bank, addr }
      elseif (bank & 0x40) == 0 and addr < 0x2000 then tables[#tables + 1] = { n, 0x7E, addr } end   -- low work RAM mirror
    end
  end
  local s = table.concat(parts, ";")
  if s ~= lastPicture then file:write("y," .. tt .. "," .. s .. "\n"); lastPicture = s end
  if tt % 60 == 0 then
    for _, c in ipairs(tables) do
      local hexs = {}
      for a = 0, 511 do
        hexs[#hexs + 1] = string.format("%02X", emu.read(((c[2] - 0x7E) << 16) + ((c[3] + a) & 0xFFFF), WRAM))
      end
      file:write(string.format("z,%d,%d,%02X:%04X,%s\n", tt, c[1], c[2], c[3], table.concat(hexs)))
    end
  end
end

local firstEnd = true
emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, CB.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local tt = t()
  if not livesFree then emu.write(0x5E, 3, WRAM) end   -- lives held at 3 (capture aid; the replay applies the same stand-in)
  local st = emu.getState()
  file:write(string.format("f,%d,%04X,%d,%d,%d,%s\n", tt, w(0x36), st["ppu.layers[0].hscroll"] or 0,
    st["ppu.layers[1].hscroll"] or 0, st["ppu.layers[2].hscroll"] or 0, sent))
  if firstEnd then file:write(string.format("x,%d,%04X,%04X,%04X\n", tt, w(0x5C), w(0x1E62), w(0x32))) end
  if ppuFrom >= 0 and tt >= ppuFrom and tt <= ppuTo then
    logPicture(tt, st)
    file:write(string.format("s,%d,%d,%d,%d\n", tt, st["ppu.layers[0].vscroll"] or -1, st["ppu.layers[1].vscroll"] or -1,
      st["ppu.layers[2].vscroll"] or -1))
  end
  if soundOnly then firstEnd = false
  elseif firstEnd or tt % 600 == 0 or vramAt[tt] then dumpVram(tt); firstEnd = false end
  if not soundOnly and (tt % 300 == 0 or shotAt[tt]) then
    local png = emu.takeScreenshot()
    local o = assert(io.open(string.format("%s/shot-%d.png", out, tt), "wb")); o:write(png); o:close()
    file:write(string.format("p,%d\n", tt))
  end
  if ramDumpAt and tt == ramDumpAt then
    local o = assert(io.open(string.format("%s/wram-%d.txt", out, tt), "w"))
    o:write("tilemap 4000-5FFF\n", hex(0x4000, 0x5FFF), "\ntilemap 6000-7FFF\n", hex(0x6000, 0x7FFF), "\nground FC00-FFFF\n", hex(0xFC00, 0xFFFF), "\n"); o:close()
  end
  if tt % 60 == 0 then file:flush() end
  if stopAfter == nil and tt - firstFrame >= SEGMENT_FRAMES then stopAfter = tt end
end, emu.eventType.endFrame)

emu.log("log-stage: segment " .. segment .. " from frame " .. firstFrame)

-- (M7 step 3) snd rows, what the game asks of the sound side, in the order it happens (sound-findings.md sections 2-3):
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
  if start == nil then return end
  file:write(string.format("snd,%d,%s,%s,%s\n", t(), kind, value, caller))
end
for _, bank in ipairs({ 0x000000, 0x800000 }) do
  emu.addMemoryCallback(function() sndRow("push", string.format("%02X", (emu.getState()["cpu.a"] or 0) & 0xFF), sndCaller()) end, CB.exec, bank + 0x9C0E, bank + 0x9C0E)
  emu.addMemoryCallback(function() sndRow("reset", "", sndCaller()) end, CB.exec, bank + 0x9BD2, bank + 0x9BD2)
  emu.addMemoryCallback(function() sndRow("load", string.format("%04X", emu.getState()["cpu.x"] or 0), sndCaller()) end, CB.exec, bank + 0x809A, bank + 0x809A)
  emu.addMemoryCallback(function() sndRow("defer", string.format("%04X", emu.getState()["cpu.x"] or 0), sndCaller()) end, CB.exec, bank + 0x8115, bank + 0x8115)
  emu.addMemoryCallback(function() sndRow("upload", string.format("%04X", emu.getState()["cpu.x"] or 0), "") end, CB.exec, bank + 0x80A8, bank + 0x80A8)
end
