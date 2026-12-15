#ifndef HORDE_CROWD_WEB_INCLUDED
#define HORDE_CROWD_WEB_INCLUDED

// The browser's version of the crowd: the same skinning, dirt, blood, burning and thermal sight, lit by the sun,
// its shadow, the sky and up to four flashes. A few kilobytes instead of eighty, because a browser compiles it
// while the player waits, and without variants, because each one is compiled again.
#define _MAIN_LIGHT_SHADOWS_CASCADE 1
#define _SHADOWS_SOFT 1
#define _SHADOWS_SOFT_LOW 1
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
float4 _BaseColor;
float _CrowdDull, _CrowdGlow, _HordeThermal;
float4 _HordeSky, _HordeEquator, _HordeGround;
float4 _HordeFlashAt[4], _HordeFlash[4];   // xyz place, w 1 / range^2; rgb light

#include "CrowdSkin.hlsl"

struct CrowdAttributes
{
    float4 positionOS : POSITION;
    float3 normalOS   : NORMAL;
    float2 texcoord   : TEXCOORD0;
    float4 bones      : TEXCOORD1;
    float4 weights    : TEXCOORD2;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

float3 HordeAmbient(float3 n)
{
    float up = n.y;
    return up > 0 ? lerp(_HordeEquator.rgb, _HordeSky.rgb, up) : lerp(_HordeEquator.rgb, _HordeGround.rgb, -up);
}

float3 HordeFlashes(float3 ws, float3 n)
{
    float3 c = 0;
    for (int i = 0; i < 4; i++)
    {
        float3 to = _HordeFlashAt[i].xyz - ws;
        float d2 = dot(to, to), k = saturate(1.0 - d2 * d2 * _HordeFlashAt[i].w * _HordeFlashAt[i].w);
        c += _HordeFlash[i].rgb * (k * k / max(d2, 1.0)) * saturate(0.35 + 0.65 * dot(n, to * rsqrt(max(d2, 0.01))));
    }
    return c;
}

float3 HordeFog(float3 color, float dist)
{
    float f = unity_FogParams.x * dist;
    return lerp(unity_FogColor.rgb, color, saturate(exp2(-f * f)));
}

#endif
