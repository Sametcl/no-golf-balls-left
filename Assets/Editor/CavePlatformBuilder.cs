using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CavePlatformBuilder
{
    public const float BaseY = 3.045f;
    public static float PlinthTopY => ApprovedCavePlatformBuilder.ReadLayout().showcase_world_y;
    public static void Apply(Transform cave) => ApprovedCavePlatformBuilder.Apply(cave);

    [MenuItem("Golf Prototype/Rebuild Cave Stone Platform")]
    public static void Rebuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Run outside Play Mode");
        var cave = GameObject.Find("Cave_Root");
        if (!cave) throw new InvalidOperationException("Cave_Root missing");
        Apply(cave.transform);
        EditorSceneManager.MarkSceneDirty(cave.scene);
        EditorSceneManager.SaveScene(cave.scene);
    }
}
