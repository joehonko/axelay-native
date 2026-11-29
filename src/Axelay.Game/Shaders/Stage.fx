// Stage.fx: the stage backdrop drawn from the pack (M2; grown from the Spike A prototype tools/prototypes/bend-gpu/Bend.fx).
// Inputs: per layer a map texture of SNES tilemap entries (one texel per 8x8 tile: r = entry low byte, g = high byte),
// the BG tile sheet (r = colour index 0-15), the palette (256x1), and 224x1 line tables filled each frame from the Core's
// frame view: LineMapY (pack map pixel row per line for BG1 in rg, BG2 in ba, 16 bits each), LineMisc (r: BG1 shown,
// g: BG2 shown, ba: BG1 horizontal scroll), LineBackdrop (colour 0 per line), LineFixed (colour added by colour maths).
// Smooth = 0: one table entry per original line (reference mode, what the console does). Smooth = 1: the map rows and
// colours are interpolated between line centres, so a high-resolution picture gets a continuous ground plane.

#if OPENGL
#define PS_SHADERMODEL ps_3_0
#else
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float Smooth;
float Brightness;       // n / 15, n = screen brightness 0..15
float2 Bg1MapSize;      // in tiles
float2 Bg2MapSize;
float Bg2HScroll;         // BG2's horizontal scroll, added to the per-line value of LineBg2HTex (rg: 16 bits; zero except on stage 5, whose lava wave moves it per line)
float Bg1Maths;         // 1: the fixed colour is added to BG1 too; 0 during the final boss ($2131 = $22: BG2 and backdrop only, $00:94CC)
float BackdropMaths = 1;  // 0: colour maths does not reach the backdrop (stage 3: colorMathEnabled 19, stage 1: 51)
float SubtractMaths;    // 1: colour maths subtracts the fixed colour ($2131 bit 7; stage 5's haze darkens the horizon)
float Bg1Sub;           // 1: BG1 on the sub screen, not the main (request $14, the mid-boss fading: $212C = $12, $212D = $05, $00:8E9F):
                        // where BG1 is opaque its colour is added instead of the fixed colour
float Bg2Sub;           // 1: BG2 on the sub screen, added onto BG1 (the stage 3 boss's first fade: $212C = $11, $212D = $02)
float SubFirstRow;      // Bg1Sub and Bg2Sub apply from this picture row down (the stage 3 boss's interrupt at line 64)
float SubBackdrop;      // 1: the sub screen reaches the backdrop on those rows ($2131 = $31, $32)
float SpriteMaths;      // 1: colour maths reaches sprites of palettes 4-7 (stage 3's $2131 bit 4)
float MosaicSize = 1;   // BG1's mosaic in pixels ($2106, the stage 3 boss being hit)
float2 ChrSize;         // tile sheet size in pixels (16 tiles per row)
float SpriteFirstRow;   // sprites are switched off above this picture row (main screen $212C, set by the interrupt)

