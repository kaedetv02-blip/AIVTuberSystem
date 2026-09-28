using UnityEngine;

[DisallowMultipleComponent]
public sealed class EnvironmentController : MonoBehaviour
{
    public static EnvironmentController Instance { get; private set; }
    public bool ControlsMainCamera => false;
    public bool OwnsPhaseMusic => false;
    private void Awake() { Instance = this; }
    private void OnDestroy() { if (Instance == this) Instance = null; }
}
