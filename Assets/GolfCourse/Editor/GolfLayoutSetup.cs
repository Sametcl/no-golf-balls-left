using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class GolfLayoutSetup
{
    const string Folder = "Assets/GolfCourse";
    const string EnvironmentPath = Folder + "/Prefabs/GolfEnvironment.prefab";
    [Serializable] class Boundary { public float height; public Vector3[] points; }
    static string Preview => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/Previews"));

    [MenuItem("Golf Course/Build Reference River And Layered Valley")]
    public static void Build()
    {
        GolfEnvironmentSetup.Build();
        var root = PrefabUtility.LoadPrefabContents(EnvironmentPath);
        try
        {
            var fence = new GameObject("GolfPerimeterFence"); fence.transform.SetParent(root.transform, false);
            foreach (var chunk in root.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("Perimeter_Fence_")).ToArray())
            {
                chunk.transform.SetParent(fence.transform, true);
                chunk.shadowCastingMode = ShadowCastingMode.Off;
            }
            var boundary = JsonUtility.FromJson<Boundary>(File.ReadAllText(Folder + "/Models/boundary-points.json"));
            for (int i = 0; i < boundary.points.Length; i++)
            {
                var a = boundary.points[i]; var b = boundary.points[(i + 1) % boundary.points.Length]; var delta = b - a;
                var barrier = new GameObject("FenceBarrier_" + i.ToString("000")); barrier.transform.SetParent(fence.transform, false);
                float bottom = Mathf.Min(a.y, b.y) - 1, top = Mathf.Max(a.y, b.y) + boundary.height;
                barrier.transform.position = new Vector3((a.x + b.x) / 2, (bottom + top) / 2, (a.z + b.z) / 2);
                barrier.transform.rotation = Quaternion.Euler(0, -Mathf.Atan2(delta.z, delta.x) * Mathf.Rad2Deg, 0);
                barrier.AddComponent<BoxCollider>().size = new Vector3(new Vector2(delta.x, delta.z).magnitude + .28f, top - bottom, .45f);
                barrier.isStatic = true;
            }
            var water = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Materials/RiverSimpleWater.mat");
            water.SetFloat("_Scale", 3.5f);
            water.SetFloat("_WaveIntensity", .025f);
            water.SetFloat("_WaterFoamAmount", .07f);
            EditorUtility.SetDirty(water);
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("River_Water_")))
            {
                renderer.sharedMaterials = Enumerable.Repeat(water, renderer.sharedMaterials.Length).ToArray();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("Backdrop_")))
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            GolfOptimizationSetup.ConfigureForest(root);
            ConfigureWaterBody(root);
            GolfCaveSetup.Install(root);
            GolfBoundarySetup.SecurePerimeter(root);
            PrefabUtility.SaveAsPrefabAsset(root, EnvironmentPath, out bool prefabSaved);
            if (!prefabSaved) throw new InvalidOperationException("Failed to save " + EnvironmentPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        GolfPlayerSetup.Build();
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var extra in scene.GetRootGameObjects()) if (extra.name == "GolfPerimeterFence") UnityEngine.Object.DestroyImmediate(extra);
        var camera = Camera.main; camera.clearFlags = CameraClearFlags.Skybox; camera.farClipPlane = 1300;
        var cameraData = camera.GetUniversalAdditionalCameraData(); cameraData.requiresDepthTexture = true; cameraData.requiresColorTexture = false; cameraData.renderPostProcessing = true;
        RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Materials/CourseSky.mat");
        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(.62f, .73f, .79f); RenderSettings.fogStartDistance = 150; RenderSettings.fogEndDistance = 1150;
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
        {
            pipeline.shadowDistance = 55; pipeline.shadowCascadeCount = 2; pipeline.mainLightShadowmapResolution = 1024;
            pipeline.supportsCameraDepthTexture = true; pipeline.supportsCameraOpaqueTexture = false; EditorUtility.SetDirty(pipeline);
        }
        EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets(); Physics.SyncTransforms();
        GolfPerformanceSetup.Apply();
        ValidateGeometry(GameObject.Find("GolfEnvironment")); GolfBoundarySetup.Validate();
        var layout = GolfCourseLayout.Read(); var saved = GameObject.Find("GolfEnvironment");
        if (GameObject.Find("GolfPerimeterFence").GetComponentsInChildren<MeshRenderer>().Length != layout.fenceChunks)
            throw new InvalidOperationException("Simplified fence chunks are missing.");
        if (saved.GetComponentsInChildren<LODGroup>().Length != 0 || saved.GetComponentsInChildren<MeshRenderer>().Any(r => r.name.StartsWith("Billboard_Tree_") || r.name.StartsWith("Billboard_Backdrop_NearPine_")))
            throw new InvalidOperationException("A 3D tree still changes to a different picture at distance.");
        File.WriteAllText(Path.Combine(Preview, "layout-performance-after.json"), JsonUtility.ToJson(GolfPerformanceAudit.Measure(), true));
        GolfBoundarySetup.CaptureSavedSceneViews();
        Debug.Log("GOLF_REFERENCE_LAYOUT_COMPLETE: diagonal river, pond, two bridges, northwest shop, eight lightweight fence meshes and layered distant scenery.");
    }

    public static void BuildAndVerify()
    {
        Build(); SessionState.SetBool("GolfBoundary.VerifyRequested", true); SessionState.SetBool("GolfPlayer.VerifyRequested", true);
        EditorApplication.EnterPlaymode();
    }

    static void ConfigureWaterBody(GameObject root)
    {
        var surface = root.GetComponentsInChildren<MeshFilter>().First(f => f.name == "River_Water_Surface");
        var body = root.GetComponentsInChildren<MeshFilter>().First(f => f.name == "River_Volume_Interior");
        const string materialPath = Folder + "/Materials/WaterVolumeInterior.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        var shader = Shader.Find("Golf/Water Volume Interior");
        if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, materialPath); }
        material.shader = shader; material.SetColor("_BaseColor", new Color(.035f, .30f, .34f, .65f)); EditorUtility.SetDirty(material);
        body.GetComponent<MeshRenderer>().sharedMaterial = material;
        body.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        const string profilePath = Folder + "/Materials/UnderwaterColor.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
        if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, profilePath); }
        if (!profile.TryGet<ColorAdjustments>(out var color)) color = profile.Add<ColorAdjustments>(true);
        color.colorFilter.Override(new Color(.55f, .86f, .91f)); color.postExposure.Override(-.25f); color.saturation.Override(-10);
        if (!AssetDatabase.Contains(color)) AssetDatabase.AddObjectToAsset(color, profile);
        EditorUtility.SetDirty(color);
        EditorUtility.SetDirty(profile);
        var volume = body.gameObject.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 60; volume.weight = 0; volume.sharedProfile = profile;
        body.gameObject.AddComponent<GolfWaterVolume>().Configure(surface, volume);
    }

    public static void ValidateGeometry(GameObject root)
    {
        Physics.SyncTransforms(); var layout = GolfCourseLayout.Read();
        var terrain = root.GetComponentsInChildren<MeshCollider>().First(c => c.name == "Ground_Fairway_Rough_Greens");
        int deckSamples = 0;
        foreach (var b in layout.bridges)
        {
            var collider = root.GetComponentsInChildren<MeshCollider>().First(c => c.name == b.name);
            for (int i = 0; i <= 24; i++)
            {
                var p = b.center + b.direction * (-13 + i * 26f / 24);
                if (!collider.Raycast(new Ray(p + Vector3.up * 80, Vector3.down), out var deck, 120)
                    || !terrain.Raycast(new Ray(p + Vector3.up * 80, Vector3.down), out var bed, 120) || deck.point.y <= bed.point.y)
                    throw new InvalidOperationException("Bridge/riverbed clearance failed: " + b.name + " at " + p);
                deckSamples++;
            }
        }
        foreach (var p in layout.riverSamples.Append(layout.pondCenter))
            if (!terrain.Raycast(new Ray(p + Vector3.up * 80, Vector3.down), out var bed, 120) || bed.point.y > p.y - .5f)
                throw new InvalidOperationException("New river/pond is not carved at " + p);
        foreach (var p in layout.shorelineSamples)
            if (!terrain.Raycast(new Ray(p + Vector3.up * 80, Vector3.down), out var shore, 120) || p.y - shore.point.y > .08f)
                throw new InvalidOperationException("Water edge is floating above the bank at " + p);
        var waterBody = root.GetComponentsInChildren<MeshFilter>().First(f => f.name == "River_Volume_Interior");
        var positions = waterBody.sharedMesh.vertices; var indices = waterBody.sharedMesh.triangles;
        var welded = new System.Collections.Generic.Dictionary<Vector3Int, int>(); var vertexIds = new int[positions.Length];
        for (int i = 0; i < positions.Length; i++)
        {
            var p = positions[i]; var key = new Vector3Int(Mathf.RoundToInt(p.x * 1000), Mathf.RoundToInt(p.y * 1000), Mathf.RoundToInt(p.z * 1000));
            if (!welded.TryGetValue(key, out int id)) welded[key] = id = welded.Count; vertexIds[i] = id;
        }
        var edges = new System.Collections.Generic.Dictionary<(int, int), int>();
        for (int i = 0; i < indices.Length; i += 3)
            for (int j = 0; j < 3; j++)
            {
                int a = vertexIds[indices[i + j]], b = vertexIds[indices[i + (j + 1) % 3]];
                if (a == b) continue; var edge = (Mathf.Min(a, b), Mathf.Max(a, b));
                edges.TryGetValue(edge, out int count); edges[edge] = count + 1;
            }
        if (edges.Any(e => e.Value != 2)) throw new InvalidOperationException("Water body has an open or nonmanifold edge.");
        if (root.GetComponentsInChildren<MeshRenderer>().Any(r => r.name.StartsWith("Backdrop_Distant_Ridge_"))
            || layout.mountainMassifs < 10 || layout.mountainDistances.Max() - layout.mountainDistances.Min() < 500)
            throw new InvalidOperationException("Distant scenery is still a continuous mountain wall.");
        foreach (var p in layout.restoredSamples)
            if (!terrain.Raycast(new Ray(p + Vector3.up * 80, Vector3.down), out var hit, 120) || Mathf.Abs(p.y - hit.point.y) > .05f)
                throw new InvalidOperationException("Old river corridor was not restored: " + p);
        if (root.GetComponentsInChildren<MeshFilter>().Any(f => f.sharedMesh == null)) throw new InvalidOperationException("Missing map mesh.");
        File.WriteAllText(Path.Combine(Preview, "reference-layout-validation.txt"),
            $"Two bridges: {deckSamples} deck/bed clearance samples passed\nNew river and pond: {layout.riverSamples.Length + 1} depth samples passed\nShoreline ground contact: {layout.shorelineSamples.Length} passed\nWater volume: closed mesh, {edges.Count} manifold edges\nOld river restored: {layout.restoredSamples.Length} passed\nShop: {layout.shop}\nNew fence: {layout.fenceChunks} chunks, {layout.fenceSections} barriers\nNear 3D pines: {layout.nearPines}; permanent distant tree cards: {layout.forestCards}\nMountains: {layout.mountainMassifs} multi-peak ridge groups at {layout.mountainDistances.Min():F0}..{layout.mountainDistances.Max():F0} m\n");
    }
}
