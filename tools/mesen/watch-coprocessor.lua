-- watch-coprocessor.lua
-- Task 0.2: checks that the game never touches the places where cartridge coprocessors live.
-- Counts CPU reads and writes (banks $00 and $80) in:
--   $2200-$23FF  SA-1 registers
--   $3000-$34FF  Super FX / SA-1 internal registers and work area
--   $6000-$7FFF  battery RAM / DSP / Cx4 area (this cartridge has no SRAM per its header)
-- Zero hits over a minute of play, together with the header (ROM type $00), supports "no coprocessor at run time".
-- The header only says what the cartridge declares; this script checks what the game actually does.
--
-- Play the title screen and stage 1 for about a minute (die once, pause once), then stop the script.
-- Requirements: none for the log (no file is written). Prints a summary every 10 seconds and when stopped.

local ranges = {
  { name = "SA-1 regs  $2200-$23FF", from = 0x2200, to = 0x23FF },
  { name = "SFX/SA-1   $3000-$34FF", from = 0x3000, to = 0x34FF },
  { name = "SRAM/DSP   $6000-$7FFF", from = 0x6000, to = 0x7FFF },
}
local banks = { 0x00, 0x80 }

-- Mesen versions differ on this name; the probe script lists the real one.
local CB = emu.callbackType or emu.memCallbackType
if CB == nil then
  emu.log("No callback type table found (emu.callbackType / emu.memCallbackType). Run probe-api.lua first.")
  return
end

local reads, writes, firstHit = {}, {}, {}
for i = 1, #ranges do reads[i] = 0; writes[i] = 0 end

for i, r in ipairs(ranges) do
  for _, bank in ipairs(banks) do
    local from, to = bank * 0x10000 + r.from, bank * 0x10000 + r.to
    emu.addMemoryCallback(function(addr, value)
      reads[i] = reads[i] + 1
      if not firstHit[i] then firstHit[i] = string.format("read $%06X = $%02X", addr, value or 0) end
    end, CB.read, from, to)
    emu.addMemoryCallback(function(addr, value)
      writes[i] = writes[i] + 1
      if not firstHit[i] then firstHit[i] = string.format("write $%06X = $%02X", addr, value or 0) end
    end, CB.write, from, to)
  end
end

local frame = 0
local function report(tag)
  emu.log("---- coprocessor watch " .. tag .. " at frame " .. frame)
  for i, r in ipairs(ranges) do
    emu.log(string.format("  %s: reads %d, writes %d%s", r.name, reads[i], writes[i],
      firstHit[i] and ("  (first: " .. firstHit[i] .. ")") or ""))
  end
end

emu.addEventCallback(function()
  frame = frame + 1
  if frame % 600 == 0 then report("progress") end
end, emu.eventType.endFrame)
emu.addEventCallback(function() report("FINAL") end, emu.eventType.scriptEnded)
emu.log("Watching for coprocessor access. Play for about a minute, then stop the script.")
