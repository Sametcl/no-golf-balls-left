using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Worn timber upgrade for existing cave lanterns, preserving their light anchors.</summary>
public static class CaveLanternWearBuilder
{
    public const string ModelPath="Assets/Models/Cave/Furniture/WornLantern/Prop_CaveLanternWorn.fbx";
    public const string PrefabPath="Assets/Prefabs/Cave/Furniture/Prop_CaveLanternCrafted.prefab";
    public const string TextureFolder="Assets/Textures/Cave/LanternWorn/";
    public const string WoodPath="Assets/Materials/Cave/Furniture/LanternWorn/Mat_LanternAgedWood.mat";
    public static bool Available=>File.Exists(ModelPath)&&File.Exists(TextureFolder+"AgedTimber_Albedo.png");

    static Texture2D Texture(string name,bool normal)
    {
        string path=TextureFolder+name;AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
        var i=(TextureImporter)AssetImporter.GetAtPath(path);
        i.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        i.sRGBTexture=!normal;i.convertToNormalmap=normal;i.heightmapScale=.05f;
        i.wrapMode=TextureWrapMode.Repeat;i.filterMode=FilterMode.Trilinear;i.mipmapEnabled=true;
        i.maxTextureSize=2048;i.anisoLevel=8;i.textureCompression=TextureImporterCompression.CompressedHQ;
        i.SaveAndReimport();return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    static Material Wood()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(WoodPath));AssetDatabase.Refresh();
        var mat=AssetDatabase.LoadAssetAtPath<Material>(WoodPath);
        if(!mat){mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(mat,WoodPath);}
        mat.SetTexture("_BaseMap",Texture("AgedTimber_Albedo.png",false));
        mat.SetTexture("_BumpMap",Texture("AgedTimber_HeightSource.png",true));
        mat.SetColor("_BaseColor",new Color(.85f,.88f,.91f,1));
        mat.SetFloat("_BumpScale",.22f);mat.SetFloat("_Smoothness",.14f);mat.SetFloat("_Metallic",0);
        mat.SetFloat("_ReceiveShadows",1);mat.EnableKeyword("_NORMALMAP");mat.enableInstancing=true;
        EditorUtility.SetDirty(mat);return mat;
    }
    public static GameObject UpdatePrefab()
    {
        var importer=(ModelImporter)AssetImporter.GetAtPath(ModelPath);
        importer.bakeAxisConversion=true;importer.importAnimation=false;
        importer.materialImportMode=ModelImporterMaterialImportMode.None;
        importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
        importer.SaveAndReimport();
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var mesh=model.GetComponentInChildren<MeshFilter>().sharedMesh;
        if(mesh.subMeshCount!=5||mesh.uv.Length!=mesh.vertexCount||mesh.colors.Length!=mesh.vertexCount)
            throw new InvalidOperationException("Worn lantern needs five ordered material regions, beam UVs and hardware vertex colors.");
        Material Old(string name)=>AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Cave/Furniture/Mat_Furniture{name}.mat");
        var materials=new[]{Wood(),Old("Iron"),Old("Flame"),Old("Glass"),Old("Wood")};
        if(materials.Any(m=>!m))throw new InvalidOperationException("Original lantern hardware materials missing.");
        var root=PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            root.GetComponent<MeshFilter>().sharedMesh=mesh;
            root.GetComponent<MeshRenderer>().sharedMaterials=materials;
            PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);
        }
        finally{PrefabUtility.UnloadPrefabContents(root);}
        AssetDatabase.SaveAssets();return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
    }
    public static void Apply(Transform cave)
    {
        var prefab=UpdatePrefab();var mesh=prefab.GetComponent<MeshFilter>().sharedMesh;
        var materials=prefab.GetComponent<MeshRenderer>().sharedMaterials;
        foreach(var post in cave.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("Prop_LanternPost_")))
        {
            var filter=post.GetComponent<MeshFilter>();var renderer=post.GetComponent<MeshRenderer>();
            if(filter.sharedMesh!=mesh){filter.sharedMesh=mesh;PrefabUtility.RecordPrefabInstancePropertyModifications(filter);}
            if(!renderer.sharedMaterials.SequenceEqual(materials))
            {renderer.sharedMaterials=materials;PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);}
        }
    }
    [MenuItem("Golf Prototype/Refresh Worn Cave Lanterns")]
    public static void Rebuild()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Stop Play Mode first.");
        var cave=GameObject.Find("Cave_Root");if(!cave)throw new InvalidOperationException("Open the cave scene first.");
        Apply(cave.transform);AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(cave.scene);EditorSceneManager.SaveScene(cave.scene);
    }
}
