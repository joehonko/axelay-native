-- log-ppu-setup.lua
-- M2 research (docs/scroll-findings.md, plain sky): every CPU/DMA write to the picture registers $2100-$2133 during the
-- stage 1 load, which happens right after save-state slot 1 (the state sits just before the stage loads, M1 finding).
-- Skipped as too frequent and not about layer visibility: VRAM/OAM/CGRAM data ports ($2104, $2118, $2119, $2122) and the
-- HDMA targets $210E, $2110, $2132.
-- Rows: frame,register,value,scanline,pc24 for frames 0-RUN_FRAMES after the load.
-- Headless: Mesen.exe --testrunner "Axelay (USA).sfc" <absolute path>/log-ppu-setup.lua
-- Output: <Mesen home>/LuaScriptData/log-ppu-setup/

local RUN_FRAMES = 120
local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then emu.log("No data folder."); return end
local stamp = os.date("%Y%m%d-%H%M%S")
local file = assert(io.open(folder .. "/setup-" .. stamp .. ".csv", "w"))
file:write("frame,register,value,scanline,pc24\n")
local f = assert(io.open(folder .. "/../../SaveStates/Axelay (USA)_1.mss", "rb"))
local state = f:read("a"); f:close()
local CB = emu.callbackType
local frame, start = 0, nil

local loadRef
loadRef = emu.addMemoryCallback(function()
  if start then return end
  emu.loadSavestate(state)
  start = frame
end, CB.exec, 0x008000, 0x00FFFF)

local skip = { [0x04] = true, [0x18] = true, [0x19] = true, [0x22] = true, [0x0E] = true, [0x10] = true, [0x32] = true }
emu.addMemoryCallback(function(address, value)
  if start == nil then return end
  local reg = address & 0xFF
  if skip[reg] then return end
  local st = emu.getState()
  file:write(string.format("%d,21%02X,%02X,%d,%02X%04X\n", frame - start, reg, value, st["ppu.scanline"] or -1,
    st["cpu.k"] or 0, st["cpu.pc"] or 0))
end, CB.write, 0x002100, 0x002133)

emu.addEventCallback(function()
  frame = frame + 1
  if start == nil then return end
  if loadRef then emu.removeMemoryCallback(loadRef, CB.exec, 0x008000, 0x00FFFF); loadRef = nil end
  if frame - start >= RUN_FRAMES then file:close(); emu.stop(0) end
end, emu.eventType.endFrame)
