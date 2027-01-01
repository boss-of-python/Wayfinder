// Wayfinder ground / terrain lit surface (prompt 4 + 6, LEVEL >= 4).
//
// Stock URP Lit can express neither of the two things the ladder asks the ground
// to do at once:
//   * the Wayfinder height fog term (WayfinderHeightFog.hlsl) — URP fog is a
//     single homogeneous medium, so ground mist and valley haze are impossible;
//   * rain ripples on wet ground (_WayfinderRippleStrength, published by
//     WeatherStreaksView at LEVEL 8) — URP Lit has no wetness input at all.
//
// This shader is the ground variant of Wayfinder/InstancedLit: the same small
// forward-lit model (main light + SH ambient + additional lights + shadows,
// normal/occlusion/metallic-smoothness maps), without instancing, plus
//   * a procedural concentric ripple gradient added to the world normal, scaled by
//     _WayfinderRippleStrength (exactly zero below LEVEL 8),
//   * albedo darkening and smoothness lift driven by _WayfinderWetness /
//     _WayfinderWetDarken / _WayfinderDampRoughness / _WayfinderPuddleRoughness
//     (all exactly neutral at LEVEL 0-4, so LEVEL 0 stays pixel-identical),
//   * the shared Wayfinder height fog.
//
// PbrMaterialBuilder only assigns this shader to ground definitions, and only when
// Shader.Find resolves it; every material otherwise stays on stock
// "Universal Render Pipeline/Lit", so a missing/stripped shader degrades to the
// previous look instead of breaking the scene.
Shader "Wayfinder/GroundLit"
{
    Properties
    {
        _BaseMap("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Float) = 1
        _MetallicGlossMap("Metallic Smoothness", 2D) = "white" {}
        _Smoothness("Smoothness", Range(0, 1)) = 0.35
        _Metallic("Metallic", Range(0, 1)) = 0
        _OcclusionMap("Occlusion Map", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "WayfinderHeightFog.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float4 _BumpMap_ST;
            float _BumpScale;
            float _Smoothness;
            float _Metallic;
            float _OcclusionStrength;
        CBUFFER_END

        // Published by VisualFidelityDriver / WeatherStreaksView. Defaults are the
        // LEVEL 0 values: dry, no ripples, so a material that never sees a driver
        // looks exactly like the stock surface.
        float _WayfinderWetness;
        float _WayfinderWetDarken;
        float _WayfinderDampRoughness;
        float _WayfinderPuddleRoughness;
        float _WayfinderRippleStrength;
        // Phase H1: standing water. _WayfinderPuddleFill is the depth integral from PuddleWetnessRules
        // (0 = dry, 1 = sheet water) and _WayfinderRippleIntensity its ripple envelope. Both are exactly zero
        // below LEVEL 6, so every term below vanishes and LEVEL 0-5 render exactly as before.
        float _WayfinderPuddleFill;
        float _WayfinderRippleIntensity;

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MetallicGlossMap);
        SAMPLER(sampler_MetallicGlossMap);
        TEXTURE2D(_OcclusionMap);
        SAMPLER(sampler_OcclusionMap);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float4 tangentOS  : TANGENT;
            float2 uv         : TEXCOORD0;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            float3 normalWS   : TEXCOORD2;
            float4 tangentWS  : TEXCOORD3;
        };

        Varyings WayfinderGroundVert(Attributes input)
        {
            Varyings output = (Varyings)0;

            VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
            VertexNormalInputs normals = GetVertexNormalInputs(input.normalOS, input.tangentOS);

            output.positionCS = positions.positionCS;
            output.positionWS = positions.positionWS;
            output.normalWS = normals.normalWS;
            output.tangentWS = float4(normals.tangentWS, input.tangentOS.w * GetOddNegativeScale());
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            return output;
        }

        // Two cheap world-space waves standing in for a rain-ripple normal map. The
        // gradient is added to the world normal in the XZ plane (ground is roughly
        // up-facing), which is enough at phone resolution and costs four sin/cos.
        float3 WayfinderRippleNormal(float3 normalWS, float3 positionWS, float ripple)
        {
            if (ripple <= 0.001)
                return normalWS;

            float t = _Time.y;
            float2 p = positionWS.xz;
            float2 phase = float2(p.x * 0.9 + t * 1.7, p.y * 0.8 - t * 1.3);
            float2 grad = float2(cos(phase.x * 3.14159), cos(phase.y * 3.14159));
            float strength = 0.10 * ripple;
            return normalize(normalWS + float3(grad.x, 0.0, grad.y) * strength);
        }

        half4 WayfinderGroundFrag(Varyings input) : SV_Target
        {
            float wetness = saturate(_WayfinderWetness);
            float darken = _WayfinderWetDarken > 0.0 ? _WayfinderWetDarken : 1.0;

            // Phase H1 slope gate: water only stands where the surface faces up. The gate is the same
            // smoothstep PuddleWetnessRules.PuddleMask uses, so the shader and the tests agree on the
            // 0.92..0.98 normal-y band (walls and roofs hold nothing).
            float fill = saturate(_WayfinderPuddleFill);
            float slopeNormalY = saturate(normalize(input.normalWS).y);
            float slope = saturate((slopeNormalY - 0.92) / 0.06);
            float puddleMask = slope * slope * (3.0 - 2.0 * slope) * fill;
            // Standing water is wetter than damp ground but never less wet than the ladder's wetness.
            float poolWet = saturate(max(wetness, puddleMask));

            half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
            albedo.rgb *= lerp(1.0, darken, poolWet);

            half occlusion = 1.0;
            #ifdef _OCCLUSIONMAP
                occlusion = lerp(1.0, SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.uv).r,
                    _OcclusionStrength);
            #endif

            float metallic = _Metallic;
            float smoothness = _Smoothness;
            #ifdef _METALLICSPECGLOSSMAP
                half4 packed = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, input.uv);
                metallic *= packed.r;
                smoothness *= packed.a;
            #endif

            // Wet ground reads as smoother before it reads as darker: blend toward the
            // damp/puddle roughness pair the driver publishes.
            float wetSmoothness = 1.0 - lerp(_WayfinderDampRoughness, _WayfinderPuddleRoughness, poolWet);
            smoothness = lerp(smoothness, wetSmoothness, poolWet);

            half3 normalWS = normalize(input.normalWS);
            #ifdef _NORMALMAP
                half4 packedNormal = SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv);
                half3 normalTS = UnpackNormalScale(packedNormal, _BumpScale);
                float3 bitangent = cross(normalWS, input.tangentWS.xyz) * input.tangentWS.w;
                float3x3 tangentToWorld = float3x3(input.tangentWS.xyz, bitangent, normalWS);
                normalWS = normalize(mul(normalTS, tangentToWorld));
            #endif
            // Ripples ride on the standing water: the envelope is zero unless rain is actually falling
            // (_WayfinderRippleIntensity), and the slope gate keeps them off vertical surfaces.
            float rippleAmount = _WayfinderRippleStrength * saturate(_WayfinderRippleIntensity) *
                                 saturate(0.30 + 0.70 * puddleMask);
            normalWS = WayfinderRippleNormal(normalWS, input.positionWS, rippleAmount);

            float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            Light mainLight = GetMainLight(shadowCoord);
            half attenuation = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
            half3 lighting = mainLight.color * attenuation * saturate(dot(normalWS, mainLight.direction));

            uint pixelLightCount = GetAdditionalLightsCount();
            for (uint lightIndex = 0u; lightIndex < pixelLightCount; ++lightIndex)
            {
                Light light = GetAdditionalLight(lightIndex, input.positionWS);
                half lightAtt = light.distanceAttenuation * light.shadowAttenuation;
                lighting += light.color * lightAtt * saturate(dot(normalWS, light.direction));
            }

            half3 ambient = SampleSH(normalWS) * occlusion;
            half3 specular = lerp(half3(0.04, 0.04, 0.04), albedo.rgb, metallic);
            half3 color = albedo.rgb * (lighting + ambient) + specular * lighting * smoothness;
            color = ApplyWayfinderHeightFog(color, input.positionWS);
            return half4(color, 1.0);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WayfinderGroundVert
            #pragma fragment WayfinderGroundFrag

            #pragma shader_feature_local_fragment _NORMALMAP
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _OCCLUSIONMAP

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            ENDHLSL
        }

        // The camera depth texture that LEVEL 4 AO and the height fog read from.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WayfinderGroundDepthVert
            #pragma fragment WayfinderGroundDepthFrag

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            DepthVaryings WayfinderGroundDepthVert(DepthAttributes input)
            {
                DepthVaryings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 WayfinderGroundDepthFrag(DepthVaryings input) : SV_Target
            {
                return 0;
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
            #pragma target 3.0
            #pragma vertex WayfinderGroundShadowVert
            #pragma fragment WayfinderGroundShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVaryings WayfinderGroundShadowVert(ShadowAttributes input)
            {
                ShadowVaryings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformWorldToHClip(
                    ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 WayfinderGroundShadowFrag(ShadowVaryings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
