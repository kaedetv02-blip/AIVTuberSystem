// 猫カフェのアーチ窓から見える、いつでも晴れた昼の景色。
// やわらかな青空と流れるわた雲・パステルカラーの街並み・揺れる丸い木・白いピケットフェンスと花の生け垣。
// ときどき柵の上を猫がてくてく歩き、ちょうちょがひらひら飛び、花びらがふわっと舞う。
// _ArchHeight > 0 のとき、上辺をアーチ形に切り抜く（窓枠は LiveStudioBackground が同じ形で組む）。
Shader "AIVTuber/LiveStudioScreen"
{
    Properties
    {
        _Speed("Speed", Float) = 1
        _Intensity("HDR Intensity", Float) = 1.05
        _Aspect("Aspect (width / height)", Float) = 1.45
        _ArchHeight("Arch Height (0-0.5, height ratio)", Float) = 0.32
        _Variant("Time Offset", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" }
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
                float _Aspect;
                float _ArchHeight;
                float _Variant;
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
                [unroll] for (int i = 0; i < 4; i++) { v += a * ValueNoise(p); p = p * 2.03 + 17.0; a *= 0.5; }
                return v;
            }

            float2 Rotate(float2 p, float a) { float c = cos(a), s = sin(a); return float2(c * p.x - s * p.y, s * p.x + c * p.y); }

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

            float Fill(float d, float blur) { return 1.0 - smoothstep(-blur, blur, d); }

            // 横向きに歩く猫（+x 向き）。足もとが y=0、高さ約 0.55。
            float SdWalkingCat(float2 p, float walk, float tailSway)
            {
                float body = SdEllipse(p - float2(0.0, 0.25), float2(0.3, 0.115));
                float head = length(p - float2(0.33, 0.36)) - 0.1;
                float d = SmoothMin(body, head, 0.06);
                d = min(d, SdTriangle(p, float2(0.26, 0.42), float2(0.29, 0.53), float2(0.34, 0.44)));
                d = min(d, SdTriangle(p, float2(0.34, 0.44), float2(0.39, 0.52), float2(0.41, 0.41)));
                float4 legX = float4(0.2, 0.12, -0.17, -0.25);
                float4 phase = float4(0.0, 3.1416, 3.1416, 0.0);
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float swing = 0.06 * sin(walk + phase[i]);
                    float lift = 0.025 * saturate(cos(walk + phase[i]));
                    d = min(d, SdSegment(p, float2(legX[i], 0.2), float2(legX[i] + swing, lift)) - 0.032);
                }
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

                // アーチ形に切り抜く：上の _ArchHeight の範囲を楕円の上半分にする
                float arch = saturate(_ArchHeight);
                if (arch > 0.001 && uv.y > 1.0 - arch)
                {
                    float2 q = float2((uv.x - 0.5) * 2.0, (uv.y - (1.0 - arch)) / arch);
                    clip(1.0 - dot(q, q));
                }

                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float t = _Time.y * _Speed + _Variant * 71.0;

                // 空：上はやさしい水色、地平線へ向かってミルク色に
                float3 color = lerp(float3(0.86, 0.93, 0.98), float3(0.52, 0.76, 0.97), smoothstep(0.2, 1.0, uv.y));
                // 左上からの日ざし
                float2 sunPos = float2(-aspect * 0.32, 0.42);
                float sunDist = length(p - sunPos);
                color += float3(1.0, 0.97, 0.88) * (exp(-sunDist * 3.5) * 0.45 + smoothstep(0.07, 0.06, sunDist) * 0.6);

                // わた雲：ふちに少し影をつけて立体的に
                float2 cp = float2(p.x * 1.3 + t * 0.01, p.y * 2.6);
                float cloud = Fbm(cp);
                float cloudShade = Fbm(cp + float2(0.06, -0.08));
                float cloudMask = smoothstep(0.5, 0.66, cloud) * smoothstep(0.3, 0.72, uv.y);
                float3 cloudColor = lerp(float3(0.86, 0.9, 0.97), float3(1.0, 1.0, 1.0), smoothstep(0.45, 0.7, cloudShade));
                color = lerp(color, cloudColor, cloudMask * 0.95);

                // 鳥：ときどき空を横切る
                float birdCycle = frac(t / 41.0);
                [unroll] for (int b = 0; b < 3; b++)
                {
                    float2 bp = float2(lerp(-aspect * 0.6, aspect * 0.6, birdCycle) - b * 0.08, 0.28 + 0.035 * b + 0.015 * sin(t + b));
                    float flap = 0.022 * sin(t * 9.0 + b * 2.0);
                    float2 q = p - bp;
                    float bird = min(SdSegment(q, float2(-0.03, flap), float2(0.0, 0.0)), SdSegment(q, float2(0.0, 0.0), float2(0.03, flap)));
                    color = lerp(color, float3(0.45, 0.48, 0.6), smoothstep(0.005, 0.002, bird) * step(birdCycle, 0.6));
                }

                // パステルカラーの街並み（三角屋根と窓）
                float column = floor(p.x * 5.0 + 20.0);
                float local = frac(p.x * 5.0 + 20.0);
                float h = hash11(column);
                float wallTop = -0.16 + 0.1 * h;
                float roofPeak = wallTop + 0.07;
                float roofEdge = wallTop + 0.07 * (1.0 - abs(local - 0.5) * 2.0);
                float3 wallTint = lerp(lerp(float3(1.0, 0.86, 0.86), float3(0.86, 0.95, 0.88), step(0.33, h)), float3(1.0, 0.95, 0.82), step(0.66, h));
                float3 roofTint = lerp(float3(0.85, 0.5, 0.5), float3(0.55, 0.62, 0.8), step(0.5, hash11(column + 7.0)));
                float houseWall = step(p.y, wallTop) * step(0.06, local) * step(local, 0.94);
                float houseRoof = step(p.y, roofEdge) * step(wallTop, p.y);
                color = lerp(color, roofTint, houseRoof);
                color = lerp(color, wallTint, houseWall);
                float2 wcell = frac(float2(local * 4.0, (p.y - wallTop) * 22.0));
                float win = step(0.35, wcell.x) * step(wcell.x, 0.7) * step(0.3, wcell.y) * step(wcell.y, 0.75) * houseWall * step(0.1, local) * step(local, 0.9) * step(p.y, wallTop - 0.025);
                color = lerp(color, float3(0.62, 0.78, 0.92), win * 0.85);

                // 丸い木（ゆっくり揺れる）
                float sway = 0.012 * sin(t * 0.7 + p.x * 2.0);
                float canopy = -0.22 + 0.08 * Fbm(float2(p.x * 3.0 + sway * 4.0, 1.0)) + 0.06 * sin(p.x * 6.0 + 1.0);
                float leaf = Fbm(float2(p.x * 10.0 + sway * 20.0, p.y * 10.0));
                float tree = step(p.y, canopy + leaf * 0.04);
                float3 treeColor = lerp(float3(0.45, 0.68, 0.42), float3(0.62, 0.82, 0.5), leaf);
                color = lerp(color, treeColor, tree);

                // 花の生け垣（ピンク・白・黄色の小花）
                float hedgeTop = -0.33 + 0.02 * sin(p.x * 18.0);
                float hedge = step(p.y, hedgeTop);
                color = lerp(color, float3(0.48, 0.7, 0.45), hedge);
                float2 fg = float2(p.x * 40.0, p.y * 40.0);
                float2 fid = floor(fg);
                float fh = hash21(fid);
                float flower = step(0.72, fh) * Fill(length(frac(fg) - 0.5) - 0.22, 0.06) * hedge;
                float3 flowerTint = fh > 0.9 ? float3(1.0, 0.95, 0.6) : (fh > 0.81 ? float3(1.0, 1.0, 1.0) : float3(1.0, 0.7, 0.8));
                color = lerp(color, flowerTint, flower);

                // 白いピケットフェンス
                float fenceTop = -0.3;
                float picket = frac(p.x * 7.0);
                float picketShape = step(abs(picket - 0.5), 0.17) * step(p.y, fenceTop + 0.025 - abs(picket - 0.5) * 0.12) * step(-0.46, p.y);
                float rail = step(abs(p.y - (fenceTop - 0.05)), 0.008) + step(abs(p.y - (fenceTop - 0.12)), 0.008);
                float fence = saturate(picketShape + rail * step(-0.46, p.y));
                color = lerp(color, float3(0.98, 0.97, 0.95), fence);
                // 歩道
                color = lerp(color, float3(0.9, 0.85, 0.8), step(p.y, -0.46));

                // ときどき柵の上を猫が歩く（45 秒ごと、約 18 秒かけて横切る）
                float catCycle = t / 45.0;
                float catT = frac(catCycle) * 45.0;
                if (catT < 18.0)
                {
                    float dir = hash11(floor(catCycle)) > 0.5 ? 1.0 : -1.0;
                    float catX = dir * lerp(-aspect * 0.5 - 0.3, aspect * 0.5 + 0.3, catT / 18.0);
                    float catScale = 0.18;
                    float2 cq = (p - float2(catX, fenceTop + 0.02)) / catScale;
                    cq.x *= dir;
                    float cat = SdWalkingCat(cq, catT * 5.0, sin(t * 1.3)) * catScale;
                    float furPick = hash11(floor(catCycle) + 9.0);
                    float3 fur = furPick > 0.66 ? float3(1.0, 0.68, 0.38) : (furPick > 0.33 ? float3(0.98, 0.97, 0.95) : float3(0.25, 0.24, 0.28));
                    color = lerp(color, float3(0.3, 0.25, 0.3), smoothstep(0.004, 0.0, cat - 0.004) * 0.6);
                    color = lerp(color, fur, smoothstep(0.003, 0.0, cat));
                }

                // ちょうちょ：2 匹がひらひら
                [unroll] for (int f = 0; f < 2; f++)
                {
                    float ft = t * 0.18 + f * 3.7;
                    float2 fp = float2(sin(ft) * aspect * 0.38, -0.1 + 0.12 * sin(ft * 1.7 + f) + 0.04 * sin(t * 2.3 + f));
                    float flap = abs(sin(t * 10.0 + f * 1.3));
                    float2 q = (p - fp) / 0.03;
                    q.x = abs(q.x) / max(flap, 0.25);
                    float wing = min(SdEllipse(q - float2(0.55, 0.35), float2(0.6, 0.5)), SdEllipse(q - float2(0.45, -0.35), float2(0.45, 0.38)));
                    float3 wingColor = f == 0 ? float3(1.0, 0.82, 0.9) : float3(1.0, 0.95, 0.6);
                    color = lerp(color, wingColor, Fill(wing, 0.15));
                }

                // 舞う花びら
                [unroll] for (int k = 0; k < 6; k++)
                {
                    float kk = k;
                    float life = frac(t * 0.05 + hash11(kk) );
                    float2 pp = float2(lerp(-aspect * 0.5, aspect * 0.5, hash11(kk + 3.0)) + life * 0.5 + 0.05 * sin(t * 1.5 + kk), 0.5 - life * 1.1);
                    float2 q = Rotate(p - pp, t * 1.2 + kk);
                    float petal = Fill(SdEllipse(q, float2(0.012, 0.007)), 0.003);
                    color = lerp(color, float3(1.0, 0.8, 0.86), petal * 0.9);
                }

                // 窓ガラスのやわらかな映り込み
                float streak = exp(-abs(uv.x * 1.2 + uv.y * 0.6 - 0.55) * 40.0) + 0.6 * exp(-abs(uv.x * 1.2 + uv.y * 0.6 - 0.68) * 70.0);
                color += float3(1.0, 1.0, 1.0) * streak * 0.05;

                return half4(color * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
