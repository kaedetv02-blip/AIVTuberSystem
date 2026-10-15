using System.Text;
using UnityEditor;
using UnityEngine;

public static class SeatHeightDebug
{
    [MenuItem("AIVTuber/Debug/Dump Seat Height")]
    public static void Dump()
    {
        var sb = new StringBuilder("[SeatHeight]\n");
        foreach (var anim in Object.FindObjectsByType<Animator>(FindObjectsSortMode.None))
        {
            if (anim == null || !anim.isHuman) continue;
            var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            var lu = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
            var lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            if (hips == null) continue;
            var clips = anim.GetCurrentAnimatorClipInfo(0);
            sb.AppendLine(anim.name + ": rootY=" + anim.transform.position.y.ToString("F3") +
                " hipsY=" + hips.position.y.ToString("F3") +
                " upperLegY=" + (lu ? lu.position.y : 0f).ToString("F3") +
                " footY=" + (lf ? lf.position.y : 0f).ToString("F3") +
                " clip=" + (clips.Length > 0 ? clips[0].clip.name : "-"));
            Vector3 p = hips.position;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r is SkinnedMeshRenderer || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                if (p.x < b.min.x - 0.2f || p.x > b.max.x + 0.2f || p.z < b.min.z - 0.2f || p.z > b.max.z + 0.2f) continue;
                if (b.max.y > p.y + 0.1f || b.max.y < p.y - 0.8f) continue;
                sb.AppendLine("   under " + anim.name + ": " + r.name + " top=" + b.max.y.ToString("F3") +
                    " (hips-top=" + (p.y - b.max.y).ToString("F3") + ")");
            }
        }
        Debug.Log(sb.ToString());
    }
}
