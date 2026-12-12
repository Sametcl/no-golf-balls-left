using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Import the Blender-authored mesh as an editable, static Unity course.</summary>
public static class GolfTerrainSetup
{
    const string Folder = "Assets/GolfCourse";
    const string ModelPath = Folder + "/Models/GolfTerrain.fbx";
    const string PrefabPath = Folder + "/Prefabs/GolfTerrain.prefab";
    const string ScenePath = "Assets/Scenes/SampleScene.unity";

    [MenuItem("Golf Course/Import Blender Terrain Into Sample Scene")]
    public static void Build()
    {
        Directory.CreateDirectory(Folder + "/Materials");
        Directory.CreateDirectory(Folder + "/Prefabs");
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("URP Lit shader is missing.");
        var palette = File.ReadAllText(Folder + "/Models/terrain-palette.json");
        var colors = new Dictionary<string, Material>();
        var matches = Regex.Matches(palette, "\"([^\"]+)\"\\s*:\\s*\\[([^\\]]+)\\]");
        foreach (Match match in matches)
        {
            var name = match.Groups[1].Value;
            var values = match.Groups[2].Value.Split(',');
            var color = new Color(float.Parse(values[0], CultureInfo.InvariantCulture),
                float.Parse(values[1], CultureInfo.InvariantCulture),
                float.Parse(values[2], CultureInfo.InvariantCulture));
            var path = Folder + "/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", .04f);
            material.SetFloat("_Metallic", 0);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            colors.Add(name, material);
        }
        if (colors.Count != 15) throw new InvalidOperationException("Terrain palette is incomplete.");
        var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (importer == null) throw new InvalidOperationException("Blender FBX could not be imported.");
        importer.globalScale = 1;
        importer.useFileScale = true;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importAnimation = false;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.None;
        importer.isReadable = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (var pair in colors)
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
        importer.SaveAndReimport();

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (model == null) throw new InvalidOperationException("Terrain model is missing.");
        var root = UnityEngine.Object.Instantiate(model);
        root.name = "GolfTerrain";
        // Blender's forward-axis conversion introduces a half turn in this FBX.
        // Restore the XY source layout to Unity XZ without changing its scale.
        root.transform.rotation = Quaternion.AngleAxis(180, Vector3.up) * root.transform.rotation;
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
        {
            renderer.gameObject.isStatic = true;
            renderer.receiveShadows = true;
            renderer.shadowCastingMode = ShadowCastingMode.On;
            foreach (var material in renderer.sharedMaterials)
                if (material == null || material.shader != shader)
                    throw new InvalidOperationException("Unmapped terrain material on " + renderer.name);
            var filter = renderer.GetComponent<MeshFilter>();
            var collider = renderer.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
            collider.convex = false;
        }
        root.isStatic = true;
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        UnityEngine.Object.DestroyImmediate(root);

