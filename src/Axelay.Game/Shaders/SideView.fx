// SideView.fx: a side-view stage's picture drawn from the pack (M5 step 9d; the rules of PackView's SideViewScreen, docs/stage2-findings.md
// sections 9-10 and 15). Inputs: BG1 and BG2 map textures of SNES tilemap entries (one texel per 8x8 tile: r = entry low byte,
// g = high byte), the BG tile sheet (r = colour index 0-15), BG3's map (the starfield) with its own sheet and the HUD font (2 bits
// per pixel), video memory words 0-$3FFF as the mode-7 map (r = low byte: rows 0-111 the boss's map, rows 112-127 the band
// tilemap with g = high byte) and the mode-7 sheet (r = palette index), the palette (256x1), the sprite layer, and
// 224x1 float line tables filled each frame from the Core's frame view:
//   LineScroll: x = BG1's map x at screen x 0, y = BG1's map y before the wrap, z = BG3's horizontal scroll, w = flags
//               (1 mode 2: BG1 from the band tilemap with per-column offsets, no BG3; 2 mode 7; 4 BG3 shown; 8 no BG2: the arena's main screen;
//               16 LineExtra holds the colour window: window 1 left, right, window 2 left, right)
//   LineMode7:  the mode-7 map position at screen x 0 split into whole pixels and 1/256 parts (u whole, u part, v whole, v part)
//   LineExtra:  rgb = the gradient's fixed colour (5-bit units), a = BG1's horizontal scroll & 7 (mode 2's column phase)
// One sample per original pixel at any size (pixel art; the side view has no bend to smooth).

#if OPENGL
#define PS_SHADERMODEL ps_3_0
#else
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float Brightness;       // n / 15
float2 Bg1MapSize;      // in tiles
float2 Bg2MapSize;
float2 Bg2Pos;          // BG2's map x at screen x 0, its vertical scroll + 1
float Bg2Shown;         // 0 after a "bg2map" load: the font bytes over BG2's tilemap do not show (screenshots 30,000-31,800; Hypothesis)
float2 ChrSize;         // BG tile sheet size in pixels (16 tiles per row)
float2 Bg3MapSize;      // columns, rows
float Bg3FirstRow;      // BG3 map row of the map texture's row 0
float Bg3FirstTile;     // BG3 tiles from here come from Bg3Chr, below from the font
float2 Bg3ChrSize;
float2 FontSize;
float GradientLayer;    // the layer the gradient is added to when it is in front (0 BG1, 1 BG2, -1 none)
float2 Mode7AC;         // the matrix's A and C (8.8): the map position's step per screen pixel
float Mode7Tiles;       // tiles in the mode-7 sheet (beyond: transparent)
float2 Mode7ChrSize;
float Dissolved;        // tile bytes [0, n) whose odd pixel values show as transparent
float White;            // the boss's white flash, a fixed colour (0-31) added to everything but the sprites
float3 Glow;            // the fixed colour (5-bit units) added inside the boss arena's colour window (lines with flag 16)
float HudShown;         // 1: the HUD (HudTex, 256x32, BG3's high-priority rows 0-3: in front of everything) is drawn
float BandXOffset;      // from a BG1 map x to the band tilemap's ring x (512 - scroll.json `mapXOffset`)
float MapWrap;          // 1 (stage 6): the BG1/BG2 maps are 64 x 64 RAM tilemaps that wrap both ways, the tile number offset by ChrBase
float ChrBase;          // tiles of video memory before the layers' tile 0 (stage 6: 512 = word $2000, 256 = word $1000)
float Bg1Shown;         // 0: BG1 off the main screen
float3 BandAdd;         // stage 6's laser band (5-bit units): added to BG1, BG2 and the backdrop inside the colour window (lines with flag 16)
float BandSprites;      // 1: BandAdd also on the sprites with palettes 4-7 (stage 6's flash band, $2131 = $33)
float3 Subtract;      // stage 6's fade (5-bit units): taken off BG1, BG2 and the backdrop outside both colour windows
float MainMask;         // stage 6 (0: the other stages, every layer on the main screen): $212C's bits (1 BG1, 2 BG2, 4 BG3, 16 sprites)
float SubMask;          // $212D: the sub screen, added ($2130 = 2) onto the main screen's pixels of the layers in MathMask
float MathMask;         // $2131's layer bits (32: the backdrop)

