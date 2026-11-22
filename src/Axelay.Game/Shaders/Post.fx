// Post.fx: display filters over the composed frame (M9 step 3). The game's picture is drawn into a 4x target first (1024 x 896) and
// this pass draws it to the window. Each filter is a switch, so a mix is one setting. All work in the picture's own coordinates
// (256 x 224 source pixels), with the window's size of the picture as OutSize.

#if OPENGL
#define PS_SHADERMODEL ps_3_0
#else
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float2 SrcSize;     // 256 x 224
float2 OutSize;     // the picture's size in window pixels
float2 TexelSize;   // 1 / target size
float UseSharp, UseScan, UseMask, UseBloom, UseGrade;

texture SrcTex;
sampler2D Src : register(s0) = sampler_state { Texture = <SrcTex>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

float3 Fetch(float2 uv) { return tex2D(Src, uv).rgb; }

float4 MainPS(float4 pos : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR
{
    float2 p = uv * SrcSize;
    float s = OutSize.y / SrcSize.y;                    // window pixels per source pixel
    float2 q = p;
    if (UseSharp > 0.5)
    {
        // sharp bilinear: each source pixel stays flat, only a one-window-pixel ramp at its edges is blended
        float range = 0.5 - 0.5 / max(s, 1.0);
        float2 d = frac(p) - 0.5;
        q = floor(p) + (d - clamp(d, -range, range)) * max(s, 1.0) + 0.5;
    }
    float2 suv = q / SrcSize;
    float3 c = Fetch(suv);

    if (UseBloom > 0.5)
    {
        // soft bloom: the bright part of a ring of taps (1.5 and 3.5 source pixels out), added back softly
        float3 acc = 0;
        for (int i = 0; i < 8; i++)
        {
            float a = 0.7853982 * i;
            float2 dir = float2(cos(a), sin(a)) / SrcSize;
            acc += max(Fetch(suv + dir * 1.5) - 0.55, 0.0) + max(Fetch(suv + dir * 3.5) - 0.55, 0.0);
        }
        c += acc * 0.09;
    }
    if (UseScan > 0.5)
    {
        // one dark gap per source line, fading out when the picture is too small to show it
        float strength = saturate((s - 1.5) / 1.5) * 0.4;
        float dist = abs(frac(p.y) - 0.5) * 2.0;
        c *= (1.0 - strength * dist * dist) * (1.0 + strength * 0.3);
    }
    if (UseMask > 0.5)
    {
        // aperture grille: window pixels in threes take red, green, blue
        float strength = saturate((s - 2.0) / 2.0) * 0.35;
        float3 m = float3(1.0 - strength, 1.0 - strength, 1.0 - strength);
        float x = floor(uv.x * OutSize.x);
        float k = x - 3.0 * floor(x / 3.0);
        if (k < 0.5) m.r = 1.0; else if (k < 1.5) m.g = 1.0; else m.b = 1.0;
        c *= m * (1.0 + strength * 0.5);
    }
    if (UseGrade > 0.5)
    {
        // slight grade: a touch more colour and contrast, a warm tint in the lights
        float l = dot(c, float3(0.299, 0.587, 0.114));
        c = lerp(l.xxx, c, 1.12);
        c = (c - 0.5) * 1.05 + 0.5;
        c *= float3(1.02, 1.0, 0.97);
    }
    return float4(saturate(c), 1.0);
}

technique Post
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};
