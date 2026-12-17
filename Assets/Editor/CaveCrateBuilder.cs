using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CaveCrateBuilder
{
    const string Models = "Assets/Models/Cave/Furniture/";
    const string RegularPrefab = "Assets/Prefabs/Cave/Prop_CaveCrate.prefab";
    const string HeroPrefab = "Assets/Prefabs/Cave/Reference/Prop_HeroCrate.prefab";

    public static bool IsCrate(MeshFilter filter)
    {
        if (!filter.sharedMesh) return false;
        string path = AssetDatabase.GetAssetPath(filter.sharedMesh);
        return filter.name == "Prop_IslandPedestal" || filter.name.StartsWith("Prop_CaveCrate") ||
            path.EndsWith("/Prop_CaveCrate.fbx") || path.EndsWith("/Prop_HeroCrate.fbx") ||
            path.EndsWith("/Prop_CaveCrateCrafted.fbx") || path.EndsWith("/Prop_CaveHeroCrateCrafted.fbx");
    }

    static Mesh LoadMesh(string name)
    {
        string path = Models + name + ".fbx";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        if (!importer) throw new InvalidOperationException("Missing modeled crate: " + path);
        if (!importer.bakeAxisConversion || importer.importAnimation || importer.materialImportMode != ModelImporterMaterialImportMode.None)
        {
            importer.bakeAxisConversion = true;
            importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();
        }
        var mesh = AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<MeshFilter>().sharedMesh;
        if (mesh.colors.Length != mesh.vertexCount || mesh.subMeshCount < 2 || mesh.subMeshCount > 5)
            throw new InvalidOperationException("Crate palette or submeshes invalid: " + name);
        return mesh;
    }

    static void Configure(GameObject go, Mesh mesh, Material wood, Material iron)
    {
        var filter = go.GetComponent<MeshFilter>();
        var renderer = go.GetComponent<MeshRenderer>();
        if (!filter || !renderer) throw new InvalidOperationException("Crate must have a root mesh: " + go.name);
        filter.sharedMesh = mesh;
        var materials = Enumerable.Repeat(wood, mesh.subMeshCount).ToArray();
        materials[1] = iron;
        renderer.sharedMaterials = materials;
        var box = go.GetComponent<BoxCollider>();
        if (!box) box = go.AddComponent<BoxCollider>();
        box.center = mesh.bounds.center;
        box.size = mesh.bounds.size;
        go.layer = 10;
        if (PrefabUtility.IsPartOfPrefabInstance(go))
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            PrefabUtility.RecordPrefabInstancePropertyModifications(box);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go);
        }
    }

    static void UpdatePrefab(string path, Mesh mesh, Material wood, Material iron)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            Configure(root, mesh, wood, iron);
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static int Apply(Transform cave)
    {
        AssetDatabase.Refresh();
        var targets = cave.GetComponentsInChildren<MeshFilter>(true).Where(IsCrate).ToArray();
        var regular = LoadMesh("Prop_CaveCrateCrafted");
        var hero = LoadMesh("Prop_CaveHeroCrateCrafted");
        var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cave/Furniture/Mat_FurnitureWood.mat");
        var iron = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cave/Furniture/Mat_FurnitureIron.mat");
        if (!wood || !iron || !wood.enableInstancing || !iron.enableInstancing)
            throw new InvalidOperationException("Shared instanced furniture materials missing");
        UpdatePrefab(RegularPrefab, regular, wood, iron);
        UpdatePrefab(HeroPrefab, hero, wood, iron);
        foreach (var filter in targets)
        {
            bool isHero = filter.name == "Prop_IslandPedestal" ||
                AssetDatabase.GetAssetPath(filter.sharedMesh).Contains("HeroCrate");
            Configure(filter.gameObject, isHero ? hero : regular, wood, iron);
        }
        AssetDatabase.SaveAssets();
        Physics.SyncTransforms();
        Debug.Log($"[CaveCrates] Replaced {targets.Length} existing cave crates in place, including the showcase pedestal.");
        return targets.Length;
    }

    [MenuItem("Golf Prototype/Rebuild Cave Crates")]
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
