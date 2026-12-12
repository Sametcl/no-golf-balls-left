using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class GolfPerformanceAudit
{
    [Serializable] public class Budget
    {
        public int renderers;
        public int fenceRenderers;
        public int shadowCasters;
        public int colliders;
        public int lodGroups;
        public long meshTriangles;
        public Vector3 backdropSize;
    }

    public static Budget Measure()
    {
        var renderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        var fence = GameObject.Find("GolfPerimeterFence");
        var backdrop = renderers.FirstOrDefault(r => r.name == "Backdrop_Continuous_Terrain");
        return new Budget
        {
            renderers = renderers.Length,
            fenceRenderers = fence == null ? 0 : fence.GetComponentsInChildren<MeshRenderer>().Length,
            shadowCasters = renderers.Count(r => r.shadowCastingMode != ShadowCastingMode.Off),
            colliders = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Length,
            lodGroups = UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Length,
            meshTriangles = renderers.Sum(r => { var mesh = r.GetComponent<MeshFilter>()?.sharedMesh; return mesh == null ? 0L : (long)mesh.triangles.Length / 3; }),
            backdropSize = backdrop == null ? Vector3.zero : backdrop.bounds.size
        };
    }

    public static void Baseline()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/Previews"));
        File.WriteAllText(Path.Combine(folder, "performance-before.json"), JsonUtility.ToJson(Measure(), true));
        Debug.Log("GOLF_PERFORMANCE_BASELINE " + JsonUtility.ToJson(Measure()));
    }
}
