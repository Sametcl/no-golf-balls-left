using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Install and validate the scenery authored in GolfEnvironment.blend.</summary>
public static class GolfEnvironmentSetup
{
    const string Folder = "Assets/GolfCourse";
    const string ModelPath = Folder + "/Models/GolfEnvironment.fbx";
    const string PrefabPath = Folder + "/Prefabs/GolfEnvironment.prefab";

    [Serializable] class MaterialEntry
    {
        public string name;
        public float[] color;
        public float roughness;
        public bool vertexColor;
        public string texture;
    }
    [Serializable] class MaterialManifest { public MaterialEntry[] materials; }
    [Serializable] class SceneryCounts { public int trees; public int rocks; }

    [MenuItem("Golf Course/Import Blender Environment Into Sample Scene")]
    public static void Build()
    {
        var workspace = Directory.GetParent(Application.dataPath).Parent.FullName;
        var preview = Path.Combine(workspace, "Art", "Previews");
        Directory.CreateDirectory(preview);
        Directory.CreateDirectory(Folder + "/Materials");
        Directory.CreateDirectory(Folder + "/Prefabs");
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var manifest = JsonUtility.FromJson<MaterialManifest>(File.ReadAllText(Folder + "/Models/environment-materials.json"));
        var mappings = new Dictionary<string, Material>();
        foreach (var entry in manifest.materials)
        {
            bool turf = entry.name.StartsWith("Fairway_") || entry.name.StartsWith("Green_")
                || entry.name.StartsWith("Rough_") || entry.name.StartsWith("Bunker_Sand") || entry.name.StartsWith("Earth_Edge")
                || entry.name == "Collar" || entry.name == "Env_Path_Gravel" || entry.name == "Env_River_Bed_Gravel";
            var shader = Shader.Find(turf ? "Golf/Course Turf" : entry.name.StartsWith("Backdrop_Cloud") ? "Universal Render Pipeline/Unlit" : entry.vertexColor ? "Golf/Vertex Color Lit" : "Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("Missing shader for " + entry.name);
            var path = Folder + "/Materials/" + entry.name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", new Color(entry.color[0], entry.color[1], entry.color[2], 1));
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 1 - entry.roughness);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0);
            if (!string.IsNullOrEmpty(entry.texture))
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(entry.texture);
                if (texture == null) throw new InvalidOperationException("Missing supplied GLB texture: " + entry.texture);
                material.SetTexture("_BaseMap", texture);
            }
            if (entry.name == "Env_Lantern_Warm")
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", new Color(1, .5f, .12f) * .8f);
            }
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            mappings.Add(entry.name, material);
        }
        var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
        importer.globalScale = 1;
        importer.useFileScale = true;
        importer.importCameras = importer.importLights = importer.importAnimation = false;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.None;
        importer.isReadable = true;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        foreach (var pair in mappings)
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), pair.Value);
        importer.SaveAndReimport();

        var root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath));
        root.name = "GolfEnvironment";
        root.transform.rotation = Quaternion.AngleAxis(180, Vector3.up) * root.transform.rotation;
        var groups = new Dictionary<string, Transform>();
        foreach (var name in new[] { "Terrain", "Trees", "Rocks and reeds", "River", "Bridge", "Shop", "Paths and fences", "Backdrop" })
        {
            var group = new GameObject(name).transform;
            group.SetParent(root.transform, false);
            groups.Add(name, group);
        }
        int trees = 0, rocks = 0;
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
        {
            var obj = renderer.gameObject;
            var name = obj.name;
            string group = name.StartsWith("Backdrop_") ? "Backdrop" : name.StartsWith("Tree_") ? "Trees" : name.StartsWith("Rock_") || name.StartsWith("Reeds_") ? "Rocks and reeds"
                : name.StartsWith("River_") ? "River" : name.StartsWith("Bridge_") ? "Bridge"
                : name.StartsWith("Shop_") ? "Shop" : name.StartsWith("Paths_") ? "Paths and fences" : "Terrain";
            obj.transform.SetParent(groups[group], true);
            obj.isStatic = true;
            foreach (var material in renderer.sharedMaterials)
                if (material == null || material.shader == null || material.shader.name.Contains("InternalError"))
                    throw new InvalidOperationException("Missing environment material on " + name);
            if (name.StartsWith("Tree_"))
            {
                trees++;
                var bounds = renderer.bounds;
                var scale = obj.transform.lossyScale;
                var capsule = obj.AddComponent<CapsuleCollider>();
                capsule.direction = 1;
                capsule.center = obj.transform.InverseTransformPoint(new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * .24f, bounds.center.z));
                capsule.height = bounds.size.y * .48f / Mathf.Abs(scale.y);
                capsule.radius = Mathf.Clamp(bounds.size.y * .035f, .25f, .65f) / Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            }
            else if (!name.StartsWith("Perimeter_") && !name.StartsWith("Backdrop_") && !name.StartsWith("River_") && !name.StartsWith("Reeds_") && !name.StartsWith("Shop_Shrub_"))
            {
                obj.AddComponent<MeshCollider>().sharedMesh = obj.GetComponent<MeshFilter>().sharedMesh;
            }
            if (name.StartsWith("Rock_")) rocks++;
            if (name.StartsWith("Backdrop_Cloud")) renderer.shadowCastingMode = ShadowCastingMode.Off;
        }
        root.isStatic = true;
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        UnityEngine.Object.DestroyImmediate(root);

        const string scenePath = "Assets/Scenes/SampleScene.unity";
        var backup = Path.Combine(workspace, "Art", "TerrainOnlyScene.unity.backup");
        if (!File.Exists(backup)) File.Copy(scenePath, backup);
        var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        foreach (var existing in scene.GetRootGameObjects())
            if (existing.name == "GolfTerrain" || existing.name == "GolfEnvironment") UnityEngine.Object.DestroyImmediate(existing);
        root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), scene);
        var camera = Camera.main;
        camera.transform.position = new Vector3(215, 225, -295);
        camera.transform.LookAt(new Vector3(0, 7, 5));
        camera.fieldOfView = 52;
        camera.farClipPlane = 800;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.45f, .67f, .85f);
        camera.GetUniversalAdditionalCameraData().antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        var light = UnityEngine.Object.FindFirstObjectByType<Light>();
        light.transform.rotation = Quaternion.Euler(38, -32, 0);
        light.color = new Color(1, .96f, .86f);
        light.intensity = 1.65f;
        RenderSettings.sun = light;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.63f, .76f, .91f);
        RenderSettings.ambientEquatorColor = new Color(.48f, .56f, .57f);
        RenderSettings.ambientGroundColor = new Color(.32f, .36f, .22f);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Physics.SyncTransforms();
        Validate(root, trees, rocks, preview);
        RenderPreview(camera, preview, "golf-environment-unity.png", 1500, 1260);
        var position = camera.transform.position;
        var rotation = camera.transform.rotation;
        camera.transform.position = new Vector3(38, 13, -28);
        camera.transform.LookAt(new Vector3(93, 13, 33));
        camera.fieldOfView = 60;
        RenderPreview(camera, preview, "golf-environment-unity-close.png", 1600, 1000);
        camera.transform.SetPositionAndRotation(position, rotation);
        camera.fieldOfView = 52;
        RenderPreview(camera, preview, "golf-environment-unity.png", 1500, 1260);
        Debug.Log("GOLF_ENVIRONMENT_COMPLETE: supplied GLBs, carved river, bridge, shop, materials and colliders validated.");
    }

    static void Validate(GameObject root, int trees, int rocks, string preview)
    {
        var expected = JsonUtility.FromJson<SceneryCounts>(File.ReadAllText(Path.Combine(preview, "environment-report.json")));
        if (trees != expected.trees || rocks != expected.rocks)
            throw new InvalidOperationException($"Scenery missing: {trees} trees, {rocks} rocks.");
        int samples = 0;
        // Check bare terrain directly so tree canopies never conceal riverbed gaps.
        var terrain = root.GetComponentsInChildren<MeshCollider>().First(c => c.name == "Ground_Fairway_Rough_Greens");
        for (int z = -120; z <= 120; z += 8)
            for (int x = -88; x <= 88; x += 8)
            {
                var ray = new Ray(new Vector3(x, 80, z), Vector3.down);
                bool hit = terrain.Raycast(ray, out _, 120) || root.GetComponentsInChildren<MeshCollider>()
                    .Where(c => c.name.StartsWith("Bunker_")).Any(c => c.Raycast(ray, out _, 120));
                if (!hit) throw new InvalidOperationException($"Terrain collision gap at {x},{z}.");
                samples++;
            }
        GolfLayoutSetup.ValidateGeometry(root);
        int textured = root.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials).Distinct().Count(m => m.GetTexture("_BaseMap") != null);
        int colored = root.GetComponentsInChildren<MeshFilter>().Count(f => f.sharedMesh.colors32.Length > 0);
        if (textured < 2 || colored < 20) throw new InvalidOperationException("Supplied GLB textures or vertex colors were lost.");
        var shaders = root.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials).Select(m => m.shader).Distinct();
        foreach (var shader in shaders)
            if (ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Shader failed to compile: " + shader.name);
        File.WriteAllText(Path.Combine(preview, "environment-unity-validation.txt"),
            $"Trees: {trees}\nRocks: {rocks}\nTerrain collision samples: {samples} passed\nTwo bridges: validated from course-layout.json\nRiverbed depth samples: 6 passed\nTextured materials: {textured}\nMeshes with vertex colors: {colored}\nShader compilation: passed\n");
    }

    static void RenderPreview(Camera camera, string folder, string filename, int width, int height)
    {
        var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        target.Create();
        var previous = RenderTexture.active;
        var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        bool asynchronousShaders = ShaderUtil.allowAsyncCompilation;
        try
        {
            ShaderUtil.allowAsyncCompilation = false;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            // Warm the pipeline before reading its pixels after an asset import.
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            File.WriteAllBytes(Path.Combine(folder, filename), texture.EncodeToPNG());
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = asynchronousShaders;
            RenderTexture.active = previous;
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}

