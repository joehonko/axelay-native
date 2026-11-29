// Flooded.fx: stage 4's picture (M5 step 12s; docs/stage4-findings.md sections 3, 9 and 14). The console's split: BG3 alone on the main
// screen (the HUD, the water) and BG1, BG2 and the sprites on the sub screen, the two added in 5-bit channels. Inputs: BG1's tilemap as
// video memory holds it (64 x 64 texels: r = entry low byte, g = high byte), BG2's map, the BG tile sheet (r = colour index), BG3's map
// (32 x 64) with the water's tiles, the palette, the sprite layer, the HUD, and a 224 x 1 float table filled each frame from the frame view:
//   LineScroll: x = BG1's tilemap x at screen x 0, y = BG1's tilemap y, z = BG2's map x at screen x 0 (the ripple), w = flags (1 BG1 shown,
//               2 BG3's water and the colour maths on all layers: from the interrupt at line 24)
// One sample per original pixel at any size.

#if OPENGL
#define PS_SHADERMODEL ps_3_0
#else
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float Brightness;       // n / 15
float2 Bg2MapSize;      // in tiles
float Bg2Repeat;        // BG2's map x wraps here (pixels): its columns repeat
float Bg2V;             // BG2's vertical scroll + 1
float Bg3V;             // BG3's vertical scroll + 1 (the camera)
float2 ChrSize;         // BG tile sheet size in pixels (16 tiles per row)
float2 Bg3ChrSize;
float Bg3FirstTile;     // BG3's sheet holds the tiles from here on; lower tiles are empty below the HUD
float HudShown;         // 1: the HUD (HudTex, 256x32, BG3's rows 0-3) is drawn

