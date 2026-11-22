-- trace-oam-copy.lua
-- (v2: the game sets the sprite address once, not every frame, so the log starts at each end-of-frame event instead)
-- Spike C: the game copies its sprite list into sprite memory with plain CPU writes to $2104 (about 540 per frame, seen with
-- trace-oam-writers.lua). This script catches the routine that does it. After each end-of-frame event
-- it logs the first N writes to $2104 with the CPU state at the writing instruction: program counter, A, X, Y,
-- direct page, data bank, stack, status flags. From the program counter I read the routine in the ROM and find the buffer
-- it copies from; X or Y usually shows the buffer position.
-- It also counts writes to $420B (DMA start), $420C (HDMA enable) and $4200 (interrupt enable) and reads of $4218, so we
-- learn whether callbacks on those registers fire at all and how the game uses DMA/HDMA.
-- Use: start the script, press F1 (load the save state), play for about 10 seconds, stop the script.
--
-- Rows: kind,frame,idx,pc24,A,X,Y,D,DBR,SP,P,value   (hex; idx = write number after the frame start)
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/trace-oam-copy/oamcopy-<date>-<time>.csv (outside the repo on purpose).

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local CB = emu.callbackType
local path = folder .. "/oamcopy-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("kind,frame,idx,pc24,A,X,Y,D,DBR,SP,P,value\n")

local N = 16            -- writes logged after each address reset
local MAX_FRAMES = 60   -- logged frames (every 3rd frame after the first 3)
local frame = 0
local remaining = 0
local idx = 0
local loggedFrames = 0
local counts = { dmaStart = 0, hdmaEnable = 0, nmiEnable = 0, padRead = 0, oamAddr = 0 }
local lastHdma = nil

local function row(kind, value)
  local st = emu.getState()
  file:write(string.format("%s,%d,%d,%02X%04X,%04X,%04X,%04X,%04X,%02X,%04X,%02X,%02X\n", kind, frame, idx,
    st["cpu.k"] or 0, st["cpu.pc"] or 0, st["cpu.a"] or 0, st["cpu.x"] or 0, st["cpu.y"] or 0,
    st["cpu.d"] or 0, st["cpu.dbr"] or 0, st["cpu.sp"] or 0, st["cpu.ps"] or 0, value or 0))
end

emu.addMemoryCallback(function(address, value)
  if remaining > 0 then
    row("oam", value)
    idx = idx + 1
    remaining = remaining - 1
  end
end, CB.write, 0x2104, 0x2104)

emu.addMemoryCallback(function(a, v) counts.dmaStart = counts.dmaStart + 1; if counts.dmaStart <= 40 then row("dma", v) end end, CB.write, 0x420B, 0x420B)
emu.addMemoryCallback(function(a, v)
  counts.hdmaEnable = counts.hdmaEnable + 1
  if v ~= lastHdma then lastHdma = v; row("hdma", v) end
end, CB.write, 0x420C, 0x420C)
emu.addMemoryCallback(function(a, v) counts.nmiEnable = counts.nmiEnable + 1 end, CB.write, 0x4200, 0x4200)
emu.addMemoryCallback(function(a, v) counts.padRead = counts.padRead + 1 end, CB.read, 0x4218, 0x4218)

emu.addEventCallback(function()
  frame = frame + 1
  remaining = 0
  if (frame < 4 or frame % 3 == 0) and loggedFrames < MAX_FRAMES then
    remaining = N
    idx = 0
    loggedFrames = loggedFrames + 1
  end
  if frame % 60 == 0 then file:flush() end
end, emu.eventType.endFrame)

emu.addEventCallback(function()
  local s = string.format("# frames %d; writes: $2102/3 %d, $420B %d, $420C %d, $4200 %d; reads $4218 %d",
    frame, counts.oamAddr, counts.dmaStart, counts.hdmaEnable, counts.nmiEnable, counts.padRead)
  file:write(s .. "\n")
  file:close()
  emu.log("Done. " .. s .. " -> " .. path)
end, emu.eventType.scriptEnded)

emu.log("Logging the sprite-copy routine to " .. path)
