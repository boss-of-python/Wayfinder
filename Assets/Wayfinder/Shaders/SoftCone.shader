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
        _DepthFadeDistance ("Depth Fade Distance", Float) = 0.35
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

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
                float3 positionWS : TEXCOORD3;
                float4 screenPos : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                float _DepthFadeDistance;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float, _Intensity)
            UNITY_INSTANCING_BUFFER_END(Props)

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionWS = worldPos;
                OUT.positionCS = TransformWorldToHClip(worldPos);
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = _WorldSpaceCameraPos - worldPos;
                OUT.screenPos = ComputeScreenPos(OUT.positionCS);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                float axial = pow(saturate(1.0 - IN.uv.y), 1.8);
                float ndv = abs(dot(normalize(IN.normalWS), normalize(IN.viewDirWS)));
                float rim = pow(ndv, 1.5);
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 0.0001);
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float coneDepth = -TransformWorldToView(IN.positionWS).z;
                float depthFade = saturate((sceneDepth - coneDepth) / max(_DepthFadeDistance, 0.001));
                float4 color = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                float intensity = UNITY_ACCESS_INSTANCED_PROP(Props, _Intensity);
                float a = axial * rim * depthFade * intensity * color.a;
                return half4(color.rgb * a, a);
            }
            ENDHLSL
        }
    }
}
