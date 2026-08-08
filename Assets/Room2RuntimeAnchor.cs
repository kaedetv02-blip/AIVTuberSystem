using UnityEngine;

/// <summary>
/// Keeps the imported Room 2 geometry centred on this project's stage.
/// The original VRChat scene was authored around an offset world origin.
/// </summary>
public static class Room2RuntimeAnchor
{
    private const string RoomRootName = "Room 2 Environment";
    private const string StageCenterName = "CenterPoint";

    /// <summary>
    /// Retained as a harmless compatibility point for older scenes.  Room 2 is
    /// positioned once in the editor against its original in-room spawn point;
    /// it must not be recentered while the game runs.
    /// </summary>
    public static bool Align(GameObject roomRoot, Transform stageCenter)
    {
        return roomRoot != null;
    }
}
