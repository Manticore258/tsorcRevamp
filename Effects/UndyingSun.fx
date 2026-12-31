// The Undying Sun: a burning sun whose heart is the void. The black core hides whatever is behind it, the fire
// around it glows, and the ragged corona fades out before the quad ends.
#include "PixelShaderCommon.fxh"

sampler FlameNoise : register(s0);
sampler DetailNoise : register(s1);

float3 EmberColor;     // the outer fire
float3 FlameColor;     // the body of the sun
float3 HeatColor;      // the white-hot edge around the void
float Opacity;
float Age;             // seconds since it appeared. Keep it under 15: the flames shrink to a point at about 18
float4 PixelGrid;      // xy = block count across the quad, zw = its reciprocal

float4 UndyingSunPixel(float2 coords : TEXCOORD0) : COLOR0
{
    float2 p = (PixelateShaderUV(coords, PixelGrid) - 0.5) * 2.0;
    float r = length(p);
    float2 dir = p / max(r, 0.001);
    float2 around = float2(-dir.y, dir.x);

    // Sampled around the circle, so the corona has no seam and never tiles. Moving the radius inward over time makes
    // the flames travel outward; the slow slide along the rim turns them.
    float flame = tex2D(FlameNoise, dir * (1.10 + r * 0.30 - Age * 0.06) + around * (Age * 0.03) + 0.5).r;
    float detail = tex2D(DetailNoise, p * 0.85 + around * (Age * 0.05) + 0.5).r;

    // reach is at most 0.46 + 0.46 = 0.92, so the fire is gone before the quad edge at r = 1 whatever the noise does.
    float reach = 0.46 + flame * 0.46;
    float fire = saturate((reach - r) * 3.0);
    float heat = saturate((0.62 - r) * 2.6 + detail * 0.70 - 0.42);

    // The void: radius 0.22, its edge gnawed by the fire. rim is the bright band just outside it.
    float edge = r - 0.22 - (detail - 0.5) * 0.05;
    float outsideCore = saturate(edge * 22.0);
    float rim = saturate(1.0 - edge * 6.0);

    float3 color = EmberColor * fire + (FlameColor * heat + HeatColor * (rim + heat * heat * 0.35)) * fire;
    return float4(color * (outsideCore * Opacity), fire * Opacity);
}

technique UndyingSun
{
    pass UndyingSunPass
    {
        PixelShader = compile ps_2_0 UndyingSunPixel();
    }
}
