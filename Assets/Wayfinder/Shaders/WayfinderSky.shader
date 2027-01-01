// Wayfinder procedural sky dome (Phase H1, part A — LEVEL >= 5).
//
// Why not Skybox/Procedural: the stock shader is a physically-styled atmosphere with exactly one
// homogeneous medium and no cloud, no stars and no per-biome grading. Phase H1 asks for an
// elevation-keyed Rayleigh/Mie dome with a moving two-layer cloud plane, a star field that only
// appears when the sky is clear, and a horizon colour the biomes can lean (see AtmosphericSkyRules).
//
// Everything the fragment needs arrives as globals published by AtmosphericSkyView from
// AtmosphericSkyRules.Evaluate(); the material itself is stateless, so the skybox can be swapped
// per camera and a capture at a frozen time is reproducible.
//
// Cost: no textures, no derivatives beyond one 4-octave value-noise fBm, one star cell hash. The
// whole dome is one full-screen draw, which is why LEVEL 5 can afford it on a Moto G45-class GPU.
Shader "Wayfinder/Sky"
{
    Properties
    {
        // Kept empty on purpose: all inputs are globals (documented above) so no material instance
        // can silently disagree with the rules mainframe.
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }
        Cull Off
        ZWrite Off
        ZTest LEqual

        Pass
        {
            Name "WayfinderSky"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WayfinderSkyVert
            #pragma fragment WayfinderSkyFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // --- published by AtmosphericSkyView (one place: AtmosphericSkyRules) ---------------
            float4 _WayfinderSkyZenith;     // linear RGB of the dome overhead
            float4 _WayfinderSkyHorizon;    // linear RGB at the horizon
            float4 _WayfinderSkyGround;     // linear RGB of the haze under the horizon
            float4 _WayfinderSunDirection;  // xyz = unit vector towards the sun
            float4 _WayfinderSunDiscColor;  // linear RGB of the disc
            float  _WayfinderCloudCoverage; // 0..1
            float  _WayfinderCloudDensity;  // 0..1 opacity multiplier
            float2 _WayfinderCloudOffset;   // accumulated scroll, dome fractions
            float  _WayfinderStarVisibility; // 0 in daylight, 1 on a clear night
            float  _WayfinderMieGlow;       // 0..1 halo around the disc
            float  _WayfinderSkyExposure;   // 1 = neutral

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dirWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WayfinderSkyVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                // The skybox mesh is centred on the camera, so its object-space position *is* the
                // view direction — no matrix inverse needed in the fragment.
                output.dirWS = input.positionOS.xyz;
                return output;
            }

            float SkyHash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float SkyValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = SkyHash(i);
                float b = SkyHash(i + float2(1.0, 0.0));
                float c = SkyHash(i + float2(0.0, 1.0));
                float d = SkyHash(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            // Four octaves is the most a phone can spend on a full-screen pass; the fourth is mostly
            // texture, the first two are the shape.
            float SkyFbm(float2 p)
            {
                float sum = 0.0;
                float amplitude = 0.5;
                [unroll]
                for (int i = 0; i < 4; i++)
                {
                    sum += SkyValueNoise(p) * amplitude;
                    p = p * 2.03 + 17.0;
                    amplitude *= 0.5;
                }
                return sum;
            }

            half4 WayfinderSkyFrag(Varyings input) : SV_Target
            {
                float3 dir = normalize(input.dirWS);
                float3 sunDir = normalize(_WayfinderSunDirection.xyz);
                float up = saturate(dir.y);

                // Elevation gradient: the horizon colour dominates the bottom third, the dome colour
                // the top half. The exponent is what makes a sunset's band stay close to the ground.
                float horizonBand = pow(saturate(1.0 - up), 5.0);
                float3 color = lerp(_WayfinderSkyZenith.rgb, _WayfinderSkyHorizon.rgb, horizonBand);

                // Below the horizon the dome blends into the ground haze so the terrain edge is soft.
                float below = saturate(-dir.y * 6.0);
                color = lerp(color, _WayfinderSkyGround.rgb, below);

                // --- sun --------------------------------------------------------------------
                float cosSun = saturate(dot(dir, sunDir));
                float disc = smoothstep(0.99900, 0.99975, cosSun);
                float mie = pow(cosSun, 12.0) * _WayfinderMieGlow;
                color += _WayfinderSunDiscColor.rgb * (disc * 4.0 + mie * 0.55);

                // --- stars ------------------------------------------------------------------
                if (_WayfinderStarVisibility > 0.001 && dir.y > 0.02)
                {
                    float2 skyUv = float2(atan2(dir.z, dir.x), asin(clamp(dir.y, -1.0, 1.0)));
                    float2 cells = skyUv * 48.0;
                    float2 cell = floor(cells);
                    float2 local = frac(cells) - 0.5;
                    float rnd = SkyHash(cell);
                    float star = step(0.982, rnd) * saturate(1.0 - length(local) * 3.0);
                    float twinkle = 0.72 + 0.28 * sin(_Time.y * 1.7 + rnd * 37.0);
                    color += half3(0.86, 0.90, 1.0) * (star * twinkle * _WayfinderStarVisibility) *
                             saturate(dir.y * 4.0);
                }

                // --- clouds -----------------------------------------------------------------
                // The plane is projected from the dome: dividing by (y + k) keeps cells near the
                // horizon from stretching to infinity, which is what a real cloud deck looks like.
                float2 planePos = dir.xz / max(0.10, dir.y + 0.16);
                float shape = SkyFbm(planePos * 0.55 + _WayfinderCloudOffset);
                float threshold = lerp(0.78, 0.30, saturate(_WayfinderCloudCoverage));
                float cloud = smoothstep(threshold, threshold + 0.16, shape);
                cloud *= saturate(_WayfinderCloudDensity) * saturate(dir.y * 3.0 + 0.35);

                if (cloud > 0.001)
                {
                    // Cloud tops catch the sun, bases stay in the dome's own colour.
                    float lit = saturate(dot(dir, sunDir) * 0.5 + 0.5);
                    float3 cloudColor = lerp(_WayfinderSkyZenith.rgb * 0.75, _WayfinderSkyHorizon.rgb * 1.15, 0.55);
                    cloudColor = lerp(cloudColor, _WayfinderSunDiscColor.rgb * 1.1, lit * (1.0 - cloud) * 0.45);
                    color = lerp(color, cloudColor, saturate(cloud));
                }

                color *= max(0.05, _WayfinderSkyExposure);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