// s0 is left free: SpriteBatch binds the texture it draws (a 1x1 white) there, which hid the BG1 map until M4 step 7d
texture Bg1MapTex; sampler2D Bg1Map : register(s9) = sampler_state { Texture = <Bg1MapTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Bg2MapTex; sampler2D Bg2Map : register(s1) = sampler_state { Texture = <Bg2MapTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture ChrTex; sampler2D Chr : register(s2) = sampler_state { Texture = <ChrTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture PaletteTex; sampler2D Palette : register(s3) = sampler_state { Texture = <PaletteTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture LineMapYTex; sampler2D LineMapY : register(s4) = sampler_state { Texture = <LineMapYTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture LineMiscTex; sampler2D LineMisc : register(s5) = sampler_state { Texture = <LineMiscTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture LineBackdropTex; sampler2D LineBackdrop : register(s6) = sampler_state { Texture = <LineBackdropTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture LineFixedTex; sampler2D LineFixed : register(s7) = sampler_state { Texture = <LineFixedTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture SpriteTex; sampler2D Sprites : register(s8) = sampler_state { Texture = <SpriteTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture LineBg2HTex; sampler2D LineBg2H : register(s10) = sampler_state { Texture = <LineBg2HTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
// M16: the blend offsets per line (ViewMotion), original pixels: BG1 x, y, BG2 x, y (all 0 when not blending: the picture is exactly the step's)
texture LineMotionTex; sampler2D LineMotion : register(s11) = sampler_state { Texture = <LineMotionTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

float4 LineAt(sampler2D s, float row)
{
    return tex2D(s, float2((clamp(row, 0, 223) + 0.5) / 224.0, 0.5));
}

float Word(float2 b) { return round(b.x * 255.0) + round(b.y * 255.0) * 256.0; }
float SignedWord(float2 b) { float w = Word(b); return w >= 32768.0 ? w - 65536.0 : w; }

// Whole-number division and remainder for whole-number x and d. The GPU's division is not exact (on the user's machine 256 / 256
// came out just below 1, M4 step 12): floor(x / d) then drops a step at exact multiples, and a layer's wrap read one tile past
// the map's edge (a one-pixel line in native mode). Half a unit of margin keeps the result exact.
float Quot(float x, float d) { return floor((x + 0.5) / d); }
float2 Quot(float2 x, float2 d) { return floor((x + 0.5) / d); }
float Rem(float x, float d) { return x - d * Quot(x, d); }

// One layer pixel at map pixel (x, y): rgb, a = 0 transparent, 0.5 priority 0, 1 priority 1.
float4 LayerPixel(sampler2D map, float2 mapSize, float2 pos)
{
    float2 sizePx = mapSize * 8.0;
    pos = floor(pos);
    pos = pos - sizePx * Quot(pos, sizePx);                         // wrap
    float2 tilePos = Quot(pos, float2(8.0, 8.0));
    float4 e = tex2D(map, (tilePos + 0.5) / mapSize);
    float lo = round(e.r * 255.0), hi = round(e.g * 255.0);
    float tile = lo + Rem(hi, 4.0) * 256.0;
    float pal = Rem(Quot(hi, 4.0), 8.0);
    float pri = Rem(Quot(hi, 32.0), 2.0);
    float fx = Rem(Quot(hi, 64.0), 2.0);
    float fy = Quot(hi, 128.0);
    float2 inTile = pos - tilePos * 8.0;
    if (fx > 0.5) inTile.x = 7.0 - inTile.x;
    if (fy > 0.5) inTile.y = 7.0 - inTile.y;
    float2 chrPos = float2(Rem(tile, 16.0) * 8.0, Quot(tile, 16.0) * 8.0) + inTile;
    float index = round(tex2D(Chr, (chrPos + 0.5) / ChrSize).r * 255.0);
    if (index < 0.5) return float4(0, 0, 0, 0);
    float3 rgb = tex2D(Palette, float2((pal * 16.0 + index + 0.5) / 256.0, 0.5)).rgb;
    return float4(rgb, pri > 0.5 ? 1.0 : 0.5);
}

float4 MainPS(float4 position : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR
{
    float2 p = uv * float2(256.0, 224.0);     // original picture coordinates, continuous
    float row = floor(p.y);
    if (Smooth < 0.5) p = floor(p) + 0.5;      // reference: one sample per original pixel

    float y1, y2; float3 backdrop, fixedCol;
    float4 m0 = LineAt(LineMapY, row);
    if (Smooth < 0.5)
    {
        y1 = Word(m0.rg); y2 = Word(m0.ba);
        backdrop = LineAt(LineBackdrop, row).rgb; fixedCol = LineAt(LineFixed, row).rgb;
    }
    else
    {
        // interpolate between line centres; the map row advances smoothly down the plane
        float t = p.y - 0.5; float l0 = floor(t); float f = t - l0;
        float4 a = LineAt(LineMapY, l0), b = LineAt(LineMapY, l0 + 1);
        float a1 = Word(a.rg), b1 = Word(b.rg), a2 = Word(a.ba), b2 = Word(b.ba);
        // do not blend across a jump (sky border, the stale row on line 32): use the nearer line then
        y1 = abs(b1 - a1) < 24.0 ? lerp(a1, b1, f) : (f < 0.5 ? a1 : b1);
        y2 = abs(b2 - a2) < 24.0 ? lerp(a2, b2, f) : (f < 0.5 ? a2 : b2);
        y1 += 0.5; y2 += 0.5;
        backdrop = lerp(LineAt(LineBackdrop, l0).rgb, LineAt(LineBackdrop, l0 + 1).rgb, f);
        fixedCol = lerp(LineAt(LineFixed, l0).rgb, LineAt(LineFixed, l0 + 1).rgb, f);
    }
    float4 misc = LineAt(LineMisc, row);
    bool bg1On = misc.r > 0.5, bg2On = misc.g > 0.5;
    float h1 = Word(misc.ba);

    float4 motion = LineAt(LineMotion, row);
    float2 pos1 = float2(p.x + h1 + motion.x, y1 + motion.y);
    if (MosaicSize > 1.5)
    {
        // the block's top-left pixel, with its line's scroll
        float rowBlock = row - Rem(row, MosaicSize);
        float4 mb = LineAt(LineMapY, rowBlock);
        float xp = floor(p.x);
        pos1 = float2(xp - Rem(xp, MosaicSize) + Word(LineAt(LineMisc, rowBlock).ba), Word(mb.rg));
    }
    float4 c1 = bg1On ? LayerPixel(Bg1Map, Bg1MapSize, pos1) : float4(0, 0, 0, 0);
    float3 sub = fixedCol;
    bool subRow = row >= SubFirstRow;
    if (Bg1Sub > 0.5 && subRow) { if (c1.a > 0.1) sub = c1.rgb; c1 = float4(0, 0, 0, 0); }
    float hWave = SignedWord(LineAt(LineBg2H, row).rg);
    if (Smooth > 0.5) { float t = p.y - 0.5; float l0 = floor(t); hWave = lerp(SignedWord(LineAt(LineBg2H, l0).rg), SignedWord(LineAt(LineBg2H, l0 + 1).rg), t - l0); }
    float4 c2 = bg2On ? LayerPixel(Bg2Map, Bg2MapSize, float2(p.x + Bg2HScroll + hWave + motion.z, y2 + motion.w)) : float4(0, 0, 0, 0);
    if (Bg2Sub > 0.5 && subRow) { if (c2.a > 0.1) sub = c2.rgb; c2 = float4(0, 0, 0, 0); }

    // sprites: one texel per picture pixel (GpuSpriteLayer; whole original pixels until sprites get offsets): r = CGRAM index, g = priority x 85, a = opaque
    float4 s = tex2D(Sprites, uv);   // the sprite layer is drawn at the picture's size (GpuSpriteLayer, M16 step 3)
    bool sOn = s.a > 0.5 && row >= SpriteFirstRow;
    float sPri = round(s.g * 255.0 / 85.0);
    float3 sCol = tex2D(Palette, float2((round(s.r * 255.0) + 0.5) / 256.0, 0.5)).rgb;

    // mode 1, painted back to front: backdrop, S0, S1, BG2.0, BG1.0, S2, BG2.1, BG1.1, S3 (BG3 comes with the HUD)
    float3 col = backdrop; bool maths = BackdropMaths > 0.5 || (SubBackdrop > 0.5 && subRow);
    bool sMaths = SpriteMaths > 0.5 && round(s.r * 255.0) >= 192.0;
    if (sOn && sPri < 1.5) { col = sCol; maths = sMaths; }
    if (c2.a > 0.1 && c2.a < 0.75) { col = c2.rgb; maths = true; }
    if (c1.a > 0.1 && c1.a < 0.75) { col = c1.rgb; maths = Bg1Maths > 0.5; }
    if (sOn && sPri > 1.5 && sPri < 2.5) { col = sCol; maths = sMaths; }
    if (c2.a > 0.75) { col = c2.rgb; maths = true; }
    if (c1.a > 0.75) { col = c1.rgb; maths = Bg1Maths > 0.5; }
    if (sOn && sPri > 2.5) { col = sCol; maths = sMaths; }

    // colour maths: add the sub screen (the fixed colour, or BG1 with Bg1Sub; saturating) to BG1 (unless Bg1Maths is 0), BG2 and the
    // backdrop (not sprites), then brightness, in 5-bit steps
    float3 c5 = round(col * 31.0);
    if (maths) c5 = SubtractMaths > 0.5 ? max(0.0, c5 - round(sub * 31.0)) : min(31.0, c5 + round(sub * 31.0));
    c5 = floor(c5 * Brightness);
    return float4(c5 / 31.0, 1.0);
}

technique Stage
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
