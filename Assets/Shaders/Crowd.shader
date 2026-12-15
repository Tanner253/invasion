// Instanced, GPU-skinned characters lit by URP's own Lit code (shadows, fog, ambient occlusion, extra lights).
// The vertex stage skins from a matrix texture (CrowdSkin.hlsl) and then hands over to the stock URP passes.
Shader "Horde/Crowd"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.18
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _SpecColor("Specular", Color) = (0.2, 0.2, 0.2)
        _BumpScale("Scale", Float) = 1.0
        _OcclusionStrength("Strength", Range(0.0, 1.0)) = 1.0
        [HDR] _EmissionColor("Emission", Color) = (0,0,0)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        [NoScaleOffset] _CrowdAnimTex("Animation", 2D) = "black" {}
        _CrowdAnimTexel("Animation texel", Vector) = (0.0138, 0.001, 0, 0)
        _CrowdAnim("Frame rows", Vector) = (0, 0, 0, 0)
        _CrowdTint("Tint", Color) = (1, 1, 1, 0)
        _CrowdDull("Dulling", Range(0, 1)) = 0
        _CrowdGlow("Machine glow", Range(0, 1)) = 0
        [HideInInspector] _Surface("__surface", Float) = 0.0
        [HideInInspector] _Cull("__cull", Float) = 2.0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "IgnoreProjector" = "True" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma exclude_renderers gles3
            #pragma vertex CrowdLitVertex
            #pragma fragment CrowdLitFragment

            #pragma shader_feature_local_vertex _ _CROWD_BONES_1 _CROWD_BONES_2
            #pragma shader_feature_local_vertex _CROWD_BLEND

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "CrowdSkin.hlsl"

            float _CrowdDull, _CrowdGlow;
            float _HordeThermal;

            struct CrowdAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 texcoord   : TEXCOORD0;
                float4 bones      : TEXCOORD1;
                float4 weights    : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings CrowdLitVertex(CrowdAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = v.positionOS.xyz;
                float3 n = v.normalOS;
                CrowdSkin(v.bones, v.weights, p, n);
                Attributes a = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                a.positionOS = float4(p, 1.0);
                a.normalOS = n;
                a.tangentOS = float4(1.0, 0.0, 0.0, 1.0);
                a.texcoord = v.texcoord;
                return LitPassVertex(a);
            }

            void CrowdLitFragment(
                Varyings input
                , out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                SurfaceData surfaceData;
                InitializeStandardLitSurfaceData(input.uv, surfaceData);
                // INVASION: a machine's texture marks what glows (eyes, cores, muzzles) with alpha under a half.
                half4 rawTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half glow = _CrowdGlow * step(rawTex.a, 0.5);
                // Atlas alpha .75 marks polished panels. Leave joints and human uniforms alone.
                half chrome = _CrowdGlow * step(0.6, rawTex.a) * step(rawTex.a, 0.9);
                surfaceData.metallic = lerp(surfaceData.metallic, 0.82, chrome);
                surfaceData.smoothness = lerp(surfaceData.smoothness, 0.78, chrome);

                float4 tint = UNITY_ACCESS_INSTANCED_PROP(CrowdProps, _CrowdTint);
                float gore = UNITY_ACCESS_INSTANCED_PROP(CrowdProps, _CrowdAnim).w;
                // Weeks of dirt, then each body's own clothes (CrowdSkin.hlsl).
                surfaceData.albedo = CrowdDress(surfaceData.albedo, tint.rgb, _CrowdDull);
                // Oil and scorch spread over a body as it takes damage (INVASION: no blood).
                float blotch = CrowdNoise(input.uv * 34.0) * 0.55 + CrowdNoise(input.uv * 91.0) * 0.45;
                float edge = 1.0 - gore * 0.62;
                float blood = smoothstep(edge, edge + 0.22, blotch) * step(0.02, gore);
                surfaceData.albedo = lerp(surfaceData.albedo, half3(0.035, 0.033, 0.03), blood * 0.85);
                surfaceData.smoothness = lerp(surfaceData.smoothness, 0.6, blood);
                // Burning: the body chars and embers crawl over it.
                // An alpha over 2 is a body just hit (ZombieHorde HitFlash): a white flash instead of the burn.
                float hit = saturate(tint.a - 2.0);
                float burn = tint.a > 1.5 ? 0.0 : saturate(tint.a);
                surfaceData.albedo = lerp(surfaceData.albedo, surfaceData.albedo * 0.16, burn);
                float ember = CrowdNoise(input.uv * 37.0 + float2(0.0, _Time.y * 0.9));
                surfaceData.emission += burn * burn * half3(0.7, 0.14, 0.015) * smoothstep(0.55, 1.0, ember);
                surfaceData.emission += hit * half3(1.0, 0.9, 0.78) * 0.9;
                surfaceData.emission += glow * rawTex.rgb * 5.0 * saturate(1.0 - abs(tint.a) * 1.5);

                InputData inputData;
                InitializeInputData(input, surfaceData.normalTS, inputData);
                SETUP_DEBUG_TEXTURE_DATA(inputData, UNDO_TRANSFORM_TEX(input.uv, _BaseMap));
            #if defined(_DBUFFER)
                ApplyDecalToSurfaceData(input.positionCS, surfaceData, inputData);
            #endif
                InitializeBakedGIData(input, inputData);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                if (chrome > 0.0)
                {
                    float3 reflected = reflect(-inputData.viewDirectionWS, inputData.normalWS);
                    half skyline = saturate(1.0 - abs(reflected.y - 0.12) * 6.0);
                    half strip = saturate(1.0 - abs(reflected.x + 0.52) * 9.0);
                    half3 sky = half3(.19,.27,.39) * smoothstep(-.04,.22,reflected.y);
                    color.rgb += (sky + .54 * skyline * skyline + half3(.94,.84,.72)*strip*strip) * (1-burn)*(1-blood)*saturate(1+tint.a);
                }
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                if (_HordeThermal > 0.5)
                {
                    // White hot: the infected glow, a little unevenly; our own men carry strobes.
                    half rim = 0.75 + 0.25 * saturate(dot(inputData.normalWS, inputData.viewDirectionWS));
                    half heat = _CrowdDull > 0.5 || _CrowdGlow > 0.5 ? lerp(1.35, 0.10, saturate(-tint.a)) * rim : (frac(_Time.y * 1.6) < 0.35 ? 5.0 : 0.9);
                    color.rgb = heat.xxx * lerp(0.8, 1.0, saturate(tint.r));
                }
                color.a = 1.0;
                outColor = color;
            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma exclude_renderers gles3
            #pragma vertex CrowdShadowVertex
            #pragma fragment ShadowPassFragment
            #pragma shader_feature_local_vertex _ _CROWD_BONES_1 _CROWD_BONES_2
            #pragma shader_feature_local_vertex _CROWD_BLEND
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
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

            Varyings CrowdShadowVertex(CrowdAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = v.positionOS.xyz;
                float3 n = v.normalOS;
                CrowdSkin(v.bones, v.weights, p, n);
                Attributes a = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                a.positionOS = float4(p, 1.0);
                a.normalOS = n;
                a.texcoord = v.texcoord;
                return ShadowPassVertex(a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma exclude_renderers gles3
            #pragma vertex CrowdDepthVertex
            #pragma fragment DepthOnlyFragment
            #pragma shader_feature_local_vertex _ _CROWD_BONES_1 _CROWD_BONES_2
            #pragma shader_feature_local_vertex _CROWD_BLEND
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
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

            Varyings CrowdDepthVertex(CrowdAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = v.positionOS.xyz;
                float3 n = v.normalOS;
                CrowdSkin(v.bones, v.weights, p, n);
                Attributes a = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                a.position = float4(p, 1.0);
                a.texcoord = v.texcoord;
                return DepthOnlyVertex(a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma exclude_renderers gles3
            #pragma vertex CrowdDepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma shader_feature_local_vertex _ _CROWD_BONES_1 _CROWD_BONES_2
            #pragma shader_feature_local_vertex _CROWD_BLEND
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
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

            Varyings CrowdDepthNormalsVertex(CrowdAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = v.positionOS.xyz;
                float3 n = v.normalOS;
                CrowdSkin(v.bones, v.weights, p, n);
                Attributes a = (Attributes)0;
                UNITY_TRANSFER_INSTANCE_ID(v, a);
                a.positionOS = float4(p, 1.0);
                a.normal = n;
                a.tangentOS = float4(1.0, 0.0, 0.0, 1.0);
                a.texcoord = v.texcoord;
                return DepthNormalsVertex(a);
            }
            ENDHLSL
        }
    }

    // The browser.
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma only_renderers gles3
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_vertex _ _CROWD_BONES_1 _CROWD_BONES_2
            #pragma shader_feature_local_vertex _CROWD_BLEND
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:250 assumeuniformscaling nolightprobe nolightmap
            #include "CrowdWeb.hlsl"

            struct V
            {
                float4 cs : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 ws : TEXCOORD1;
                float3 n : TEXCOORD2;
                half4 tint : TEXCOORD3;
                half4 extra : TEXCOORD4;   // rgb flashes, a gore
            };

            V vert(CrowdAttributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = v.positionOS.xyz, n = v.normalOS;
                CrowdSkin(v.bones, v.weights, p, n);
                V o;
                o.ws = TransformObjectToWorld(p);
                o.cs = TransformWorldToHClip(o.ws);
                o.n = normalize(mul((float3x3)GetObjectToWorldMatrix(), n));
                o.uv = v.texcoord;
                o.tint = UNITY_ACCESS_INSTANCED_PROP(CrowdProps, _CrowdTint);
                o.extra = half4(HordeFlashes(o.ws, o.n), UNITY_ACCESS_INSTANCED_PROP(CrowdProps, _CrowdAnim).w);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 view = normalize(_WorldSpaceCameraPos - i.ws);
                if (_HordeThermal > 0.5)
                {
                    half rim = 0.75 + 0.25 * saturate(dot(n, view));
                    half heat = _CrowdDull > 0.5 || _CrowdGlow > 0.5 ? lerp(1.35, 0.10, saturate(-i.tint.a)) * rim : (frac(_Time.y * 1.6) < 0.35 ? 5.0 : 0.9);
                    return half4(heat.xxx * lerp(0.8, 1.0, saturate(i.tint.r)), 1);
                }
                half4 rawTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half glow = _CrowdGlow * step(rawTex.a, 0.5);
                // Atlas alpha .75 marks polished panels. Leave joints and human uniforms alone.
                half chrome = _CrowdGlow * step(0.6, rawTex.a) * step(rawTex.a, 0.9);
                half3 albedo = rawTex.rgb * _BaseColor.rgb;
                albedo = CrowdDress(albedo, i.tint.rgb, _CrowdDull);
                float gore = i.extra.a, blood = 0;
                if (gore > 0.02)
                {
                    float blotch = CrowdNoise(i.uv * 34.0) * 0.55 + CrowdNoise(i.uv * 91.0) * 0.45, edge = 1.0 - gore * 0.62;
                    blood = smoothstep(edge, edge + 0.22, blotch);
                    albedo = lerp(albedo, half3(0.035, 0.033, 0.03), blood * 0.85);
                }
                // An alpha over 2 is a body just hit (ZombieHorde HitFlash): a white flash instead of the burn.
                half hit = saturate(i.tint.a - 2.0);
                half burn = i.tint.a > 1.5 ? 0.0 : saturate(i.tint.a);
                albedo = lerp(albedo, albedo * 0.16, burn);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half ndl = saturate(dot(n, sun.direction));
                half3 lit = sun.color * (ndl * sun.shadowAttenuation);
                // A little sheen, more where it is wet.
                half spec = pow(saturate(dot(n, normalize(sun.direction + view))), lerp(18.0, 40.0, _CrowdGlow)) * (0.05 + 0.3 * blood + 0.55 * _CrowdGlow);
                half3 c = albedo * (lit + HordeAmbient(n) + i.extra.rgb) + lit * spec;
                if (chrome > 0.0)
                {
                    float3 reflected = reflect(-view, n);
                    half edgeLight = 1.0 - saturate(dot(n, view));
                    half band = saturate(1.0 - abs(reflected.y - 0.12) * 6.0);
                    half3 sky = half3(.024,.036,.058) + half3(0.16, 0.23, 0.34) * smoothstep(-0.04, 0.22, reflected.y);
                    half polish = (1.0 - burn) * (1.0 - blood) * saturate(1.0 + i.tint.a);
                    // Compress bright daylight before adding the reflected horizon.
                    half3 steel = c / (1.0 + 2.6 * c) + sky * (0.55 + edgeLight * edgeLight)
                        + 0.32 * band * band + min(lit * spec, 0.4);
                    c = lerp(c, steel, polish);
                }
                if (burn > 0.01) c += burn * burn * half3(0.7, 0.14, 0.015) * smoothstep(0.55, 1.0, CrowdNoise(i.uv * 37.0 + float2(0.0, _Time.y * 0.9)));
                c += glow * rawTex.rgb * 5.0 * saturate(1.0 - abs(i.tint.a) * 1.5);
                c = lerp(c, half3(1.0, 0.92, 0.8), hit * lerp(0.7, 0.22, _CrowdGlow));
                return half4(HordeFog(c, length(_WorldSpaceCameraPos - i.ws)), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma only_renderers gles3
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_vertex _ _CROWD_BONES_1 _CROWD_BONES_2
            #pragma shader_feature_local_vertex _CROWD_BLEND
            #pragma multi_compile_instancing
            #pragma instancing_options forcemaxcount:250 assumeuniformscaling nolightprobe nolightmap
            #include "CrowdWeb.hlsl"
            float3 _LightDirection;

            float4 vert(CrowdAttributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = v.positionOS.xyz, n = v.normalOS;
                CrowdSkin(v.bones, v.weights, p, n);
                float3 ws = TransformObjectToWorld(p), wn = normalize(mul((float3x3)GetObjectToWorldMatrix(), n));
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, wn, _LightDirection));
                cs.z = max(cs.z, cs.w * UNITY_NEAR_CLIP_VALUE);
                return cs;
            }

            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