// s0 is left free: SpriteBatch binds the texture it draws there (Stage.fx)
texture Bg1MapTex; sampler2D Bg1Map : register(s1) = sampler_state { Texture = <Bg1MapTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Bg2MapTex; sampler2D Bg2Map : register(s2) = sampler_state { Texture = <Bg2MapTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture ChrTex; sampler2D Chr : register(s3) = sampler_state { Texture = <ChrTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture PaletteTex; sampler2D Palette : register(s4) = sampler_state { Texture = <PaletteTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Bg3MapTex; sampler2D Bg3Map : register(s5) = sampler_state { Texture = <Bg3MapTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Bg3ChrTex; sampler2D Bg3Chr : register(s6) = sampler_state { Texture = <Bg3ChrTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture FontTex; sampler2D Font : register(s7) = sampler_state { Texture = <FontTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Mode7MapTex; sampler2D Mode7Map : register(s8) = sampler_state { Texture = <Mode7MapTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Mode7ChrTex; sampler2D Mode7Chr : register(s9) = sampler_state { Texture = <Mode7ChrTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture SpriteTex; sampler2D Sprites : register(s10) = sampler_state { Texture = <SpriteTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture LineScrollTex; sampler2D LineScroll : register(s11) = sampler_state { Texture = <LineScrollTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture LineMode7Tex; sampler2D LineMode7 : register(s12) = sampler_state { Texture = <LineMode7Tex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture LineExtraTex; sampler2D LineExtra : register(s13) = sampler_state { Texture = <LineExtraTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture ColumnTex; sampler2D Columns : register(s14) = sampler_state { Texture = <ColumnTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture HudTex; sampler2D Hud : register(s15) = sampler_state { Texture = <HudTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

float4 LineAt(sampler2D s, float row) { return tex2D(s, float2((clamp(row, 0, 223) + 0.5) / 224.0, 0.5)); }

// Whole-number division and remainder with half a unit of margin (the GPU's division is not exact: Stage.fx)
float Quot(float x, float d) { return floor((x + 0.5) / d); }
float Rem(float x, float d) { return x - d * Quot(x, d); }

float3 Colour(float index) { return tex2D(Palette, float2((index + 0.5) / 256.0, 0.5)).rgb; }

// The colour index (0 = transparent) of tile `tile` at (x, y) in a sheet of 16 or more tiles per row.
float SheetIndex(sampler2D sheet, float2 size, float tile, float2 inTile)
{
    float perRow = Quot(size.x, 8.0);
    float2 at = float2(Rem(tile, perRow) * 8.0, Quot(tile, perRow) * 8.0) + inTile;
    return round(tex2D(sheet, (at + 0.5) / size).r * 255.0);
}

float2 Flip(float hi, float2 inTile)
{
    if (Rem(Quot(hi, 64.0), 2.0) > 0.5) inTile.x = 7.0 - inTile.x;
    if (Quot(hi, 128.0) > 0.5) inTile.y = 7.0 - inTile.y;
    return inTile;
}

// A 4-bit layer's pixel at map pixel (x, y): x outside the map is transparent (the side view's maps do not repeat), y wraps at 256;
// returns (palette index, priority 0/1), index 0 = transparent.
float2 BgPixel(sampler2D map, float2 mapSize, float x, float y)
{
    if (MapWrap > 0.5) { x = Rem(x, mapSize.x * 8.0); y = Rem(y, mapSize.y * 8.0); }
    else
    {
        y = Rem(y, 256.0);
        if (x < 0.0 || x >= mapSize.x * 8.0) return float2(0, 0);
    }
    float2 tilePos = float2(Quot(x, 8.0), Quot(y, 8.0));
    float4 e = tex2D(map, (tilePos + 0.5) / mapSize);
    float lo = round(e.r * 255.0), hi = round(e.g * 255.0);
    float tile = lo + Rem(hi, 4.0) * 256.0 + ChrBase;
    float index = SheetIndex(Chr, ChrSize, tile, Flip(hi, float2(x, y) - tilePos * 8.0));
    if (index < 0.5) return float2(0, 0);
    return float2(Rem(Quot(hi, 4.0), 8.0) * 16.0 + index, Rem(Quot(hi, 32.0), 2.0));
}

// The band tilemap ($3800-$3FFF, BandTilemap) lives where the original keeps it: in the mode-7 map texture's rows 112-127
// (r = entry low byte, g = high byte; word w at (w mod 128, 112 + w / 128)). BG1's pixel on a mode-2 band line at ring pixel
// (x, y): x wraps at 512 (64 columns in two 32-column screens), y at 256.
float2 BandPixel(float x, float y)
{
    x = Rem(x, 512.0); y = Rem(y, 256.0);
    float column = Quot(x, 8.0), tileRow = Quot(y, 8.0);
    float screen = Quot(column, 32.0);
    float word = screen * 1024.0 + tileRow * 32.0 + (column - screen * 32.0);
    float4 e = tex2D(Mode7Map, (float2(Rem(word, 128.0), 112.0 + Quot(word, 128.0)) + 0.5) / 128.0);
    float lo = round(e.r * 255.0), hi = round(e.g * 255.0);
    float tile = lo + Rem(hi, 4.0) * 256.0;
    float index = SheetIndex(Chr, ChrSize, tile, Flip(hi, float2(x - column * 8.0, y - tileRow * 8.0)));
    if (index < 0.5) return float2(0, 0);
    return float2(Rem(Quot(hi, 4.0), 8.0) * 16.0 + index, Rem(Quot(hi, 32.0), 2.0));
}

// BG3's pixel (2 bits per pixel: palette p uses colours 4p..4p+3) at map pixel (x, y), both wrapping at 256.
float2 Bg3Pixel(float x, float y)
{
    x = Rem(x, 256.0); y = Rem(y, 256.0);
    float row = Quot(y, 8.0) - Bg3FirstRow, column = Quot(x, 8.0);
    if (row < 0.0 || row >= Bg3MapSize.y || column >= Bg3MapSize.x) return float2(0, 0);
    float4 e = tex2D(Bg3Map, (float2(column, row) + 0.5) / Bg3MapSize);
    float lo = round(e.r * 255.0), hi = round(e.g * 255.0);
    float tile = lo + Rem(hi, 4.0) * 256.0;
    float2 inTile = Flip(hi, float2(x - column * 8.0, y - Quot(y, 8.0) * 8.0));
    float v = tile >= Bg3FirstTile ? SheetIndex(Bg3Chr, Bg3ChrSize, tile - Bg3FirstTile, inTile) : Rem(SheetIndex(Font, FontSize, tile, inTile), 4.0);
    if (v < 0.5) return float2(0, 0);
    return float2(Rem(Quot(hi, 4.0), 8.0) * 4.0 + v, Rem(Quot(hi, 32.0), 2.0));
}

// The mode-7 pixel (palette index, 0 = transparent) at screen x on a line whose map position at x 0 is m (LineMode7).
float Mode7Pixel(float x, float4 m)
{
    float u = floor((Mode7AC.x * x + m.y) / 256.0) + m.x, w = floor((Mode7AC.y * x + m.w) / 256.0) + m.z;
    if (u < 0.0 || w < 0.0 || u >= 1024.0 || w >= 1024.0) return 0.0;
    float2 tilePos = float2(Quot(u, 8.0), Quot(w, 8.0));
    float tile = round(tex2D(Mode7Map, (tilePos + 0.5) / 128.0).r * 255.0);
    if (tile >= Mode7Tiles) return 0.0;
    float2 inTile = float2(u, w) - tilePos * 8.0;
    float p = SheetIndex(Mode7Chr, Mode7ChrSize, tile, inTile);
    if (tile * 64.0 + inTile.y * 8.0 + inTile.x < Dissolved && Rem(p, 2.0) > 0.5) return 0.0;
    return p;
}

// M16: a layer's map coordinate at screen pixel `whole` and `within` (0-1) inside it, the scroll `s` with the blend's fraction of a pixel
// (ViewMotion): floor(s) + whole + floor(within + fraction). With a whole scroll (not blending) exactly s + whole, as before.
float Fine(float s, float whole, float within) { float si = floor(s); return si + whole + floor(within + (s - si)); }

bool Has(float mask, float bit) { return Rem(Quot(mask, bit), 2.0) > 0.5; }

// Mode 1 with BG3's high priority in front (as below), only the layers in `mask`; returns the colour and the top layer (0 BG1, 1 BG2, 2 BG3, 3 sprite, -1 backdrop)
float4 Mode1Masked(float mask, float2 b1, float2 b2, float2 b3, bool sOn, float sPri, float3 sCol, float3 back)
{
    float3 col = back; float top = -1.0;
    bool o = sOn && Has(mask, 16.0), l1 = Has(mask, 1.0), l2 = Has(mask, 2.0), l3 = Has(mask, 4.0);
    if (l3 && b3.x > 0.5 && b3.y < 0.5) { col = Colour(b3.x); top = 2.0; }
    if (o && sPri < 1.5) { col = sCol; top = 3.0; }
    if (l2 && b2.x > 0.5 && b2.y < 0.5) { col = Colour(b2.x); top = 1.0; }
    if (l1 && b1.x > 0.5 && b1.y < 0.5) { col = Colour(b1.x); top = 0.0; }
    if (o && sPri > 1.5 && sPri < 2.5) { col = sCol; top = 3.0; }
    if (l2 && b2.x > 0.5 && b2.y > 0.5) { col = Colour(b2.x); top = 1.0; }
    if (l1 && b1.x > 0.5 && b1.y > 0.5) { col = Colour(b1.x); top = 0.0; }
    if (o && sPri > 2.5) { col = sCol; top = 3.0; }
    if (l3 && b3.x > 0.5 && b3.y > 0.5) { col = Colour(b3.x); top = 2.0; }
    return float4(col, top);
}

float4 MainPS(float4 position : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR
{
    float2 p = floor(uv * float2(256.0, 224.0));
    float2 within = uv * float2(256.0, 224.0) - p;   // where in the original pixel (M16: the layers move by fractions of a pixel)
    float x = p.x, row = p.y;
    float4 scroll = LineAt(LineScroll, row);
    float4 extra = LineAt(LineExtra, row);
    float flags = round(scroll.w);
    bool mode2 = Rem(flags, 2.0) > 0.5, mode7 = Rem(Quot(flags, 2.0), 2.0) > 0.5, bg3On = Rem(Quot(flags, 4.0), 2.0) > 0.5;
    bool bg2On = Bg2Shown > 0.5 && Rem(Quot(flags, 8.0), 2.0) < 0.5, windowLine = Quot(flags, 16.0) > 0.5;

    // sprites: r = CGRAM index, g = priority x 85, a = opaque
    float4 s = tex2D(Sprites, uv);   // the sprite layer is drawn at the picture's size (GpuSpriteLayer, M16 step 3)
    bool sOn = s.a > 0.5;
    float sPri = round(s.g * 255.0 / 85.0);
    float sIndex = round(s.r * 255.0);
    float3 sCol = Colour(sIndex);
    bool sMaths = sIndex >= 192.0;   // sprite palettes 4-7 take part in colour maths, 0-3 do not (hardware rule)

    float3 col = Colour(0.0); float top = -1.0;   // top: 0 BG1, 1 BG2, 2 BG3, 3 sprite, -1 backdrop
    if (mode7)
    {
        // mode 7, back to front: backdrop, S0, BG1, S1, S2, S3 (main screen BG1 and sprites, $212C = $11)
        float m = Mode7Pixel(x, LineAt(LineMode7, row));
        if (sOn && sPri < 0.5) { col = sCol; top = 3.0; }
        if (m > 0.5) { col = Colour(m); top = 0.0; }
        if (sOn && sPri > 0.5) { col = sCol; top = 3.0; }
    }
    else
    {
        float v1 = scroll.y;   // the line's map y (with the blend's fraction: Fine below)
        if (mode2)
        {
            // BG mode 2: screen tile columns 1-32 take their vertical scroll from BG3's row of offsets (bit 13 set: the offset applies)
            float column = Quot(Fine(extra.a, x, within.x), 8.0);   // the tile column BG1 is sampled in (M16: with the blend's fraction, as the layer)
            float4 offset = tex2D(Columns, float2((Rem(column - 1.0, 32.0) + 0.5) / 32.0, 0.5));
            if (column >= 1.0 && offset.x > 0.5) v1 = offset.y + 1.0 + row;
        }
        float2 b1 = Bg1Shown < 0.5 && !mode2 ? float2(0, 0) : mode2 ? BandPixel(Fine(scroll.x + BandXOffset, x, within.x), Fine(v1, 0.0, within.y)) : BgPixel(Bg1Map, Bg1MapSize, Fine(scroll.x, x, within.x), Fine(v1, 0.0, within.y));
        float2 b2 = bg2On ? BgPixel(Bg2Map, Bg2MapSize, Fine(Bg2Pos.x, x, within.x), Fine(Bg2Pos.y, row, within.y)) : float2(0, 0);
        float2 b3 = bg3On ? Bg3Pixel(Fine(scroll.z, x, within.x), 1.0 + row) : float2(0, 0);
        if (mode2)
        {
            // mode 2, back to front: backdrop, BG2.0, S0, BG1.0, S1, BG2.1, S2, BG1.1, S3
            if (b2.x > 0.5 && b2.y < 0.5) { col = Colour(b2.x); top = 1.0; }
            if (sOn && sPri < 0.5) { col = sCol; top = 3.0; }
            if (b1.x > 0.5 && b1.y < 0.5) { col = Colour(b1.x); top = 0.0; }
            if (sOn && sPri > 0.5 && sPri < 1.5) { col = sCol; top = 3.0; }
            if (b2.x > 0.5 && b2.y > 0.5) { col = Colour(b2.x); top = 1.0; }
            if (sOn && sPri > 1.5 && sPri < 2.5) { col = sCol; top = 3.0; }
            if (b1.x > 0.5 && b1.y > 0.5) { col = Colour(b1.x); top = 0.0; }
            if (sOn && sPri > 2.5) { col = sCol; top = 3.0; }
        }
        else
        {
            // mode 1 with BG3's high priority in front, back to front: backdrop, BG3.0, S0, S1, BG2.0, BG1.0, S2, BG2.1, BG1.1, S3, BG3.1
            if (b3.x > 0.5 && b3.y < 0.5) { col = Colour(b3.x); top = 2.0; }
            if (sOn && sPri < 1.5) { col = sCol; top = 3.0; }
            if (b2.x > 0.5 && b2.y < 0.5) { col = Colour(b2.x); top = 1.0; }
            if (b1.x > 0.5 && b1.y < 0.5) { col = Colour(b1.x); top = 0.0; }
            if (sOn && sPri > 1.5 && sPri < 2.5) { col = sCol; top = 3.0; }
            if (b2.x > 0.5 && b2.y > 0.5) { col = Colour(b2.x); top = 1.0; }
            if (b1.x > 0.5 && b1.y > 0.5) { col = Colour(b1.x); top = 0.0; }
            if (sOn && sPri > 2.5) { col = sCol; top = 3.0; }
            if (b3.x > 0.5 && b3.y > 0.5) { col = Colour(b3.x); top = 2.0; }
        }
        if (MainMask > 0.5 && !mode2)   // stage 6: the main screen, and the sub screen (black backdrop: $2132 = $E0) added where $2131 says
        {
            float4 m = Mode1Masked(MainMask, b1, b2, b3, sOn, sPri, sCol, Colour(0.0));
            col = m.rgb; top = m.w;
            float bit = top < -0.5 ? 32.0 : top < 0.5 ? 1.0 : top < 1.5 ? 2.0 : top < 2.5 ? 4.0 : 16.0;
            if (SubMask > 0.5 && Has(MathMask, bit) && (abs(top - 3.0) > 0.5 || sMaths))
                col = min(1.0, col + Mode1Masked(SubMask, b1, b2, b3, sOn, sPri, sCol, float3(0, 0, 0)).rgb);
        }
    }

    // the HUD: BG3's map rows 0-3, its tiles with priority (in front of the sprites too)
    if (HudShown > 0.5 && row < 32.0)
    {
        float4 h = tex2D(Hud, (p + 0.5) / float2(256.0, 32.0));
        if (h.a > 0.5) { col = h.rgb; top = 2.0; }
    }

    // colour maths, in 5-bit steps and saturating: the gradient on its layer where that layer is in front, the boss's white flash
    // on every line (not on sprites with palettes 0-3; the screenshot at 41,400 shows the HUD and the walls white too); then the brightness
    float3 c5 = round(col * 31.0);
    if (!mode7 && !windowLine && abs(top - GradientLayer) < 0.5) c5 = min(31.0, c5 + extra.rgb);
    bool spriteFront = abs(top - 3.0) < 0.5;
    // the colour window (a pixel inside window 1 or 2, edges inclusive) adds the fixed colour the same way
    bool inWindow = windowLine && ((x >= extra.r && x <= extra.g) || (x >= extra.b && x <= extra.a));
    if (!spriteFront || (sOn && sMaths))
    {
        c5 = min(31.0, c5 + White);
        if (inWindow) c5 = min(31.0, c5 + Glow);
    }
    if (top < 1.5 && !inWindow) c5 = max(0.0, c5 - Subtract);
    if (inWindow && (top < 1.5 || (BandSprites > 0.5 && spriteFront && sMaths))) c5 = min(31.0, c5 + BandAdd);   // stage 6's laser band (BG1, BG2 and the backdrop) and flash band (the sprites too)
    c5 = floor(c5 * Brightness);
    return float4(c5 / 31.0, 1.0);
}

technique SideView
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
