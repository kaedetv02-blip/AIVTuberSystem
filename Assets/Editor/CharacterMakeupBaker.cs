using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 目の下の「火照り」チークを、モデルの UV の配置に関係なくテクスチャへ焼き込む。
/// 目のボーン位置を基準に 3D 空間で楕円のぼかしを作り、それを各ポリゴンの UV へ描き写す。
/// ほかの部位（髪など）と同じ場所の UV を使っている所は塗らない。
/// </summary>
public static class CharacterMakeupBaker
{
    public sealed class Settings
    {
        public Color blushColor = new Color(1f, 0.55f, 0.58f); // 掛け合わせる色
        public float strength = 0.30f;      // 中心での濃さ
        public float below = 0.021f;        // 目の中心からの下方向（m）
        public float outward = 0.008f;      // 外側方向（m）
        public float radiusX = 0.016f;      // 横の広がり（m）
        public float radiusY = 0.0085f;     // 縦の広がり（m）
        public float depth = 0.03f;        // 目のボーン（眼球の中心）より奥は塗らない（耳・ヘッドホンなどを除外）（m）
        public bool hatching = true;        // 斜線（照れ線「///」）を入れる
        public float hatchStrength = 0.38f;
        public Color hatchColor = new Color(0.92f, 0.52f, 0.56f); // 線の色（掛け合わせ）
        public float hatchSpacing = 0.0042f; // 線の間隔（m）
        public float hatchWidth = 0.0009f;   // 線の太さ（m）
        public float hatchSlant = 0.6f;      // 傾き（大きいほど寝る）
        public float eyeClearStart = 0.010f; // 目の中心からこの距離（下方向）までは塗らない（m）
        public float eyeClearEnd = 0.017f;   // ここから下で濃さ100%（m）
        public bool skipSharedTexels = false; // UVを共有する別の部位があれば塗らない
    }

    public static bool DebugDump;

    // クロエは目元（上）寄り
    public static Settings KuroeSettings() => new Settings { below = 0.0165f, eyeClearStart = 0.0085f, eyeClearEnd = 0.0135f };

    [MenuItem("Tools/Character Makeup/Bake Blush (Kuroe & Ruru)")]
    public static void BakeMenu()
    {
        AIManager manager = Object.FindFirstObjectByType<AIManager>();
        if (manager == null) { Debug.LogError("AIManager が見つかりません"); return; }
        Debug.Log(Bake(manager.kuroeAnim, "Kuroe", KuroeSettings()));
        Debug.Log(Bake(manager.ruruAnim, "Ruru", new Settings { strength = 0.36f })); // ルルは肌が明るめなので少し濃く
    }

    public static string Bake(Animator animator, string label, Settings s)
    {
        if (animator == null) return label + ": なし";
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        Transform leftEye = animator.GetBoneTransform(HumanBodyBones.LeftEye);
        Transform rightEye = animator.GetBoneTransform(HumanBodyBones.RightEye);
        if (head == null || leftEye == null || rightEye == null) return label + ": 目のボーンがありません";

        // 頭の向き（横・上・前）
        Vector3 right = (rightEye.position - leftEye.position).normalized;
        Vector3 forward = Vector3.ProjectOnPlane(animator.transform.forward, right).normalized;
        Vector3 up = Vector3.Cross(forward, right).normalized;
        if (Vector3.Dot(up, Vector3.up) < 0f) up = -up;
        Vector3[] centers =
        {
            leftEye.position - up * s.below - right * s.outward,
            rightEye.position - up * s.below + right * s.outward,
        };
        Vector3 eyeMid = (leftEye.position + rightEye.position) * 0.5f;

        // テクスチャごとに、塗る量と「ほかの部位が使っている」印を集める
        var weightByTexture = new Dictionary<Texture, float[]>();
        var hatchByTexture = new Dictionary<Texture, float[]>();
        var occupiedByTexture = new Dictionary<Texture, bool[]>();
        var report = new System.Text.StringBuilder(label + ":");

        // 顔の表面（最も手前）の位置を目の周りで測る
        float faceFront = float.MinValue;
        var baked = new List<(SkinnedMeshRenderer r, Mesh mesh, Vector3[] world, Vector3[] normals)>();
        foreach (SkinnedMeshRenderer r in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            var mesh = new Mesh();
            r.BakeMesh(mesh, true);
            Vector3[] v = mesh.vertices, n = mesh.normals;
            var world = new Vector3[v.Length];
            var normals = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                world[i] = r.transform.TransformPoint(v[i]);
                normals[i] = n.Length == v.Length ? r.transform.TransformDirection(n[i]).normalized : forward;
            }
            baked.Add((r, mesh, world, normals));
        }

