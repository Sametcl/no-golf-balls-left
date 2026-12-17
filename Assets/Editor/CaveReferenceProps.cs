using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using GolfPrototype;

public static class CaveReferenceProps
{
    const string Models="Assets/Models/Cave/Reference";
    const string Prefabs="Assets/Prefabs/Cave/Reference";
    const string Mats="Assets/Materials/Cave/Reference";
    static Material Existing(string name)=>AssetDatabase.LoadAssetAtPath<Material>($"Assets/Materials/Cave/{name}.mat");
    static Material CopyMaterial(Material source,string name)
    {
        Directory.CreateDirectory(Mats);AssetDatabase.Refresh();
        string path=$"{Mats}/{name}.mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat){mat=new Material(source);AssetDatabase.CreateAsset(mat,path);}
        mat.enableInstancing=true;return mat;
    }
    public static GameObject Prefab(string name,string material,bool box=false)
    {
        Directory.CreateDirectory(Prefabs);AssetDatabase.Refresh();
        var importer=(ModelImporter)AssetImporter.GetAtPath($"{Models}/{name}.fbx");
        if(!importer.bakeAxisConversion||importer.materialImportMode!=ModelImporterMaterialImportMode.None)
        {importer.bakeAxisConversion=true;importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.importAnimation=false;importer.SaveAndReimport();}
        var model=AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/{name}.fbx");
        var mesh=model.GetComponentInChildren<MeshFilter>().sharedMesh;
        var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
        go.GetComponent<MeshFilter>().sharedMesh=mesh;
        Material mat=Existing(material);
        if(name=="Prop_ReferenceCrystal")
        {
            mat=CopyMaterial(mat,"Mat_ReferenceCrystal");
            mat.SetColor("_BaseColor",new Color(.27f,.65f,.78f));
            mat.SetColor("_EmissionColor",new Color(.18f,.86f,1.28f));
            mat.SetFloat("_EmissionTexStrength",.65f);mat.SetFloat("_Smoothness",.65f);EditorUtility.SetDirty(mat);
        }
        Material second=name=="Prop_HeroCrate"?Existing("Mat_Cave_Iron"):mat;
        if(name=="Prop_IslandRims")
        {
            second=CopyMaterial(mat,"Mat_ReferencePlatformTop");
            second.SetColor("_BaseColor",mat.GetColor("_BaseColor")*.80f);
            if(second.HasProperty("_BumpScale"))second.SetFloat("_BumpScale",.35f);
            second.SetFloat("_Smoothness",.18f);EditorUtility.SetDirty(second);
        }
        go.GetComponent<MeshRenderer>().sharedMaterials=mesh.subMeshCount>1?new[]{mat,second}:new[]{mat};
        if(name=="Prop_IslandRims")go.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
        if(box){var c=go.AddComponent<BoxCollider>();c.center=mesh.bounds.center;c.size=mesh.bounds.size;go.layer=10;}
        var prefab=PrefabUtility.SaveAsPrefabAsset(go,$"{Prefabs}/{name}.prefab");
        UnityEngine.Object.DestroyImmediate(go);return prefab;
    }

    public static GameObject Showcase()
    {
        Directory.CreateDirectory(Prefabs);
        var original=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/GoldenBallShowcase.prefab");
        var go=UnityEngine.Object.Instantiate(original);go.name="ReferenceGoldenBallShowcase";
        var c=go.GetComponent<GoldenBallShowcaseController>();
        c.fadeDomeOnRise=false;
        var baseT=go.transform.Find("PedestalBase");baseT.localScale=new Vector3(1,.40f,1);
        var brass=CopyMaterial(AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cave/Showcase/Mat_Showcase_GoldenBall.mat"),"Mat_ReferenceBrass");
        brass.SetColor("_BaseColor",new Color(.65f,.37f,.06f));brass.SetFloat("_Smoothness",.72f);EditorUtility.SetDirty(brass);
        brass.SetTexture("_BumpMap",null);brass.SetFloat("_BumpScale",0);
        brass.SetFloat("_Metallic",.65f);brass.EnableKeyword("_EMISSION");brass.SetColor("_EmissionColor",new Color(.22f,.10f,.008f));
        brass.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");brass.SetFloat("_EnvironmentReflections",0);
        baseT.GetComponent<Renderer>().sharedMaterial=brass;
        go.transform.Find("GolfTee").gameObject.SetActive(false);
        c.glassDome.localPosition=new Vector3(0,.052f,0);
        var bellImporter=(ModelImporter)AssetImporter.GetAtPath($"{Models}/Prop_BellDome.fbx");
        if(!bellImporter.bakeAxisConversion){bellImporter.bakeAxisConversion=true;bellImporter.materialImportMode=ModelImporterMaterialImportMode.None;bellImporter.SaveAndReimport();}
        c.glassDome.GetComponent<MeshFilter>().sharedMesh=AssetDatabase.LoadAssetAtPath<GameObject>($"{Models}/Prop_BellDome.fbx").GetComponentInChildren<MeshFilter>().sharedMesh;
        var domeCollider=(CapsuleCollider)c.glassDomeCollider;domeCollider.center=new Vector3(0,.3775f,0);domeCollider.height=.755f;domeCollider.radius=.295f;
        c.goldenBall.transform.localPosition=new Vector3(0,.285f,0);
        c.goldenBall.transform.localScale*=1.70f;
        c.goldenBallCollider.radius/=1.70f;
        var ballMat=CopyMaterial(c.goldenBall.GetComponent<Renderer>().sharedMaterial,"Mat_ReferenceGoldBall");
        ballMat.SetColor("_BaseColor",new Color(.92f,.60f,.07f));ballMat.SetFloat("_Smoothness",.78f);
        ballMat.SetFloat("_Metallic",.72f);ballMat.SetFloat("_BumpScale",.5f);
        ballMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");ballMat.SetFloat("_EnvironmentReflections",0);
        ballMat.EnableKeyword("_EMISSION");ballMat.SetColor("_EmissionColor",new Color(.75f,.37f,.025f));
        c.goldenBall.GetComponent<Renderer>().sharedMaterial=ballMat;EditorUtility.SetDirty(ballMat);
        var glass=CopyMaterial(c.glassDomeRenderer.sharedMaterial,"Mat_ReferenceBellGlass");
        glass.shader=Shader.Find("Golf/Reference Bell Glass");glass.SetColor("_BaseColor",new Color(.95f,.86f,.65f,.10f));
        glass.SetFloat("_Smoothness",.96f);c.glassDomeRenderer.sharedMaterial=glass;EditorUtility.SetDirty(glass);
        var main=c.domeFogParticles.main;main.startColor=new Color(.85f,.82f,.65f,.025f);
        var emission=c.domeFogParticles.emission;emission.rateOverTime=.8f;
        c.ballSpinSpeed=16;c.interactRange=4.8f;
        c.domeOpenKey=UnityEngine.InputSystem.Key.F;
        var prefab=PrefabUtility.SaveAsPrefabAsset(go,$"{Prefabs}/ReferenceGoldenBallShowcase.prefab");
        UnityEngine.Object.DestroyImmediate(go);return prefab;
    }
}
