// ねこ部屋の大型スクリーン用シェーダー（のんびりしたBGMに合わせた、ゆっくり動く猫テーマの映像）。
// シーンを長めの秒数でゆっくりクロスフェードしながら流し続ける。
//   0: 月夜の屋根  … 三日月と瞬く星、屋根の上で並んで座る2匹の猫のシルエット（しっぽがゆらゆら）
//   1: 肉球のあしあと … やわらかいパステルの背景を、肉球の足あとがてくてく横切る
//   2: ふわふわ灯り … ぼんやりした光の玉がゆっくり昇っていく（ときどき猫耳の形）
//   3: おさかなの夢 … 光の差しこむ水の中を、おさかながゆっくり泳ぐ
// 画面全体を薄く LED パネルの粒に見せ、全体の明るさをゆっくり呼吸させる。明滅やフラッシュは無し。
// _Variant を変えると、同じマテリアル設定のまま別の時間・別のシーンを流す（サイドの縦長パネル用）。
Shader "AIVTuber/LiveStudioScreen"
{
    Properties
    {
        _Speed("Speed", Float) = 1
        _Intensity("HDR Intensity", Float) = 1.1
        _Cells("LED Cells (x, y)", Vector) = (360, 150, 0, 0)
        _Gap("LED Gap", Range(0, 0.45)) = 0.08
        _LedVisibility("LED Grain Visibility", Range(0, 1)) = 0.35
        _SceneSeconds("Seconds Per Scene", Float) = 24
        _Variant("Variant (0 = main, 1+ = side)", Float) = 0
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
                float _LedVisibility;
                float _SceneSeconds;
                float _Variant;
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

            // ---- 共通の小道具 ----
            float hash11(float n) { return frac(sin(n * 127.1) * 43758.5453); }
            float hash21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float2 Rotate(float2 p, float a)
            {
                float c = cos(a), s = sin(a);
                return float2(c * p.x - s * p.y, s * p.x + c * p.y);
            }

            float SmoothMin(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / k);
                return lerp(b, a, h) - k * h * (1.0 - h);
            }

            float SdEllipse(float2 p, float2 r)
            {
                return (length(p / r) - 1.0) * min(r.x, r.y);
            }

            float SdSegment(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a, ba = b - a;
                float h = saturate(dot(pa, ba) / dot(ba, ba));
                return length(pa - ba * h);
            }

            float SdTriangle(float2 p, float2 p0, float2 p1, float2 p2)
            {
                float2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
                float2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
                float2 pq0 = v0 - e0 * saturate(dot(v0, e0) / dot(e0, e0));
                float2 pq1 = v1 - e1 * saturate(dot(v1, e1) / dot(e1, e1));
                float2 pq2 = v2 - e2 * saturate(dot(v2, e2) / dot(e2, e2));
                float s = sign(e0.x * e2.y - e0.y * e2.x);
                float2 d = min(min(float2(dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                                   float2(dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                                   float2(dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
                return -sqrt(d.x) * sign(d.y);
            }

            // 座って後ろを向いた猫のシルエット。原点が足もと、高さ約 1.1。
            float SdSittingCat(float2 p, float tailSway, float headTilt)
            {
                float body = SdEllipse(p - float2(0.0, 0.34), float2(0.3, 0.36));
                float hips = SdEllipse(p - float2(0.0, 0.16), float2(0.36, 0.18));
                float2 hp = Rotate(p - float2(0.0, 0.8), headTilt);
                float head = length(hp) - 0.2;
                float2 ep = float2(abs(hp.x), hp.y);
                float ears = SdTriangle(ep, float2(0.18, 0.04), float2(0.04, 0.16), float2(0.17, 0.27));
                float d = SmoothMin(SmoothMin(body, hips, 0.08), head, 0.06);
                d = min(d, ears);

                // しっぽ：右下から外へ伸びて、先が上へくるりと上がる。ゆっくり揺れる
                float tail = 1e5;
                float2 prev = float2(0.24, 0.05);
                [unroll] for (int i = 1; i <= 8; i++)
                {
                    float k = i / 8.0;
                    float2 cur = float2(0.24 + 0.34 * k, 0.05 + 0.04 * k + 0.55 * k * k * k)
                               + float2(-0.12 * k * k, 0.0) * (0.5 + 0.5 * tailSway)
                               + float2(0.06, 0.0) * tailSway * k * k;
                    tail = min(tail, SdSegment(p, prev, cur) - lerp(0.045, 0.032, k));
                    prev = cur;
                }

                return min(d, tail);
            }

            float SdPaw(float2 p)
            {
                float pad = SdEllipse(p - float2(0.0, -0.05), float2(0.2, 0.16));
                float toes = min(min(length(p - float2(-0.19, 0.17)), length(p - float2(-0.07, 0.26))),
                                 min(length(p - float2(0.07, 0.26)), length(p - float2(0.19, 0.17)))) - 0.075;
                return min(pad, toes);
            }

            float SdCatHead(float2 p)
            {
                float head = length(p) - 0.32;
                float2 ep = float2(abs(p.x), p.y);
                float ears = SdTriangle(ep, float2(0.3, 0.1), float2(0.08, 0.26), float2(0.28, 0.46));
                return SmoothMin(head, ears, 0.04);
            }

            float SdFish(float2 p, float wiggle)
            {
                float body = SdEllipse(p, float2(0.3, 0.13));
                float2 tp = Rotate(p - float2(-0.27, 0.0), wiggle) + float2(0.27, 0.0);
                float tail = SdTriangle(tp, float2(-0.24, 0.0), float2(-0.45, 0.13), float2(-0.45, -0.13));
                return SmoothMin(body, tail, 0.03);
            }

            float Fill(float d, float blur) { return 1.0 - smoothstep(-blur, blur, d); }

            // ---- 0: 月夜の屋根 ----
            float3 SceneMoonlitRoof(float2 uv, float t, float aspect)
            {
                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float3 skyTop = float3(0.02, 0.025, 0.09);
                float3 skyLow = float3(0.24, 0.14, 0.3);
                float3 color = lerp(skyLow, skyTop, pow(saturate(uv.y * 1.1), 0.8));

                // 星：ゆっくり瞬く
                float2 g = uv * float2(aspect, 1.0) * 26.0;
                float2 id = floor(g);
                float h = hash21(id);
                float2 starPos = float2(hash21(id + 7.0), hash21(id + 13.0)) - 0.5;
                float star = step(0.82, h) * exp(-length(frac(g) - 0.5 - starPos * 0.6) * 18.0);
                star *= 0.45 + 0.55 * (0.5 + 0.5 * sin(t * (0.6 + h * 1.4) + h * 40.0));
                color += float3(1.0, 0.95, 0.85) * star * smoothstep(0.25, 0.55, uv.y) * 1.6;

                // 三日月とその光
                float2 moonCenter = float2(aspect * 0.27, 0.22);
                float moonDist = length(p - moonCenter);
                float crescent = max(moonDist - 0.12, -(length(p - moonCenter - float2(0.055, 0.035)) - 0.11));
                color += float3(1.0, 0.92, 0.72) * Fill(crescent, 0.004) * 1.4;
                color += float3(0.75, 0.6, 0.85) * exp(-moonDist * 5.0) * 0.35;

                // ときどき流れ星
                float cycle = frac(t / 11.0);
                float2 shootStart = float2(-aspect * 0.1 + hash11(floor(t / 11.0)) * aspect * 0.3, 0.42);
                float2 shootHead = shootStart + float2(0.6, -0.22) * saturate(cycle * 6.0);
                float shoot = exp(-SdSegment(p, shootHead - float2(0.18, -0.066), shootHead) * 250.0);
                color += float3(1.0, 0.95, 0.9) * shoot * step(cycle, 0.17) * (1.0 - cycle * 5.0);

                // 遠くの街の灯り
                float townY = -0.28 + 0.05 * hash11(floor(p.x * 9.0 + 40.0));
                float town = step(p.y, townY);
                float windows = step(0.88, hash21(floor(p * float2(60.0, 40.0)))) * town;
                color = lerp(color, float3(0.05, 0.035, 0.09), town);
                color += float3(1.0, 0.75, 0.45) * windows * 0.4 * (0.8 + 0.2 * sin(t * 0.3 + p.x * 9.0));

                // 手前の屋根と、並んで座る2匹の猫
                float roofY = -0.33;
                float roof = step(p.y, roofY - 0.02 * abs(sin(p.x * 30.0)));
                float3 silhouette = float3(0.012, 0.01, 0.025);
                color = lerp(color, silhouette, roof);

                float2 catBase = float2(-aspect * 0.18, roofY);
                float catA = SdSittingCat((p - catBase) / 0.3, sin(t * 0.55), 0.06 * sin(t * 0.21)) * 0.3;
                float catB = SdSittingCat((p - catBase - float2(0.27, 0.0)) / 0.26 * float2(-1.0, 1.0), sin(t * 0.47 + 2.0), -0.08 + 0.06 * sin(t * 0.18 + 1.0)) * 0.26;
                float cats = min(catA, catB);
                color = lerp(color, silhouette, Fill(cats, 0.002));
                color += float3(0.85, 0.7, 1.0) * exp(-abs(cats) * 220.0) * 0.18 * smoothstep(roofY, roofY + 0.1, p.y);
                return color;
            }

            // ---- 1: 肉球のあしあと ----
            float3 ScenePawPrints(float2 uv, float t, float aspect)
            {
                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float3 color = lerp(float3(0.32, 0.2, 0.24), float3(0.2, 0.17, 0.3), uv.y);
                // うっすら水玉
                float2 dots = frac(p * 7.0 + float2(t * 0.02, 0.0)) - 0.5;
                color += float3(0.06, 0.04, 0.05) * Fill(length(dots) - 0.08, 0.02);

                float stepTime = 0.9;
                float current = floor(t / stepTime);
                float span = aspect + 0.8;
                [unroll] for (int i = 0; i < 12; i++)
                {
                    float k = current - i;
                    float age = (t / stepTime - k);
                    float fade = smoothstep(0.0, 0.3, age) * (1.0 - smoothstep(6.0, 11.0, age));
                    float pathX = fmod(k * 0.17, span) - span * 0.5;
                    float side = fmod(abs(k), 2.0) < 1.0 ? 1.0 : -1.0;
                    float pathY = 0.12 * sin(k * 0.09) + side * 0.06;
                    float2 q = Rotate(p - float2(pathX, pathY), 1.5708 + 0.15 * sin(k * 0.09 + 1.0)) / 0.075;
                    float paw = Fill(SdPaw(q), 0.04);
                    color = lerp(color, float3(0.95, 0.62, 0.72), paw * fade * 0.85);
                }

                return color;
            }

            // ---- 2: ふわふわ灯り ----
            float3 SceneLanterns(float2 uv, float t, float aspect)
            {
                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float3 color = lerp(float3(0.1, 0.05, 0.12), float3(0.03, 0.03, 0.08), uv.y);
                [unroll] for (int layer = 0; layer < 3; layer++)
                {
                    float density = 3.0 + layer * 2.0;
                    float2 g = p * density + float2(0.0, -t * (0.05 + 0.03 * layer));
                    float2 id = floor(g);
                    float h = hash21(id + layer * 17.0);
                    float2 f = frac(g) - 0.5;
                    f += (float2(hash21(id + 3.0), hash21(id + 9.0)) - 0.5) * 0.4;
                    f.x += 0.08 * sin(t * 0.3 + h * 20.0);
                    float radius = 0.16 + 0.14 * hash21(id + 5.0);
                    float d = h > 0.8 ? SdCatHead(f / radius * 0.32) * radius / 0.32 : length(f) - radius;
                    float glow = Fill(d, 0.06 + 0.04 * layer) * step(0.45, h);
                    float3 tint = lerp(float3(1.0, 0.7, 0.5), float3(0.8, 0.65, 1.0), hash21(id + 21.0));
                    tint = lerp(tint, float3(0.6, 0.95, 0.85), step(0.85, hash21(id + 31.0)));
                    color += tint * glow * (0.35 - 0.08 * layer) * (0.8 + 0.2 * sin(t * 0.5 + h * 30.0));
                }

                return color;
            }

            // ---- 3: おさかなの夢 ----
            float3 SceneFishDream(float2 uv, float t, float aspect)
            {
                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float3 color = lerp(float3(0.02, 0.06, 0.12), float3(0.08, 0.22, 0.3), uv.y);
                // 水面から差しこむ光
                float rays = 0.0;
                [unroll] for (int r = 0; r < 4; r++)
                {
                    rays += pow(0.5 + 0.5 * sin(p.x * (3.0 + r * 1.7) + p.y * 1.2 + t * (0.12 + r * 0.05) + r * 2.0), 8.0);
                }
                color += float3(0.5, 0.8, 0.85) * rays * 0.08 * uv.y;

                float span = aspect + 0.8;
                [unroll] for (int i = 0; i < 6; i++)
                {
                    float fi = i;
                    float speed = 0.05 + 0.03 * hash11(fi + 2.0);
                    float x = fmod(t * speed + hash11(fi) * span, span) - span * 0.5;
                    float y = -0.3 + 0.6 * hash11(fi + 5.0) + 0.03 * sin(t * 0.7 + fi);
                    float size = 0.08 + 0.06 * hash11(fi + 8.0);
                    float2 q = (p - float2(x, y)) / size;
                    float fish = Fill(SdFish(q, 0.25 * sin(t * 2.0 + fi * 1.3)), 0.06);
                    float3 tint = lerp(float3(1.0, 0.55, 0.35), float3(1.0, 0.8, 0.6), hash11(fi + 11.0));
                    color = lerp(color, tint * 0.75, fish);
                }

                // 泡
                float2 bg = p * 9.0 + float2(0.0, -t * 0.25);
                float2 bid = floor(bg);
                float bh = hash21(bid);
                float2 bf = frac(bg) - 0.5 + float2(0.12 * sin(t + bh * 10.0), 0.0);
                float bubble = exp(-abs(length(bf) - 0.07) * 60.0) * step(0.86, bh);
                color += float3(0.7, 0.9, 1.0) * bubble * 0.35;
                return color;
            }

            float3 RenderScene(int id, float2 uv, float t, float aspect)
            {
                if (id == 0) return SceneMoonlitRoof(uv, t, aspect);
                if (id == 1) return ScenePawPrints(uv, t, aspect);
                if (id == 2) return SceneLanterns(uv, t, aspect);
                return SceneFishDream(uv, t, aspect);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 cells = max(_Cells.xy, float2(8, 8));
                float aspect = cells.x / cells.y;
                float2 cellUv = frac(input.uv * cells);
                float2 uv = input.uv;

                // LED パネルの粒（控えめ）
                float d = max(abs(cellUv.x - 0.5), abs(cellUv.y - 0.5));
                float led = 1.0 - smoothstep(0.5 - _Gap, 0.5 - _Gap + 0.08, d);
                led = lerp(1.0, lerp(0.35, 1.0, led), _LedVisibility);

                float t = _Time.y * _Speed + _Variant * 53.0;
                float progress = t / max(_SceneSeconds, 4.0);
                int current = ((int)floor(progress) + (int)_Variant * 2) % 4;
                int next = (current + 1) % 4;
                float blend = smoothstep(0.78, 1.0, frac(progress));

                float3 color = RenderScene(current, uv, t, aspect);
                if (blend > 0.0) color = lerp(color, RenderScene(next, uv, t, aspect), blend);

                // ゆっくり呼吸する明るさと、やわらかい周辺減光
                color *= 0.92 + 0.08 * sin(t * 0.35);
                float2 v = uv - 0.5;
                color *= saturate(1.1 - dot(v, v) * 1.1);

                return half4(color * led * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
