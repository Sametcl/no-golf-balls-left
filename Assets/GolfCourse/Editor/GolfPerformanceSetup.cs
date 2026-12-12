using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class GolfPerformanceSetup
{
    const string EnvironmentPath = "Assets/GolfCourse/Prefabs/GolfEnvironment.prefab";
    [MenuItem("Golf Course/Apply Measured Performance Settings")]
    public static void Apply()
    {
        var root = PrefabUtility.LoadPrefabContents(EnvironmentPath);
        try
        {
            if (root.GetComponent<GolfEditorSceneBatching>() == null) root.AddComponent<GolfEditorSceneBatching>();
            PrefabUtility.SaveAsPrefabAsset(root, EnvironmentPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
        var rendererSettings = new SerializedObject(renderer);
        Set(rendererSettings, "m_RenderingMode", 0); // One sun: clustered Forward+ adds no useful lighting.
        rendererSettings.ApplyModifiedPropertiesWithoutUndo();
        foreach (var feature in renderer.rendererFeatures)
        {
            if (feature == null || feature.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
            feature.SetActive(false); // Clean stylized surfaces: remove stochastic contact-shadow grain.
            var settings = new SerializedObject(feature);
            Bool(settings, "m_Settings.Downsample", true);
            Bool(settings, "m_Settings.AfterOpaque", true);
            Set(settings, "m_Settings.Source", 0); // Reuse the existing water depth, omit the normals prepass.
            Set(settings, "m_Settings.NormalSamples", 0);
            Set(settings, "m_Settings.Samples", 2);
            Set(settings, "m_Settings.BlurQuality", 2);
            settings.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(feature);
        }
        EditorUtility.SetDirty(renderer);
        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
        pipeline.shadowDistance = 35;
        pipeline.shadowCascadeCount = 1;
        var pipelineSettings = new SerializedObject(pipeline); Set(pipelineSettings, "m_SoftShadowQuality", 1);
        Set(pipelineSettings, "m_AdditionalLightsRenderingMode", 0);
        Bool(pipelineSettings, "m_AdditionalLightShadowsSupported", false);
        pipelineSettings.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(pipeline);
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        var camera = Camera.main.GetUniversalAdditionalCameraData();
        camera.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        camera.requiresColorTexture = false; camera.requiresDepthTexture = true;
        EditorUtility.SetDirty(camera); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/Previews"));
        File.WriteAllText(Path.Combine(folder, "general-performance-settings.txt"),
            "Forward renderer for one directional light\nScreen-space ambient occlusion disabled to remove contact-shadow grain\nReuses water depth; removes full scene depth-normals prepass\nLower-cost soft shadows, 35 m range, one cascade\nFXAA replaces three-pass SMAA\nEditor Play Mode static batching, original tree geometry/materials retained\n");
        Debug.Log("GOLF_BALANCED_PERFORMANCE_SETTINGS_APPLIED");
    }
    public static void ApplyAndVerify()
    {
        Apply(); GolfBoundarySetup.Validate();
        SessionState.SetBool("GolfBoundary.VerifyRequested", true); SessionState.SetBool("GolfPlayer.VerifyRequested", true);
        EditorApplication.EnterPlaymode();
    }
    static void Set(SerializedObject obj, string path, int value)
    {
        var p = obj.FindProperty(path); if (p == null) throw new InvalidOperationException("Missing render property " + path); p.intValue = value;
    }
    static void Bool(SerializedObject obj, string path, bool value)
    {
        var p = obj.FindProperty(path); if (p == null) throw new InvalidOperationException("Missing render property " + path); p.boolValue = value;
    }
}
