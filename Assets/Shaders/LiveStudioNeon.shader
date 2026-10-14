// ライブスタジオのネオン管・電球・足あと用。HDR の単色を出し、uv.x 方向に光が流れる（チェイス）か、ゆっくり明滅する。
// _BaseColor はマテリアル側でも MaterialPropertyBlock でも変えられる。
Shader "AIVTuber/LiveStudioNeon"
{
    Properties
    {
        [HDR] _BaseColor("Color", Color) = (1, 0.3, 0.8, 1)
        _Intensity("HDR Intensity", Float) = 3
        _ChaseSpeed("Chase Speed", Float) = 0.4
        _ChaseScale("Chase Count", Float) = 3
        _ChaseDepth("Chase Depth (0 = steady)", Range(0, 1)) = 0.45
        _Twinkle("Twinkle Depth (0 = steady)", Range(0, 1)) = 0
        _TwinkleSpeed("Twinkle Speed", Float) = 1
        _Phase("Twinkle Phase", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float _Intensity;
                float _ChaseSpeed;
                float _ChaseScale;
                float _ChaseDepth;
                float _Twinkle;
                float _TwinkleSpeed;
                float _Phase;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float wave = 0.5 + 0.5 * sin((input.uv.x * _ChaseScale - _Time.y * _ChaseSpeed) * 6.2831);
                float level = lerp(1.0, 0.35 + 0.65 * wave * wave, _ChaseDepth);
                // ゆっくり呼吸するように明るさを変える（電球・足あと用。_Phase で一つずつずらす）
                float twinkle = 0.5 + 0.5 * sin(_Time.y * _TwinkleSpeed + _Phase);
                level *= lerp(1.0, twinkle, _Twinkle);
                return half4(_BaseColor.rgb * _Intensity * level, 1.0);
            }
            ENDHLSL
        }
    }
}
