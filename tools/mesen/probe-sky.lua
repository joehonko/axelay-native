-- probe-sky.lua
-- M2 research (docs/scroll-findings.md): why the top 32 rows of stage 1 show only the backdrop gradient although BG1 and
-- BG2 are enabled there ($212C = $17) and their sky entry in the per-row scroll tables is 454 ($01C6).
-- Experiment: load slot 1, play to frame 300, then change one thing at a time and take a screenshot two frames later:
--   300 baseline
--   302 sky entry of BG1's table ($7E:F001) set to 0      -> shot 304
--   306 restored; sky entry of BG2's table ($7E:F201) set to 0 -> shot 308
--   310 restored; both sky entries set to 128             -> shot 312
--   314/316/318/320 main-screen layers ($212C) for lines 0-32 of the next frame set to $03, $01, $02, $14 -> shots 315-321
--       (no effect seen: Lua writes to $212C do not reach the PPU, or are overwritten)
--   322 on: BG palettes 1-7 painted red in CGRAM at each frame start -> shot 325
-- Also writes, per screenshot, the pixel colours of column 128 rows 0-40 (screen buffer) into probe-sky-<stamp>.txt.
-- Headless: Mesen.exe --testrunner "Axelay (USA).sfc" <absolute path>/probe-sky.lua
-- Output: <Mesen home>/LuaScriptData/probe-sky/

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then emu.log("No data folder."); return end
local stamp = os.date("%Y%m%d-%H%M%S")
local f = assert(io.open(folder .. "/../../SaveStates/Axelay (USA)_1.mss", "rb"))
local state = f:read("a"); f:close()
local WRAM = emu.memType.snesWorkRam
local CB = emu.callbackType
local frame, start = 0, nil
local log = assert(io.open(folder .. "/probe-sky-" .. stamp .. ".txt", "w"))

local loadRef
loadRef = emu.addMemoryCallback(function()
  if start then return end
  emu.loadSavestate(state)
  start = frame
end, CB.exec, 0x008000, 0x00FFFF)

emu.addEventCallback(function()
  if start == nil then return end
  local t = frame - start
  emu.setInput({ a = false, b = (t // 4) % 2 == 0, x = false, y = (t // 4) % 2 == 0, l = false, r = false, up = false,
    down = false, left = false, right = false, select = false, start = false }, 0)
end, emu.eventType.inputPolled)

local function setSky(addr, value) emu.write(addr, value & 0xFF, WRAM); emu.write(addr + 1, value >> 8, WRAM) end
-- Main-screen layers for the top rows: the game writes $212C only at lines 33 and 37, so a value written at the end of a
-- frame holds for lines 0-32 of the next one.
local function setLayers(v) emu.write(0x212C, v, emu.memType.snesMemory) end
-- Paint BG palettes 1-7 (CGRAM 16-127, all but the backdrop row) red straight in CGRAM at the start of each frame from
-- 322 on (after the game's vblank palette copy, before line 0): any BG1/BG2 pixel then shows red. (Painting the buffer
-- $7E:2200 instead had no effect: the game refills that buffer.)
local function paintRed()
  for i = 16, 127 do emu.write(2 * i, 0x1F, emu.memType.snesCgRam); emu.write(2 * i + 1, 0x00, emu.memType.snesCgRam) end
end
local red = false
emu.addEventCallback(function() if red then paintRed() end end, emu.eventType.startFrame)
local function shot(name)
  local png = emu.takeScreenshot()
  local out = assert(io.open(string.format("%s/sky-%s-%s.png", folder, stamp, name), "wb")); out:write(png); out:close()
  local buf = emu.getScreenBuffer()
  local cols = {}
  local width = #buf // 239 >= 512 and 512 or 256
  for y = 0, 40 do cols[#cols + 1] = string.format("%06X", buf[y * width + 128 + 1] & 0xFFFFFF) end
  log:write(name .. " (buffer " .. #buf .. "): " .. table.concat(cols, " ") .. "\n")
end

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, CB.exec, 0x008000, 0x00FFFF); loadRef = nil end
  local t = frame - start
  emu.write(0x5E, 3, WRAM)
  if t == 300 then shot("300-base")
  elseif t == 302 then setSky(0xF001, 0)
  elseif t == 304 then shot("304-bg1sky0")
  elseif t == 306 then setSky(0xF001, 0x1C6); setSky(0xF201, 0)
  elseif t == 308 then shot("308-bg2sky0")
  elseif t == 310 then setSky(0xF201, 128); setSky(0xF001, 128)
  elseif t == 312 then shot("312-both128")
  elseif t == 314 then setLayers(0x03)
  elseif t == 315 then shot("315-main03-bg1bg2")
  elseif t == 316 then setLayers(0x01)
  elseif t == 317 then shot("317-main01-bg1")
  elseif t == 318 then setLayers(0x02)
  elseif t == 319 then shot("319-main02-bg2")
  elseif t == 320 then setLayers(0x14)
  elseif t == 321 then shot("321-main14-bg3obj")
  elseif t == 322 then red = true
  elseif t == 325 then shot("325-bg-palettes-red")
  elseif t >= 326 then log:close(); emu.stop(0) end
end, emu.eventType.endFrame)
