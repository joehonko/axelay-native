-- trace-ship-writers.lua (copy of trace-oam-writers.lua aimed at the ship object: $7E:1006-$1009 = X and Y words)
-- Spike C (and useful for Spikes A/B): finds the code that positions the ship's sprite, without guessing addresses.
-- v3: the buffer address is fixed ($7E:1A00, found from the ROM code); the DMA detection of v1/v2 is gone.
-- Step 2: once that buffer is known, logs every CPU write into its first 4 bytes (sprite 0: X, Y, tile, attributes) with the
--   program counter and registers of the writing instruction. Sprite 0 is part of the ship (ship-find.cs).
-- Direct CPU writes to $2102-$2104 (sprite memory without DMA) are counted too and reported when the script stops.
-- Use: start the script, press F1 (load the save state), hold Right for 2 s, release, Left 2 s, release, Up 2 s, release, Down 2 s, release. Stop the script.
--
-- Rows: "dma,<frame>,<channel>,<dest reg>,<src bank:addr>,<size>,<mode>" and
--       "<frame>,<pc24>,<A>,<X>,<Y>,<P>,<cpu address>,<value>"   (hex)
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output: <Mesen home>/LuaScriptData/trace-ship-writers/shipw-<date>-<time>.csv (outside the repo on purpose).

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end
local CB = emu.callbackType
local path = folder .. "/shipw-" .. os.date("%Y%m%d-%H%M%S") .. ".csv"
local file = assert(io.open(path, "w"))
file:write("# rows: dma,frame,channel,dest,src,size,mode  |  frame,pc24,A,X,Y,P,address,value\n")

local frame = 0
local hooked = false
local hits = 0
local directOamWrites = 0
local MAX_HITS = 20000
local seen = {}

local function hook(bank, src)
  local cpuAddr
  if bank == 0x7E or bank == 0x7F then cpuAddr = bank * 0x10000 + src
  elseif bank < 0x40 and src < 0x2000 then cpuAddr = src
  else
    emu.log(string.format("OAM DMA source $%02X:%04X is not work RAM; not hooked", bank, src))
    return true
  end
  emu.log(string.format("OAM DMA source: $%02X:%04X; watching its first 4 bytes", bank, src))
  file:write(string.format("# oam buffer $%02X:%04X\n", bank, src))
  local function onWrite(address, value)
    if hits >= MAX_HITS then return end
    hits = hits + 1
    local st = emu.getState()
    file:write(string.format("%d,%02X%04X,%04X,%04X,%04X,%02X,%06X,%02X\n", frame, st["cpu.k"] or 0, st["cpu.pc"] or 0,
      st["cpu.a"] or 0, st["cpu.x"] or 0, st["cpu.y"] or 0, st["cpu.ps"] or 0, address, value))
  end
  -- Work RAM below $2000 is visible in many banks ($00-$3F, $80-$BF mirror it) and in $7E:0000; the game may use any of
  -- them, and Mesen matches the exact bus address, so watch the likely mirrors.
  local low = cpuAddr % 0x10000
  if low < 0x2000 then
    for _, bk in ipairs({ 0x00, 0x01, 0x02, 0x03, 0x7E, 0x80, 0x81, 0x82, 0x83 }) do
      emu.addMemoryCallback(onWrite, CB.write, bk * 0x10000 + low, bk * 0x10000 + low + 3)
    end
  else
    emu.addMemoryCallback(onWrite, CB.write, cpuAddr, cpuAddr + 3)
  end
  return true
end

-- The sprite-list buffer is known from the ROM: the routine at $00:9694 DMAs $7E:1A00-$1BFF to sprite memory every frame
-- (docs/rom-notes.md). Watch the first 4 bytes (sprite 0: X, Y, tile, attributes) and, with a second range, the next sprites.
hooked = hook(0x7E, 0x1006)

emu.addMemoryCallback(function() directOamWrites = directOamWrites + 1 end, CB.write, 0x2102, 0x2104)

emu.addEventCallback(function()
  frame = frame + 1
  if not hooked and frame % 120 == 0 then
    emu.log("No DMA to $2104 seen yet (direct CPU writes to $2102-$2104 so far: " .. directOamWrites .. "); keep the game running.")
  end
  if frame % 60 == 0 then file:flush() end
end, emu.eventType.endFrame)

emu.addEventCallback(function()
  file:write("# direct CPU writes to $2102-$2104: " .. directOamWrites .. "\n")
  file:close()
  emu.log("Done: " .. hits .. " writes logged, " .. directOamWrites .. " direct OAM register writes, file " .. path)
end, emu.eventType.scriptEnded)

emu.log("Watching DMA starts; logging to " .. path)
