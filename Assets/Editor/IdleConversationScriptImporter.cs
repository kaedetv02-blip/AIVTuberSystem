using UnityEditor;

// Local idle scripts are project assets.  They must never depend on a file in
// Downloads: that location is outside Unity's build and may be cleaned up.
public static class IdleConversationScriptImporter
{
    [MenuItem("AIVTuber/雑談台本/プロジェクト内台本を再読み込み")]
    public static void ReloadProjectScripts()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        IdleConversationLibrary.ResetCache();
        UnityEngine.Debug.Log("💬 プロジェクト内の雑談台本を再読み込みしました。");
    }
}
