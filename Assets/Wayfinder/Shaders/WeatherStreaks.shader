// Prompt 9 / LEVEL 8 GPU weather streaks (KI-051).
//
// Every particle is one instance of a unit quad. The CPU never rewrites the
// instance matrices: the vertex shader recentres the whole field on the camera
// and wraps it inside a fixed box, so a million-metre drive costs the same as
// standing still. Drift and fall come in as accumulated globals (never as
// absolute time), which is what stops the ISS-008 teleport bug where steering
// snapped every streak to a new position.
//
// Mode (rain / dust / snow) only changes the fragment look: the CPU already
// baked the per-mode streak length into the instance scale.
Shader "Wayfinder/WeatherStreaks"
{
    Properties
    {
        _BaseColor ("Base Colour", Color) = (0.75, 0.82, 0.95, 0.14)
        _Brightness ("Brightness", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "WeatherStreaks"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Brightness;
            CBUFFER_END

            // Published by WeatherStreaksView every frame.
            float3 _WayfinderWeatherCentre;
            float _WayfinderWeatherHalfExtent;
            float3 _WayfinderWeatherDrift;
            float _WayfinderWeatherFall;
            float _WayfinderWeatherLean;
            float _WayfinderWeatherLamp;
            float _WayfinderWeatherMode;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fade : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            // Wrap x into [-extent, extent) without the CPU ever touching the
            // instance matrices.
            float WrapCentred(float x, float extent)
            {
                return x - extent * floor(x / (2.0 * extent) + 0.5);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);

                // Translation column = the particle's static offset in the box.
                // Rotation/scale stay in the 3x3 so the quad keeps its direction
                // and streak length after the wrap.
                float3 offset = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23);
                offset += _WayfinderWeatherDrift;
                offset.y -= _WayfinderWeatherFall;

                float leanCos = cos(_WayfinderWeatherLean);
                float leanSin = sin(_WayfinderWeatherLean);
                float3 leaned = float3(
                    offset.x * leanCos + offset.y * leanSin,
                    offset.y * leanCos - offset.x * leanSin,
                    offset.z);

                float extent = max(1.0, _WayfinderWeatherHalfExtent);
                float3 local = float3(
                    WrapCentred(leaned.x, extent),
                    WrapCentred(leaned.y, extent * 0.5),
                    WrapCentred(leaned.z, extent));

                float3 world = _WayfinderWeatherCentre + local +
                    mul((float3x3)unity_ObjectToWorld, IN.positionOS.xyz);

                OUT.positionCS = TransformWorldToHClip(world);
                OUT.uv = IN.uv;

                // Fade toward the box walls so the wrap seam never pops.
                float2 planar = float2(local.x, local.z) / extent;
                OUT.fade = saturate(1.0 - dot(planar, planar));
                return OUT;
            }

            float4 frag(Varyings IN) : SV_Target
            {
                float4 colour = _BaseColor;
                if (_WayfinderWeatherMode > 2.5)      // snow: soft round flake
                    colour.a *= saturate(1.0 - length(IN.uv * 2.0 - 1.0));
                else if (_WayfinderWeatherMode > 1.5) // dust: faint haze mote
                    colour.a *= 0.55;
                colour.rgb *= _Brightness * (1.0 + _WayfinderWeatherLamp * 1.6);
                colour.a *= IN.fade;
                return colour;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
