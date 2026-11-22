# Spike B: data and compression (converter viability)

Findings of 2026-10-10. Facts are tagged **Verified** (checked against the emulator or by reproducing real data) or **Hypothesis**. The same facts are in `rom-notes.md` (tables); this file is the readable summary and the sketch of the converter's inputs. Tools: `tools/analysis/lz-search.cs`, `lz-callers.cs`, `lz-blocks.cs`, `render-sprite.cs`, `dis65816.cs`; Mesen scripts `log-vram-dma.lua`, `trace-wram-writers.lua`, `snapshot-frame.lua`.

## Verdict per data class
| Data class | Stored as | Status | Evidence |
|---|---|---|---|
| Tile graphics (BG and sprite tiles) | **Compressed** with one LZ77-family scheme (below) | Verified | 12 blocks decompress to exactly the tile data found in a stage 1 video-memory dump (e.g. `$0B:C41C` -> BG tiles at VRAM `$4020-$5B20`, `$0B:D264`, `$0B:E0B2` -> more BG tiles, `$06:8000` -> HUD font at VRAM word `$5000`, `$0C:8000` -> sprite tiles at `$7000`) |
| Palettes | Compressed blocks of 256 bytes (and others) to `$7E:FC00-$7E:FF00`, then copied (full palette copied to CGRAM every frame from `$7E:2200`) | Hypothesis (sizes and destinations fit; not yet matched to CGRAM) | call table |
| Tilemaps and stage layout | Probably compressed; streamed to VRAM during play (VRAM writes of 32 and 83 words per frame) | Hypothesis; **not yet found** | needs the stage-script/scroll spike (M1) |
| Sprite frames (metasprites) | **Raw** in ROM: header (pointer, piece count) then pieces of 4 bytes (dy, dx, tile, attribute) | Verified | ship header `$01:8785` -> pieces `$01:8989`; rendered ship matches the game |
| Code | Raw | Verified | read with `dis65816.cs` |

## The decompressor (routine `$00:8922`-`$00:8A18`, read from the ROM)
Entry by `JSL $00:8922` with X = source address (16 bit), A = (source bank << 8 | destination bank) loaded as 8-bit values, Y = destination address. Output goes to RAM (`$7F:xxxx`, `$7E:xxxx`), later copied to VRAM by DMA.

Stream format (**Verified**: all 155 call sites decode to a stream that ends with the end marker; 12 blocks reproduce VRAM bytes exactly):
- Flag bits are taken MSB first from flag bytes in the stream; a new flag byte is read when the 8 bits are used up (the first bit reads one).
- Flag 1: one literal byte copied from the stream to the output.
- Flag 0 then 0: short match: two more flag bits give n (0..3); one byte b follows; copy n+2 bytes from output position - (256 - b).
- Flag 0 then 1: long match: bytes b0, b1; distance = 0x10000 - (((b0 << 8 | b1) >> 3) | 0xE000) (13 bits); k = b1 & 7: if k != 0 copy k+2 bytes; if k = 0 read b2: 0 ends the stream, otherwise copy b2+1 bytes.
- Copies run byte by byte from the output already written (overlap allowed).

## Asset inventory (calls to the decompressor)
155 call sites, 133 distinct compressed blocks, about 600 KB decompressed in total (sizes mostly 8192, 2048, 256, 1792, 4864 bytes). Destination buffers: mostly `$7F:8000` (69 calls), `$7F:A000`, `$7F:C000`, `$7E:8000`, `$7E:B000`, and the four palette-like buffers `$7E:FC00/FD00/FE00/FF00`. One call pattern covers all of them: `LDX #src ; LDA #srcBank ; XBA ; LDY #dst ; LDA #dstBank ; JSL $00:8922`. Not every block loaded in a stage is reached that way (7 of the 12 VRAM-matched blocks are in the call list; the others are loaded by other call forms): the converter needs the full list, found by tracing the loader during each stage (Spike follow-up in M1).

## Sketch of the converter's inputs (M1)
1. The block table (source address, destination, decompressed size) from the call sites, plus the per-stage load lists.
2. A C# port of the decompressor (about 40 lines) with a test against the 12 VRAM-matched blocks.
3. Tile sheets per layer from the blocks, palettes from the palette blocks, and the VRAM layout (BG chr and tilemap word addresses, OBJ base) from the stage's register setup.
4. Metasprite tables: header (pointer, count, flag) and 4-byte pieces, rendered whole into frames with the OBJ tiles and palettes.
5. Stage maps and scripts: still to locate (they scroll in as VRAM tilemap rows; the scroll accumulator at `$58-$5A` and the VRAM streaming bursts are the leads).

## Open questions
- (Answered in `stage-data-findings.md`, M1 2026-10-11: stage maps are metatile maps in the stage blocks, the stage script is a 5-byte record list in bank `$1C`.)
- How the VRAM/sprite chr layouts are chosen per stage (register setup code).
- The remaining blocks not reached by the common call pattern.
