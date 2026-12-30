// A sheet in front of the eyes: fades to black, and narrows the view while moving fast.
Shader "QuietHands/ViewOverlay"
{
    Properties
    {
        _Fade("Fade to black", Range(0,1)) = 0
        _Tunnel("Comfort vignette", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Overlay" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZTest Always ZWrite Off Cull Off
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Fade;
                half _Tunnel;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V Vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv * 2 - 1;
                return o;
            }
            half4 Frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // The sheet is 1.6 m wide at 0.2 m, so r = 0.25 is about 45 degrees from the centre.
                half r = length(i.uv);
                half inner = lerp(0.60h, 0.13h, _Tunnel);
                half ring = _Tunnel > 0.001h ? smoothstep(inner, inner + 0.10h, r) : 0;
                return half4(0, 0, 0, max(_Fade, ring));
            }
            ENDHLSL
        }
    }
}
