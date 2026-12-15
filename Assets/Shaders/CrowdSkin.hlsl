#ifndef HORDE_CROWD_SKIN_INCLUDED
#define HORDE_CROWD_SKIN_INCLUDED

// GPU skinning for instanced crowds.
// _CrowdAnimTex holds one row per animation frame; each bone takes three texels (the rows of its 3x4 skinning
// matrix). Sampling between two rows with bilinear filtering interpolates the pose, so playback is smooth at any
// speed. Every instance carries its own frame rows, which is what lets thousands of bodies animate independently.

TEXTURE2D(_CrowdAnimTex);
float4 _CrowdAnimTexel;   // x = 1 / width, y = 1 / height

UNITY_INSTANCING_BUFFER_START(CrowdProps)
    UNITY_DEFINE_INSTANCED_PROP(float4, _CrowdAnim)   // x: frame row, y: second clip's frame row, z: weight of the second clip, w: gore 0..1
    UNITY_DEFINE_INSTANCED_PROP(float4, _CrowdTint)   // rgb: tint, a: burning 0..1
UNITY_INSTANCING_BUFFER_END(CrowdProps)

float3x4 CrowdBone(float bone, float v)
{
    float u = (bone * 3.0 + 0.5) * _CrowdAnimTexel.x;
    float4 r0 = SAMPLE_TEXTURE2D_LOD(_CrowdAnimTex, sampler_LinearClamp, float2(u, v), 0);
    float4 r1 = SAMPLE_TEXTURE2D_LOD(_CrowdAnimTex, sampler_LinearClamp, float2(u + _CrowdAnimTexel.x, v), 0);
    float4 r2 = SAMPLE_TEXTURE2D_LOD(_CrowdAnimTex, sampler_LinearClamp, float2(u + 2.0 * _CrowdAnimTexel.x, v), 0);
    return float3x4(r0, r1, r2);
}

float3x4 CrowdPose(float4 bones, float4 weights, float v)
{
#if defined(_CROWD_BONES_1)
    return CrowdBone(bones.x, v);
#elif defined(_CROWD_BONES_2)
    float w0 = weights.x / max(1e-5, weights.x + weights.y);
    return CrowdBone(bones.x, v) * w0 + CrowdBone(bones.y, v) * (1.0 - w0);
#else
    float3x4 m = CrowdBone(bones.x, v) * weights.x + CrowdBone(bones.y, v) * weights.y;
    m += CrowdBone(bones.z, v) * weights.z + CrowdBone(bones.w, v) * weights.w;
    return m;
#endif
}

void CrowdSkin(float4 bones, float4 weights, inout float3 positionOS, inout float3 normalOS)
{
    float4 anim = UNITY_ACCESS_INSTANCED_PROP(CrowdProps, _CrowdAnim);
    float3x4 m = CrowdPose(bones, weights, (anim.x + 0.5) * _CrowdAnimTexel.y);
#if defined(_CROWD_BLEND)
    if (anim.z > 0.002)
    {
        float3x4 mb = CrowdPose(bones, weights, (anim.y + 0.5) * _CrowdAnimTexel.y);
        m = m * (1.0 - anim.z) + mb * anim.z;
    }
#endif
    positionOS = mul(m, float4(positionOS, 1.0));
    normalOS = SafeNormalize(mul((float3x3)m, normalOS));
}

// A distant city reflected in the chrome. Two window banks, blue sky and warm
// pavement move across the curved surfaces without a reflection probe per instance.
half3 MachineFinish(float3 view, float3 normal, half3 baseLit, half3 tint)
{
    float3 r = reflect(-view, normal);
    half rim = 1.0 - saturate(dot(normal, view));
    half skyline = .08 + .11*r.x + .07*r.z;
    half sky = smoothstep(skyline-.014, skyline+.024, r.y);
    half window = saturate(1.0 - abs(r.x + .42*r.z - .24)*7.0) * smoothstep(-.52,-.24,r.y) * (1-smoothstep(.22,.42,r.y));
    half key = saturate(1.0 - abs(r.z - .28*r.y + .55)*6.0) * smoothstep(-.05,.18,r.y);
    half road = saturate(1.0 - abs(r.y + .48)*4.5);
    half3 env = lerp(half3(.009,.014,.022),half3(.52,.66,.78) * (1.0-.84*saturate(r.y)),sky);
    env += half3(.26,.20,.145) * road * road;
    env += half3(1.1,1.28,1.4) * window*window + half3(1.35,1.12,.91) * key*key;
    env += half3(.48,.61,.71) * rim*rim*rim;
    half3 bounce = baseLit / (1.0 + 4.0 * baseLit);
    return bounce * .34 + env * tint;
}

// The fine red centre and the outer lens have different intensities. Keep
// power during a hit (tint alpha > 2), fade only with a burn or a wreck.
half3 MachineLight(half3 rgb, float state)
{
    half redLens = step(.47, rgb.r) * (1.0-step(.23, rgb.g));
    half3 led = lerp(rgb * 3.4, half3(rgb.r*3.8, rgb.g*.45, rgb.b*.56), redLens);
    return led * (state > 1.5 ? 1.0 : saturate(1.0 - abs(state)*1.5));
}

half3 MachineHit(half3 n, half3 view, half hit)
{
    half edge = 1.0 - saturate(dot(n,view));
    return half3(1.0,.34,.075) * hit * (.028 + .55 * edge*edge);
}

// A body's colour from its texture, its dirt and its tint. dull 1 (the infected): weeks of dirt take most of the colour
// and brightness out of the clothes, whites most of all; then the tint's colour goes in full on what was pale (white
// shirts, grey coats) and at under half strength on skin and on clothes that had a colour, while its brightness goes on
// everything. So the same baked white shirt comes out khaki, slate or rust, body by body, and a crowd is mottled rather
// than one pale mass. dull 0 (our men): the texture times the tint, as it always was.
half3 CrowdDress(half3 albedo, half3 tint, half dull)
{
    half hi = max(albedo.r, max(albedo.g, albedo.b)), lo = min(albedo.r, min(albedo.g, albedo.b));
    half pale = saturate(1.0 - (hi - lo) / max(hi, 0.04) * 3.5) * smoothstep(0.1, 0.35, hi);
    half lum = dot(albedo, half3(0.3, 0.59, 0.11));
    half3 drab = lerp(albedo, lum.xxx * half3(1.04, 0.97, 0.88), 0.55);
    drab = drab / (1.0 + drab * 1.5);
    albedo = lerp(albedo, drab, dull);
    half tl = dot(tint, half3(0.3, 0.59, 0.11));
    half hue = lerp(1.0, lerp(0.4, 1.0, pale), dull);
    return albedo * lerp(tl.xxx, tint, hue);
}

float CrowdHash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float CrowdNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(CrowdHash(i), CrowdHash(i + float2(1, 0)), f.x), lerp(CrowdHash(i + float2(0, 1)), CrowdHash(i + float2(1, 1)), f.x), f.y);
}

#endif
