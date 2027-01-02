// Wayfinder animated water (Phase H3, part A — LEVEL >= 5).
//
// Replaces the flat unlit ford/creek/canal surfaces with one URP shader that carries everything the phase asks
// for without a single texture:
//   * two procedural normal waves scrolling in different directions (value-noise gradients, pure HLSL),
//   * a Fresnel term that tints the surface with the sky's horizon colour as the view grazes it,
//   * a biome absorption colour published by WaterSurfaceRules (clear teal highland streams, olive wetlands,
//     muddy canyon wash, slate city canals),
//   * a shoreline foam band where the water is shallow,
//   * an expanding vehicle wake ring centred on _WayfinderWakePos with _WayfinderWakeStrength.
//
// Every global below is published by WaterSurfaceView; at LEVEL < 5 the view restores the original material, so
// the baseline picture is untouched. Normals are built from the analytic gradients of two wave trains, which is
// cheaper than sampling a normal map and needs no texture memory on a phone.
Shader "Wayfinder/Water"
{
    Properties
    {
        _BaseMap("Base Map (unused, kept for material swaps)", 2D) = "white" {}
        _ShallowColor("Shallow Color", Color) = (0.35, 0.62, 0.60, 1)
        _DeepColor("Deep Color", Color) = (0.10, 0.28, 0.32, 1)
        _Smoothness("Smoothness", Range(0, 1)) = 0.92
        _WaveScale("Wave Scale", Float) = 0.55
        _WaveSpeed("Wave Speed", Float) = 1.0
        _FoamWidth("Foam Width (m)", Float) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent-10"
            "RenderPipeline" = "UniversalPipeline"
        }
        Cull Back
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "WayfinderWater"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WayfinderWaterVert
            #pragma fragment WayfinderWaterFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WayfinderHeightFog.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _ShallowColor;
                float4 _DeepColor;
                float _Smoothness;
                float _WaveScale;
                float _WaveSpeed;
                float _FoamWidth;
            CBUFFER_END

            // --- published by WaterSurfaceView (WaterSurfaceRules) --------------------------------
            float4 _WayfinderWaterAbsorption;   // rgb = biome body colour, a = absorption strength
            float4 _WayfinderSkyHorizon;        // reuse of the sky dome's horizon colour (AtmosphericSkyView)
            float4 _WayfinderSkyZenith;         // Phase I5: the dome's zenith, for the grazing-angle reflection
            float4 _WayfinderWakePos;           // xyz = vehicle position in the water, w = wake age (s)
            float  _WayfinderWakeStrength;      // 0 = no wake, 1 = full
            float  _WayfinderWaterDepth;        // metres of water under the surface at the body
            float  _WayfinderShoreFoam;         // 0..1 shoreline foam amount for this body
            float  _WayfinderWaterTime;         // seconds since the view started (scroll clock)
            float  _WayfinderWaterChop;         // Phase I4: wind-driven wave amplitude (global, 1 = authored)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WayfinderWaterVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            float WaterHash(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            // One scrolling wave train: height = sin(k·p + ωt), so the gradient is analytic and cheap.
            float2 WaveGradient(float2 p, float2 direction, float frequency, float speed, float amplitude)
            {
                float phase = dot(p, direction) * frequency + _WayfinderWaterTime * speed;
                return direction * (cos(phase) * frequency * amplitude);
            }

            half4 WayfinderWaterFrag(Varyings input) : SV_Target
            {
                float3 viewDir = normalize(_WorldSpaceCameraPos - input.positionWS);
                float2 p = input.positionWS.xz * max(0.05, _WaveScale);

                // Two trains at different angles and frequencies; the sum is a wandering cross-sea.
                // Phase I4: the climate's wind scales the swell, so a storm chops the ford and a calm
                // afternoon leaves it glassy. _WayfinderWaterChop defaults to 1 when nothing publishes it.
                float chop = max(0.05, _WayfinderWaterChop);
                float2 gradient = WaveGradient(p, normalize(float2(1.0, 0.35)), 2.4, 1.15 * _WaveSpeed, 0.045 * chop)
                                  + WaveGradient(p, normalize(float2(-0.4, 1.0)), 4.1, -0.85 * _WaveSpeed, 0.028 * chop)
                                  // Phase I5: a third, much finer train. Long swells alone read as plastic; the
                                  // small chop is what puts the sky's reflection into motion at phone resolution.
                                  + WaveGradient(p, normalize(float2(0.75, -0.66)), 9.7, 2.3 * _WaveSpeed,
                                      0.010 * chop);

                // --- vehicle wake ring ---------------------------------------------------------
                if (_WayfinderWakeStrength > 0.001)
                {
                    float2 toVehicle = input.positionWS.xz - _WayfinderWakePos.xz;
                    float wakeDistance = length(toVehicle);
                    float age = max(0.0, _WayfinderWakePos.w);
                    float3 radius = float3(1.2 + age * 3.4, 1.2 + (age - 0.55) * 3.4, 1.2 + (age - 1.1) * 3.4);
                    // Three trailing rings rather than one: a hull pushes a train of crests, and the gaps
                    // between them are what reads as motion from the driver's seat.
                    float ripple = 0.0;
                    ripple += (1.0 - saturate(abs(wakeDistance - radius.x) / 0.85)) * 1.0;
                    ripple += (1.0 - saturate(abs(wakeDistance - radius.y) / 0.75)) * 0.6;
                    ripple += (1.0 - saturate(abs(wakeDistance - radius.z) / 0.65)) * 0.35;
                    ripple *= sin(wakeDistance * 5.5 - age * 9.0) * saturate(_WayfinderWakeStrength);
                    gradient += normalize(toVehicle + 1e-4) * ripple * 0.55;
                }

                float3 normalWS = normalize(input.normalWS + float3(gradient.x, 0.0, gradient.y));

                // --- body colour --------------------------------------------------------------
                float depth = saturate(_WayfinderWaterDepth / 1.6);
                float3 body = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth);
                body = lerp(body, _WayfinderWaterAbsorption.rgb,
                            saturate(_WayfinderWaterAbsorption.a) * 0.65);

                // --- shoreline foam -----------------------------------------------------------
                float foam = 0.0;
                if (_WayfinderShoreFoam > 0.001)
                {
                    float shore = 1.0 - saturate(_WayfinderWaterDepth / max(0.05, _FoamWidth * 3.0));
                    foam = shore * _WayfinderShoreFoam * (0.55 + 0.45 * sin(_WayfinderWaterTime * 2.3 + p.x * 3.0));
                }

                // --- lighting and Fresnel -----------------------------------------------------
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 lighting = mainLight.color * saturate(dot(normalWS, mainLight.direction));
                half3 ambient = SampleSH(normalWS);

                // Schlick with a water F0 of 0.02: grazing angles are almost a mirror, a look-down is not.
                float cosTheta = saturate(dot(normalWS, viewDir));
                float fresnel = saturate(0.02 + 0.98 * pow(1.0 - cosTheta, 5.0));
                // The reflection is the dome itself: horizon at a glance, zenith steepening as the angle rises.
                half3 reflection = lerp(_WayfinderSkyHorizon.rgb, _WayfinderSkyZenith.rgb,
                                        saturate(1.0 - cosTheta) * 0.65);
                half3 color = body * (lighting * 0.55 + ambient * 0.75);
                color = lerp(color, reflection * (0.55 + 0.45 * lighting), saturate(fresnel * 0.95 + 0.05));
                // Specular glint along the wave normal.
                half3 halfDir = normalize(mainLight.direction + viewDir);
                color += mainLight.color * pow(saturate(dot(normalWS, halfDir)), 64.0) * _Smoothness;
                color = lerp(color, half3(0.92, 0.96, 0.98), saturate(foam));

                float alpha = saturate(0.55 + depth * 0.4 + foam * 0.3 + fresnel * 0.25);
                color = ApplyWayfinderHeightFog(color, input.positionWS);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}