        // Back up the template scene once before the initial installation.
        var projectRoot = Directory.GetParent(Application.dataPath).Parent.FullName;
        var backup = Path.Combine(projectRoot, "Art", "OriginalSampleScene.unity.backup");
        if (!File.Exists(backup)) File.Copy(ScenePath, backup);
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        foreach (var existing in scene.GetRootGameObjects())
            if (existing.name == "GolfTerrain") UnityEngine.Object.DestroyImmediate(existing);
        root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        var camera = Camera.main;
        if (camera == null) throw new InvalidOperationException("Sample scene has no main camera.");
        camera.transform.position = new Vector3(115, 134, -184);
        camera.transform.LookAt(new Vector3(0, 1, 8));
        camera.fieldOfView = 57;
        camera.nearClipPlane = .1f;
        camera.farClipPlane = 700;
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        var light = UnityEngine.Object.FindFirstObjectByType<Light>();
        if (light != null)
        {
            light.transform.rotation = Quaternion.Euler(38, -32, 0);
            light.color = new Color(1, .96f, .86f);
            light.intensity = 1.65f;
            light.shadows = LightShadows.Soft;
            RenderSettings.sun = light;
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.63f, .76f, .91f);
        RenderSettings.ambientEquatorColor = new Color(.48f, .56f, .57f);
        RenderSettings.ambientGroundColor = new Color(.32f, .36f, .22f);
        RenderSettings.fog = false;
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Physics.SyncTransforms();
        Validate(root, projectRoot);
        RenderPreview(camera, projectRoot);
        Debug.Log("GOLF_TERRAIN_SETUP_COMPLETE: Blender model, URP materials, static prefab, mesh colliders and SampleScene saved.");
    }

    static void Validate(GameObject root, string projectRoot)
    {
        int meshes = 0, triangles = 0, hits = 0, misses = 0;
        var diagnostics = new System.Text.StringBuilder();
        var bounds = new Bounds();
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = filter.sharedMesh;
            if (mesh == null || mesh.vertexCount == 0) throw new InvalidOperationException("Empty terrain mesh.");
            if (meshes++ == 0) bounds = filter.GetComponent<Renderer>().bounds;
            else bounds.Encapsulate(filter.GetComponent<Renderer>().bounds);
            triangles += mesh.triangles.Length / 3;
            diagnostics.AppendLine(filter.name + " " + filter.GetComponent<Renderer>().bounds);
        }
        if (Mathf.Abs(bounds.size.x - 224) > 1 || Mathf.Abs(bounds.size.z - 290) > 1)
            throw new InvalidOperationException("FBX axis or metre scale mismatch: " + bounds.size);
        for (int z = -120; z <= 120; z += 8)
            for (int x = -88; x <= 88; x += 8)
                if (Physics.Raycast(new Vector3(x, 80, z), Vector3.down, 120)) hits++;
                else
                {
                    misses++;
                    Physics.queriesHitBackfaces = true;
                    bool backface = Physics.Raycast(new Vector3(x, 80, z), Vector3.down, out var alternate, 120);
                    diagnostics.AppendLine($"Miss {x},{z}; backface hit: {backface}; collider: {(backface ? alternate.collider.name : "none")}");
                    Physics.queriesHitBackfaces = false;
                }
        File.WriteAllText(Path.Combine(projectRoot, "Art", "Previews", "unity-mesh-diagnostics.txt"), diagnostics.ToString());
        if (misses != 0) throw new InvalidOperationException("Terrain collision has gaps: " + misses);
        var bunkerCenters = new[] {new Vector2(-32, -73), new Vector2(34, -13),
            new Vector2(-20, 42), new Vector2(50, 69), new Vector2(-56, 74)};
        foreach (var center in bunkerCenters)
        {
            if (!Physics.Raycast(new Vector3(center.x, 80, center.y), Vector3.down, out var hit, 120)
                || !hit.collider.name.StartsWith("Bunker_"))
                throw new InvalidOperationException("Bunker cavity is covered by grass or has no collision: " + center);
        }
        // The cup must have a real recess, with no grass collision across its mouth.
        if (!Physics.Raycast(new Vector3(10.5f, 80, 37), Vector3.down, out var cup, 120)
            || !cup.collider.name.StartsWith("Cup_"))
            throw new InvalidOperationException("The golf cup recess is blocked.");
        var report = $"Meshes: {meshes}\nTriangles: {triangles}\nBounds: {bounds}\nCollision samples: {hits} passed, {misses} missed\nBunker centers: 5 passed\nCup recess: passed\nMissing materials: 0\n";
        File.WriteAllText(Path.Combine(projectRoot, "Art", "Previews", "unity-validation.txt"), report);
        Debug.Log(report);
    }

    static void RenderPreview(Camera camera, string projectRoot)
    {
        var rt = new RenderTexture(1500, 1050, 24, RenderTextureFormat.ARGB32);
        rt.Create();
        var previous = RenderTexture.active;
        var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        try
        {
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = rt;
            texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            texture.Apply();
            File.WriteAllBytes(Path.Combine(projectRoot, "Art", "Previews", "golf-terrain-unity.png"), texture.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}
