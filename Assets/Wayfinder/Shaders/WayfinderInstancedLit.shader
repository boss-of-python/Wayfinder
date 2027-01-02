// Wayfinder instanced lit surface (prompt 2 + 3)
//
// URP Lit has no per-instance colour slot: its _BaseColor lives in the
// per-material CBUFFER, so every instance of one batch draws the same tone.
// This shader is a deliberately small forward-lit surface for the LEVEL 1
// scatter batches that adds
//   * a per-instance tint (MaterialPropertyBlock "_InstanceTint" vector array),
//   * one base map + smoothness/metallic scalars from the generated PBR sets,
//   * main light + SH ambient + additional lights and main-light shadows,
//   * the Wayfinder height fog term (prompt 4),
// while staying inside APIs that have been stable across URP 12–17.
//
// InstancedScatterView falls back to stock "Universal Render Pipeline/Lit"
// (flat tone, no tint) if this shader is missing, so a shader problem degrades
// instead of breaking the scene.
Shader "Wayfinder/InstancedLit"
{
    Properties
    {
        _BaseMap("Base Map", 2D) = "white" {}
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Float) = 1
        _Smoothness("Smoothness", Range(0, 1)) = 0.35
        _Metallic("Metallic", Range(0, 1)) = 0
        _OcclusionMap("Occlusion Map", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0, 1)) = 1
        _InstanceTint("Instance Tint (per instance)", Vector) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Emission Color (LEVEL 6 lamps/windows)", Color) = (0, 0, 0, 0)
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
            float4 _EmissionColor;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        SAMPLER(sampler_BumpMap);
        TEXTURE2D(_OcclusionMap);
        SAMPLER(sampler_OcclusionMap);

        // Per-instance tint fed by MaterialPropertyBlock.SetVectorArray("_InstanceTint", …).
        UNITY_INSTANCING_BUFFER_START(Props)
            UNITY_DEFINE_INSTANCED_PROP(float4, _InstanceTint)
        UNITY_INSTANCING_BUFFER_END(Props)

        // Phase F3 wind sway. Published once per level change by VisualFidelityDriver and strictly 0.0 at
        // LEVEL 0 and LEVEL 1, so the baseline picture stays bit-identical. The offset is scaled by the vertex's
        // own height, which pins a tree's base to the ground while its crown moves — the cheapest wind that
        // still reads as wind.
        float _WayfinderWindStrength;
        float _WayfinderWindTime;

        // Phase I5: the same wind, expressed as the climate knows it. xy = direction × speed (m/s), z = flutter
        // phase (radians, gust envelope folded in), w = sway per metre of height. Published by
        // VisualFidelityDriver from FoliageWindRules.WindPacked; all zero at LEVEL 0-2.
        float4 _WayfinderWindVec;
        // Warm rim a canopy carries when the sun is low and behind it (FoliageWindRules.BacklitWeight).
        float _WayfinderFoliageBacklit;
        float4 _WayfinderFoliageGlowColor;
        // Published by AtmosphericSkyView; the backlit rim needs to know where the sun is.
        float4 _WayfinderSunDirection;

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float4 tangentOS  : TANGENT;
            float2 uv         : TEXCOORD0;
            // Phase I3: per-vertex coat colours. A mesh with no colour channel reads as white here (the guard in
            // the fragment says so), so every existing scatter batch is untouched by this.
            half4 color       : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            float3 normalWS   : TEXCOORD2;
            float4 tangentWS  : TEXCOORD3;
            half4 color       : TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings WayfinderInstancedLitVert(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

            float3 positionOS = input.positionOS.xyz;
            float3 positionWS = TransformObjectToWorld(positionOS);

            // Phase I5 wind: height-weighted, in world space, along the climate's own wind direction. The base of
            // a trunk (y <= 0) never moves, which is what keeps a swaying canopy planted in the ground.
            float swayPerMeter = _WayfinderWindVec.w;
            if (swayPerMeter <= 0.0001)
                swayPerMeter = _WayfinderWindStrength * 0.045;   // legacy LEVEL 2-4 path, unchanged
            if (swayPerMeter > 0.0001)
            {
                float sway = max(0.0, positionOS.y) * swayPerMeter;
                float phase = _WayfinderWindVec.z > 0.0
                    ? _WayfinderWindVec.z + positionWS.x * 0.35 + positionWS.z * 0.27
                    : _WayfinderWindTime + positionOS.x * 0.35 + positionOS.z * 0.27;
                float2 windDir = _WayfinderWindVec.x * _WayfinderWindVec.x + _WayfinderWindVec.y * _WayfinderWindVec.y
                    > 0.0001 ? normalize(_WayfinderWindVec.xy) : float2(0.83, 0.55);
                // Two frequencies: a slow lean plus a faster flutter, so a gust reads as a gust and not a metronome.
                float bend = sin(phase) + 0.45 * sin(phase * 1.73 + 1.1) + 0.18 * sin(phase * 3.11 + 2.7);
                float3 offset = float3(windDir.x, 0.0, windDir.y) * (sway * bend);
                // A little vertical squash as the crown leans, so it bends rather than shears.
                offset.y = -abs(bend) * sway * 0.18;
                positionWS += offset;
            }

            VertexPositionInputs positions;
            positions.positionWS = positionWS;
            positions.positionCS = TransformWorldToHClip(positionWS);
            positions.positionVS = TransformWorldToView(positionWS);
            VertexNormalInputs normals = GetVertexNormalInputs(input.normalOS, input.tangentOS);

            output.positionCS = positions.positionCS;
            output.positionWS = positions.positionWS;
            output.normalWS = normals.normalWS;
            output.tangentWS = float4(normals.tangentWS, input.tangentOS.w * GetOddNegativeScale());
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            output.color = input.color;
            return output;
        }

        half4 WayfinderInstancedLitFrag(Varyings input) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(input);

            float4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceTint);
            // A batch drawn without a property block reads zeros; treat that as
            // "no tint" instead of black.
            float3 tintRgb = any(tint.rgb) ? tint.rgb : float3(1.0, 1.0, 1.0);

            half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
            albedo.rgb *= tintRgb;
            // Per-vertex coat colour (I3 wildlife). `any(...)` guards meshes that carry no colour channel: an
            // unset channel reads black on some backends, and black animals would be worse than flat ones.
            half3 vertexTint = any(input.color.rgb) ? input.color.rgb : half3(1.0, 1.0, 1.0);
            albedo.rgb *= vertexTint;

            half occlusion = lerp(1.0, SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.uv).r,
                _OcclusionStrength);
            half3 normalWS = normalize(input.normalWS);

            // Main light with realtime shadows (soft shadows come from the
            // shadow sampling settings, so nothing here overrides LEVEL settings).
            float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            Light mainLight = GetMainLight(shadowCoord);
            half attenuation = mainLight.distanceAttenuation * mainLight.shadowAttenuation;
            half3 lighting = mainLight.color * attenuation * saturate(dot(normalWS, mainLight.direction));

            // Additional (LEVEL 6 dynamic) lights, if the pipeline has any. Compiled only in the variant that can
            // have them: a phone at night is the case this variant exists for, and GLES3 does not pay for the
            // loop on every opaque surface when the scene carries no additional lights at all.
            #ifdef _ADDITIONAL_LIGHTS
                uint pixelLightCount = GetAdditionalLightsCount();
                for (uint lightIndex = 0u; lightIndex < pixelLightCount; ++lightIndex)
                {
                    Light light = GetAdditionalLight(lightIndex, input.positionWS);
                    half lightAtt = light.distanceAttenuation * light.shadowAttenuation;
                    lighting += light.color * lightAtt * saturate(dot(normalWS, light.direction));
                }
            #endif

            // Sky/ambient irradiance so shaded sides keep the scene's ambient tone.
            half3 ambient = SampleSH(normalWS) * occlusion;

            half3 specular = lerp(half3(0.04, 0.04, 0.04), albedo.rgb, _Metallic);
            half3 color = albedo.rgb * (lighting + ambient) + specular * lighting * _Smoothness;

            // Phase I5: backlit foliage. When the sun is low and behind the canopy, a little of its light comes
            // *through* the leaves instead of bouncing off them — the warm rim that makes a pine at golden hour
            // read as needles rather than a cone. _WayfinderFoliageBacklit is the authored weight
            // (FoliageWindRules.BacklitWeight) and is exactly zero with the sun high, in front, or down.
            if (_WayfinderFoliageBacklit > 0.001)
            {
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - input.positionWS);
                float3 sunDir = normalize(_WayfinderSunDirection.xyz + float3(0.0, 1e-4, 0.0));
                // Only faces turned away from the viewer transmit, which is what a thin leaf does.
                float through = saturate(dot(-viewDir, sunDir));
                float rim = pow(saturate(dot(viewDir, -sunDir)), 2.0) * through;
                half3 glow = _WayfinderFoliageGlowColor.a > 0.001
                    ? _WayfinderFoliageGlowColor.rgb
                    : half3(1.0, 0.72, 0.38);
                color += albedo.rgb * glow * (rim * _WayfinderFoliageBacklit);
            }
            #ifdef _EMISSION
                // HDR emissive (prompt 7: windows ~2, lamps ~10, tail lights ~6).
                // Tinted per instance so a lit window is not a flat white block.
                color += _EmissionColor.rgb * tintRgb;
            #endif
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
            // Compile the GLES3 path with hlslcc (Unity's recommendation for SHADER_API_GLES3 with modern HLSL);
            // the legacy path miscompiles some half/float mixes on Mali/Adreno and draws magenta.
            #pragma prefer_hlslcc gles
            #pragma vertex WayfinderInstancedLitVert
            #pragma fragment WayfinderInstancedLitFrag

            // URP lighting/shadow feature variants.
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _EMISSION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing
            // No "assumeuniformscaling": the scatter batches include stretched props
            // (tall thin lamp posts, flat wide ledges, long wires), and telling Unity to
            // skip the inverse-transpose normal path skews their lighting.
            ENDHLSL
        }

        // URP needs an explicit depth pass for the camera depth texture that
        // LEVEL 4 AO (and any depth-reading effect) samples.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WayfinderDepthVert
            #pragma fragment WayfinderDepthFrag
            #pragma multi_compile_instancing

            struct DepthAttributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            DepthVaryings WayfinderDepthVert(DepthAttributes input)
            {
                DepthVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 WayfinderDepthFrag(DepthVaryings input) : SV_Target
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
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVaryings ShadowVert(ShadowAttributes input)
            {
                ShadowVaryings output;
                UNITY_SETUP_INSTANCE_ID(input);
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

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
