Shader "IceSurvival/Frosted Ice"
{
    Properties
    {
        [MainColor] _BaseColor("Tile Color", Color) = (0.35,0.48,0.65,1)
        [HDR] _EmissionColor("Warning Glow", Color) = (0,0,0,1)
        _RimColor("Edge Rim", Color) = (0.28,0.75,0.95,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _RimColor;
            CBUFFER_END
            Varyings vert(Attributes input)
            {
                Varyings o; o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS); o.uv = input.uv; return o;
            }
            half4 frag(Varyings input) : SV_Target
            {
                Light light = GetMainLight();
                half diffuse = saturate(dot(normalize(input.normalWS), light.direction));
                
                // タイル表面：明るく鮮やかなクリスタルアイス
                half3 baseCol = _BaseColor.rgb;
                half3 surface = baseCol * (0.60 + diffuse * 0.42);
                
                // 六角形の上面と側面のエッジ検出
                float isTop = saturate(input.normalWS.y);
                float distFromCenter = length(input.uv - float2(0.5, 0.5)) * 2.0;
                
                // 上面の外周ネオンリム
                float topEdge = smoothstep(0.70, 0.98, distFromCenter) * isTop;
                
                // 側面のエッジネオンリム
                float sideBorder = min(input.uv.x, 1.0 - input.uv.x);
                float sideEdge = (1.0 - smoothstep(0.01, 0.08, sideBorder)) * (1.0 - isTop);
                
                float edge = max(topEdge, sideEdge);
                
                // ネオンリム発光。面取りした縁がはっきり立つよう強めにする。
                surface += _RimColor.rgb * edge * 1.28;

                // Fine frost bands and fractured seams give the ice depth without textures.
                float2 p = (input.uv - 0.5) * 2.0;
                float frost = sin(p.x * 43.0 + sin(p.y * 17.0)) * sin(p.y * 37.0);
                // 中心から縁へ明度と色相が変わる、はっきりした氷のグラデーション。
                float centerGradient = pow(saturate(1.0 - dot(p, p) * 0.58), 1.55);
                float verticalGradient = saturate(p.y * 0.5 + 0.5);
                half3 gradientTint = lerp(baseCol * 0.68, _RimColor.rgb * 1.18, verticalGradient * 0.72 + 0.12);
                surface = lerp(surface, gradientTint * (0.82 + centerGradient * 0.58), isTop);
                float cushion = pow(saturate(1.0 - dot(p, p) * 0.65), 2.0);
                float softHighlight = exp(-dot(p - float2(-0.25, 0.25), p - float2(-0.25, 0.25)) * 5.0);
                surface += (_RimColor.rgb * (0.18 + cushion * 0.30) + half3(0.25, 0.32, 0.38) * softHighlight * 1.35) * isTop;
                float seam = abs(p.x + sin(p.y * 13.0) * 0.055);
                float branch = abs(p.y - p.x * 0.65 + sin(p.x * 19.0) * 0.035);
                float cracks = 1.0 - smoothstep(0.008, 0.025, min(seam, branch));
                surface += _RimColor.rgb * cracks * isTop * 0.05;
                
                // 崩落警告時の赤色発光
                surface += _EmissionColor.rgb * (0.65 + cracks * isTop * 1.8 + edge * 0.5);
                
                return half4(surface, 1.0);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
