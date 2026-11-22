-- log-map-position.lua
-- M1 stage-layout research, second capture (lighter than log-tilemap-stream.lua: no read or VRAM-write callbacks).
-- Records how the scroll position selects map rows, and periodic copies of the tilemaps to check a decoded map against.
-- Runs by itself: loads save-state slot 1 (stage 1), plays scripted input, stops Mesen after RUN_FRAMES.
--   "m" rows: each call of the metatile fetchers $00:F0E4 (BG1) and $00:EE4E (BG2): frame, layer, X (map offset from
--       $7E:7000), $AC (row-buffer offset)                                     (docs/stage-data-findings.md section 5)
--   "s" rows: per frame, the scroll engine words $7E:0800-$0833 (26 words, hex), BG1/BG2 h/v scroll, joypad input sent
--   "d" rows: a dump: vram-<stamp>-<n>.bin (VRAM bytes $0000-$2FFF = BG1 and BG2 tilemaps) and region-<stamp>-<n>.bin
--       (work RAM $7E:7000-$EBBF), taken 2 frames after the state load and every 120 frames
-- Headless use (no window; see CLAUDE.md "Mesen test runner"):
--   Mesen.exe --testrunner "Axelay (USA).sfc" <path>/log-map-position.lua
-- Also works from the Script Window (Mesen stops emulation at the end).
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/log-map-position/

local RUN_FRAMES = 5400            -- 90 seconds after the state load
local KEEP_LIVES = true            -- capture aid: rewrite the lives counter $7E:005E to 3 every frame so the run never ends
                                   -- in game over (the ship still dies and respawns). $005E = lives is a Hypothesis (it
                                   -- dropped 3, 2, 1, 0 at the three deaths of a scripted run; rom-notes RAM map)
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local stamp = os.date("%Y%m%d-%H%M%S")
local file = assert(io.open(folder .. "/mappos-" .. stamp .. ".csv", "w"))
file:write("kind,frame,data\n")

local f = assert(io.open(folder .. "/../../SaveStates/Axelay (USA)_1.mss", "rb"))
local state = f:read("a"); f:close()

local WRAM = emu.memType.snesWorkRam
local frame, dumps, start = 0, 0, nil

-- Save states can only be loaded from an execution callback (Verified, Mesen 2.2.1); Mesen sends no stateLoaded event for it.
local loadRef
loadRef = emu.addMemoryCallback(function()
  if start then return end
  emu.loadSavestate(state)
  start = frame
end, emu.callbackType.exec, 0x008000, 0x00FFFF)

-- Scripted input, by frames since the load: fly forward tapping fire (B and Y, 4 frames on, 4 off); every 600 frames
-- drift left for 60, then right for 60.
local function inputFor(t)
  local i = { a = false, b = false, x = false, y = false, l = false, r = false, up = false, down = false,
              left = false, right = false, select = false, start = false }
  local p = t % 600
  i.b = (t // 4) % 2 == 0; i.y = i.b
  if p >= 300 and p < 360 then i.left = true elseif p >= 360 and p < 420 then i.right = true end
  return i
end
local lastInput = ""
emu.addEventCallback(function()
  if start == nil then return end
  local i = inputFor(frame - start)
  emu.setInput(i, 0)
  lastInput = (i.left and "L" or "") .. (i.right and "R" or "")
end, emu.eventType.inputPolled)

local function fetcher(layer)
  return function()
    local st = emu.getState()
    local ac = emu.read(0xAC, WRAM) | (emu.read(0xAD, WRAM) << 8)
    file:write(string.format("m,%d,%d,%04X,%04X\n", frame, layer, st["cpu.x"] or 0, ac))
  end
end
emu.addMemoryCallback(fetcher(1), emu.callbackType.exec, 0x00F0E4, 0x00F0E4)
emu.addMemoryCallback(fetcher(2), emu.callbackType.exec, 0x00EE4E, 0x00EE4E)

local function dumpBinary(name, memType, from, to)
  local parts = {}
  for i = from, to do parts[#parts + 1] = string.char(emu.read(i, memType) & 0xFF) end
  local out = assert(io.open(folder .. "/" .. name, "wb"))
  out:write(table.concat(parts)); out:close()
end

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, emu.callbackType.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local t = frame - start
  if KEEP_LIVES then emu.write(0x5E, 3, WRAM) end
  local words = {}
  for a = 0x0800, 0x0832, 2 do words[#words + 1] = string.format("%04X", emu.read(a, WRAM) | (emu.read(a + 1, WRAM) << 8)) end
  local st = emu.getState()
  file:write(string.format("s,%d,%s,%d,%d,%d,%d,%s\n", frame, table.concat(words, " "),
    st["ppu.layers[0].hscroll"] or 0, st["ppu.layers[0].vscroll"] or 0, st["ppu.layers[1].hscroll"] or 0,
    st["ppu.layers[1].vscroll"] or 0, lastInput))
  if t == 2 or t % 120 == 0 then
    dumps = dumps + 1
    dumpBinary(string.format("vram-%s-%d.bin", stamp, dumps), emu.memType.snesVideoRam, 0, 0x2FFF)
    dumpBinary(string.format("region-%s-%d.bin", stamp, dumps), WRAM, 0x7000, 0xEBBF)
    file:write(string.format("d,%d,%d\n", frame, dumps))
  end
  if t % 60 == 0 then file:flush() end
  if t >= RUN_FRAMES then
    local png = emu.takeScreenshot()
    local out = assert(io.open(folder .. "/end-" .. stamp .. ".png", "wb")); out:write(png); out:close()
    file:close()
    emu.stop(0)
  end
end, emu.eventType.endFrame)

emu.log("log-map-position: loading slot 1 and playing " .. RUN_FRAMES .. " frames")
