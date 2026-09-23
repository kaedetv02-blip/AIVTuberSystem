using UnityEngine;

/// <summary>
/// Persistent editor-authored hand-prop transforms for Ruru's AFK animation.
/// This asset survives leaving Play Mode and is also included in player builds.
/// </summary>
public sealed class RuruPhoneDrinkAfkPoseSettings : ScriptableObject
{
    public bool hasSavedPose;

    public Vector3 phoneRootLocalPosition;
    public Vector3 phoneRootLocalEulerAngles;
    public Vector3 phoneRootLocalScale = Vector3.one;
    public Vector3 phoneMeshLocalPosition;
    public Vector3 phoneMeshLocalEulerAngles;
    public Vector3 phoneMeshLocalScale = Vector3.one;

    public Vector3 drinkRootLocalPosition;
    public Vector3 drinkRootLocalEulerAngles;
    public Vector3 drinkRootLocalScale = Vector3.one;
}
