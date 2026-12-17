using System;
using System.IO;
using System.Linq;
using GolfPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Places the user's supplied ivy without changing cave surfaces or lighting.</summary>
public static class CaveSuppliedIvyBuilder
{
    public const string Models = "Assets/Models/Cave/SuppliedIvy";
    public const string Textures = "Assets/Textures/Cave/SuppliedIvy";
    public const string Materials = "Assets/Materials/Cave/SuppliedIvy";
    public const string Prefabs = "Assets/Prefabs/Cave/SuppliedIvy";
    public static readonly string[] Names = { "Ivy_WallDrape_A", "Ivy_WallDrape_B", "Ivy_WallBase_A", "Ivy_WallBase_B", "Ivy_Canopy_A", "Ivy_Canopy_B", "Ivy_Ground_A", "Ivy_Ground_B" };
    public static bool Available => File.Exists($"{Models}/{Names[0]}.fbx");

    static Texture2D Texture(string name, bool normal = false, bool linear = false)
    {
        string path=$"{Textures}/{name}.png";
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        if(!importer) throw new InvalidOperationException("Missing supplied ivy texture: "+path);
        var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
        bool srgb=!normal&&!linear;
        if(importer.textureType!=type || importer.sRGBTexture!=srgb || !importer.alphaIsTransparency && name.EndsWith("AlbedoAlpha"))
        {
            importer.textureType=type;importer.sRGBTexture=srgb;
            importer.alphaIsTransparency=name.EndsWith("AlbedoAlpha");
            importer.mipmapEnabled=true;importer.maxTextureSize=2048;importer.anisoLevel=4;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
    static Material PlantMaterial(string name)
    {
        string path=$"{Materials}/Mat_Supplied{name}.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader=Shader.Find("Golf/Supplied Cave Ivy");
        if(!shader)throw new InvalidOperationException("Supplied ivy shader is missing");
        if(!material){material=new Material(shader);AssetDatabase.CreateAsset(material,path);}
        material.shader=shader;
        material.SetTexture("_BaseMap",Texture(name+"_AlbedoAlpha"));
        material.SetTexture("_BumpMap",Texture(name+"_Normal",true));
        var mask=Texture(name+"_Mask",false,true);
        material.SetTexture("_MetallicGlossMap",mask);material.SetTexture("_OcclusionMap",mask);
        material.SetColor("_BaseColor",Color.white);material.SetFloat("_BumpScale",.45f);
        material.SetFloat("_Smoothness",1);material.SetFloat("_OcclusionStrength",.65f);
        material.SetFloat("_AlphaClip",1);material.SetFloat("_Cutoff",.42f);
        material.SetFloat("_BackingEdgeBlend",name=="Ivy"?1:0);
        material.SetFloat("_Cull",0);material.SetFloat("_ReceiveShadows",1);
        material.EnableKeyword("_ALPHATEST_ON");material.EnableKeyword("_NORMALMAP");
        material.EnableKeyword("_METALLICSPECGLOSSMAP");material.EnableKeyword("_OCCLUSIONMAP");
        material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");material.DisableKeyword("_RECEIVE_SHADOWS_OFF");
        material.SetOverrideTag("RenderType","TransparentCutout");material.renderQueue=2450;
        material.enableInstancing=true;material.doubleSidedGI=true;
        EditorUtility.SetDirty(material);return material;
    }
    static GameObject Prefab(string name,Material leaves)
    {
        string sourceName=name.Replace("Ivy_Ground_","Ivy_Canopy_");
        string path=$"{Models}/{sourceName}.fbx";
        var importer=(ModelImporter)AssetImporter.GetAtPath(path);
        if(importer.importAnimation || importer.addCollider || !importer.bakeAxisConversion || !importer.isReadable ||
           importer.materialImportMode!=ModelImporterMaterialImportMode.ImportStandard)
        {
            importer.importAnimation=false;importer.addCollider=false;importer.bakeAxisConversion=true;
            importer.isReadable=true;importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
            importer.SaveAndReimport();
        }
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var root=new GameObject(name);root.layer=10;
        var group=root.AddComponent<LODGroup>();var levels=new LOD[3];
        try
        {
            for(int lod=0;lod<3;lod++)
            {
                var source=model.GetComponentsInChildren<MeshFilter>(true).Single(m=>m.sharedMesh.name==sourceName+"_LOD"+lod);
                var go=new GameObject("LOD"+lod,typeof(MeshFilter),typeof(MeshRenderer));go.layer=10;go.transform.SetParent(root.transform,false);
                var renderer=go.GetComponent<MeshRenderer>();
                var slots=source.GetComponent<MeshRenderer>().sharedMaterials;
                int leafSlot=Array.FindIndex(slots,m=>m && m.name.StartsWith("Hanging_plant_mat"));
                if(leafSlot<0)throw new InvalidOperationException("Supplied leaf material slot missing");
                go.GetComponent<MeshFilter>().sharedMesh=CaveIvyCompositionMeshes.Leaves(source.sharedMesh,leafSlot,name,lod);
                renderer.sharedMaterial=leaves;
                renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=true;
                renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.OccludeeStatic);
                levels[lod]=new LOD(lod==0?.20f:lod==1?.075f:.012f,new Renderer[]{renderer});
            }
            group.fadeMode=LODFadeMode.None;group.SetLODs(levels);group.RecalculateBounds();
            return PrefabUtility.SaveAsPrefabAsset(root,$"{Prefabs}/{name}.prefab");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);}
    }
    public static void Build(Transform cave,MeshCollider shell)
    {
        if(!Available)throw new InvalidOperationException("Supplied ivy models are not prepared");
        Directory.CreateDirectory(Materials);Directory.CreateDirectory(Prefabs);
        Directory.CreateDirectory(Models+"/PlacementMeshes");AssetDatabase.Refresh();
        var leaves=PlantMaterial("Leaves");
        var prefabs=Names.Select(n=>Prefab(n,leaves)).ToArray();
        CaveIvyCompositionBuilder.Compose(cave,shell,prefabs);
        AssetDatabase.SaveAssets();Physics.SyncTransforms();
    }
    [MenuItem("Golf Prototype/Apply Supplied Cave Ivy")]
    public static void Rebuild()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Run outside Play Mode");
        var cave=GameObject.Find("Cave_Root");
        var shell=cave.GetComponentsInChildren<MeshCollider>().First(c=>c.name=="Cave_Shell");
        Build(cave.transform,shell);EditorSceneManager.MarkSceneDirty(cave.scene);EditorSceneManager.SaveScene(cave.scene);
    }
}
