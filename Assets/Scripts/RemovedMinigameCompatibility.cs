using System;
using UnityEngine;

// Serialization-only compatibility for old scene references; contains no gameplay.
[Obsolete("The minigame was removed.")]
public sealed class IceSurvivalManager : MonoBehaviour
{
    public bool IsRunning => false;
    public event Action<int, string> OnBombTriggered;
    public string GetMatchContextForAi() => string.Empty;
    public void TriggerBombInterference(int ignoredTarget, string ignoredSender = "") { }
}
