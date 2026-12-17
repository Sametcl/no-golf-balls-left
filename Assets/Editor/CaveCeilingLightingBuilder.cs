using System;
using System.IO;
using GolfPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Reference ceiling formations and localized amber illumination, shared by scene rebuilds.</summary>
public static class CaveCeilingLightingBuilder
{
    const string Mats="Assets/Materials/Cave/Reference";
    const string Prefabs="Assets/Prefabs/Cave/Reference";
    static Material Copy(Material original,string name)
    {
        string path=$"{Mats}/{name}.mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat){mat=new Material(original);AssetDatabase.CreateAsset(mat,path);}
        mat.enableInstancing=true;return mat;
    }
    static GameObject Crystal(bool amber)
    {
        string name=amber?"Prop_CeilingCrystal_Amber":"Prop_CeilingCrystal_Blue";
        var source=AssetDatabase.LoadAssetAtPath<GameObject>($"{Prefabs}/Prop_ReferenceCrystal.prefab");
        var go=UnityEngine.Object.Instantiate(source);go.name=name;
        var mat=Copy(source.GetComponent<Renderer>().sharedMaterial,amber?"Mat_CeilingCrystal_Amber":"Mat_CeilingCrystal_Blue");
        mat.SetColor("_BaseColor",amber?new Color(.95f,.78f,.28f):new Color(.30f,.72f,.86f));
        mat.SetColor("_EmissionColor",amber?new Color(2.3f,1.78f,.55f):new Color(.28f,1.12f,1.7f));
        mat.SetFloat("_EmissionTexStrength",.45f);EditorUtility.SetDirty(mat);
        var r=go.GetComponent<MeshRenderer>();r.sharedMaterial=mat;r.shadowCastingMode=ShadowCastingMode.Off;
        var prefab=PrefabUtility.SaveAsPrefabAsset(go,$"{Prefabs}/{name}.prefab");
        UnityEngine.Object.DestroyImmediate(go);return prefab;
    }
    public static void Apply(Transform cave,MeshCollider shell)
    {
        Directory.CreateDirectory(Mats);Directory.CreateDirectory(Prefabs);AssetDatabase.Refresh();
        var old=cave.Find("CeilingDetails");if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);
        var props=cave.Find("Props");
        foreach(var t in props.GetComponentsInChildren<Transform>())
            if(t && t.name.StartsWith("Prop_Stalactite_"))UnityEngine.Object.DestroyImmediate(t.gameObject);
        var root=new GameObject("CeilingDetails").transform;root.SetParent(cave,false);
        Vector3 Surface(float angle,float radius,bool roof)
        {
            var p=CaveHall.At(angle*Mathf.Deg2Rad,radius);
            if(!shell.Raycast(new Ray(new Vector3(p.x,6.25f,p.y),roof?Vector3.up:Vector3.down),out var hit,16))throw new Exception("Missing ceiling surface");
            return hit.point;
        }
        string[] names={"Prop_CeilingStalactite_Tapered","Prop_CeilingStalactite_Broad","Prop_CeilingStalactite_Forked"};
        var models=new GameObject[3];for(int i=0;i<3;i++)models[i]=CaveReferenceProps.Prefab(names[i],"Mat_Cave_Rock");
        for(int i=0;i<42;i++)
        {
            float a=6+i*360f/42+Mathf.Sin(i*3.7f)*3.7f;
            float radius=i%3==0?13.9f:(i%3==1?16.3f:17.8f);
            var roof=Surface(a,radius,true);var floor=Surface(a,radius,false);
            float height=Mathf.Min(roof.y-floor.y-2.6f,1.75f+.63f*(i%5));
            int variant=i%3;float sourceHeight=variant==0?3.6f:(variant==1?2.8f:3.3f);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(models[variant],root);go.name=$"Ceiling_Stalactite_{i+1:00}";
            go.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.GetComponent<Renderer>());
            go.transform.SetPositionAndRotation(roof+Vector3.up*.12f,Quaternion.Euler(0,i*67,0));
            float width=.64f+.15f*(i%4);go.transform.localScale=new Vector3(width,height/sourceHeight,width);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        }
        var blue=Crystal(false);var yellow=Crystal(true);
        var lights=cave.Find("Lighting");
        foreach(var t in lights.GetComponentsInChildren<Transform>())if(t&&t.name.StartsWith("Light_CeilingCrystal_"))UnityEngine.Object.DestroyImmediate(t.gameObject);
        var placements=new[]{(85f,13.6f,.82f,false),(307f,17.1f,.55f,false),(350f,5f,1.02f,true)};
        for(int i=0;i<placements.Length;i++)
        {
            var(a,r,s,amber)=placements[i];Vector3 roof=Surface(a,r,true);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(amber?yellow:blue,root);
            go.name=amber?"Ceiling_Amber_HeroCluster":$"Ceiling_BlueCluster_{i+1:00}";
            go.transform.SetPositionAndRotation(roof+Vector3.up*.08f,Quaternion.Euler(0,a*2,180));
            go.transform.localScale=Vector3.one*s;PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
            Point(lights,$"Light_CeilingCrystal_{i+1:00}",roof-Vector3.up*.65f,amber?new Color(1,.79f,.34f):new Color(.25f,.72f,1),amber?5.5f:4f,5.2f);
        }
        var showcase=cave.GetComponentInChildren<GoldenBallShowcaseController>();
        Vector3 lid=showcase.transform.position;
        Point(lights,"Light_Island_Gold",lid+new Vector3(-.48f,1.32f,.28f),new Color(1,.77f,.36f),16f,8.5f);
        Point(lights,"Light_Island_WarmFill",lid+new Vector3(-2.8f,1.45f,-1.25f),new Color(1,.80f,.49f),34f,9.5f);
        var wash=Point(lights,"Light_Island_AmberWash",new Vector3(CaveHall.Center.x-.5f,9.1f,CaveHall.Center.y-.4f),new Color(1,.65f,.30f),100f,13f);
        wash.type=LightType.Spot;wash.spotAngle=86;wash.innerSpotAngle=64;
        wash.transform.rotation=Quaternion.LookRotation(new Vector3(CaveHall.Center.x,3.8f,CaveHall.Center.y)-wash.transform.position);
        var stone=AssetDatabase.LoadAssetAtPath<Material>($"{Mats}/Mat_ReferencePlatformTop.mat");
        stone.SetColor("_BaseColor",new Color(.624f,.60f,.57f));EditorUtility.SetDirty(stone);
        var ball=showcase.goldenBall.GetComponent<Renderer>().sharedMaterial;
        ball.SetColor("_BaseColor",new Color(1,.72f,.15f));ball.SetColor("_EmissionColor",new Color(1.45f,.91f,.20f));ball.EnableKeyword("_EMISSION");EditorUtility.SetDirty(ball);
        var glass=showcase.glassDomeRenderer.sharedMaterial;glass.SetColor("_BaseColor",new Color(1,.84f,.55f,.055f));EditorUtility.SetDirty(glass);
        var main=showcase.domeFogParticles.main;main.startColor=new Color(1,.84f,.50f,.035f);
        var emission=showcase.domeFogParticles.emission;emission.rateOverTime=.6f;
        PrefabUtility.RecordPrefabInstancePropertyModifications(showcase.domeFogParticles);
        AlignAmberAboveShowcase(cave,shell);
        AssetDatabase.SaveAssets();Physics.SyncTransforms();
        Debug.Log("[CaveCeilingLighting] 42 varied formations, 2 blue clusters, 1 amber cluster, localized golden platform light.");
    }
    /// <summary>Move only the amber crystal and its attached glow, retaining every light setting.</summary>
    public static void AlignAmberAboveShowcase(Transform cave,MeshCollider shell)
    {
        Physics.SyncTransforms();
        var showcase=cave.GetComponentInChildren<GoldenBallShowcaseController>();
        var crystal=cave.Find("CeilingDetails/Ceiling_Amber_HeroCluster");
        if(!showcase||!crystal)throw new InvalidOperationException("Amber crystal or showcase is missing");
        Vector3 target=showcase.glassDomeCollider.bounds.center;
        Vector3 previous=crystal.position;
        var p=crystal.position;p.x=target.x;p.z=target.z;crystal.position=p;
        Vector3 center=crystal.GetComponent<Renderer>().bounds.center;
        crystal.position+=new Vector3(target.x-center.x,0,target.z-center.z);
        var ray=new Ray(new Vector3(crystal.position.x,7f,crystal.position.z),Vector3.up);
        if(!shell.Raycast(ray,out var roof,16))throw new InvalidOperationException("Ceiling above showcase is missing");
        crystal.position=new Vector3(crystal.position.x,roof.point.y+.08f,crystal.position.z);
        var glow=cave.Find("Lighting/Light_CeilingCrystal_03");
        if(glow)glow.position+=crystal.position-previous;
        PrefabUtility.RecordPrefabInstancePropertyModifications(crystal);
    }
    static Light Point(Transform parent,string name,Vector3 position,Color color,float intensity,float range)
    {
        var t=parent.Find(name);var light=t?t.GetComponent<Light>():new GameObject(name,typeof(Light)).GetComponent<Light>();
        light.transform.SetParent(parent,true);light.transform.position=position;light.type=LightType.Point;light.color=color;
        light.intensity=intensity;light.range=range;light.shadows=LightShadows.None;return light;
    }
    [MenuItem("Golf Prototype/Match Cave Ceiling And Golden Lighting")]
    public static void Rebuild()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Run outside Play Mode");
        var cave=GameObject.Find("Cave_Root");MeshCollider shell=null;
        foreach(var c in cave.GetComponentsInChildren<MeshCollider>())if(c.name=="Cave_Shell")shell=c;
        Apply(cave.transform,shell);var scene=cave.scene;EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
    }
}
