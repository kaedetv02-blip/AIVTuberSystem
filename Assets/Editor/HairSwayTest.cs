using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

// 2026-10-13: クロエの髪（lk*/st*）の揺れ量を計測する一時ツール。
// SetParams で値を設定・保存し、RunOnNextPlay(true) してから Play すると、頭を ±15°・1.5Hz で 2 秒振り、
// 先端の揺れ（頭基準のずれ）を Temp/hair_sway.txt に書き出す。
[InitializeOnLoad]
public static class HairSwayTest
{
    static HairSwayTest()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("HairVertPending", false))
            {
                SessionState.SetBool("HairVertPending", false);
                StartVertex();
            }
            if (s == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("HairSwayPending", false))
            {
                SessionState.SetBool("HairSwayPending", false);
                Start();
            }
        };
    }

    public static void RunOnNextPlay(bool on) { SessionState.SetBool("HairSwayPending", on); }
    // Temp/hair_params.json（ジョイント名 → [硬さ, 抵抗, 重力, 半径]）をシーンのクロエに反映し、髪スプリングの Center/コライダーを lk01 に揃えて保存する
    public static string ApplyHairParamsFromJson(float bgRadius)
    {
        var go = GameObject.Find("Kuroe");
        MonoBehaviour inst = null; foreach (var c in go.GetComponents<MonoBehaviour>()) if (c != null && c.GetType().Name == "Vrm10Instance") inst = c;
        var so = new SerializedObject(inst); var springs = so.FindProperty("SpringBone.Springs");
        SerializedProperty refS = null;
        for (int i = 0; i < springs.arraySize; i++) { var s = springs.GetArrayElementAtIndex(i); if (s.FindPropertyRelative("Name").stringValue == "lk01") refS = s; }
        var refCg = refS.FindPropertyRelative("ColliderGroups"); var rx = new Regex("^(lk|st|bg)\\d+$"); int fixedS = 0;
        for (int i = 0; i < springs.arraySize; i++)
        {
            var s = springs.GetArrayElementAtIndex(i); if (!rx.IsMatch(s.FindPropertyRelative("Name").stringValue)) continue;
            s.FindPropertyRelative("Center").objectReferenceValue = null;
            var cg = s.FindPropertyRelative("ColliderGroups"); cg.arraySize = refCg.arraySize;
            for (int k = 0; k < refCg.arraySize; k++) cg.GetArrayElementAtIndex(k).objectReferenceValue = refCg.GetArrayElementAtIndex(k).objectReferenceValue;
            fixedS++;
        }
        so.ApplyModifiedProperties();
        var txt = System.IO.File.ReadAllText("Temp/hair_params.json"); var dict = new Dictionary<string, float[]>();
        foreach (Match mm in Regex.Matches(txt, "\"([^\"]+)\": \\[([^\\]]+)\\]")) { var parts = mm.Groups[2].Value.Split(','); var f = new float[4]; for (int i = 0; i < 4; i++) f[i] = float.Parse(parts[i].Trim(), System.Globalization.CultureInfo.InvariantCulture); dict[mm.Groups[1].Value] = f; }
        int set = 0;
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            float[] f; if (!dict.TryGetValue(t.name, out f)) continue;
            foreach (var c in t.GetComponents<MonoBehaviour>()) if (c != null && c.GetType().Name == "VRM10SpringBoneJoint")
                { var js = new SerializedObject(c); js.FindProperty("m_stiffnessForce").floatValue = f[0]; js.FindProperty("m_dragForce").floatValue = f[1]; js.FindProperty("m_gravityPower").floatValue = f[2]; js.FindProperty("m_jointRadius").floatValue = t.name.StartsWith("bg") ? bgRadius : f[3]; js.ApplyModifiedProperties(); set++; }
        }
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(go.scene);
        return "springs=" + springs.arraySize + " hairSprings=" + fixedS + " joints=" + set + "/" + dict.Count;
    }

    public static void RunVertexOnNextPlay(bool on) { SessionState.SetBool("HairVertPending", on); }

    // 髪メッシュの頂点ごとのずれ（頭基準）を、前髪・横髪の範囲で集計する
    static void StartVertex()
    {
        var go = GameObject.Find("Kuroe"); var an = go.GetComponent<Animator>();
        var head = an.GetBoneTransform(HumanBodyBones.Head);
        SkinnedMeshRenderer smr = null; foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>()) if (s.sharedMesh.name == "Head.001") smr = s;
        var mesh = new Mesh(); var rot0 = go.transform.rotation; double t0 = EditorApplication.timeSinceStartup; int phase = 0;
        Vector3[] rest = null; float[] maxd = null; int[] bang = null, side = null;
        SkinnedMeshRenderer face = null; foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>()) if (s.sharedMesh.name == "Face") face = s;
        int[] pIdx = null; Vector3[] pF = null, pN = null; float[] pRest = null; float[] pMax = null; float maxDepth = 0; int maxCount = 0; int restInside = 0;
        System.Func<Vector3[]> sample = () => { smr.BakeMesh(mesh, true); var v = mesh.vertices; var m = smr.transform.localToWorldMatrix; var o = new Vector3[v.Length]; for (int i = 0; i < v.Length; i++) o[i] = head.InverseTransformPoint(m.MultiplyPoint3x4(v[i])); return o; };
        EditorApplication.CallbackFunction cb = null;
        cb = () =>
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= cb; return; }
            double t = EditorApplication.timeSinceStartup - t0;
            if (phase == 0)
            {
                if (t > 1.5)
                {
                    rest = sample(); maxd = new float[rest.Length];
                    var b = new List<int>(); var sd = new List<int>();
                    for (int i = 0; i < rest.Length; i++) { var p = rest[i]; if (p.y > 0.04f && p.y < 0.16f && p.z > 0.07f && Mathf.Abs(p.x) < 0.07f) b.Add(i); if (p.y > -0.02f && p.y < 0.06f && Mathf.Abs(p.x) > 0.08f) sd.Add(i); }
                    bang = b.ToArray(); side = sd.ToArray();
                    // 顔の表面（頭基準）と、前側の髪の頂点ごとの最寄り点・法線
                    var fm = new Mesh(); face.BakeMesh(fm, true); var fv = fm.vertices; var fn = fm.normals; var fmat = face.transform.localToWorldMatrix;
                    var FV = new Vector3[fv.Length]; var FN = new Vector3[fv.Length];
                    for (int i = 0; i < fv.Length; i++) { FV[i] = head.InverseTransformPoint(fmat.MultiplyPoint3x4(fv[i])); FN[i] = head.InverseTransformDirection(fmat.MultiplyVector(fn[i])).normalized; }
                    var cand = new List<int>(); for (int i = 0; i < rest.Length; i++) { var p = rest[i]; if (p.z > 0.02f && p.y > -0.01f && p.y < 0.13f) cand.Add(i); }
                    pIdx = cand.ToArray(); pMax = new float[pIdx.Length]; pF = new Vector3[pIdx.Length]; pN = new Vector3[pIdx.Length]; pRest = new float[pIdx.Length];
                    for (int c = 0; c < pIdx.Length; c++)
                    {
                        var p = rest[pIdx[c]]; float bd = 1e9f; int bi = 0;
                        for (int f = 0; f < FV.Length; f++) { float d = (FV[f] - p).sqrMagnitude; if (d < bd) { bd = d; bi = f; } }
                        pF[c] = FV[bi]; pN[c] = FN[bi]; pRest[c] = Vector3.Dot(p - FV[bi], FN[bi]);
                        if (Mathf.Sqrt(bd) < 0.02f && pRest[c] < 0) restInside++;
                    }
                    phase = 1; t0 = EditorApplication.timeSinceStartup;
                }
                return;
            }
            float a = 15f * Mathf.Sin((float)(t * 2 * System.Math.PI * 1.5)); go.transform.rotation = rot0 * Quaternion.Euler(0, a, 0);
            var cur = sample(); for (int i = 0; i < cur.Length; i++) { var d = (cur[i] - rest[i]).magnitude; if (d > maxd[i]) maxd[i] = d; }
            { int cnt = 0; for (int c = 0; c < pIdx.Length; c++) { if (pRest[c] < 0.0005f) continue; if ((pF[c] - rest[pIdx[c]]).magnitude > 0.02f) continue; float sdv = Vector3.Dot(cur[pIdx[c]] - pF[c], pN[c]); if (-sdv > pMax[c]) pMax[c] = -sdv; if (sdv < -0.001f) { cnt++; if (-sdv > maxDepth) maxDepth = -sdv; } } if (cnt > maxCount) maxCount = cnt; }
            if (t > 2.0)
            {
                go.transform.rotation = rot0;
                System.Func<int[], string> st = idx => { var arr = new float[idx.Length]; for (int i = 0; i < idx.Length; i++) arr[i] = maxd[idx[i]]; System.Array.Sort(arr); int mv = 0; foreach (var x in arr) if (x > 0.005f) mv++; return "n=" + arr.Length + " p50=" + (arr[arr.Length / 2] * 1000).ToString("F1") + " p90=" + (arr[(int)(arr.Length * 0.9)] * 1000).ToString("F1") + " max=" + (arr[arr.Length - 1] * 1000).ToString("F1") + " moving>5mm=" + (100f * mv / arr.Length).ToString("F0") + "%"; };
                { var pen = new System.Text.StringBuilder(); for (int c = 0; c < pIdx.Length; c++) if (pMax[c] > 0.001f) { var q = rest[pIdx[c]]; pen.Append(pIdx[c] + "," + q.x.ToString("F4") + "," + q.y.ToString("F4") + "," + q.z.ToString("F4") + "," + (pMax[c] * 1000).ToString("F1") + "\n"); } System.IO.File.WriteAllText("Temp/hair_pen.csv", pen.ToString()); }
                System.IO.File.WriteAllText("Temp/hair_vert_sway.txt", "bangs: " + st(bang) + "\nside: " + st(side) + "\nface: restInside=" + restInside + " maxPenetratingVerts=" + maxCount + " maxDepth_mm=" + (maxDepth * 1000).ToString("F1"));
                EditorApplication.update -= cb;
            }
        };
        EditorApplication.update += cb;
    }
    public static void SetFilter(string regex) { SessionState.SetString("HairSwayFilter", regex); }

    public static List<string> LastNames = new List<string>();
    static IList HairSprings(GameObject go, out List<IList> joints)
    {
        joints = new List<IList>(); LastNames.Clear();
        Component inst = null;
        foreach (var c in go.GetComponents<MonoBehaviour>()) if (c != null && c.GetType().Name == "Vrm10Instance") inst = c;
        var sbo = inst.GetType().GetField("SpringBone").GetValue(inst);
        var springs = (IList)sbo.GetType().GetField("Springs").GetValue(sbo);
        foreach (var s in springs)
        {
            var name = (string)s.GetType().GetField("Name").GetValue(s);
            if (!Regex.IsMatch(name.ToLowerInvariant(), SessionState.GetString("HairSwayFilter", "^(lk|st)\\d+$"))) continue;
            joints.Add((IList)s.GetType().GetField("Joints").GetValue(s)); LastNames.Add(name);
        }
        return springs;
    }

    public static string SetParams(float sRoot, float sTip, float drag, float gravity)
    {
        var go = GameObject.Find("Kuroe");
        List<IList> joints; HairSprings(go, out joints);
        int n = 0;
        foreach (var js in joints)
            for (int i = 0; i < js.Count; i++)
            {
                var so = new SerializedObject((Component)js[i]);
                float f = js.Count > 2 ? Mathf.Min(1f, i / (float)(js.Count - 2)) : 0f;
                so.FindProperty("m_stiffnessForce").floatValue = Mathf.Lerp(sRoot, sTip, f);
                so.FindProperty("m_dragForce").floatValue = drag;
                so.FindProperty("m_gravityPower").floatValue = gravity;
                so.ApplyModifiedProperties(); n++;
            }
        UnityEditor.SceneManagement.EditorSceneManager.SaveScene(go.scene);
        return "set " + n;
    }

    static void Start()
    {
        var go = GameObject.Find("Kuroe"); var an = go.GetComponent<Animator>();
        var head = an.GetBoneTransform(HumanBodyBones.Head);
        List<IList> js; HairSprings(go, out js);
        int n = js.Count; var tr = new Transform[n, 4];
        for (int c = 0; c < n; c++) for (int i = 0; i < 4; i++) tr[c, i] = ((Component)js[c][Mathf.Min(i, js[c].Count - 1)]).transform;
        var rest = new Vector3[n, 4]; var maxd = new float[n, 4]; var post = new float[n]; var init = new Vector3[n]; bool got = false;
        var rot0 = go.transform.rotation; double t0 = EditorApplication.timeSinceStartup; int phase = 0;
        EditorApplication.CallbackFunction cb = null;
        cb = () =>
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= cb; return; }
            double t = EditorApplication.timeSinceStartup - t0;
            if (phase == 0) { if (!got) { for (int c = 0; c < n; c++) init[c] = head.InverseTransformPoint(tr[c, 3].position); got = true; } if (t > 1.5) { for (int c = 0; c < n; c++) for (int i = 0; i < 4; i++) rest[c, i] = head.InverseTransformPoint(tr[c, i].position); phase = 1; t0 = EditorApplication.timeSinceStartup; } return; }
            if (phase == 1)
            {
                float a = 15f * Mathf.Sin((float)(t * 2 * System.Math.PI * 1.5));
                go.transform.rotation = rot0 * Quaternion.Euler(0, a, 0);
                for (int c = 0; c < n; c++) for (int i = 0; i < 4; i++) { var d = (head.InverseTransformPoint(tr[c, i].position) - rest[c, i]).magnitude; if (d > maxd[c, i]) maxd[c, i] = d; }
                if (t > 2.0) { go.transform.rotation = rot0; phase = 2; t0 = EditorApplication.timeSinceStartup; }
                return;
            }
            for (int c = 0; c < n; c++) { var d = (head.InverseTransformPoint(tr[c, 3].position) - rest[c, 3]).magnitude; if (t > 0.5 && d > post[c]) post[c] = d; }
            if (t > 1.5)
            {
                float[] avg = new float[4]; float mx = 0, pa = 0, drift = 0, dmx = 0; for (int c = 0; c < n; c++) { var dd = (rest[c, 3] - init[c]).magnitude; drift += dd / n; dmx = Mathf.Max(dmx, dd); }
                for (int c = 0; c < n; c++) { for (int i = 0; i < 4; i++) avg[i] += maxd[c, i] / n; mx = Mathf.Max(mx, maxd[c, 3]); pa += post[c] / n; }
                System.IO.File.WriteAllText("Temp/hair_sway.txt", "chains=" + n + " avgMaxDev_mm j1,j2,tip=" + (avg[1] * 1000).ToString("F1") + "," + (avg[2] * 1000).ToString("F1") + "," + (avg[3] * 1000).ToString("F1") + " maxTip_mm=" + (mx * 1000).ToString("F1") + " residual_mm=" + (pa * 1000).ToString("F1") + " restDrift_avg_mm=" + (drift * 1000).ToString("F1") + " restDrift_max_mm=" + (dmx * 1000).ToString("F1"));
                var det = new System.Text.StringBuilder(); for (int c = 0; c < n; c++) det.Append(LastNames[c] + " tip=" + (maxd[c, 3] * 1000).ToString("F1") + " drift=" + ((rest[c, 3] - init[c]).magnitude * 1000).ToString("F1") + "\n");
                System.IO.File.WriteAllText("Temp/hair_sway_detail.txt", det.ToString());
                EditorApplication.update -= cb;
            }
        };
        EditorApplication.update += cb;
    }
}
