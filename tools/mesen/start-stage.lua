-- start-stage.lua (M6 step 6): in Mesen, start a game at a later stage, as the port's --stage n does, so that the weapon select
-- offers the weapons unlocked by then (stage 2: explosion bomb; 3: needle cracker; 4: cluster bomb; 5: morning star; 6: wind laser).
-- On the title (mode $32 = 1) press Select to step the starting stage 1-6 (shown at the top left); Start then begins there:
-- the title copies $0E08 (the starting stage, 0 = stage 1) into $1E62 (docs/flow-findings.md section 2). The script writes $0E08
-- every frame while the title shows; nothing else is changed. Can run together with hold-lives.lua.
local WRAM = emu.memType.snesWorkRam
local stage = 6
local selectWas = false

emu.addEventCallback(function()
  local mode = emu.read(0x32, WRAM) | (emu.read(0x33, WRAM) << 8)
  if mode ~= 1 then return end
  local pad = emu.getInput(0)
  local select = pad ~= nil and pad.select == true
  if select and not selectWas then stage = stage % 6 + 1 end
  selectWas = select
  emu.write(0x0E08, stage - 1, WRAM)
  emu.write(0x0E09, 0, WRAM)
  emu.drawString(4, 4, "START AT STAGE " .. stage .. " (SELECT: change)", 0xFFFFFF, 0x000000)
end, emu.eventType.endFrame)
