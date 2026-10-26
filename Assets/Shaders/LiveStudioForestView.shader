// 森の奥にひっそりある猫カフェの窓から見える景色。
// 霧にかすむ木立（奥・中・手前の3層）・木漏れ日の差す樹冠・斜めの光の筋・シダの茂る苔むした地面。
// ゆっくり漂うホタルの光と舞い落ちる葉、ときどき苔むした倒木の上を猫が歩く。
// _ArchHeight > 0 のとき、上辺をアーチ形に切り抜く（窓枠は LiveStudioBackground が同じ形で組む）。
Shader "AIVTuber/LiveStudioForestView"
{
    Properties
    {
        _Speed("Speed", Float) = 1
        _Intensity("HDR Intensity", Float) = 1.0
        _Aspect("Aspect (width / height)", Float) = 1.45
        _ArchHeight("Arch Height (0-0.5, height ratio)", Float) = 0.32
        _Variant("Time Offset", Float) = 0
        [Header(Time of day)]
        _FogLow("Haze Low", Color) = (0.62, 0.72, 0.58, 1)
        _FogHigh("Haze High (sky glow)", Color) = (0.9, 0.93, 0.74, 1)
        _RayTint("Light Ray Tint", Color) = (1, 0.95, 0.72, 1)
        _RayStrength("Light Ray Strength", Float) = 0.18
        _MistColor("Ground Mist Color", Color) = (0.82, 0.88, 0.8, 1)
        _MistAmount("Ground Mist Amount", Float) = 0.35
        _FireflyAmount("Firefly Amount", Float) = 0.9
        _SceneTint("Overall Tint", Color) = (1, 1, 1, 1)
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
                float4 _FogLow;
                float4 _FogHigh;
                float4 _RayTint;
                float _RayStrength;
                float4 _MistColor;
                float _MistAmount;
                float _FireflyAmount;
                float4 _SceneTint;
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

            // 1層ぶんの木立。density 本/単位幅、widthScale で幹の太さ。戻り値 x=幹の覆い, y=幹の中での横位置(-1..1)
            float2 TrunkLayer(float2 p, float density, float offset, float widthScale, float sway)
            {
                float x = p.x * density + offset;
                float id = floor(x);
                float h = hash11(id + offset * 13.0);
                float present = step(0.28, h);
                float center = 0.5 + (hash11(id + 5.0) - 0.5) * 0.5 + sway * (p.y + 0.5);
                float width = widthScale * (0.11 + 0.08 * hash11(id + 9.0)) * (1.0 - 0.18 * p.y);
                float local = frac(x) - center;
                float cover = present * (1.0 - smoothstep(width - 0.012, width, abs(local)));
                return float2(cover, clamp(local / max(width, 0.001), -1.0, 1.0));
            }

            half4 frag(Varyings input) : SV_Target
            {
                float aspect = max(_Aspect, 0.1);
                float2 uv = input.uv;

                float arch = saturate(_ArchHeight);
                if (arch > 0.001 && uv.y > 1.0 - arch)
                {
                    float2 q = float2((uv.x - 0.5) * 2.0, (uv.y - (1.0 - arch)) / arch);
                    clip(1.0 - dot(q, q));
                }

                float2 p = (uv - 0.5) * float2(aspect, 1.0);
                float t = _Time.y * _Speed + _Variant * 71.0;

                // 奥の明るい霧（上ほど木漏れ日で明るい、やわらかな緑金色）
                float3 fogColor = lerp(_FogLow.rgb, _FogHigh.rgb, smoothstep(-0.3, 0.55, p.y));
                float3 color = fogColor;

                // 木立：奥→中→手前。奥ほど霧に溶ける
                float breeze = 0.004 * sin(t * 0.4);
                float2 farT = TrunkLayer(p, 9.0, 3.0, 0.7, breeze * 0.5);
                color = lerp(color, lerp(float3(0.48, 0.55, 0.45), fogColor, 0.55), farT.x);
                float2 mid = TrunkLayer(p, 5.0, 11.0, 0.9, breeze);
                float3 midBark = lerp(float3(0.3, 0.32, 0.26), float3(0.42, 0.44, 0.34), 0.5 + 0.5 * mid.y);
                color = lerp(color, lerp(midBark, fogColor, 0.3), mid.x);
                float2 nearT = TrunkLayer(p, 2.6, 27.0, 1.0, breeze * 1.5);
                float bark = Fbm(float2(nearT.y * 3.0, p.y * 14.0));
                float3 nearBark = lerp(float3(0.17, 0.15, 0.12), float3(0.36, 0.3, 0.22), saturate(0.55 + 0.45 * nearT.y)) * (0.85 + 0.3 * bark);
                // 幹の根もとに苔
                nearBark = lerp(nearBark, float3(0.3, 0.42, 0.2), smoothstep(-0.15, -0.38, p.y) * 0.8);
                color = lerp(color, nearBark, nearT.x);

                // 樹冠：上部の葉の重なり。すき間から光がこぼれる
                float leafSway = 0.02 * sin(t * 0.5 + p.x * 3.0);
                float foliage = Fbm(float2(p.x * 4.0 + leafSway * 6.0, p.y * 5.0 + 3.0));
                float canopyMask = smoothstep(0.08, 0.32, p.y + (foliage - 0.5) * 0.35);
                float3 leafColor = lerp(float3(0.16, 0.3, 0.14), float3(0.36, 0.52, 0.22), Fbm(float2(p.x * 12.0 + leafSway * 30.0, p.y * 12.0)));
                float gap = smoothstep(0.62, 0.72, Fbm(float2(p.x * 7.0 + leafSway * 10.0, p.y * 7.0 + 9.0)));
                float3 canopy = lerp(leafColor, float3(1.0, 0.97, 0.78), gap * 0.85);
                color = lerp(color, canopy, canopyMask);

                // 斜めに差しこむ光の筋（ゆっくり明滅）
                float2 rp = Rotate(p - float2(-aspect * 0.4, 0.55), 0.45);
                float rays = pow(saturate(0.5 + 0.5 * sin(rp.x * 26.0 + 1.3 * sin(rp.x * 7.0))), 6.0);
                float rayFade = smoothstep(-0.55, 0.3, p.y) * (0.6 + 0.4 * sin(t * 0.25 + rp.x * 3.0));
                color += _RayTint.rgb * rays * rayFade * _RayStrength * (1.0 - nearT.x * 0.7);

                // 地面：苔とシダ
                float groundTop = -0.3 + 0.03 * sin(p.x * 5.0) + 0.02 * Fbm(float2(p.x * 8.0, 0.0));
                float ground = smoothstep(groundTop + 0.01, groundTop - 0.01, p.y);
                float3 moss = lerp(float3(0.22, 0.32, 0.15), float3(0.38, 0.5, 0.24), Fbm(p * 18.0));
                color = lerp(color, moss, ground);
                // シダ：放射状の葉を持つ株が地面に並ぶ（風でそよぐ）
                float fernCell = floor(p.x * 6.0 + 50.0);
                float fernX = (fernCell + 0.5 + (hash11(fernCell) - 0.5) * 0.5) / 6.0 - 50.0 / 6.0;
                float2 fq = p - float2(fernX, groundTop - 0.02);
                fq.x -= 0.01 * sin(t * 0.8 + fernCell) * saturate(fq.y * 6.0);
                float fernAngle = atan2(fq.x, fq.y);
                float fernLen = 0.17 * (0.7 + 0.5 * hash11(fernCell + 2.0));
                float frond = abs(frac(fernAngle * 2.2 + 0.5) - 0.5);
                float fern = step(abs(fernAngle), 1.2) * step(length(fq), fernLen * (1.0 - abs(fernAngle) * 0.35)) * smoothstep(0.32, 0.1, frond) * step(-0.02, fq.y);
                color = lerp(color, lerp(float3(0.25, 0.42, 0.17), float3(0.45, 0.6, 0.26), saturate(fq.y * 6.0)), fern * step(0.35, hash11(fernCell + 4.0)));

                // 苔むした倒木（猫の通り道）
                float logY = -0.36 + 0.015 * sin(p.x * 2.0);
                float logBody = smoothstep(0.035, 0.03, abs(p.y - logY));
                float3 logColor = lerp(float3(0.3, 0.22, 0.15), float3(0.32, 0.45, 0.2), smoothstep(logY - 0.005, logY + 0.03, p.y));
                color = lerp(color, logColor, logBody);

                // ときどき倒木の上を猫が歩く（60 秒ごと、約 22 秒かけて横切る）
                float catCycle = t / 60.0;
                float catT = frac(catCycle) * 60.0;
                if (catT < 22.0)
                {
                    float dir = hash11(floor(catCycle)) > 0.5 ? 1.0 : -1.0;
                    float catX = dir * lerp(-aspect * 0.5 - 0.3, aspect * 0.5 + 0.3, catT / 22.0);
                    float catScale = 0.13;
                    float2 cq = (p - float2(catX, logY + 0.03)) / catScale;
                    cq.x *= dir;
                    float cat = SdWalkingCat(cq, catT * 4.0, sin(t * 1.1)) * catScale;
                    float furPick = hash11(floor(catCycle) + 9.0);
                    float3 fur = furPick > 0.66 ? float3(0.85, 0.58, 0.34) : (furPick > 0.33 ? float3(0.92, 0.9, 0.86) : float3(0.2, 0.19, 0.21));
                    color = lerp(color, float3(0.15, 0.17, 0.12), smoothstep(0.004, 0.0, cat - 0.004) * 0.5);
                    color = lerp(color, fur, smoothstep(0.003, 0.0, cat));
                }

                // 地表を漂う霧
                float mist = Fbm(float2(p.x * 2.0 + t * 0.015, p.y * 6.0)) * smoothstep(-0.05, -0.4, p.y);
                color = lerp(color, _MistColor.rgb, saturate(mist * _MistAmount));

                // ホタル（やわらかく明滅しながら漂う光）
                [unroll] for (int f = 0; f < 7; f++)
                {
                    float ff = f;
                    float2 fp = float2(sin(t * 0.07 + ff * 2.1) * aspect * 0.45, -0.2 + 0.2 * sin(t * 0.11 + ff * 1.7));
                    float glow = exp(-length(p - fp) * 90.0) * (0.5 + 0.5 * sin(t * 1.3 + ff * 4.0));
                    color += float3(0.95, 1.0, 0.6) * glow * _FireflyAmount;
                }

                // 舞い落ちる葉
                [unroll] for (int k = 0; k < 5; k++)
                {
                    float kk = k;
                    float life = frac(t * 0.035 + hash11(kk + 1.0));
                    float2 lp = float2(lerp(-aspect * 0.5, aspect * 0.5, hash11(kk + 3.0)) + 0.08 * sin(t * 0.9 + kk), 0.5 - life * 1.1);
                    float2 q = Rotate(p - lp, t * 0.9 + kk);
                    float leaf = Fill(SdEllipse(q, float2(0.014, 0.007)), 0.003);
                    float3 leafTint = hash11(kk + 7.0) > 0.5 ? float3(0.75, 0.6, 0.25) : float3(0.5, 0.62, 0.25);
                    color = lerp(color, leafTint, leaf * 0.9);
                }

                // 窓ガラスのやわらかな映り込み
                float streak = exp(-abs(uv.x * 1.2 + uv.y * 0.6 - 0.55) * 40.0) + 0.6 * exp(-abs(uv.x * 1.2 + uv.y * 0.6 - 0.68) * 70.0);
                color += float3(1.0, 1.0, 1.0) * streak * 0.035;

                return half4(color * _SceneTint.rgb * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
