// Cheap wet-looking surface for Quest: texture x vertex colour, normal map, specular shine and fog.
Shader "QuietHands/WetSurface"
{
    Properties
    {
        [MainTexture] _BaseMap("Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Colour", Color) = (1,1,1,1)
        [Normal] _BumpMap("Normal map", 2D) = "bump" {}
        _BumpScale("Normal strength", Range(0,2)) = 1
        _Smoothness("Wetness", Range(0,1)) = 0.6
        _Shine("Shine strength", Range(0,1)) = 0.35
        [HDR] _EmissionColor("Glow", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half _BumpScale;
            half _Smoothness;
            half _Shine;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma shader_feature_local _STORED_LIGHT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #include "LampLevels.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float4 stored : TEXCOORD2;
                float4 storedWay : TEXCOORD3;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 vertexSH : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half3 normalWS : TEXCOORD3;
                half4 tangentWS : TEXCOORD4;
                half4 color : COLOR;
                half4 fogAndVertexLight : TEXCOORD5;
                #if _STORED_LIGHT
                    half4 stored : TEXCOORD6;
                    half4 storedWay : TEXCOORD7;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                VertexNormalInputs n = GetVertexNormalInputs(v.normalOS, v.tangentOS);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = n.normalWS;
                o.tangentWS = half4(n.tangentWS, v.tangentOS.w * GetOddNegativeScale());
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.color = v.color;
                #if !_STORED_LIGHT
                    // Furniture keeps the light it gets off the walls here. Everything else has none.
                    half off = 1 - v.color.a;
                    o.color.a = off * off * (_QHLampCount < 1 ? 1 : _QHLampAverage);
                #endif
                o.vertexSH = SampleSHVertex(o.normalWS);
                o.fogAndVertexLight = half4(ComputeFogFactor(p.positionCS.z), VertexLighting(p.positionWS, n.normalWS));
                #if _STORED_LIGHT
                    o.stored = half4(v.stored.rgb * LampLevel(p.positionWS), v.stored.a);
                    o.storedWay = v.storedWay;
                #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                half3 bitangent = i.tangentWS.w * cross(i.normalWS, i.tangentWS.xyz);

                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.normalWS = normalize(mul(normalTS, half3x3(i.tangentWS.xyz, bitangent, i.normalWS)));
                d.viewDirectionWS = SafeNormalize(GetCameraPositionWS() - i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.vertexLighting = i.fogAndVertexLight.yzw;
                d.bakedGI = SampleSHPixel(i.vertexSH, d.normalWS);
                #if !_STORED_LIGHT
                    d.bakedGI += i.color.a;
                #endif
                #if _STORED_LIGHT
                    // Bumps catch the light from the side it comes from. A little even light keeps dark corners readable.
                    half bump = saturate(dot(d.normalWS, i.storedWay.xyz)) / max(.25h, dot(i.normalWS, i.storedWay.xyz));
                    half3 stored = i.stored.rgb * lerp(1, min(bump, 1.8h), saturate(i.storedWay.w));
                    d.bakedGI = stored + unity_AmbientSky.rgb * i.stored.a * i.stored.a;
                #endif
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = tex.rgb * _BaseColor.rgb * i.color.rgb;
                s.alpha = 1;
                s.specular = _Shine.xxx * lerp(0.5h, 1.0h, tex.a);
                s.smoothness = _Smoothness;
                s.normalTS = normalTS;
                s.emission = _EmissionColor.rgb;
                s.occlusion = 1;

                half4 c = UniversalFragmentBlinnPhong(d, s);
                #if _STORED_LIGHT
                    // Wet glints from the nearest lamps, only where their light really lands.
                    half3 glint = 0;
                    half power = exp2(10 * _Smoothness + 1);
                    for (int n = 0; n < min(5, (int)_QHLampCount); n++)
                    {
                        float3 to = _QHLamps[n].xyz - i.positionWS;
                        float far2 = max(dot(to, to), .01);
                        half3 way = to * rsqrt(far2);
                        half shine = pow(saturate(dot(d.normalWS, normalize(way + d.viewDirectionWS))), power) * step(0, dot(d.normalWS, way));
                        glint += _QHLampColours[n].rgb * (_QHLamps[n].w * shine * saturate(1 - far2 * .0095) / far2);
                    }
                    c.rgb += glint * s.specular * saturate(dot(stored, half3(1.2h, 2.4h, .6h)));
                #endif
                c.rgb = MixFog(c.rgb, i.fogAndVertexLight.x);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 Vert(A v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 l = normalize(_LightPosition - p);
                #else
                    float3 l = _LightDirection;
                #endif
                float4 c = TransformWorldToHClip(ApplyShadowBias(p, n, l));
                #if UNITY_REVERSED_Z
                    c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return c;
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V Vert(A v)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }
            half4 Frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
