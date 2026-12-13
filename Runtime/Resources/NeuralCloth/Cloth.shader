// SPDX-License-Identifier: Apache-2.0
Shader "NeuralCloth/Cloth"
{
    Properties { _BaseColor ("Color", Color) = (0.12,0.35,0.65,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 5.0
            #pragma only_renderers d3d11
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            ByteAddressBuffer _Positions;
            ByteAddressBuffer _Normals;
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; uint id : SV_VertexID; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformWorldToHClip(asfloat(_Positions.Load3(v.id * 16)));
                o.normalWS = asfloat(_Normals.Load3(v.id * 16));
                return o;
            }
            half4 Frag(Varyings v) : SV_Target
            {
                float light = 0.3 + 0.7 * abs(dot(normalize(v.normalWS), normalize(float3(0.3,0.8,0.5))));
                return half4(_BaseColor.rgb * light, _BaseColor.a);
            }
            ENDHLSL
        }
    }
}
