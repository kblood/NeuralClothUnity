// SPDX-License-Identifier: Apache-2.0
Shader "NeuralCloth/Fallback"
{
    Properties { [MainColor] _BaseColor ("Color", Color) = (0.12,0.35,0.65,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            CBUFFER_END
            struct A { float3 positionOS:POSITION; float3 normalOS:NORMAL; };
            struct V { float4 positionCS:SV_POSITION; float3 normalWS:TEXCOORD0; };
            V Vert(A a) { V o; o.positionCS=TransformObjectToHClip(a.positionOS); o.normalWS=TransformObjectToWorldNormal(a.normalOS); return o; }
            half4 Frag(V v):SV_Target { float light=.3+.7*abs(dot(normalize(v.normalWS),normalize(float3(.3,.8,.5)))); return half4(_BaseColor.rgb*light,_BaseColor.a); }
            ENDHLSL
        }
    }
}
