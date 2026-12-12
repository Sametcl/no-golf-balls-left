using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class GolfOptimizationSetup
{
    const string Folder = "Assets/GolfCourse";
    const string EnvironmentPath = Folder + "/Prefabs/GolfEnvironment.prefab";
    const string FencePath = Folder + "/Prefabs/GolfPerimeterFence.prefab";
    static string Preview => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/Previews"));
    [Serializable] class ForestCard { public Vector3 position; public float height; public float width; public int variant; }
    [Serializable] class ForestData { public ForestCard[] trees; }

    [MenuItem("Golf Course/Apply Compact Map And Performance Fixes")]
    public static void Build()
    {
        GolfLayoutSetup.Build();
    }

    public static void ConfigureForest(GameObject root)
    {
        // Authored 3D trees always keep their own geometry and source material.
        // Only the permanent distant forest uses cards, without a model swap.
        CreateForest(root, CardMaterials());
    }
    public static void BuildAndVerify() => GolfLayoutSetup.BuildAndVerify();

    static void SaveMeshes(string path, IEnumerable<Mesh> meshes)
    {
        if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
        bool first = true;
        foreach (var mesh in meshes)
        {
            if (first) { AssetDatabase.CreateAsset(mesh, path); first = false; }
            else AssetDatabase.AddObjectToAsset(mesh, path);
        }
    }

    static Material[] CardMaterials()
    {
        var shader = Shader.Find("Golf/Forest Billboard");
        if (shader == null) throw new InvalidOperationException("Forest billboard shader is missing.");
        var names = new[] { "ForestPineDark", "ForestPineLight", "ForestBroadleaf" };
        var materials = new Material[3];
        for (int i = 0; i < names.Length; i++)
        {
            string path = Folder + "/Materials/" + names[i] + ".mat";
            string texturePath = Folder + "/Textures/" + names[i] + ".png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            if (importer == null) throw new InvalidOperationException("Missing baked tree texture: " + texturePath);
            importer.alphaIsTransparency = true; importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp; importer.maxTextureSize = 512;
            importer.SaveAndReimport();
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) { material = new Material(shader); AssetDatabase.CreateAsset(material, path); }
            material.shader = shader; material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            material.SetColor("_BaseColor", Color.white); material.enableInstancing = true;
            EditorUtility.SetDirty(material); materials[i] = material;
        }
        return materials;
    }

    static Mesh CardMesh()
    {
        const string path = Folder + "/Models/UnitTreeCard.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh != null) return mesh;
        mesh = new Mesh { name = "UnitTreeCard" };
        mesh.vertices = new[] { new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0), new Vector3(-.5f, 1, 0), new Vector3(.5f, 1, 0) };
        mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
        mesh.SetUVs(1, new List<Vector3> { Vector3.zero, Vector3.zero, Vector3.zero, Vector3.zero });
        mesh.colors = Enumerable.Repeat(Color.white, 4).ToArray(); mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        mesh.bounds = new Bounds(new Vector3(0, .5f, 0), Vector3.one);
        AssetDatabase.CreateAsset(mesh, path); return mesh;
    }

    static void CreateForest(GameObject root, Material[] materials)
    {
        var manifest = JsonUtility.FromJson<ForestData>(File.ReadAllText(Folder + "/Models/forest-billboards.json"));
        var meshes = new List<Mesh>();
        for (int variant = 0; variant < 2; variant++)
        {
            var verts = new List<Vector3>(); var anchors = new List<Vector3>(); var uv = new List<Vector2>(); var indices = new List<int>(); var colors = new List<Color>();
            var bounds = new Bounds(); bool first = true;
            foreach (var card in manifest.trees.Where(t => t.variant == variant))
            {
                int start = verts.Count; var anchor = root.transform.InverseTransformPoint(card.position);
                verts.AddRange(new[] { new Vector3(-card.width / 2, 0, 0), new Vector3(card.width / 2, 0, 0),
                    new Vector3(-card.width / 2, card.height, 0), new Vector3(card.width / 2, card.height, 0) });
                anchors.AddRange(Enumerable.Repeat(anchor, 4)); uv.AddRange(new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one });
                colors.AddRange(Enumerable.Repeat(Color.white, 4)); indices.AddRange(new[] { start, start + 2, start + 1, start + 1, start + 2, start + 3 });
                var b = new Bounds(anchor + Vector3.up * card.height / 2, new Vector3(card.width, card.height, card.width));
                if (first) { bounds = b; first = false; } else bounds.Encapsulate(b);
            }
            var mesh = new Mesh { name = "DistantForestCards_" + variant };
            mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetUVs(1, anchors); mesh.SetColors(colors); mesh.SetTriangles(indices, 0); mesh.bounds = bounds; meshes.Add(mesh);
            var obj = new GameObject(mesh.name); obj.transform.SetParent(root.transform, false); obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>(); renderer.sharedMaterial = materials[variant]; renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        }
        SaveMeshes(Folder + "/Models/DistantForestCards.asset", meshes);
    }

}


