Shader "IceSurvival/Abyss"
{
    Properties { _BaseColor("Lava", Color) = (0.42,0.065,0.016,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; };
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END
            Varyings vert(Attributes input) { Varyings o; o.world = TransformObjectToWorld(input.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.world); return o; }
            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.world.xz * 0.35;
                float t = _Time.y * 0.4;
                p += float2(sin(p.y * 1.8 + t), cos(p.x * 1.5 - t * 0.8)) * 0.45;
                
                // 溶岩の割れ目・脈動
                float fissure = abs(sin(p.x * 2.2) * sin(p.y * 1.9));
                float flow = sin(p.x * 3.0 + p.y * 2.0 + t * 1.5) * 0.5 + 0.5;
                float glow = 1.0 - smoothstep(0.02, 0.18, fissure);
                
                // 明るい燃え盛る溶岩カラー
                half3 darkLava = half3(0.45, 0.06, 0.01); // 固まりかけの暗いマグマ
                half3 brightLava = half3(1.4, 0.35, 0.04); // 燃える溶岩
                half3 hotCore = half3(2.5, 1.4, 0.3);      // 超高温の白熱コア（HDR発光）
                
                half3 color = lerp(darkLava, brightLava, flow * 0.6 + glow * 0.4);
                color += hotCore * pow(glow, 2.5) * 1.4;
                
                // 呼吸するように脈打つ熱気
                color *= (0.88 + 0.12 * sin(t * 2.5));
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }
}
