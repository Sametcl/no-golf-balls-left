using System;
using System.IO;
using GolfPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class CaveFurnitureBuilder
{
    const string Models="Assets/Models/Cave/Furniture";
    const string Prefabs="Assets/Prefabs/Cave/Furniture";
    const string Mats="Assets/Materials/Cave/Furniture";
    static Material Surface(string name,float metallic,float smoothness)
    {
        string path=$"{Mats}/{name}.mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat){mat=new Material(Shader.Find("Golf/Cave Prop Surface"));AssetDatabase.CreateAsset(mat,path);}
        mat.enableInstancing=true;mat.SetColor("_BaseColor",Color.white);mat.SetFloat("_Metallic",metallic);mat.SetFloat("_Smoothness",smoothness);
        mat.SetFloat("_MacroStrength",.06f);mat.SetFloat("_BumpScale",.18f);mat.SetFloat("_TileScale",.7f);
        var old=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cave/Mat_Cave_Wood.mat");
        mat.SetTexture("_DetailNoiseTex",old.GetTexture("_DetailNoiseTex"));
        mat.SetColor("_EmissionColor",Color.black);EditorUtility.SetDirty(mat);return mat;
    }
    static Material[] Materials()
    {
        var wood=Surface("Mat_FurnitureWood",0,.17f);
        var iron=Surface("Mat_FurnitureIron",.48f,.29f);
        var rope=Surface("Mat_FurnitureRope",0,.08f);
        var flame=Surface("Mat_FurnitureFlame",0,.12f);flame.SetColor("_EmissionColor",new Color(2.3f,1.25f,.32f));flame.SetShaderPassEnabled("ShadowCaster",false);EditorUtility.SetDirty(flame);
        string path=$"{Mats}/Mat_FurnitureGlass.mat";
        var glass=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!glass){glass=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(glass,path);}
        glass.enableInstancing=true;glass.SetFloat("_Surface",1);glass.SetFloat("_Blend",0);glass.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
        glass.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);glass.SetFloat("_ZWrite",0);glass.SetFloat("_Cull",0);
        glass.SetFloat("_Smoothness",.46f);glass.SetColor("_BaseColor",new Color(1,.62f,.21f,.12f));
        glass.SetFloat("_SpecularHighlights",0);glass.SetFloat("_EnvironmentReflections",0);
        glass.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");glass.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");glass.DisableKeyword("_ALPHAPREMULTIPLY_ON");glass.EnableKeyword("_EMISSION");
        glass.SetColor("_EmissionColor",new Color(.06f,.022f,.001f));glass.SetOverrideTag("RenderType","Transparent");glass.renderQueue=3000;
        glass.SetShaderPassEnabled("ShadowCaster",false);EditorUtility.SetDirty(glass);
        return new[]{wood,iron,rope,flame,glass};
    }
    static GameObject Prefab(string name,Material[] materials,int kind)
    {
        if(kind==0&&CaveLanternWearBuilder.Available)return CaveLanternWearBuilder.UpdatePrefab();
        string path=$"{Models}/{name}.fbx";var importer=(ModelImporter)AssetImporter.GetAtPath(path);
        if(!importer.bakeAxisConversion||importer.importAnimation||importer.materialImportMode!=ModelImporterMaterialImportMode.None)
        {importer.bakeAxisConversion=true;importer.importAnimation=false;importer.materialImportMode=ModelImporterMaterialImportMode.None;importer.SaveAndReimport();}
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(path);var mesh=model.GetComponentInChildren<MeshFilter>().sharedMesh;
        if(mesh.colors.Length!=mesh.vertexCount)throw new Exception("Furniture vertex colors missing "+name);
        var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));go.layer=10;
        go.GetComponent<MeshFilter>().sharedMesh=mesh;
        Material[] selected=kind==0?new[]{materials[0],materials[1],materials[3],materials[4]}:
            kind==1?new[]{materials[0],materials[1],materials[2]}:kind==2?new[]{materials[0]}:new[]{materials[0],materials[1]};
        if(mesh.subMeshCount==5)selected=materials;
        if(selected.Length!=mesh.subMeshCount)throw new Exception($"Unexpected furniture slots {name}: {mesh.subMeshCount}");
        go.GetComponent<MeshRenderer>().sharedMaterials=selected;
        void Box(Vector3 center,Vector3 size){var b=go.AddComponent<BoxCollider>();b.center=center;b.size=size;}
        if(kind==0){Box(new Vector3(0,1.77f,0),new Vector3(.25f,3.55f,.25f));Box(new Vector3(0,.24f,0),new Vector3(.85f,.48f,.85f));}
        if(kind==1)
        {
            Box(new Vector3(-2.1f,-.06f,0),new Vector3(4.2f,.18f,2.08f));
            foreach(float x in new[]{-.12f,-2.1f,-4.08f})foreach(float z in new[]{-.99f,.99f})Box(new Vector3(x,-.37f,z),new Vector3(.22f,1.62f,.22f));
        }
        if(kind==2)
        {
            Box(new Vector3(0,.53f,0),new Vector3(2.35f,.25f,.56f));
            foreach(float x in new[]{-.86f,.86f})Box(new Vector3(x,.22f,0),new Vector3(.33f,.44f,.56f));
        }
        if(kind==3){var c=go.AddComponent<CapsuleCollider>();c.center=new Vector3(0,.495f,0);c.radius=.405f;c.height=.99f;}
        GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.OccludeeStatic);
        var prefab=PrefabUtility.SaveAsPrefabAsset(go,$"{Prefabs}/{name}.prefab");UnityEngine.Object.DestroyImmediate(go);return prefab;
    }
    static Mesh PileMesh()
    {
        string path=$"{Models}/Mesh_PileExtension.asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(mesh)return mesh;
        var vertices=new Vector3[20];var colors=new Color[20];var triangles=new int[120];int t=0;
        for(int i=0;i<10;i++)for(int row=0;row<2;row++)
        {int j=row*10+i;float a=i*Mathf.PI*2/10;vertices[j]=new Vector3(Mathf.Cos(a)*.108f,row-.5f,Mathf.Sin(a)*.108f);colors[j]=new Color(.19f,.105f,.046f);}
        for(int i=0;i<10;i++)
        {int next=(i+1)%10;foreach(int j in new[]{i,next,next+10,i,next+10,i+10,0,next,i,10,i+10,next+10})triangles[t++]=j;}
        for(int i=0;i<triangles.Length;i+=3){int swap=triangles[i+1];triangles[i+1]=triangles[i+2];triangles[i+2]=swap;}
        mesh=new Mesh{name="CaveDockPileExtension"};mesh.vertices=vertices;mesh.colors=colors;mesh.triangles=triangles;mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh;
    }
    public static void Build(Transform cave,MeshCollider shell)
    {
        Directory.CreateDirectory(Models);Directory.CreateDirectory(Prefabs);Directory.CreateDirectory(Mats);AssetDatabase.Refresh();
        var mats=Materials();var post=Prefab("Prop_CaveLanternCrafted",mats,0);var dock=Prefab("Prop_CaveDockCrafted",mats,1);
        var bench=Prefab("Prop_CaveLogBench",mats,2);var barrel=Prefab("Prop_CaveBarrel",mats,3);
        var props=cave.Find("Props");
        GameObject Place(GameObject prefab,string name,Transform parent,Vector3 position,Quaternion rotation,Vector3 scale)
        {
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);go.name=name;
            go.transform.SetPositionAndRotation(position,rotation);go.transform.localScale=scale;
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);return go;
        }
        foreach(var old in props.GetComponentsInChildren<Transform>())
        {
            if(!old)continue;
            bool isPost=old.name.StartsWith("Prop_LanternPost_");bool isDock=old.name.StartsWith("Prop_WoodDock_");
            if(!isPost&&!isDock)continue;
            var go=Place(isPost?post:dock,old.name,props,old.position,old.rotation,old.localScale);
            if(isDock)
            {
                foreach(float x in new[]{-.12f,-2.1f,-4.08f})foreach(float z in new[]{-.99f,.99f})
                {
                    Vector3 end=go.transform.TransformPoint(new Vector3(x,-1.18f,z));
                    if(shell.Raycast(new Ray(end+Vector3.up*.05f,Vector3.down),out var bed,10)&&bed.point.y<end.y-.03f)
                    {
                        float h=end.y-bed.point.y+.08f;var pile=new GameObject("Pile_BedSupport",typeof(MeshFilter),typeof(MeshRenderer),typeof(BoxCollider));pile.layer=10;
                        pile.transform.SetParent(go.transform,true);pile.transform.position=new Vector3(end.x,(end.y+bed.point.y)*.5f,end.z);
                        pile.transform.localScale=new Vector3(1,h,1);pile.GetComponent<MeshFilter>().sharedMesh=PileMesh();pile.GetComponent<MeshRenderer>().sharedMaterial=mats[0];
                        pile.GetComponent<BoxCollider>().size=new Vector3(.216f,1,.216f);GameObjectUtility.SetStaticEditorFlags(pile,StaticEditorFlags.OccludeeStatic);
                    }
                }
            }
            UnityEngine.Object.DestroyImmediate(old.gameObject);
        }
        var previous=cave.Find("Furniture");if(previous)UnityEngine.Object.DestroyImmediate(previous.gameObject);
        var root=new GameObject("Furniture").transform;root.SetParent(cave,false);
        Vector3 Foot(float angle,float radius)
        {
            var p=CaveHall.At(angle*Mathf.Deg2Rad,radius);
            if(!shell.Raycast(new Ray(new Vector3(p.x,6.3f,p.y),Vector3.down),out var hit,14))throw new Exception("Furniture floor missing");return hit.point;
        }
        int n=0;
        foreach(float a in new[]{40f,108f,307f})Place(bench,$"Prop_LogBench_{++n:00}",root,Foot(a,18.1f),Quaternion.Euler(0,90-a,0),Vector3.one);
        n=0;
        foreach(float a in new[]{60f,125f,258f})for(int i=0;i<2;i++)
            Place(barrel,$"Prop_WoodBarrel_{++n:00}",root,Foot(a+(i==0?-2.2f:1f),i==0?18.1f:18.55f),Quaternion.Euler(0,a*3+i*71,0),Vector3.one*(i==0?1.03f:.91f));
        CaveCrateBuilder.Apply(cave);
        CavePlatformBuilder.Apply(cave);
        AssetDatabase.SaveAssets();Physics.SyncTransforms();Debug.Log("[CaveFurniture] Six lanterns and three docks replaced, three log benches and six barrels placed. Existing lighting preserved.");
    }
    [MenuItem("Golf Prototype/Rebuild Cave Furniture")]
    public static void Rebuild()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Run outside Play Mode");
        var cave=GameObject.Find("Cave_Root");MeshCollider shell=null;foreach(var c in cave.GetComponentsInChildren<MeshCollider>())if(c.name=="Cave_Shell")shell=c;
        Build(cave.transform,shell);var scene=cave.scene;EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
    }
}
