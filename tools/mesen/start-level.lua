-- start-level.lua (M6 step 9): in Mesen, play a new game at any level, as the port's --level n does, beyond hard included (the level
-- a hard clear unlocks: the ending's hand-over $04:9A4A sets $1E3A = LEVEL + 1 after a hard loop, so 3; here without clearing hard).
-- On the title (mode $32 = 1) press Select to step the level: EASY, NORMAL, HARD, BEYOND HARD (shown at the top left); Start then
-- begins (Select also moves the title's cursor as Down does: have it on START before pressing Start). The script writes LEVEL ($1E5A, the set-up screen's line: 0-2, HARD for beyond hard) while the title shows, so the new game
-- copies it into $1E3A ($00:DB36) and the stage start makes the script's skip word $0378 from it ($00:DC1C); for beyond hard it also
-- writes $1E3A = 3 while the weapon select runs (modes 3 and 4), as the hand-over leaves it. The continues follow LEVEL only when the
-- set-up screen's exit sets them (7 - 2 x LEVEL); nothing else is changed. Can run together with hold-lives.lua (not with
-- start-stage.lua: both use Select on the title).
local WRAM = emu.memType.snesWorkRam
local names = { [0] = "EASY", "NORMAL", "HARD", "BEYOND HARD" }
local level = 2
local selectWas = false

emu.addEventCallback(function()
  local mode = emu.read(0x32, WRAM) | (emu.read(0x33, WRAM) << 8)
  if mode == 1 then
    local pad = emu.getInput(0)
    local select = pad ~= nil and pad.select == true
    if select and not selectWas then level = (level + 1) % 4 end
    selectWas = select
    emu.write(0x1E5A, math.min(level, 2), WRAM)
    emu.write(0x1E5B, 0, WRAM)
    emu.drawString(4, 4, "LEVEL " .. names[level] .. " (SELECT: change)", 0xFFFFFF, 0x000000)
  elseif level == 3 and (mode == 3 or mode == 4) then
    emu.write(0x1E3A, 3, WRAM)
    emu.write(0x1E3B, 0, WRAM)
  end
end, emu.eventType.endFrame)
