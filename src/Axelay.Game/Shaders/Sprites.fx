// Sprites.fx: the hardware sprites as quads (M16 step 3, GpuSpriteLayer). SpriteBatch draws one quad per sprite (twice where it
// wraps below the picture's last line) from a 16x16 dummy texture with the source rectangle (0, 0, size, size), flipped by
// SpriteEffects, so uv x 16 is the sprite's own pixel already flipped. The vertex colour carries the sprite's fields:
//   r = tile & 15 (the tile's column in the page), g = tile >> 4 (its row, 0-31), b = palette + 8 x priority + 32 x large.
// Output as SpriteLayer paints it: r = CGRAM index (128 + 16 x palette + colour), g = priority x 85, a = 1; colour 0 is discarded.
// Drawn in reverse buffer order with opaque blending, so the first sprite in the buffer ends on top and wins the pixel.

#if OPENGL
#define PS_SHADERMODEL ps_3_0
#else
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

// s0 is SpriteBatch's dummy texture
texture PageTex; sampler2D Page : register(s1) = sampler_state { Texture = <PageTex>; MinFilter = Point; MagFilter = Point; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

float Quot(float x, float d) { return floor((x + 0.5) / d); }
float Rem(float x, float d) { return x - d * Quot(x, d); }

float4 MainPS(float4 position : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR
{
    float3 f = round(color.rgb * 255.0);
    float flags = f.b;
    float large = Quot(flags, 32.0);
    float priority = Rem(Quot(flags, 8.0), 4.0);
    float palette = Rem(flags, 8.0);
    float size = large > 0.5 ? 16.0 : 8.0;
    float2 at = clamp(floor(uv * 16.0), 0.0, size - 1.0);
    float column = Rem(f.r + Quot(at.x, 8.0), 16.0);
    float tileRow = Rem(f.g + Quot(at.y, 8.0), 32.0);
    float2 texel = float2(column * 8.0 + Rem(at.x, 8.0), tileRow * 8.0 + Rem(at.y, 8.0));
    float index = round(tex2D(Page, (texel + 0.5) / float2(128.0, 256.0)).r * 255.0);
    clip(index - 0.5);
    return float4((128.0 + palette * 16.0 + index) / 255.0, priority * 85.0 / 255.0, 0.0, 1.0);
}

technique Sprites
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
