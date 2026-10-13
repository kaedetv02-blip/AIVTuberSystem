using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

// 2026-10-13: 髪メッシュの「伸び」（隣り合う頂点間の長さの変化）を計測する一時ツール。
// RunStretchOnNextPlay(true) してから Play すると、頭を ±15°・1.5Hz で 2 秒振り、
// 各フレームのエッジ伸び率（現在の長さ / 静止時の長さ）を集計し、
// Temp/hair_stretch.txt（要約）と Temp/hair_stretch_edges.csv（伸びが大きいエッジ上位 40 本）に書き出す。
// 伸びのピークが 1.3 倍を超えたら Temp/stretch_peak.png に画面を保存する。
[InitializeOnLoad]
public static class HairStretchTest
{
    static HairStretchTest()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("HairStretchPending", false))
            {
                SessionState.SetBool("HairStretchPending", false);
                Start();
            }
        };
    }

    public static void RunStretchOnNextPlay(bool on) { SessionState.SetBool("HairStretchPending", on); }

    static Vector3[] WorldVerts(SkinnedMeshRenderer smr, Mesh mesh)
    {
        smr.BakeMesh(mesh, true);
        var v = mesh.vertices; var m = smr.transform.localToWorldMatrix;
        var o = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++) o[i] = m.MultiplyPoint3x4(v[i]);
        return o;
    }

    static void Start()
    {
        var go = GameObject.Find("Kuroe");
        var an = go.GetComponent<Animator>();
        var head = an.GetBoneTransform(HumanBodyBones.Head);
        SkinnedMeshRenderer smr = null;
        foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>()) if (s.sharedMesh.name == "Head.001") smr = s;
        var mesh = new Mesh();
        var tris = smr.sharedMesh.triangles;
        var seen = new HashSet<long>(); var la = new List<int>(); var lb = new List<int>();
        for (int t = 0; t < tris.Length; t += 3)
            for (int k = 0; k < 3; k++)
            {
                int p = tris[t + k], q = tris[t + (k + 1) % 3];
                int lo = p < q ? p : q, hi = p < q ? q : p;
                if (seen.Add(((long)lo << 32) | (uint)hi)) { la.Add(lo); lb.Add(hi); }
            }
        int ne = la.Count; int[] ea = la.ToArray(), eb = lb.ToArray();
        float[] restLen = new float[ne]; float[] maxRatio = new float[ne];
        var rot0 = go.transform.rotation; double t0 = EditorApplication.timeSinceStartup; int phase = 0;
        Vector3[] rest = null; float bestPeak = 0f; double bestT = 0; int shots = 0;
        var p99s = new List<float>(); var fmaxs = new List<float>();
        EditorApplication.CallbackFunction cb = null;
        cb = () =>
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= cb; return; }
            double t = EditorApplication.timeSinceStartup - t0;
            if (phase == 0)
            {
                if (t > 1.5)
                {
                    rest = WorldVerts(smr, mesh);
                    for (int e = 0; e < ne; e++) restLen[e] = (rest[ea[e]] - rest[eb[e]]).magnitude;
                    phase = 1; t0 = EditorApplication.timeSinceStartup;
                }
                return;
            }
            float ang = 15f * Mathf.Sin((float)(t * 2 * System.Math.PI * 1.5));
            go.transform.rotation = rot0 * Quaternion.Euler(0, ang, 0);
            var cur = WorldVerts(smr, mesh);
            var rs = new List<float>(ne); float fmax = 0f;
            for (int e = 0; e < ne; e++)
            {
                if (restLen[e] < 1e-5f) continue;
                float r = (cur[ea[e]] - cur[eb[e]]).magnitude / restLen[e];
                rs.Add(r);
                if (r > maxRatio[e]) maxRatio[e] = r;
                if (r > fmax) fmax = r;
            }
            rs.Sort();
            p99s.Add(rs[(int)(rs.Count * 0.99f)]); fmaxs.Add(fmax);
            if (fmax > bestPeak)
            {
                bestPeak = fmax; bestT = t;
                if (fmax > 1.3f && shots < 8) { ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("Temp/stretch_peak.png")); shots++; }
            }
            if (t > 2.0)
            {
                go.transform.rotation = rot0;
                p99s.Sort(); fmaxs.Sort();
                int n12 = 0, n15 = 0, n20 = 0;
                var idx = new List<int>(ne);
                for (int e = 0; e < ne; e++) { if (maxRatio[e] > 1.2f) n12++; if (maxRatio[e] > 1.5f) n15++; if (maxRatio[e] > 2f) n20++; idx.Add(e); }
                idx.Sort((x, y) => maxRatio[y].CompareTo(maxRatio[x]));
                var sb = new StringBuilder();
                sb.Append("frames=" + p99s.Count + " edges=" + ne + "\n");
                sb.Append("peakRatio=" + bestPeak.ToString("F2") + " at t=" + bestT.ToString("F2") + "s\n");
                sb.Append("per-frame p99 ratio: median=" + p99s[p99s.Count / 2].ToString("F2") + " max=" + p99s[p99s.Count - 1].ToString("F2") + "\n");
                sb.Append("per-frame max ratio: median=" + fmaxs[fmaxs.Count / 2].ToString("F2") + "\n");
                sb.Append("edges with maxRatio>1.2: " + n12 + ", >1.5: " + n15 + ", >2.0: " + n20 + "\n");
                System.IO.File.WriteAllText("Temp/hair_stretch.txt", sb.ToString());
                var csv = new StringBuilder("a,b,restLen_mm,maxRatio,ax,ay,az\n");
                for (int i = 0; i < Mathf.Min(40, idx.Count); i++)
                {
                    int e = idx[i]; var p = rest[ea[e]];
                    csv.Append(ea[e] + "," + eb[e] + "," + (restLen[e] * 1000).ToString("F2") + "," + maxRatio[e].ToString("F2") + "," + p.x.ToString("F4") + "," + p.y.ToString("F4") + "," + p.z.ToString("F4") + "\n");
                }
                System.IO.File.WriteAllText("Temp/hair_stretch_edges.csv", csv.ToString());
                EditorApplication.update -= cb;
            }
        };
        EditorApplication.update += cb;
    }
}
