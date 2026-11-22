-- snapshot-frame.lua
-- Spikes A and B: saves everything needed to understand one picture: video memory (VRAM 64 KB), palette memory (CGRAM 512),
-- sprite memory (OAM 544), the whole emulator state (all PPU registers and counters, as text), every DMA/HDMA channel
-- record, the bytes of each HDMA table the channels point to (up to 1 KB each), and a screenshot of the same frame.
-- When: SNAPSHOT_AFTER frames after the script starts and again after every save-state load (so: run the script, press F1,
-- wait about 5 seconds, read "snapshot done" in the log).
--
-- Requirements: Script Window settings, "Allow access to I/O and OS functions".
-- Output (outside the repo on purpose): <Mesen home>/LuaScriptData/snapshot-frame/snap-<date>-<time>-<n>-<what>.<ext>
--   -vram.bin  -cgram.bin  -oam.bin  -state.txt  -dma.txt  -hdma-chN.bin  -screen.png  -registers.bin (if readable)

local folder = emu.getScriptDataFolder()
if folder == nil or folder == "" then
  emu.log("No data folder. Enable 'Allow access to I/O and OS functions' in the Script Window settings.")
  return
end

local SNAPSHOT_AFTER = 300   -- frames (5 s) after start / state load
local HDMA_TABLE_BYTES = 1024

local stamp = os.date("%Y%m%d-%H%M%S")
local count = 0
local frame = 0
local armedAt = 0

local function writeBinary(suffix, memType, size)
  local ok, err = pcall(function()
    local parts = {}
    for i = 0, size - 1 do parts[#parts + 1] = string.char(emu.read(i, memType) & 0xFF) end
    local f = assert(io.open(folder .. "/snap-" .. stamp .. "-" .. count .. "-" .. suffix, "wb"))
    f:write(table.concat(parts))
    f:close()
  end)
  if not ok then emu.log("could not write " .. suffix .. ": " .. tostring(err)) end
end

local function writeText(suffix, text)
  local f = assert(io.open(folder .. "/snap-" .. stamp .. "-" .. count .. "-" .. suffix, "w"))
  f:write(text)
  f:close()
end

local function snapshot()
  count = count + 1
  local st = emu.getState()

  writeBinary("vram.bin", emu.memType.snesVideoRam, 65536)
  writeBinary("cgram.bin", emu.memType.snesCgRam, 512)
  writeBinary("oam.bin", emu.memType.snesSpriteRam, 544)
  writeBinary("wram.bin", emu.memType.snesWorkRam, 131072)

  -- full state, sorted
  local keys = {}
  for k in pairs(st) do keys[#keys + 1] = k end
  table.sort(keys, function(a, b) return tostring(a) < tostring(b) end)
  local lines = {}
  for _, k in ipairs(keys) do lines[#lines + 1] = tostring(k) .. " = " .. tostring(st[k]) end
  writeText("state.txt", table.concat(lines, "\n") .. "\n")

  -- DMA/HDMA channels and the HDMA tables they point to
  local dma = {}
  for n = 0, 7 do
    local p = "dmaController.channel[" .. n .. "]."
    local src = st[p .. "srcAddress"] or 0
    local sbank = st[p .. "srcBank"] or 0
    local hbank = st[p .. "hdmaBank"] or 0
    local htab = st[p .. "hdmaTableAddress"] or 0
    dma[#dma + 1] = string.format(
      "ch%d dest=$21%02X src=%02X:%04X size=%d mode=%d hdmaTable=%02X:%04X indirect=%s finished=%s lineCounter=%d",
      n, st[p .. "destAddress"] or 0, sbank, src, st[p .. "transferSize"] or 0, st[p .. "transferMode"] or 0,
      hbank, htab, tostring(st[p .. "hdmaIndirectAddressing"]), tostring(st[p .. "hdmaFinished"]),
      st[p .. "hdmaLineCounterAndRepeat"] or 0)
    -- the table starts at the channel's source address (HDMA reads from srcBank:srcAddress onwards)
    local ok = pcall(function()
      local bytes = {}
      for i = 0, HDMA_TABLE_BYTES - 1 do
        local addr = ((sbank << 16) | ((src + i) & 0xFFFF))
        bytes[#bytes + 1] = string.char(emu.read(addr, emu.memType.snesMemory) & 0xFF)
      end
      local f = assert(io.open(folder .. "/snap-" .. stamp .. "-" .. count .. "-hdma-ch" .. n .. ".bin", "wb"))
      f:write(table.concat(bytes))
      f:close()
    end)
    if not ok then dma[#dma + 1] = "  (could not read table bytes for ch" .. n .. ")" end
  end
  writeText("dma.txt", table.concat(dma, "\n") .. "\n")

  -- PPU/CPU register area, if Mesen lets us read it this way
  writeBinary("registers.bin", emu.memType.snesRegister, 65536)

  -- screenshot of this frame
  local ok, png = pcall(emu.takeScreenshot)
  if ok and type(png) == "string" and #png > 0 then
    local f = assert(io.open(folder .. "/snap-" .. stamp .. "-" .. count .. "-screen.png", "wb"))
    f:write(png)
    f:close()
  else
    emu.log("screenshot not available: " .. tostring(png))
  end

  emu.log(string.format("snapshot done: #%d (files snap-%s-%d-*) in %s", count, stamp, count, folder))
  emu.displayMessage("Snapshot", "done (#" .. count .. ")")
end

emu.addEventCallback(function()
  frame = frame + 1
  if armedAt ~= nil and frame - armedAt == SNAPSHOT_AFTER then snapshot() end
end, emu.eventType.endFrame)

emu.addEventCallback(function()
  armedAt = frame
  emu.log("state loaded: snapshot in " .. SNAPSHOT_AFTER .. " frames")
end, emu.eventType.stateLoaded)

emu.log("Snapshot in " .. SNAPSHOT_AFTER .. " frames (press F1 to load the save state, then wait).")
