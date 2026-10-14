// ムービングライトの光の筋（スモークに当たった光）を描く半透明・加算シェーダー。
// LiveStudioBackground が作る円すいメッシュ用：uv.y が根元 0 → 先端 1。
// 根元ほど明るく、輪郭（視線と平行な面）ほど薄くして、柔らかい光の柱に見せる。
Shader "AIVTuber/LiveStudioBeam"
{
    Properties
    {
        [HDR] _BaseColor("Color", Color) = (1, 1, 1, 1)
        _Intensity("Intensity", Float) = 0.35
        _Falloff("Length Falloff", Float) = 1.6
        _EdgeSoftness("Edge Softness", Float) = 1.5
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Intensity;
                float _Falloff;
                float _EdgeSoftness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirWS = GetWorldSpaceViewDir(positionWS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float facing = abs(dot(normalize(input.normalWS), normalize(input.viewDirWS)));
                float edge = pow(facing, _EdgeSoftness);
                float along = pow(saturate(1.0 - input.uv.y), _Falloff);
                float start = smoothstep(0.0, 0.04, input.uv.y);
                return half4(_BaseColor.rgb * _Intensity * edge * along * start, 0.0);
            }
            ENDHLSL
        }
    }
}