        // 1回目：チークの範囲にかかるポリゴンを描く。濃さは「ピクセルごとの3D位置」で計算する
        // （頂点が少ない大きなポリゴンでも、頂点の値をならすのではなく正確なぼかしになる）
        float reach = Mathf.Max(s.radiusX, s.radiusY) * 2.3f;
        var rangeByTexture = new Dictionary<Texture, Vector4>();
        var pending = new List<(Texture tex, Vector2[] uv, int[] tris, bool[] blush)>();
        foreach (var (r, mesh, world, normals) in baked)
        {
            Material[] mats = r.sharedMaterials;
            Vector2[] uv = mesh.uv;
            if (uv.Length != world.Length) continue;
            bool eyePart = IsEyePart(r.name) || r.name.ToLowerInvariant().Contains("headphone");
            for (int sub = 0; sub < mesh.subMeshCount && sub < mats.Length; sub++)
            {
                Material mat = mats[sub];
                if (mat == null || !mat.HasProperty("_MainTex")) continue;
                Texture tex = mat.GetTexture("_MainTex");
                if (tex == null) continue;
                int[] tris = mesh.GetTriangles(sub);
                bool skip = eyePart || mat.name.ToLowerInvariant().Contains("hair");
                var blush = new bool[tris.Length / 3];
                bool any = false;
                if (!skip)
                {
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        Vector3 pa = world[tris[t]], pb = world[tris[t + 1]], pc = world[tris[t + 2]];
                        Vector3 centroid = (pa + pb + pc) / 3f;
                        float triRadius = Mathf.Max((pa - centroid).magnitude, Mathf.Max((pb - centroid).magnitude, (pc - centroid).magnitude));
                        foreach (Vector3 center in centers)
                        {
                            // 奥行きは無視して、顔を正面から見た平面上の距離で判定する（目のボーンは顔の表面より奥にあるため）
                            Vector3 d = centroid - center;
                            float flat = new Vector2(Vector3.Dot(d, right), Vector3.Dot(d, up)).magnitude;
                            if (flat - triRadius < reach) { blush[t / 3] = true; any = true; break; }
                        }
                    }
                }
                pending.Add((tex, uv, tris, blush));
                if (!any) continue;
                if (!weightByTexture.TryGetValue(tex, out float[] buffer))
                {
                    buffer = new float[tex.width * tex.height];
                    weightByTexture[tex] = buffer;
                    hatchByTexture[tex] = new float[tex.width * tex.height];
                    occupiedByTexture[tex] = new bool[tex.width * tex.height];
                }
                Vector4 range = rangeByTexture.TryGetValue(tex, out Vector4 existing)
                    ? existing : new Vector4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
                int touched = 0;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    if (!blush[t / 3]) continue;
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    touched += RasterizeBlush(uv[a], uv[b], uv[c], world[a], world[b], world[c], normals[a], normals[b], normals[c],
                        tex.width, tex.height, buffer, hatchByTexture[tex],
                        (pos, nrm) => { float wv = Weight(pos, nrm, centers, right, up, forward, eyeMid, s, out float hc); return new Vector2(wv, hc); });
                    foreach (int vi in new[] { a, b, c })
                        range = new Vector4(Mathf.Min(range.x, uv[vi].x), Mathf.Min(range.y, uv[vi].y),
                            Mathf.Max(range.z, uv[vi].x), Mathf.Max(range.w, uv[vi].y));
                }
                rangeByTexture[tex] = range;
                report.Append($" {r.name}[{sub}]→{tex.name}");
            }
        }

        // 2回目：同じテクスチャの同じ場所を使う「チーク以外」のポリゴンに印を付ける（範囲内だけ）
        foreach (var (tex, uv, tris, blush) in pending)
        {
            if (!rangeByTexture.TryGetValue(tex, out Vector4 range)) continue;
            bool[] occupied = occupiedByTexture[tex];
            for (int t = 0; t < tris.Length; t += 3)
            {
                if (blush[t / 3]) continue;
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                float xMin = Mathf.Min(uv[a].x, Mathf.Min(uv[b].x, uv[c].x)), xMax = Mathf.Max(uv[a].x, Mathf.Max(uv[b].x, uv[c].x));
                float yMin = Mathf.Min(uv[a].y, Mathf.Min(uv[b].y, uv[c].y)), yMax = Mathf.Max(uv[a].y, Mathf.Max(uv[b].y, uv[c].y));
                if (xMax < range.x || xMin > range.z || yMax < range.y || yMin > range.w) continue;
                Rasterize(uv[a], uv[b], uv[c], 0f, 0f, 0f, 0f, 0f, 0f, tex.width, tex.height, null, null, occupied);
            }
        }

        string dir = "Assets/CharacterMakeup";
        Directory.CreateDirectory(dir);
        var makeup = animator.GetComponent<CharacterMakeup>();
        if (makeup == null) makeup = Undo.AddComponent<CharacterMakeup>(animator.gameObject);
        Undo.RecordObject(makeup, "Character Makeup");
        makeup.swaps.Clear();

        foreach (var pair in weightByTexture)
        {
            Texture tex = pair.Key;
            float[] weights = pair.Value;
            float[] hatchCoord = hatchByTexture[tex];
            bool[] occupied = occupiedByTexture[tex];
            float max = 0f;
            int before = 0, removed = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] > 0.05f) { before++; if (occupied[i]) removed++; }
                // 同じUVを別の場所のポリゴンも使っている所（顔の重ね貼りなど）。髪などは下の肌色判定で守るので、既定では塗る
                if (occupied[i] && s.skipSharedTexels) weights[i] = 0f;
                if (weights[i] > max) max = weights[i];
            }
            report.Append($" | {tex.name}: 塗る{before}px 共有で除外{removed}px max{max:F2}");
            if (DebugDump)
            {
                var dbg = new Texture2D(tex.width, tex.height, TextureFormat.RGB24, false);
                var dp = new Color32[weights.Length];
                for (int i = 0; i < weights.Length; i++)
                    dp[i] = new Color32((byte)(occupied[i] ? 255 : 0), (byte)(Mathf.Clamp01(weights[i]) * 255), (byte)(Mathf.Repeat(hatchCoord[i], s.hatchSpacing) / s.hatchSpacing * 255), 255);
                dbg.SetPixels32(dp); dbg.Apply();
                Directory.CreateDirectory("Temp/makeup");
                File.WriteAllBytes($"Temp/makeup/{label}_{tex.width}_debug.png", dbg.EncodeToPNG());
                Object.DestroyImmediate(dbg);
            }
            if (max < 0.05f) continue;

            Color32[] pixels = ReadPixels(tex);
            int width = tex.width;
            for (int i = 0; i < pixels.Length; i++)
            {
                float k = Mathf.Clamp01(weights[i]);
                if (k <= 0.001f) continue;
                Color c = pixels[i];
                // 肌色の所だけ（顔のポリゴンに重なる髪の毛の色などは塗らない）
                float luma = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
                float skin = Mathf.InverseLerp(0.45f, 0.62f, luma) * (c.r >= c.g && c.r >= c.b * 0.95f ? 1f : 0f);
                k *= skin;
                if (k <= 0.001f) continue;
                float amount = Mathf.Clamp01(k * s.strength);
                Color tinted = new Color(c.r * s.blushColor.r, c.g * s.blushColor.g, c.b * s.blushColor.b, c.a);
                Color result = Color.Lerp(c, tinted, amount);
                if (s.hatching)
                {
                    // 顔の上（3D）で測った斜めの座標から「///」の線を作る。チークの中心付近だけ
                    float f = Mathf.Repeat(hatchCoord[i], s.hatchSpacing);
                    float dist = Mathf.Min(f, s.hatchSpacing - f);
                    float line = 1f - Smooth(s.hatchWidth * 0.2f, s.hatchWidth, dist);
                    float core = Smooth(0.35f, 0.75f, k);
                    float lineAmount = Mathf.Clamp01(line * core * s.hatchStrength);
                    Color lineColor = new Color(result.r * s.hatchColor.r, result.g * s.hatchColor.g, result.b * s.hatchColor.b, c.a);
                    result = Color.Lerp(result, lineColor, lineAmount);
                }
                pixels[i] = result;
            }

            var output = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
            output.SetPixels32(pixels);
            output.Apply();
            string safe = string.Join("_", tex.name.Split(Path.GetInvalidFileNameChars())).Replace("+", "_");
            string path = $"{dir}/{label}_{safe}_makeup.png";
            File.WriteAllBytes(path, output.EncodeToPNG());
            Object.DestroyImmediate(output);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.sRGBTexture = true;
            importer.maxTextureSize = Mathf.Max(tex.width, tex.height);
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
            makeup.swaps.Add(new CharacterMakeup.TextureSwap
            {
                originalTextureName = tex.name,
                makeupTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path),
            });
            report.Append($" | 保存 {path}");
        }

        foreach (var item in baked) Object.DestroyImmediate(item.mesh);
        EditorUtility.SetDirty(makeup);
        return report.ToString();
    }

    private static float Weight(Vector3 p, Vector3 normal, Vector3[] centers, Vector3 right, Vector3 up,
        Vector3 forward, Vector3 eyeMid, Settings s, out float hatchCoord)
    {
        hatchCoord = 0f;
        // 顔の前側（正面を向いた面）だけ
        if (Vector3.Dot(normal, forward) < 0.15f) return 0f;
        float back = -Vector3.Dot(p - eyeMid, forward); // 目の中心よりどれだけ奥か
        if (back > s.depth) return 0f;
        float depthFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s.depth * 0.6f, s.depth, back));
        float best = 0f;
        foreach (Vector3 c in centers)
        {
            Vector3 d = p - c;
            float x = Vector3.Dot(d, right) / s.radiusX;
            float y = Vector3.Dot(d, up) / s.radiusY;
            float r2 = x * x + y * y;
            if (r2 > 5f) continue;
            // 目そのもの（白目・黒目・下まぶた）にはかからないよう、目の高さに近い所は薄くする
            float belowEye = -(Vector3.Dot(d, up) - s.below); // 目の中心から下へ何m
            float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s.eyeClearStart, s.eyeClearEnd, belowEye));
            float value = Mathf.Exp(-r2 * 0.5f * 1.4f) * fade * depthFade;
            if (value > best)
            {
                best = value;
                // 見る人から見て「/」の向き（キャラの right は画面の左）。線に垂直な方向の座標
                float lx = Vector3.Dot(d, right), ly = Vector3.Dot(d, up);
                hatchCoord = (lx + ly * s.hatchSlant) / Mathf.Sqrt(1f + s.hatchSlant * s.hatchSlant) + s.hatchSpacing * 0.5f;
            }
        }
        return best;
    }

    // GLSL の smoothstep と同じ（edge0〜edge1 の間で 0→1 になめらかに変化）
    private static float Smooth(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    private static bool IsEyePart(string name)
    {
        string n = name.ToLowerInvariant();
        return n.Contains("eye") || n.Contains("iris") || n.Contains("sclera") || n.Contains("lid") || n.Contains("lash") || n.Contains("pupil");
    }

    // UV 三角形を塗る。weights があれば補間した濃さの最大値、なければ「使用中」の印を付ける
    private static int Rasterize(Vector2 a, Vector2 b, Vector2 c, float wa, float wb, float wc,
        float ha, float hb, float hc, int width, int height, float[] weights, float[] hatch, bool[] occupied)
    {
        Vector2 pa = new Vector2(a.x * width, a.y * height);
        Vector2 pb = new Vector2(b.x * width, b.y * height);
        Vector2 pc = new Vector2(c.x * width, c.y * height);
        int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x))) - 1);
        int maxX = Mathf.Min(width - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))) + 1);
        int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y))) - 1);
        int maxY = Mathf.Min(height - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))) + 1);
        float area = (pb.x - pa.x) * (pc.y - pa.y) - (pc.x - pa.x) * (pb.y - pa.y);
        if (Mathf.Abs(area) < 1e-6f) return 0;
        // 縫い目に隙間が出ないよう、境界を約1ピクセル広げる
        float pad = 1.2f;
        float ab = (pb - pa).magnitude, bc = (pc - pb).magnitude, ca = (pa - pc).magnitude;
        int count = 0;
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
            float u = ((pb.x - p.x) * (pc.y - p.y) - (pc.x - p.x) * (pb.y - p.y)) / area;
            float v = ((pc.x - p.x) * (pa.y - p.y) - (pa.x - p.x) * (pc.y - p.y)) / area;
            float w = 1f - u - v;
            // 境界からの距離（ピクセル）で判定
            float du = u * Mathf.Abs(area) / Mathf.Max(bc, 1e-4f);
            float dv = v * Mathf.Abs(area) / Mathf.Max(ca, 1e-4f);
            float dw = w * Mathf.Abs(area) / Mathf.Max(ab, 1e-4f);
            bool inside = u >= 0f && v >= 0f && w >= 0f;
            bool near = du > -pad && dv > -pad && dw > -pad;
            int index = y * width + x;
            if (weights != null)
            {
                if (!near) continue;
                float value = Mathf.Clamp01(u) * wa + Mathf.Clamp01(v) * wb + Mathf.Clamp01(w) * wc;
                float sum = Mathf.Clamp01(u) + Mathf.Clamp01(v) + Mathf.Clamp01(w);
                if (sum > 0f) value /= sum;
                if (value > weights[index])
                {
                    weights[index] = value;
                    float h = Mathf.Clamp01(u) * ha + Mathf.Clamp01(v) * hb + Mathf.Clamp01(w) * hc;
                    hatch[index] = sum > 0f ? h / sum : h;
                }
                count++;
            }
            else if (inside)
            {
                occupied[index] = true;
                count++;
            }
        }
        return count;
    }

    // チーク用：ピクセルごとに3D位置と向きを補間して、その場で濃さと斜線の座標を計算する
    private static int RasterizeBlush(Vector2 a, Vector2 b, Vector2 c, Vector3 wa, Vector3 wb, Vector3 wc,
        Vector3 na, Vector3 nb, Vector3 nc, int width, int height, float[] weights, float[] hatch,
        System.Func<Vector3, Vector3, Vector2> evaluate)
    {
        Vector2 pa = new Vector2(a.x * width, a.y * height);
        Vector2 pb = new Vector2(b.x * width, b.y * height);
        Vector2 pc = new Vector2(c.x * width, c.y * height);
        int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, Mathf.Min(pb.x, pc.x))) - 1);
        int maxX = Mathf.Min(width - 1, Mathf.CeilToInt(Mathf.Max(pa.x, Mathf.Max(pb.x, pc.x))) + 1);
        int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, Mathf.Min(pb.y, pc.y))) - 1);
        int maxY = Mathf.Min(height - 1, Mathf.CeilToInt(Mathf.Max(pa.y, Mathf.Max(pb.y, pc.y))) + 1);
        float area = (pb.x - pa.x) * (pc.y - pa.y) - (pc.x - pa.x) * (pb.y - pa.y);
        if (Mathf.Abs(area) < 1e-6f) return 0;
        const float pad = 1.2f;
        float ab = (pb - pa).magnitude, bc = (pc - pb).magnitude, ca = (pa - pc).magnitude;
        int count = 0;
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
            float u = ((pb.x - p.x) * (pc.y - p.y) - (pc.x - p.x) * (pb.y - p.y)) / area;
            float v = ((pc.x - p.x) * (pa.y - p.y) - (pa.x - p.x) * (pc.y - p.y)) / area;
            float w = 1f - u - v;
            float du = u * Mathf.Abs(area) / Mathf.Max(bc, 1e-4f);
            float dv = v * Mathf.Abs(area) / Mathf.Max(ca, 1e-4f);
            float dw = w * Mathf.Abs(area) / Mathf.Max(ab, 1e-4f);
            if (du <= -pad || dv <= -pad || dw <= -pad) continue;
            float cu = Mathf.Clamp01(u), cv = Mathf.Clamp01(v), cw = Mathf.Clamp01(w);
            float sum = cu + cv + cw;
            if (sum <= 0f) continue;
            cu /= sum; cv /= sum; cw /= sum;
            Vector3 position = wa * cu + wb * cv + wc * cw;
            Vector3 normal = (na * cu + nb * cv + nc * cw).normalized;
            Vector2 result = evaluate(position, normal);
            int index = y * width + x;
            if (result.x > weights[index])
            {
                weights[index] = result.x;
                hatch[index] = result.y;
            }
            count++;
        }
        return count;
    }

    private static Color32[] ReadPixels(Texture texture)
    {
        var rt = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture previous = RenderTexture.active;
        Graphics.Blit(texture, rt);
        RenderTexture.active = rt;
        var readable = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
        readable.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        readable.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        Color32[] pixels = readable.GetPixels32();
        Object.DestroyImmediate(readable);
        return pixels;
    }
}
