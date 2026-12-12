using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

public static class GolfFrameBuild
{
    public static void BuildProbe()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        var probe = new GameObject("Runtime Frame Probe").AddComponent<GolfRuntimeFrameProbe>();
        probe.rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
        const string path = "Assets/Scenes/GolfPerformanceScene.unity";
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), path);
        PlayerSettings.enableFrameTimingStats = true;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/RuntimeFrameProbe")); Directory.CreateDirectory(folder);
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { path }, locationPathName = Path.Combine(folder, "GolfFrameProbe.exe"),
            target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
        if (result.summary.result != BuildResult.Succeeded) throw new System.InvalidOperationException("Runtime profiling build failed: " + result.summary.result);
        Debug.Log("GOLF_RUNTIME_FRAME_BUILD_READY " + result.summary.totalSize);
    }
}
