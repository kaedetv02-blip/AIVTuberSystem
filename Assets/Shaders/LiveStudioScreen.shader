// ライブスタジオの大型LEDウォール用シェーダー。
// 画面全体を LED パネル（粒と隙間）として描き、ライブ映像風のシーンを一定秒数ごとにクロスフェードで切り替えて流し続ける。
// シーン：オーロラのリボン／ネオンのトンネル／ミラーイコライザー／シンセウェーブの太陽／万華鏡。
// 上からビートに合わせた明滅・斜めの光のスイープ・周辺減光を重ねる。HDR で出力するのでブルームがかかる。
// _Variant を変えると、同じマテリアル設定のまま別の時間・別のシーンを流す（サイドの縦長パネル用）。
Shader "AIVTuber/LiveStudioScreen"
{
    Properties
    {
        _Speed("Speed", Float) = 1
        _Intensity("HDR Intensity", Float) = 1.6
        _Cells("LED Cells (x, y)", Vector) = (240, 100, 0, 0)
        _Gap("LED Gap", Range(0, 0.45)) = 0.12
        _Bpm("BPM", Float) = 124
        _SceneSeconds("Seconds Per Scene", Float) = 12
        _Variant("Variant (0 = main, 1+ = side)", Float) = 0
        _ColorA("Color A (magenta)", Color) = (1.0, 0.18, 0.58, 1)
        _ColorB("Color B (cyan)", Color) = (0.13, 0.83, 1.0, 1)
        _ColorC("Color C (violet)", Color) = (0.48, 0.17, 1.0, 1)
        _ColorD("Color D (warm white)", Color) = (1.0, 0.86, 0.72, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Off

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
                float _Variant;
                float4 _ColorA;
                float4 _ColorB;
                float4 _ColorC;
                float4 _ColorD;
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

            float hash11(float n) { return frac(sin(n * 127.1) * 43758.5453); }

            float3 Palette(float k, float3 A, float3 B, float3 C)
            {
                k = frac(k);
                if (k < 0.3333) return lerp(A, C, k * 3.0);
                if (k < 0.6666) return lerp(C, B, (k - 0.3333) * 3.0);
                return lerp(B, A, (k - 0.6666) * 3.0);
            }

            float3 Backdrop(float2 uv, float3 C)
            {
                // どのシーンでも真っ黒にはせず、下から紫がうっすら上がる
                return C * 0.05 * (1.0 - uv.y) + 0.004;
            }

            // 0: オーロラのリボン。細い光の帯がゆったり流れる
            float3 SceneRibbons(float2 uv, float t, float aspect, float3 A, float3 B, float3 C, float3 D)
            {
                float3 color = Backdrop(uv, C);
                [unroll] for (int i = 0; i < 6; i++)
                {
                    float fi = i;
                    float y = 0.5 + 0.22 * sin(uv.x * aspect * (0.9 + fi * 0.17) + t * (0.35 + fi * 0.06) + fi * 1.3)
                                  + 0.06 * sin(uv.x * aspect * 3.1 - t * 0.8 + fi);
                    float d = abs(uv.y - y);
                    float core = exp(-d * 180.0);
                    float glow = exp(-d * 22.0) * 0.35;
                    color += Palette(fi / 6.0 + t * 0.03 + uv.x * 0.2, A, B, C) * (core + glow);
                }
                color += D * exp(-abs(uv.y - 0.5) * 60.0) * 0.08;
                return color;
            }

            // 1: ネオンのトンネル。四角い光の枠が奥から手前へ迫ってくる
            float3 SceneTunnel(float2 uv, float t, float aspect, float3 A, float3 B, float3 C, float3 D)
            {
                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float r = max(abs(p.x) / aspect * 1.6, abs(p.y)) + 0.0001;
                float depth = 0.25 / r + t * 0.9;
                float frame = abs(frac(depth) - 0.5);
                float lines = exp(-frame * 30.0) * saturate(r * 3.0);
                float3 c = Palette(floor(depth) * 0.17, A, B, C);
                float angle = atan2(p.y, p.x);
                float rays = pow(abs(sin(angle * 6.0 + t * 0.2)), 40.0) * saturate(r * 2.0) * 0.5;
                float center = exp(-r * 9.0);
                return Backdrop(uv, C) + c * lines * 1.2 + B * rays + D * center * 0.9;
            }

            // 2: ミラーイコライザー。中央線から上下対称に伸びる細いバー
            float3 SceneEqualizer(float2 uv, float t, float aspect, float3 A, float3 B, float3 C, float3 D)
            {
                float cols = 72.0;
                float column = floor(uv.x * cols);
                float h = hash11(column + 3.0);
                float beat = pow(0.5 + 0.5 * cos(6.2831 * t * _Bpm / 60.0), 4.0);
                float center = 1.0 - abs(column / cols - 0.5) * 1.4;
                float level = (0.06 + 0.32 * center) * (0.55 + 0.45 * sin(t * (1.2 + h * 2.6) + h * 6.2831)) * (0.75 + 0.35 * beat);
                float dy = abs(uv.y - 0.5);
                float inColumn = step(0.22, frac(uv.x * cols)) * step(frac(uv.x * cols), 0.78);
                float bar = step(dy, level) * inColumn;
                float3 c = lerp(B, A, saturate(dy / 0.4));
                float tip = exp(-abs(dy - level) * 160.0) * inColumn;
                float horizon = exp(-dy * 90.0);
                return Backdrop(uv, C) + c * bar * (0.55 + 0.45 * (dy / max(level, 0.001))) + D * tip * 0.8 + C * horizon * 0.6;
            }

            // 3: シンセウェーブ。縞の入った太陽と、手前に流れてくるグリッド
            float3 SceneSunset(float2 uv, float t, float aspect, float3 A, float3 B, float3 C, float3 D)
            {
                float horizon = 0.42;
                float3 color;
                if (uv.y > horizon)
                {
                    float k = (uv.y - horizon) / (1.0 - horizon);
                    color = lerp(A * 0.22, float3(0.01, 0.0, 0.03), pow(k, 0.6));
                    float2 sp = float2((uv.x - 0.5) * aspect, uv.y - 0.6);
                    float sunMask = smoothstep(0.29, 0.28, length(sp));
                    float stripe = step(0.0, sin((uv.y - t * 0.03) * 90.0) + (uv.y - 0.45) * 12.0);
                    float3 sun = lerp(A, D, saturate((uv.y - 0.35) * 2.2));
                    color += sun * sunMask * stripe * 1.3;
                    color += A * exp(-length(sp) * 6.0) * 0.25;
                }
                else
                {
                    float depth = horizon / (horizon - uv.y + 0.002);
                    float2 g = float2((uv.x - 0.5) * aspect * depth * 1.4, depth - t * 1.1);
                    float2 f = abs(frac(g) - 0.5);
                    float lines = saturate(exp(-f.x * 40.0 / depth) + exp(-f.y * 40.0 / depth)) * saturate(2.0 / depth);
                    color = lerp(C, B, uv.y / horizon) * lines * 1.4 + A * exp(-(horizon - uv.y) * 25.0) * 0.5;
                }
                return color;
            }

            // 4: 万華鏡。回転する幾何学模様がゆっくり咲く
            float3 SceneKaleido(float2 uv, float t, float aspect, float3 A, float3 B, float3 C, float3 D)
            {
                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float r = length(p);
                float a = atan2(p.y, p.x) + t * 0.12;
                float seg = 6.2831 / 8.0;
                a = abs(fmod(a + 100.0 * seg, seg) - seg * 0.5);
                float2 q = float2(cos(a), sin(a)) * r;
                float pattern = sin(q.x * 18.0 - t * 1.4) * sin(q.y * 22.0 + t * 0.9);
                float edges = exp(-abs(pattern) * 10.0);
                float petals = exp(-abs(sin(r * 14.0 - t * 1.2)) * 6.0) * 0.5;
                float3 c = Palette(r * 0.9 - t * 0.05, A, B, C);
                return Backdrop(uv, C) + c * (edges + petals) * smoothstep(0.75, 0.05, r) + D * exp(-r * 14.0) * 0.6;
            }

            float3 RenderScene(int id, float2 uv, float t, float aspect, float3 A, float3 B, float3 C, float3 D)
            {
                if (id == 0) return SceneRibbons(uv, t, aspect, A, B, C, D);
                if (id == 1) return SceneTunnel(uv, t, aspect, A, B, C, D);
                if (id == 2) return SceneEqualizer(uv, t, aspect, A, B, C, D);
                if (id == 3) return SceneSunset(uv, t, aspect, A, B, C, D);
                return SceneKaleido(uv, t, aspect, A, B, C, D);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 cells = max(_Cells.xy, float2(8, 8));
                float aspect = cells.x / cells.y;
                float2 cellId = floor(input.uv * cells);
                float2 cellUv = frac(input.uv * cells);
                float2 uv = (cellId + 0.5) / cells;

                // LED の粒（角の丸い四角）と粒の間の黒い隙間
                float d = max(abs(cellUv.x - 0.5), abs(cellUv.y - 0.5));
                float led = 1.0 - smoothstep(0.5 - _Gap, 0.5 - _Gap + 0.08, d);
                led = lerp(0.12, 1.0, led);

                float t = _Time.y * _Speed + _Variant * 37.0;
                float3 A = _ColorA.rgb;
                float3 B = _ColorB.rgb;
                float3 C = _ColorC.rgb;
                float3 D = _ColorD.rgb;

                float progress = t / max(_SceneSeconds, 1.0);
                int current = ((int)floor(progress) + (int)_Variant * 2) % 5;
                int next = (current + 1) % 5;
                float blend = smoothstep(0.86, 1.0, frac(progress));

                float3 color = RenderScene(current, uv, t, aspect, A, B, C, D);
                if (blend > 0.0) color = lerp(color, RenderScene(next, uv, t, aspect, A, B, C, D), blend);

                // ビートで少しだけ明るく
                float beat = pow(0.5 + 0.5 * cos(6.2831 * t * _Bpm / 60.0), 8.0);
                color *= 1.0 + 0.25 * beat;

                // 数秒おきに斜めに走る光のスイープ
                float sweepPos = frac(t * 0.11) * 2.6 - 0.8;
                float sweep = exp(-abs(uv.x + uv.y * 0.35 - sweepPos) * 28.0);
                color += D * sweep * 0.22;

                // 周辺減光
                float2 v = uv - 0.5;
                color *= saturate(1.15 - dot(v, v) * 1.3);

                return half4(color * led * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
