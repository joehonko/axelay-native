-- hold-lives.lua: practice aid for playing the original in Mesen2 (not a capture script).
-- Keeps the lives ($7E:005E) at a fixed count so the game never ends, as the game's `--lives inf` does.
-- Load it in Mesen2: Debug > Script Window > File > Open (this file), then Run. Stop it to play normally again.
--
-- LIVES: 3 matches a new game, the captures (log-stage.lua holds 3 too) and the port's `--lives inf`.
-- More lives make the game harder: the rank ($0374, $02:B7F0) adds 8 x (lives - 1). Set it higher only if
-- you do not mind that (99 would push the rank to its cap).
local LIVES = 3

local WRAM = emu.memType.snesWorkRam

emu.addEventCallback(function()
  -- written before each frame's logic: a death takes one life, the next frame puts it back.
  -- The HUD shows the lives only when it is redrawn (each respawn), so it may show one fewer for a moment.
  if emu.read(0x5E, WRAM) < LIVES then emu.write(0x5E, LIVES, WRAM) end
end, emu.eventType.startFrame)

emu.displayMessage("Axelay", "Lives held at " .. LIVES)
