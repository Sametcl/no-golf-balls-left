using System;
using System.IO;
using System.Linq;
using GolfPrototype;
using HardArtcore.ShoreLine;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class ApprovedCavePlatformBuilder
{
    const string Models = "Assets/Models/Cave/ApprovedPlatform/";
    const string Materials = "Assets/Materials/Cave/ApprovedPlatform/";
    const string PrefabPath = "Assets/Prefabs/Cave/Reference/CaveStonePlatform.prefab";
    [Serializable] public class Layout
    {
        public float uniform_scale;
        public float base_world_y;
        public float source_pedestal_top;
        public float showcase_world_y;
    }
    public static Layout ReadLayout()
    {
        var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(Models + "Layout.json");
        if (!asset) throw new InvalidOperationException("Approved platform export metadata missing");
        return JsonUtility.FromJson<Layout>(asset.text);
    }
    static Mesh Model(string name)
    {
        string path = Models + name + ".fbx";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        if (!importer) throw new InvalidOperationException("Approved FBX missing: " + path);
        if (!importer.bakeAxisConversion || importer.importAnimation || importer.materialImportMode != ModelImporterMaterialImportMode.None)
        {
            importer.bakeAxisConversion = true;importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<MeshFilter>().sharedMesh;
    }
    static Texture2D Texture(string name, bool normal, bool srgb, int size)
    {
        string path = Materials + name + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (!importer) throw new InvalidOperationException("Baked platform texture missing");
        if (importer.textureType != type || importer.sRGBTexture != srgb || importer.maxTextureSize != size ||
            importer.wrapMode != TextureWrapMode.Clamp || importer.textureCompression != TextureImporterCompression.CompressedHQ || importer.anisoLevel != 4)
        {
            importer.textureType = type;importer.sRGBTexture = srgb;importer.maxTextureSize = size;
            importer.wrapMode = TextureWrapMode.Clamp;importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.anisoLevel = 4;importer.mipmapEnabled = true;importer.alphaIsTransparency = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    static Material BakedStone()
    {
        string path = Materials + "Mat_ApprovedPlatformStone.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetTexture("_BaseMap", Texture("Tex_ApprovedPlatform_Albedo", false, true, 4096));
        mat.SetTexture("_BumpMap", Texture("Tex_ApprovedPlatform_Normal", true, false, 2048));
        var mask = Texture("Tex_ApprovedPlatform_Mask", false, false, 2048);
        mat.SetTexture("_MetallicGlossMap", mask);mat.SetTexture("_OcclusionMap", mask);
        mat.SetColor("_BaseColor", Color.white);mat.SetFloat("_BumpScale", 1);
        mat.SetFloat("_Metallic", 0);mat.SetFloat("_Smoothness", 1);mat.SetFloat("_OcclusionStrength", .65f);
        mat.EnableKeyword("_NORMALMAP");mat.EnableKeyword("_METALLICSPECGLOSSMAP");mat.EnableKeyword("_OCCLUSIONMAP");
        mat.enableInstancing = true;EditorUtility.SetDirty(mat);return mat;
    }
    static GameObject Prefab()
    {
        var root = new GameObject("CaveStonePlatform");root.layer = 10;
        var stone = new GameObject("ApprovedStonework", typeof(MeshFilter), typeof(MeshRenderer));
        stone.transform.SetParent(root.transform, false);stone.layer = 10;
        stone.GetComponent<MeshFilter>().sharedMesh = Model("ApprovedPlatform_Stone");
        stone.GetComponent<MeshRenderer>().sharedMaterial = BakedStone();
        GameObjectUtility.SetStaticEditorFlags(stone, StaticEditorFlags.OccludeeStatic);
        var plants = new GameObject("ApprovedGrass", typeof(MeshFilter), typeof(MeshRenderer));
        plants.transform.SetParent(root.transform, false);
        plants.GetComponent<MeshFilter>().sharedMesh = Model("ApprovedPlatform_Plants");
        var renderer = plants.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cave/Vegetation/Mat_CavePlants.mat");
        renderer.shadowCastingMode = ShadowCastingMode.Off;renderer.receiveShadows = true;
        GameObjectUtility.SetStaticEditorFlags(plants, StaticEditorFlags.OccludeeStatic);
        root.AddComponent<MeshCollider>().sharedMesh = Model("ApprovedPlatform_Collider");
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        UnityEngine.Object.DestroyImmediate(root);return prefab;
    }
    static Mesh AdaptMesh(string sourcePath, string targetName, Transform transform, Func<Vector3, Vector3> edit)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath).GetComponentInChildren<MeshFilter>().sharedMesh;
        string path = Models + targetName + ".asset", stamp = Models + targetName + ".txt";
        string key = AssetDatabase.GetAssetDependencyHash(sourcePath) + "|" + transform.localToWorldMatrix.ToString("R") + "|approved-v1";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh && File.Exists(stamp) && File.ReadAllText(stamp) == key) return mesh;
        var copy = UnityEngine.Object.Instantiate(source);copy.name = targetName;
        var vertices = copy.vertices;int changed = 0;
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 point = transform.TransformPoint(vertices[i]);Vector3 next = edit(point);
            if ((next - point).sqrMagnitude > .00000001f) { vertices[i] = transform.InverseTransformPoint(next);changed++; }
        }
        if (changed == 0) throw new InvalidOperationException("No island vertices adapted: " + targetName);
        copy.vertices = vertices;copy.RecalculateBounds();
        if (!mesh) { mesh = copy;AssetDatabase.CreateAsset(mesh, path); }
        else { EditorUtility.CopySerialized(copy, mesh);UnityEngine.Object.DestroyImmediate(copy);EditorUtility.SetDirty(mesh); }
        File.WriteAllText(stamp, key);AssetDatabase.ImportAsset(stamp);
        Debug.Log($"[ApprovedPlatform] {targetName}: adapted {changed} island vertices; all other vertices/materials retained.");
        return mesh;
    }
    static void AdaptIslandSubstrateAndWater(Transform cave, float baseY)
    {
        var shell = cave.GetComponentsInChildren<MeshCollider>().First(c => c.name == "Cave_Shell");
        var floor = AdaptMesh("Assets/Models/Cave/Cave_Shell.fbx", "Mesh_ApprovedIslandShell", shell.transform, p =>
        {
            if (Vector2.Distance(new Vector2(p.x, p.z), CaveHall.Center) <= 4.15f && p.y > baseY - .03f && p.y < 5)
                p.y = baseY - .03f;
            return p;
        });
        var filter = shell.GetComponent<MeshFilter>();filter.sharedMesh = floor;shell.sharedMesh = null;shell.sharedMesh = floor;
        PrefabUtility.RecordPrefabInstancePropertyModifications(filter);PrefabUtility.RecordPrefabInstancePropertyModifications(shell);
        // The exterior blocker also contains a copy of the former island floor.
        // Recess that hidden backing too, preserving its walls and roof.
        var blocker = cave.GetComponentsInChildren<MeshFilter>().First(f => f.name == "Cave_Outer_Blocker");
        var backing = AdaptMesh("Assets/Models/Cave/Cave_Outer_Blocker.fbx", "Mesh_ApprovedIslandBlocker", blocker.transform, p =>
        {
            if (Vector2.Distance(new Vector2(p.x, p.z), CaveHall.Center) <= 4.15f && p.y > baseY - .035f && p.y < 5)
                p.y = baseY - .035f;
            return p;
        });
        blocker.sharedMesh = backing;PrefabUtility.RecordPrefabInstancePropertyModifications(blocker);
        var blockerCollider = blocker.GetComponent<MeshCollider>();
        if (blockerCollider)
        {
            blockerCollider.sharedMesh = null;blockerCollider.sharedMesh = backing;
            PrefabUtility.RecordPrefabInstancePropertyModifications(blockerCollider);
        }
        var water = cave.Find("Water/Cave_Water_Surface");
        if (!water) throw new InvalidOperationException("Existing cave water surface missing");
        var surface = AdaptMesh("Assets/Models/Cave/Cave_Water_Extension.fbx", "Mesh_ApprovedIslandWater", water, p =>
        {
            Vector2 radial = new Vector2(p.x, p.z) - CaveHall.Center;
            if (Mathf.Abs(radial.magnitude - 4.65f) < .025f)
            {
                radial = radial.normalized * 3.95f;p.x = CaveHall.Center.x + radial.x;p.z = CaveHall.Center.y + radial.y;
            }
            return p;
        });
        water.GetComponent<MeshFilter>().sharedMesh = surface;
        var waterCollider = water.GetComponent<MeshCollider>();waterCollider.sharedMesh = null;waterCollider.sharedMesh = surface;
        var underside = water.Find("Cave_Water_Underside");
        if (underside) underside.GetComponent<MeshFilter>().sharedMesh = surface;
        var waves = water.GetComponent<WaterSurface>();if (waves) waves.RefreshWaveCache();
    }
    public static void Apply(Transform cave)
    {
        Directory.CreateDirectory(Models);Directory.CreateDirectory(Materials);AssetDatabase.Refresh();
        var layout = ReadLayout();var props = cave.Find("Props");
        var crate = props.Find("Prop_IslandPedestal");var showcase = cave.GetComponentInChildren<GoldenBallShowcaseController>();
        if (!showcase || !crate) throw new InvalidOperationException("Existing showcase or pedestal anchor missing");
        var prefab = Prefab();
        var previous = cave.Find("StonePlatform");if (previous) UnityEngine.Object.DestroyImmediate(previous.gameObject);
        var root = (GameObject)PrefabUtility.InstantiatePrefab(prefab, cave);root.name = "StonePlatform";
        root.transform.SetPositionAndRotation(new Vector3(CaveHall.Center.x, layout.base_world_y, CaveHall.Center.y), crate.rotation);
        root.transform.localScale = Vector3.one * layout.uniform_scale;
        PrefabUtility.RecordPrefabInstancePropertyModifications(root.transform);
        foreach (var old in new[] { crate, props.Find("Prop_IslandRims") })
        {
            if (!old) continue;old.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(old.gameObject);
        }
        Vector3 target = new Vector3(CaveHall.Center.x, layout.showcase_world_y, CaveHall.Center.y);
        Vector3 delta = target - showcase.transform.position;showcase.transform.position = target;
        PrefabUtility.RecordPrefabInstancePropertyModifications(showcase.transform);
        foreach (string name in new[] { "Light_Island_Gold", "Light_Island_WarmFill" })
        {
            var light = cave.Find("Lighting/" + name);if (light) light.position += delta;
        }
        AdaptIslandSubstrateAndWater(cave, layout.base_world_y);
        CaveSurfaceContinuityBuilder.Apply(cave);
        AssetDatabase.SaveAssets();Physics.SyncTransforms();
        Debug.Log("[ApprovedPlatform] Exact approved Blender stonework and natural pedestal installed; old crate hidden, showcase preserved, water and collision fitted.");
    }
}
