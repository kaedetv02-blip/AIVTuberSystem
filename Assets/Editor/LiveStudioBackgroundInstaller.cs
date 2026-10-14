using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// ライブスタジオ背景をシーンへ設置・撤去するエディター拡張。
/// 既存の背景（Room 2 / Campsite Day / room_studio_01）は非表示にするだけで、削除はしません。
/// ソファは触らないので、そのまま残ります。
/// </summary>
public static class LiveStudioBackgroundInstaller
{
    private const string RootName = "Live Studio Background";
    private const string MaterialFolder = "Assets/LiveStudio";
    private static readonly string[] HiddenNames = { "Room 2 Environment", "Campsite Day Environment", "room_studio_01" };

    [MenuItem("AIVTuber/背景/ライブスタジオ背景を設置")]
    public static void Install()
    {
        Shader shader = Shader.Find("AIVTuber/LiveStudioScreen");
        if (shader == null)
        {
            Debug.LogError("シェーダー AIVTuber/LiveStudioScreen が見つかりません。Assets/Shaders/LiveStudioScreen.shader を確認してください。");
            return;
        }

        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets", "LiveStudio");

        Material screen = GetMaterial("LED Screen.mat", shader, Color.white);
        Material black = GetMaterial("Studio Black.mat", Shader.Find("Universal Render Pipeline/Lit"), new Color(0.015f, 0.015f, 0.02f));
        Material floor = GetMaterial("Studio Floor.mat", Shader.Find("Universal Render Pipeline/Lit"), new Color(0.02f, 0.02f, 0.025f));
        if (floor.HasProperty("_Smoothness")) floor.SetFloat("_Smoothness", 0.85f);
        if (floor.HasProperty("_Metallic")) floor.SetFloat("_Metallic", 0.3f);
        EditorUtility.SetDirty(floor);

        GameObject existing = GameObject.Find(RootName);
        if (existing != null) Undo.DestroyObjectImmediate(existing);

        GameObject root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Install Live Studio");
        LiveStudioBackground studio = root.AddComponent<LiveStudioBackground>();
        studio.screenMaterial = screen;
        studio.blackMaterial = black;
        studio.floorMaterial = floor;
        studio.Build();

        foreach (string name in HiddenNames)
        {
            GameObject target = FindIncludingInactive(name);
            if (target != null && target.activeSelf)
            {
                Undo.RecordObject(target, "Hide old background");
                target.SetActive(false);
            }
        }

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        AssetDatabase.SaveAssets();
        Debug.Log("ライブスタジオ背景を設置しました。位置が合わない場合は " + RootName + " の Transform を動かしてください（ソファが床の中心付近になるように）。");
    }

    [MenuItem("AIVTuber/背景/ライブスタジオ背景を撤去して元の背景を戻す")]
    public static void Uninstall()
    {
        GameObject root = GameObject.Find(RootName);
        if (root != null) Undo.DestroyObjectImmediate(root);
        foreach (string name in HiddenNames)
        {
            GameObject target = FindIncludingInactive(name);
            if (target != null && !target.activeSelf)
            {
                Undo.RecordObject(target, "Restore old background");
                target.SetActive(true);
            }
        }
        Debug.Log("ライブスタジオ背景を撤去し、元の背景を再表示しました（Room 2 / Campsite のうち元々有効だったものだけ手動で確認してください）。");
    }

    private static Material GetMaterial(string fileName, Shader shader, Color color)
    {
        string path = MaterialFolder + "/" + fileName;
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static GameObject FindIncludingInactive(string name)
    {
        foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (go.name == name && go.scene.IsValid() && !EditorUtility.IsPersistent(go)) return go;
        }
        return null;
    }
}
