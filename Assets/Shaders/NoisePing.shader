// A glowing shell that the player monster sees through walls wherever something makes a noise.
Shader "QuietHands/NoisePing"
{
    Properties { _Colour("Colour", Color) = (1, .16, .08, .7) }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+50" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZTest Always ZWrite Off Cull Back
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Colour;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; half3 normal : TEXCOORD0; half3 view : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V Vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.normal = TransformObjectToWorldNormal(v.normalOS);
                o.view = GetWorldSpaceViewDir(world);
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half edge = 1 - saturate(dot(normalize(i.normal), normalize(i.view)));
                return half4(_Colour.rgb, _Colour.a * (.18h + .82h * edge * edge));
            }
            ENDHLSL
        }
    }
}
