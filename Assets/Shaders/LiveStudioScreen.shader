// ライブスタジオの大型LEDウォール用シェーダー。
// 画面全体を LED パネル（セル格子と隙間）として描き、ライブ映像風のアニメーションを自動で切り替えて流し続ける。
// 4 つのシーン（スペクトラム／リング／シンセウェーブのグリッド／プラズマ）を一定秒数ごとに切り替え、
// 全体に BPM に合わせた明滅とレーザーの筋を重ねる。HDR で出力するのでブルームがかかる。
Shader "AIVTuber/LiveStudioScreen"
{
    Properties
    {
        _Speed("Speed", Float) = 1
        _Intensity("HDR Intensity", Float) = 1.8
        _Cells("LED Cells (x, y)", Vector) = (192, 72, 0, 0)
        _Gap("LED Gap", Range(0, 0.45)) = 0.14
        _Bpm("BPM", Float) = 128
        _SceneSeconds("Seconds Per Scene", Float) = 14
        _ColorA("Color A", Color) = (1.0, 0.15, 0.6, 1)
        _ColorB("Color B", Color) = (0.1, 0.8, 1.0, 1)
        _ColorC("Color C", Color) = (0.6, 0.3, 1.0, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Speed;
                float _Intensity;
                float4 _Cells;
                float _Gap;
                float _Bpm;
                float _SceneSeconds;
                float4 _ColorA;
                float4 _ColorB;
                float4 _ColorC;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float hash11(float n)
            {
                return frac(sin(n * 127.1) * 43758.5453);
            }

            // スペクトラム：縦に並ぶ LED バーが音楽に合わせて上下する
            float3 SceneSpectrum(float2 uv, float t, float3 A, float3 B, float3 C)
            {
                float cols = 64.0;
                float column = floor(uv.x * cols);
                float h = hash11(column);
                float level = 0.18 + 0.72 * (0.5 + 0.5 * sin(t * (1.6 + h * 2.4) + h * 6.2831))
                              * (0.6 + 0.4 * sin(t * 0.7 + column * 0.3));
                float inColumn = step(0.18, frac(uv.x * cols)) * step(frac(uv.x * cols), 0.82);
                float bar = step(uv.y, level) * inColumn;
                float segment = step(0.2, frac(uv.y * 28.0));
                float3 gradient = lerp(lerp(A, B, saturate(uv.y * 1.3)), C, pow(uv.y, 3.0));
                float peak = step(abs(uv.y - level), 0.018) * inColumn;
                return gradient * bar * segment + C * peak + 0.05 * lerp(B, A, uv.y);
            }

            // リング：中心から広がる輪と放射状の光
            float3 SceneRings(float2 uv, float t, float aspect, float3 A, float3 B, float3 C)
            {
                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float d = length(p);
                float ring = abs(frac(d * 3.2 - t * 0.35) - 0.5) * 2.0;
                float ringLine = pow(saturate(1.0 - ring), 6.0);
                float angle = atan2(p.y, p.x);
                float spokes = pow(abs(sin(angle * 8.0 + t * 0.8)), 20.0) * smoothstep(1.2, 0.2, d);
                float3 c = lerp(A, B, 0.5 + 0.5 * sin(d * 4.0 - t));
                return c * ringLine + C * spokes * 0.8 + 0.04 * B;
            }

            // シンセウェーブ：水平線に沈む太陽と、手前に流れてくるグリッド
            float3 SceneGrid(float2 uv, float t, float aspect, float3 A, float3 B, float3 C)
            {
                float horizon = 0.46;
                float3 color = float3(0, 0, 0);
                if (uv.y > horizon)
                {
                    float k = (uv.y - horizon) / (1.0 - horizon);
                    color = lerp(C * 0.25, float3(0.02, 0.0, 0.04), k);
                    float2 sp = float2((uv.x - 0.5) * aspect, uv.y - 0.62);
                    float sun = smoothstep(0.31, 0.29, length(sp));
                    float bands = lerp(1.0, step(0.5, frac(uv.y * 34.0 - t * 0.4)), step(uv.y, 0.62));
                    color += lerp(A, B, saturate(uv.y * 1.6 - 0.6)) * sun * bands * 1.2;
                }
                else
                {
                    float depth = horizon / (horizon - uv.y + 0.001);
                    float2 g = float2((uv.x - 0.5) * aspect * depth * 1.5, depth - t * 0.8);
                    float2 f = abs(frac(g) - 0.5);
                    float lines = saturate(smoothstep(0.44, 0.5, f.x) + smoothstep(0.44, 0.5, f.y)) * saturate(1.5 / depth);
                    color = lerp(B, A, 0.5 + 0.5 * sin(t)) * lines * 1.3 + 0.01 * C;
                }
                return color;
            }

            // プラズマ：ゆっくり混ざり合う色の波
            float3 ScenePlasma(float2 uv, float t, float aspect, float3 A, float3 B, float3 C)
            {
                float2 p = uv * float2(aspect, 1.0) * 3.0;
                float v = sin(p.x + t * 0.7) + sin(p.y * 1.3 - t * 0.5)
                        + sin((p.x + p.y) * 0.8 + t * 0.4)
                        + sin(length(p - float2(aspect * 1.5, 1.5)) * 1.6 - t);
                v = v * 0.25 + 0.5;
                float3 c = lerp(lerp(A, B, v), C, saturate(sin(v * 6.2831 + t * 0.3) * 0.5 + 0.5));
                return c * 0.8;
            }

            // 全シーン共通：上から左右に振れるレーザーの筋
            float3 Beams(float2 uv, float t, float3 C)
            {
                float beams = 0.0;
                for (int i = 0; i < 5; i++)
                {
                    float x = 0.5 + 0.45 * sin(t * (0.4 + 0.13 * i) + i * 1.7);
                    float w = abs(uv.x - x - (uv.y - 1.0) * 0.2 * sin(t * 0.5 + i));
                    beams += pow(saturate(1.0 - w * 18.0), 3.0);
                }
                return beams * C * 0.35;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 cells = max(_Cells.xy, float2(8, 8));
                float aspect = cells.x / cells.y;
                float2 cellId = floor(input.uv * cells);
                float2 cellUv = frac(input.uv * cells);
                float2 pixelUv = (cellId + 0.5) / cells;

                // LED の粒（角の丸い四角）と、粒の間の黒い隙間
                float d = max(abs(cellUv.x - 0.5), abs(cellUv.y - 0.5));
                float led = 1.0 - smoothstep(0.5 - _Gap, 0.5 - _Gap + 0.06, d);

                float t = _Time.y * _Speed;
                float3 A = _ColorA.rgb;
                float3 B = _ColorB.rgb;
                float3 C = _ColorC.rgb;

                float sceneProgress = t / max(_SceneSeconds, 1.0);
                int sceneId = ((int)floor(sceneProgress)) % 4;
                float f = frac(sceneProgress);
                float fade = smoothstep(0.0, 0.05, f) * (1.0 - smoothstep(0.95, 1.0, f));

                float3 color;
                if (sceneId == 0) color = SceneSpectrum(pixelUv, t, A, B, C);
                else if (sceneId == 1) color = SceneRings(pixelUv, t, aspect, A, B, C);
                else if (sceneId == 2) color = SceneGrid(pixelUv, t, aspect, A, B, C);
                else color = ScenePlasma(pixelUv, t, aspect, A, B, C);

                color += Beams(pixelUv, t, C);

                float beat = pow(0.5 + 0.5 * cos(6.2831 * t * _Bpm / 60.0 / max(_Speed, 0.01)), 6.0);
                color *= (1.0 + 0.35 * beat) * fade;

                return half4(color * led * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
