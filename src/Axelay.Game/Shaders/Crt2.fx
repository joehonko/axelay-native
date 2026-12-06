// Crt2.fx: the CRT look v2 (M11). Own shader from the ideas (beam that widens with brightness, aperture grille, tube curvature);
// no code copied. Works in the picture's own coordinates (256 x 224 source pixels), OutSize is the picture's size in window pixels.
// Tier 0 = light (beam profile, mask, grade); tier 1 = heavy (adds curvature and vignette). Later steps add halation, smear, decay.

#if OPENGL
#define PS_SHADERMODEL ps_3_0
#else
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float2 SrcSize;     // 256 x 224
float2 OutSize;     // the picture's size in window pixels
float Heavy;        // 0 light, 1 heavy
float Flicker;      // heavy: 0 or 1, which source rows are dimmer this draw (interlace-style); -1 = off (light)
float HalAmount;   // how much of the blurred glow is added back
float2 TexelSize;   // for the bright and blur passes: one texel of the texture they read
float2 BlurDir;     // (1, 0) or (0, 1)

texture SrcTex;
sampler2D Src : register(s0) = sampler_state { Texture = <SrcTex>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture HalTex;
sampler2D Hal : register(s1) = sampler_state { Texture = <HalTex>; MinFilter = Linear; MagFilter = Linear; MipFilter = Point; AddressU = Clamp; AddressV = Clamp; };

float3 Fetch(float2 uv) { return tex2D(Src, uv).rgb; }

// halation chain, pass 1: the bright part of the picture at low resolution (four taps per texel so thin lines are not lost)
float4 BrightPS(float4 pos : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR
{
    float2 o = TexelSize * 0.25;
    float3 c = (Fetch(uv + float2(-o.x, -o.y)) + Fetch(uv + float2(o.x, -o.y)) + Fetch(uv + float2(-o.x, o.y)) + Fetch(uv + float2(o.x, o.y))) * 0.25;
    float l = max(c.r, max(c.g, c.b));
    return float4(c * smoothstep(0.2, 0.8, l), 1.0);
}

// phosphor decay (heavy only): the new frame, or what is left of the last one where that is brighter. HalTex holds the last one here.
float Decay;        // what is left of the last frame after this draw's time
float4 PersistPS(float4 pos : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR
{
    return float4(max(Fetch(uv), tex2D(Hal, uv).rgb * Decay), 1.0);
}

// passes 2 and 3: a nine-tap gaussian along BlurDir (two texels per step: the glow is wide on purpose)
float4 BlurPS(float4 pos : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR
{
    float2 st = BlurDir * TexelSize * 2.0;
    float3 c = Fetch(uv) * 0.2270;
    c += (Fetch(uv + st) + Fetch(uv - st)) * 0.1945;
    c += (Fetch(uv + st * 2.0) + Fetch(uv - st * 2.0)) * 0.1216;
    c += (Fetch(uv + st * 3.0) + Fetch(uv - st * 3.0)) * 0.0540;
    c += (Fetch(uv + st * 4.0) + Fetch(uv - st * 4.0)) * 0.0162;
    return float4(c, 1.0);
}

float4 MainPS(float4 pos : SV_POSITION, float4 color : COLOR0, float2 uv : TEXCOORD0) : COLOR
{
    float vig = 1.0;
    float conv = 0.0;                                      // red/blue convergence error in source pixels (heavy)
    if (Heavy > 0.5)
    {
        // tube curvature: push the picture out towards the edges, black outside the rounded corners
        float2 c2 = uv * 2.0 - 1.0;
        c2 *= 1.0 + 0.06 * (c2.yx * c2.yx);               // x grows with y squared and the other way round
        uv = c2 * 0.5 + 0.5;
        float2 q = abs(c2) - (1.0 - 0.10);                // rounded-box distance, corner radius 0.10
        float dist = length(max(q, 0.0)) - 0.10;
        float corner = 1.0 - smoothstep(0.0, 0.02, dist);
        if (corner <= 0.0) return float4(0, 0, 0, 1);
        float edge = smoothstep(0.0, 0.12, -dist);        // dark rim just inside the glass edge
        vig = corner * lerp(0.75, 1.0, edge) * (1.0 - 0.18 * dot(c2, c2));
        conv = c2.x * 0.45;                               // grows towards the left and right edges
    }

    float2 p = uv * SrcSize;
    float s = OutSize.y / SrcSize.y;                       // window pixels per source line

    // horizontally: sharp-bilinear style flat pixels with a short ramp; vertically: the beam's own profile
    float range = 0.5 - 0.5 / max(OutSize.x / SrcSize.x, 1.0);
    float dx = frac(p.x) - 0.5;
    float x = floor(p.x) + (dx - clamp(dx, -range, range)) * max(OutSize.x / SrcSize.x, 1.0) + 0.5;
    float line0 = floor(p.y) + 0.5;
    float3 c = Fetch(float2(x, line0) / SrcSize);
    if (Heavy > 0.5)
    {
        // convergence error: the red and blue guns land a little off the green one, more so towards the sides
        c.r = Fetch(float2(x + conv, line0) / SrcSize).r;
        c.b = Fetch(float2(x - conv, line0) / SrcSize).b;
        // signal smear: the beam's colour lags a little behind the signal, so each pixel takes some of the ones to its left
        c = c * 0.66 + Fetch(float2(x - 0.5, line0) / SrcSize) * 0.20 + Fetch(float2(x - 1.0, line0) / SrcSize) * 0.14;
    }

    // beam: gaussian across the line, wider for bright pixels so lights fill the gap and darks leave it (narrower beam on heavy: deeper gaps)
    float lum = max(c.r, max(c.g, c.b));
    float sigma = lerp(lerp(0.20, 0.15, Heavy), lerp(0.42, 0.33, Heavy), lum);
    float d = frac(p.y) - 0.5;
    float beam = exp(-0.5 * d * d / (sigma * sigma));
    float strength = saturate((s - 1.5) / 1.5);
    c *= lerp(1.0, beam * lerp(1.25, 1.6, Heavy), strength);

    // aperture grille: window pixels in threes take red, green, blue
    float mstr = saturate((s - 2.0) / 2.0) * lerp(0.25, 0.50, Heavy);
    float xx = floor(uv.x * OutSize.x);
    float3 m = float3(1.0 - mstr, 1.0 - mstr, 1.0 - mstr);
    float gain = 1.0 + mstr * 0.5;
    if (Heavy > 0.5)
    {
        // slot mask: stripes of 3 (small) or 6 (tall lines) window pixels per triad, broken by dark slots that shift half a triad on alternate rows
        float w = s >= 5.0 ? 2.0 : 1.0;                    // pixels per colour stripe
        float row = floor(uv.y * OutSize.y / max(w * 3.0, 1.0));
        float shift = fmod(row, 2.0) * 1.5 * w;
        float xs = xx + shift;
        float k3 = floor(fmod(xs, 3.0 * w) / w);
        if (k3 < 0.5) m.r = 1.0; else if (k3 < 1.5) m.g = 1.0; else m.b = 1.0;
        float ys = uv.y * OutSize.y / (w * 3.0);
        float slot = frac(ys);                             // a dark slot at the end of each cell
        if (slot > 0.82) m *= 1.0 - mstr * 0.6;
        gain = 1.0 + mstr * 1.3;                         // brightness made up for the mask's average darkening
    }
    else
    {
        float k = xx - 3.0 * floor(xx / 3.0);
        if (k < 0.5) m.r = 1.0; else if (k < 1.5) m.g = 1.0; else m.b = 1.0;
    }
    c *= m * gain;

    // halation: the glow spreads over the gaps and the mask, as light scattered in the tube's glass
    c += tex2D(Hal, uv).rgb * HalAmount;

    // interlace-style flicker (heavy): every other source row is a touch dimmer, swapping each draw
    if (Heavy > 0.5 && Flicker >= 0.0)
    {
        float odd = fmod(floor(p.y), 2.0);
        c *= (abs(odd - Flicker) < 0.5) ? 0.90 : 1.0;
    }

    // slight grade (heavy: a little warmer)
    float l = dot(c, float3(0.299, 0.587, 0.114));
    c = lerp(l.xxx, c, 1.10);
    c *= lerp(float3(1.02, 1.0, 0.97), float3(1.05, 1.0, 0.92), Heavy);

    return float4(saturate(c * vig), 1.0);
}

technique Crt2
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
};

technique Bright
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL BrightPS();
    }
};

technique Persist
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL PersistPS();
    }
};

technique Blur
{
    pass P0
    {
        PixelShader = compile PS_SHADERMODEL BlurPS();
    }
};
