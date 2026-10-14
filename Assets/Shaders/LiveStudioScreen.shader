// 猫カフェの大きな窓から見える外の景色（ゆっくり時間が流れる）。
// 空と流れる雲・遠くの街並み・揺れる木・手前の木の柵を描き、ときどき柵の上を猫が歩き、鳥が横切る。
// 昼 → 夕焼け → 夕暮れ（街の窓に灯りがともる）→ 昼 と、_DayCycleSeconds 秒でゆっくり一周する。
// 窓ガラスの映り込み（斜めの光の筋）も薄く重ねる。HDR で出力するので、昼は少しだけブルームがかかる。
Shader "AIVTuber/LiveStudioScreen"
{
    Properties
    {
        _Speed("Speed", Float) = 1
        _Intensity("HDR Intensity", Float) = 1.15
        _DayCycleSeconds("Seconds Per Day Cycle", Float) = 480
        _Aspect("Aspect (width / height)", Float) = 2.5
        _Variant("Time Offset", Float) = 0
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
                float _DayCycleSeconds;
                float _Aspect;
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

            float hash11(float n) { return frac(sin(n * 127.1) * 43758.5453); }
            float hash21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash21(i), hash21(i + float2(1, 0)), u.x),
                            lerp(hash21(i + float2(0, 1)), hash21(i + float2(1, 1)), u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0, a = 0.5;
                [unroll] for (int i = 0; i < 4; i++)
                {
                    v += a * ValueNoise(p);
                    p = p * 2.03 + 17.0;
                    a *= 0.5;
                }
                return v;
            }

            float SdSegment(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a, ba = b - a;
                float h = saturate(dot(pa, ba) / dot(ba, ba));
                return length(pa - ba * h);
            }

            float SdEllipse(float2 p, float2 r) { return (length(p / r) - 1.0) * min(r.x, r.y); }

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

            float SmoothMin(float a, float b, float k)
            {
                float h = saturate(0.5 + 0.5 * (b - a) / k);
                return lerp(b, a, h) - k * h * (1.0 - h);
            }

            // 横向きに歩く猫（+x 向き）。足もとが y=0、高さ約 0.55。
            float SdWalkingCat(float2 p, float walk, float tailSway)
            {
                float body = SdEllipse(p - float2(0.0, 0.25), float2(0.3, 0.115));
                float head = length(p - float2(0.33, 0.36)) - 0.1;
                float d = SmoothMin(body, head, 0.06);
                d = min(d, SdTriangle(p, float2(0.26, 0.42), float2(0.29, 0.53), float2(0.34, 0.44)));
                d = min(d, SdTriangle(p, float2(0.34, 0.44), float2(0.39, 0.52), float2(0.41, 0.41)));

                // 足：前後でずらして交互に振る
                float4 legX = float4(0.2, 0.12, -0.17, -0.25);
                float4 phase = float4(0.0, 3.1416, 3.1416, 0.0);
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float swing = 0.06 * sin(walk + phase[i]);
                    float lift = 0.025 * saturate(cos(walk + phase[i]));
                    d = min(d, SdSegment(p, float2(legX[i], 0.2), float2(legX[i] + swing, lift)) - 0.032);
                }

                // しっぽ：後ろから上へ。ゆっくり揺れる
                float2 prev = float2(-0.27, 0.28);
                [unroll] for (int k = 1; k <= 6; k++)
                {
                    float u = k / 6.0;
                    float2 cur = float2(-0.27 - 0.12 * u + 0.05 * tailSway * u * u, 0.28 + 0.3 * u);
                    d = min(d, SdSegment(p, prev, cur) - lerp(0.03, 0.022, u));
                    prev = cur;
                }

                return d;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float aspect = max(_Aspect, 0.1);
                float2 uv = input.uv;
                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float t = _Time.y * _Speed + _Variant * 71.0;

                // 時間帯：0〜0.5 昼 / 0.5〜0.68 夕焼け / 0.7〜0.9 夕暮れ / 0.9〜1 朝へ戻る
                float k = frac(t / max(_DayCycleSeconds, 30.0) + 0.08);
                float sunset = smoothstep(0.42, 0.56, k) * (1.0 - smoothstep(0.66, 0.76, k));
                float dusk = smoothstep(0.66, 0.76, k) * (1.0 - smoothstep(0.9, 1.0, k));
                float day = saturate(1.0 - sunset - dusk);

                float3 skyTop = day * float3(0.3, 0.55, 0.92) + sunset * float3(0.35, 0.33, 0.62) + dusk * float3(0.06, 0.08, 0.22);
                float3 skyLow = day * float3(0.78, 0.88, 0.97) + sunset * float3(1.0, 0.62, 0.42) + dusk * float3(0.32, 0.22, 0.38);
                float3 sunLight = day * float3(1.0, 0.97, 0.9) + sunset * float3(1.0, 0.68, 0.45) + dusk * float3(0.35, 0.35, 0.55);
                float lightLevel = day * 1.0 + sunset * 0.8 + dusk * 0.35;

                float3 color = lerp(skyLow, skyTop, smoothstep(0.25, 1.0, uv.y));

                // 太陽（夕焼けで低く、赤く）
                float2 sunPos = float2(-aspect * 0.28, lerp(0.38, 0.02, sunset + dusk));
                float sunDist = length(p - sunPos);
                color += sunLight * (smoothstep(0.075, 0.07, sunDist) * 1.5 + exp(-sunDist * 4.0) * 0.35) * (1.0 - dusk);

                // 夕暮れの一番星
                float2 sg = uv * float2(aspect, 1.0) * 22.0;
                float2 sid = floor(sg);
                float star = step(0.93, hash21(sid)) * exp(-length(frac(sg) - 0.5) * 20.0) * smoothstep(0.5, 0.9, uv.y);
                color += float3(1.0, 0.95, 0.85) * star * dusk * 1.2;

                // 流れる雲
                float cloud = Fbm(float2(p.x * 1.4 + t * 0.012, p.y * 3.2));
                cloud = smoothstep(0.52, 0.78, cloud) * smoothstep(0.35, 0.75, uv.y);
                float3 cloudColor = lerp(float3(1.0, 1.0, 1.0), float3(1.0, 0.72, 0.6), sunset) * lightLevel;
                color = lerp(color, cloudColor, cloud * 0.85);

                // 鳥：ときどき空を横切る
                float birdCycle = frac(t / 37.0);
                [unroll] for (int b = 0; b < 3; b++)
                {
                    float2 bp = float2(lerp(-aspect * 0.6, aspect * 0.6, birdCycle) - b * 0.09, 0.3 + 0.04 * b + 0.02 * sin(t + b));
                    float flap = 0.025 * sin(t * 9.0 + b * 2.0);
                    float2 q = p - bp;
                    float bird = min(SdSegment(q, float2(-0.035, flap), float2(0.0, 0.0)), SdSegment(q, float2(0.0, 0.0), float2(0.035, flap)));
                    color = lerp(color, float3(0.12, 0.1, 0.14), smoothstep(0.006, 0.002, bird) * step(birdCycle, 0.6));
                }

                // 遠くの街並み（夕暮れには窓に灯り）
                float column = floor(p.x * 7.0 + 20.0);
                float roofY = -0.12 + 0.12 * hash11(column);
                float building = step(p.y, roofY);
                float3 buildingColor = lerp(float3(0.55, 0.6, 0.7), float3(0.85, 0.75, 0.7), hash11(column + 3.0)) * lightLevel * 0.75;
                color = lerp(color, buildingColor, building);
                float lit = step(0.6, hash21(floor(p * float2(42.0, 30.0)))) * building * step(p.y, roofY - 0.03);
                color += float3(1.0, 0.75, 0.45) * lit * (sunset * 0.25 + dusk * 0.9);

                // 揺れる木（丸い葉のかたまり）
                float sway = 0.015 * sin(t * 0.6 + p.x * 2.0);
                float canopy = -0.2 + 0.1 * Fbm(float2(p.x * 3.0 + sway * 4.0, 1.0)) + 0.07 * sin(p.x * 5.0 + 1.0);
                float leaf = Fbm(float2(p.x * 9.0 + sway * 20.0, p.y * 9.0));
                float tree = step(p.y, canopy + leaf * 0.05);
                float3 treeColor = lerp(float3(0.22, 0.42, 0.22), float3(0.38, 0.58, 0.3), leaf) * lightLevel;
                color = lerp(color, treeColor, tree);

                // 手前の木の柵（窓のすぐ外のテラス）
                float fenceTop = -0.3;
                float rail = step(abs(p.y - fenceTop + 0.015), 0.015) + step(abs(p.y - fenceTop + 0.11), 0.012);
                float post = step(abs(frac(p.x * 2.2) - 0.5), 0.035) * step(p.y, fenceTop);
                float fence = saturate(rail + post) * step(-0.5, p.y);
                float3 fenceColor = float3(0.62, 0.45, 0.3) * lightLevel;
                color = lerp(color, fenceColor, fence);
                // テラスの床
                float terrace = step(p.y, -0.42);
                color = lerp(color, float3(0.5, 0.42, 0.36) * lightLevel, terrace);

                // ときどき柵の上を猫が歩く（50 秒ごと、約 20 秒かけて横切る）
                float catCycle = t / 50.0;
                float catT = frac(catCycle) * 50.0;
                if (catT < 20.0)
                {
                    // 回ごとに左右どちらから来るかを変える
                    float dir = hash11(floor(catCycle)) > 0.5 ? 1.0 : -1.0;
                    float catX = dir * lerp(-aspect * 0.5 - 0.3, aspect * 0.5 + 0.3, catT / 20.0);
                    float catScale = 0.2;
                    float2 cq = (p - float2(catX, fenceTop)) / catScale;
                    cq.x *= dir;
                    float cat = SdWalkingCat(cq, catT * 5.0, sin(t * 1.3)) * catScale;
                    float3 fur = hash11(floor(catCycle) + 9.0) > 0.5 ? float3(1.0, 0.62, 0.3) : float3(0.75, 0.75, 0.78);
                    color = lerp(color, fur * lightLevel * 0.9, smoothstep(0.003, 0.0, cat));
                }

                // 窓ガラスの映り込み
                float streak = exp(-abs(uv.x * 1.2 + uv.y * 0.6 - 0.55) * 40.0) + 0.6 * exp(-abs(uv.x * 1.2 + uv.y * 0.6 - 0.68) * 70.0);
                color += float3(1.0, 1.0, 1.0) * streak * 0.05;

                return half4(color * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