// s0 is left free: SpriteBatch binds the texture it draws there (Stage.fx)
texture Bg1MapTex; sampler2D Bg1Map : register(s1) = sampler_state { Texture = <Bg1MapTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Bg2MapTex; sampler2D Bg2Map : register(s2) = sampler_state { Texture = <Bg2MapTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture ChrTex; sampler2D Chr : register(s3) = sampler_state { Texture = <ChrTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture PaletteTex; sampler2D Palette : register(s4) = sampler_state { Texture = <PaletteTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Bg3MapTex; sampler2D Bg3Map : register(s5) = sampler_state { Texture = <Bg3MapTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture Bg3ChrTex; sampler2D Bg3Chr : register(s6) = sampler_state { Texture = <Bg3ChrTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture SpriteTex; sampler2D Sprites : register(s7) = sampler_state { Texture = <SpriteTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture LineScrollTex; sampler2D LineScroll : register(s8) = sampler_state { Texture = <LineScrollTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture HudTex; sampler2D Hud : register(s9) = sampler_state { Texture = <HudTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

// Whole-number division and remainder with half a unit of margin (the GPU's division is not exact: Stage.fx)
float Quot(float x, float d) { return floor((x + 0.5) / d); }
float Rem(float x, float d) { return x - d * Quot(x, d); }

float3 Colour(float index) { return tex2D(Palette, float2((index + 0.5) / 256.0, 0.5)).rgb; }

float2 Flip(float hi, float2 inTile)
{
    if (Rem(Quot(hi, 64.0), 2.0) > 0.5) inTile.x = 7.0 - inTile.x;
    if (Quot(hi, 128.0) > 0.5) inTile.y = 7.0 - inTile.y;
    return inTile;
}

// A 4-bit layer's pixel at map pixel (x, y) of a tilemap of mapSize tiles (both wrapping): (palette index, priority 0/1), index 0 = transparent.
float2 BgPixel(sampler2D map, float2 mapSize, float x, float y)
{
    x = Rem(x, mapSize.x * 8.0); y = Rem(y, mapSize.y * 8.0);
    float2 tilePos = float2(Quot(x, 8.0), Quot(y, 8.0));
    float4 e = tex2D(map, (tilePos + 0.5) / mapSize);
    float lo = round(e.r * 255.0), hi = round(e.g * 255.0);
    float tile = lo + Rem(hi, 4.0) * 256.0;
    float2 at = float2(Rem(tile, 16.0) * 8.0, Quot(tile, 16.0) * 8.0) + Flip(hi, float2(x, y) - tilePos * 8.0);
    float index = round(tex2D(Chr, (at + 0.5) / ChrSize).r * 255.0);
    if (index < 0.5) return float2(0, 0);
    return float2(Rem(Quot(hi, 4.0), 8.0) * 16.0 + index, Rem(Quot(hi, 32.0), 2.0));
}

// BG3's colour index (2 bits per pixel: palette p uses colours 4p..4p+3; 0 = none) at screen x, map y: 32 columns, 64 rows.
float WaterIndex(float x, float y)
{
    y = Rem(y, 512.0);
    float2 tilePos = float2(Quot(x, 8.0), Quot(y, 8.0));
    float4 e = tex2D(Bg3Map, (tilePos + 0.5) / float2(32.0, 64.0));
    float lo = round(e.r * 255.0), hi = round(e.g * 255.0);
    float tile = lo + Rem(hi, 4.0) * 256.0 - Bg3FirstTile;
    if (tile < 0.0) return 0.0;
    float2 at = float2(Rem(tile, 16.0) * 8.0, Quot(tile, 16.0) * 8.0) + Flip(hi, float2(x, y) - tilePos * 8.0);
    float v = round(tex2D(Bg3Chr, (at + 0.5) / Bg3ChrSize).r * 255.0);
    if (v < 0.5) return 0.0;
    return Rem(Quot(hi, 4.0), 8.0) * 4.0 + v;
}

// M16: a layer's map coordinate with the blend's fraction of a pixel (SideView.fx): exactly s + whole for a whole scroll
float Fine(float s, float whole, float within) { float si = floor(s); return si + whole + floor(within + (s - si)); }

float4 MainPS(float4 position : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR
{
    float2 p = floor(uv * float2(256.0, 224.0));
    float2 within = uv * float2(256.0, 224.0) - p;
    float x = p.x, row = p.y;
    float4 scroll = tex2D(LineScroll, float2((row + 0.5) / 224.0, 0.5));
    float flags = round(scroll.w);
    bool bg1On = Rem(flags, 2.0) > 0.5, water = Quot(flags, 2.0) > 0.5;

    // sprites: r = CGRAM index, g = priority x 85, a = opaque
    float4 s = tex2D(Sprites, uv);   // the sprite layer is drawn at the picture's size (GpuSpriteLayer, M16 step 3)
    bool sOn = s.a > 0.5;
    float sPri = round(s.g * 255.0 / 85.0);
    float3 sCol = Colour(round(s.r * 255.0));

    // the sub screen, back to front: (black), S0, S1, BG2.0, BG1.0, S2, BG2.1, BG1.1, S3
    float2 b1 = bg1On ? BgPixel(Bg1Map, float2(64.0, 64.0), Fine(scroll.x, x, within.x), Fine(scroll.y, 0.0, within.y)) : float2(0, 0);
    float2 b2 = BgPixel(Bg2Map, Bg2MapSize, Rem(Fine(scroll.z, x, within.x), Bg2Repeat), Fine(Bg2V, row, within.y));
    float3 sub = float3(0, 0, 0);
    if (sOn && sPri < 1.5) sub = sCol;
    if (b2.x > 0.5 && b2.y < 0.5) sub = Colour(b2.x);
    if (b1.x > 0.5 && b1.y < 0.5) sub = Colour(b1.x);
    if (sOn && sPri > 1.5 && sPri < 2.5) sub = sCol;
    if (b2.x > 0.5 && b2.y > 0.5) sub = Colour(b2.x);
    if (b1.x > 0.5 && b1.y > 0.5) sub = Colour(b1.x);
    if (sOn && sPri > 2.5) sub = sCol;

    // the main screen: BG3 or colour 0, added onto the sub screen; on the HUD's lines the HUD's own pixels are not added ($2131 = $20)
    float w = water ? WaterIndex(x, Fine(Bg3V, row, within.y)) : 0.0;
    float3 c5 = min(31.0, round(Colour(w) * 31.0) + round(sub * 31.0));
    if (HudShown > 0.5 && row < 31.0)
    {
        float4 h = tex2D(Hud, (float2(x, row + 1.0) + 0.5) / float2(256.0, 32.0));   // BG3's vertical scroll is 0 here ($00:95FF), a line above the other stages' HUD
        if (h.a > 0.5) c5 = round(h.rgb * 31.0);
    }
    c5 = floor(c5 * Brightness);
    return float4(c5 / 31.0, 1.0);
}

technique Flooded
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
