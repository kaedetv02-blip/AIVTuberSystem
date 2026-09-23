using UnityEditor;
using UnityEngine;

/// <summary>
/// Saves any manual AFK prop adjustments made during Play Mode immediately before
/// the temporary Play Mode scene is discarded.
/// </summary>
[InitializeOnLoad]
public static class RuruPhoneDrinkAfkPosePersistence
{
    static RuruPhoneDrinkAfkPosePersistence()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    [MenuItem("AIVTuber/Ruru AFK/Save Current Hand Prop Transforms")]
    private static void SaveCurrentHandPropTransforms()
    {
        RuruPhoneDrinkAfk afk = UnityEngine.Object.FindFirstObjectByType<RuruPhoneDrinkAfk>();
        if (afk == null)
        {
            Debug.LogWarning("Ruru AFK component was not found in the active scene.");
            return;
        }

        if (afk.SaveCurrentPropTransforms())
        {
            Debug.Log("Ruru AFK hand-prop transforms were saved for the next Play Mode and build.");
        }
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.ExitingPlayMode) return;
        SaveCurrentHandPropTransforms();
    }

}
