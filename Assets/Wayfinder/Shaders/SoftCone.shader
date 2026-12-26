// Soft volumetric light cone (LEVEL 7 mobile path).
// Additive, depth-write off, axial falloff (bright at the lamp, gone at the far
// end) times a view-angle rim term so the silhouette edge never shows a hard
// line. The desktop-style 24-32 step ray march is the reference profile
// (KI-053); on phones the registered lamp/headlight cones carry the effect.
// Shader name must match VolumetricConeView.ShaderName.
Shader "Wayfinder/SoftCone"
{
    Properties
    {
        _Color ("Cone Colour", Color) = (1.0, 0.8, 0.5, 1.0)
        _Intensity ("Intensity", Float) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "SoftCone"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Intensity;
            CBUFFER_END

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float4 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(worldPos.xyz);
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = _WorldSpaceCameraPos - worldPos.xyz;
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float axial = pow(saturate(1.0 - IN.uv.y), 1.8);
                float ndv = abs(dot(normalize(IN.normalWS), normalize(IN.viewDirWS)));
                float rim = pow(ndv, 1.5);
                float a = axial * rim * _Intensity * _Color.a;
                return half4(_Color.rgb * a, a);
            }
            ENDHLSL
        }
    }
}
