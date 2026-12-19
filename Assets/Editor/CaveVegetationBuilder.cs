using System;
using System.Collections.Generic;
using System.IO;
using GolfPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Rebuildable modular vegetation with shared meshes/materials and no collision.</summary>
public static class CaveVegetationBuilder
{
    const string Models = "Assets/Models/Cave/Vegetation";
    const string Prefabs = "Assets/Prefabs/Cave/Vegetation";
    const string Materials = "Assets/Materials/Cave/Vegetation";
    static readonly string[] Names = { "Vine_Hanging_Short", "Vine_Hanging_Medium", "Vine_Hanging_Long", "Vine_Wall", "Vine_Pillar", "Moss_Cushion", "Moss_Spread", "Root_CeilingSwag", "Vine_Wall_Fan", "Vine_Wall_Creeper", "Vine_Stalactite_Wrap", "Vine_Stalactite_Drape", "Vine_Stalagmite", "Vine_WallBase" };

    static Material Material(string name, bool overlay)
    {
        string path = $"{Materials}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat) { mat = new Material(Shader.Find("Golf/Cave Vegetation")); AssetDatabase.CreateAsset(mat, path); }
        mat.enableInstancing = true;
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", overlay ? 0.31f : 0.18f);
        mat.SetFloat("_Overlay", overlay ? 1 : 0);
        mat.SetFloat("_ZWrite", overlay ? 0 : 1);
        mat.SetFloat("_SrcBlend", overlay ? (float)BlendMode.SrcAlpha : (float)BlendMode.One);
        mat.SetFloat("_DstBlend", overlay ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero);
        mat.SetFloat("_Cull", overlay ? 2 : 0);
        mat.renderQueue = overlay ? 2460 : 2000;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void RendererSettings(MeshRenderer r)
    {
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = true;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.OccludeeStatic);
    }

    public static void Build(Transform cave, MeshCollider shell)
    {
        Directory.CreateDirectory(Prefabs);
        Directory.CreateDirectory(Materials);
        AssetDatabase.Refresh();
        var shared = Material("Mat_CavePlants", false);
        var blend = Material("Mat_CaveMossBlend", true);
        var moss3D=Material("Mat_CaveMoss3D",false);
        moss3D.SetFloat("_Overlay",1);moss3D.SetFloat("_Smoothness",.25f);EditorUtility.SetDirty(moss3D);
        var prefabs = new GameObject[Names.Length];
        for (int i = 0; i < Names.Length; i++)
        {
            string path = $"{Models}/{Names[i]}.fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (importer.importAnimation || importer.addCollider || !importer.bakeAxisConversion || importer.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                importer.importAnimation = false;
                importer.addCollider = false;
                importer.bakeAxisConversion = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var mf = model.GetComponentInChildren<MeshFilter>();
            var go = new GameObject(Names[i], typeof(MeshFilter), typeof(MeshRenderer));
            go.GetComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = (i==5||i==6)?moss3D:shared;
            RendererSettings(go.GetComponent<MeshRenderer>());
            prefabs[i] = PrefabUtility.SaveAsPrefabAsset(go, $"{Prefabs}/{Names[i]}.prefab");
            UnityEngine.Object.DestroyImmediate(go);
            var b = mf.sharedMesh.bounds;
            if (b.size.y < (i < 5 ? 0.7f : 0.02f) || (i < 3 && b.max.y > 0.03f))
                throw new InvalidOperationException($"Unexpected FBX axis/pivot {Names[i]} {b}");
        }
        var old = cave.Find("Vegetation");
        if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
        // Replace the former bulbous lantern bushes with the new low moss and ivy borders.
        foreach(var t in cave.GetComponentsInChildren<Transform>())
            if(t&&t.name.StartsWith("Prop_LanternBush_"))UnityEngine.Object.DestroyImmediate(t.gameObject);
        var root = new GameObject("Vegetation").transform;
        root.SetParent(cave, false);
        var rng = new System.Random(16122026);
        float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        Vector3 At(float degrees, float radius, float y) { var p = CaveHall.At(degrees * Mathf.Deg2Rad, radius); return new Vector3(p.x,y,p.y); }
        Vector3 Floor(float degrees, float radius)
        {
            if (!shell.Raycast(new Ray(At(degrees,radius,6.3f),Vector3.down),out var hit,12))
                throw new InvalidOperationException($"Missing moss floor {degrees} {radius}");
            return hit.point;
        }
        GameObject Place(int index, Vector3 p, float yaw)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[index], root);
            go.name = $"{Names[index]}_{root.childCount:000}";
            go.transform.SetPositionAndRotation(p, Quaternion.Euler(0,yaw,0));
            go.transform.localScale = Vector3.one * Range(.85f,1.25f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
            return go;
        }
        // Outer vault only. The central tunnel-to-showcase sight corridor stays clear.
        for (int i = 0; i < 12; i++)
        {
            float angle = i * 360f / 12 + Range(-3,3);
            if (angle > 165 && angle < 195) continue;
            var origin = At(angle, Range(15.6f,18.1f), 6.3f);
            if (shell.Raycast(new Ray(origin,Vector3.up),out var hit,12))
                Place(i%3,hit.point + Vector3.up*.05f,Range(0,360));
        }
        for(int i=0;i<8;i++)
        {
            float angle=7+i*45f;
            var origin=At(angle,16.4f,6.3f);
            if(shell.Raycast(new Ray(origin,Vector3.up),out var roof,12)) Place(7,roof.point+Vector3.up*.18f,90-angle);
        }
        int[] wideIndices={3,8,9};
        for(int i=0;i<12;i++)
        {
            float angle=4+i*30f;
            if(angle>160&&angle<200)continue;
            Vector3 radial=(At(angle,1,0)-At(angle,0,0)).normalized;
            var origin=At(angle,16.8f,i%3==2?6.9f:8.15f);
            if(shell.Raycast(new Ray(origin,radial),out var wall,5))Place(wideIndices[i%3],wall.point-radial*.15f,90-angle+Range(-6,6));
        }
        // Short strands on the two sides of the interior entrance arch.
        foreach (float angle in new[] { 164f, 196f })
        {
            var origin=At(angle,18.2f,6.2f);
            if(shell.Raycast(new Ray(origin,Vector3.up),out var hit,12)) Place(0,hit.point,Range(0,360));
        }
        // A few short strands on the original tunnel's upper entrance shoulders.
        foreach(var point in new[] { new Vector3(75.8f,4.4f,-27.4f), new Vector3(75.8f,4.4f,-22.8f), new Vector3(80f,4.4f,-27.8f) })
        {
            if(shell.Raycast(new Ray(point,Vector3.up),out var hit,12)) Place(0,hit.point+Vector3.up*.025f,Range(0,360));
            else throw new InvalidOperationException("Entrance arch surface missing at "+point);
        }
        float[] lamps = {22,87,146,214,277,332};
        var groundPatches = new List<(Vector3 p, float radius)>();
        var wallPatches = new List<(Vector3 p, Vector3 normal)>();
        foreach (float angle in lamps)
        {
            var floor=Floor(angle,18.05f);
            Vector3 radial=(At(angle,1,0)-At(angle,0,0)).normalized;
            for(int cluster=0;cluster<1;cluster++)
            {
                float a=angle+cluster*3.7f-1.4f;
                Vector3 d=(At(a,1,0)-At(a,0,0)).normalized;
                if(shell.Raycast(new Ray(At(a,17.2f,8.1f+cluster*.4f),d),out var hit,6))
                    Place(wideIndices[(int)(angle/40)%3],hit.point-d*.15f,90-a+Range(-6,6));
            }
            Place(13,Floor(angle+3,18.6f)-Vector3.up*.01f,90-angle+Range(-5,5));
            for(int j=0;j<3;j++) Place(5+j%2,Floor(angle+Range(-2.8f,2.8f),Range(17.8f,18.6f))-.025f*Vector3.up,Range(0,360));
            groundPatches.Add((floor,1.35f));
            groundPatches.Add((Floor(angle-8,18.4f),1.2f));
            Place(5,Floor(angle-6.5f,18.1f)-Vector3.up*.025f,Range(0,360));
            var lower=floor+Vector3.up*.65f-radial;
            if(shell.Raycast(new Ray(lower,radial),out var wall,5)) wallPatches.Add((wall.point,wall.normal));
        }
        foreach(var pillar in cave.GetComponentsInChildren<Transform>())
        {
            if(!pillar.name.StartsWith("Prop_Pillar_")) continue;
            Place(4,pillar.position+Vector3.up*5.8f,Range(0,360));
        }
        int formationIndex=0;
        foreach(var formation in cave.GetComponentsInChildren<Transform>())
        {
            bool hanging=formation.name.StartsWith("Ceiling_Stalactite_");
            bool standing=formation.name=="Prop_WaterStalagmite";
            if(!hanging&&!standing)continue;
            int index=formationIndex++;
            if(hanging&&index%2!=0)continue;
            var mf=formation.GetComponent<MeshFilter>();if(!mf)continue;
            int variant=standing?12:(index%6==0?11:10);
            var go=Place(variant,formation.position,formation.eulerAngles.y);
            float sourceHeight=mf.sharedMesh.bounds.size.y;
            float radius=Mathf.Max(.28f,mf.sharedMesh.bounds.extents.x);
            float variation=Range(.94f,1.04f);
            float wrapRadius=standing?.35f:.40f;
            go.transform.localScale=new Vector3(formation.lossyScale.x*radius/wrapRadius*variation,
                formation.lossyScale.y*sourceHeight/3.6f,formation.lossyScale.z*radius/wrapRadius*variation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
        }
        for(int i=0;i<17;i++)
        {
            float angle=8+i*360f/17;
            if(angle>157 && angle<203) continue;
            Place(5+i%2,Floor(angle,Range(18.2f,18.7f))-.025f*Vector3.up,Range(0,360));
            if(i%2==0) groundPatches.Add((Floor(angle,17.9f),Range(1.2f,1.7f)));
        }
        // Lower island edge, clear of the upper treads and the pedestal.
        for(int i=0;i<4;i++)
        {
            float angle=i*360f/4+Range(-9,9);
            var p=Floor(angle,4.15f);
            Place(5+i%2,p-Vector3.up*.035f,Range(0,360));
            if(i%2==0) groundPatches.Add((p,.65f));
        }
        BuildBlend(root,shell,blend,groundPatches,wallPatches);
        if(CaveSuppliedIvyBuilder.Available) CaveSuppliedIvyBuilder.Build(cave,shell);
        if(CaveMossDecalBuilder.Available) CaveMossDecalBuilder.Apply(cave,shell);
        CaveCeilingLightingBuilder.AlignAmberAboveShowcase(cave,shell);
        AssetDatabase.SaveAssets();
        Debug.Log($"[CaveVegetation] {root.childCount-1} prefab instances, {groundPatches.Count} ground blends, {wallPatches.Count} wall blends.");
    }

    static void BuildBlend(Transform root,MeshCollider shell,Material material,List<(Vector3 p,float radius)> ground,List<(Vector3 p,Vector3 normal)> walls)
    {
        var vertices=new List<Vector3>(); var normals=new List<Vector3>(); var colors=new List<Color>(); var triangles=new List<int>();
        var rng=new System.Random(176);
        void Patch(Vector3 center,Vector3 n,float width,float height,bool wall)
        {
            Vector3 u=wall?Vector3.Cross(Vector3.up,n).normalized:Vector3.right;
            Vector3 v=wall?Vector3.up:Vector3.forward;
            const int slices=24,rings=6;
            int start=vertices.Count;
            for(int r=0;r<=rings;r++) for(int j=0;j<slices;j++)
            {
                float a=j*Mathf.PI*2/slices,t=(float)r/rings;
                float edge=1+.12f*Mathf.Sin(a*3+center.x)+.07f*Mathf.Cos(a*5+center.z);
                Vector3 target=center+u*(Mathf.Cos(a)*width*t*edge)+v*(Mathf.Sin(a)*height*t*edge);
                if(!wall)
                {
                    Vector2 delta=new Vector2(target.x,target.z)-CaveHall.Center;
                    if(delta.magnitude>18.65f) {delta=delta.normalized*18.65f;target.x=CaveHall.Center.x+delta.x;target.z=CaveHall.Center.y+delta.y;}
                }
                var ray=new Ray(target+n*2,-n);
                if(!shell.Raycast(ray,out var hit,4)) throw new InvalidOperationException($"Moss projection missed {target}");
                vertices.Add(hit.point+hit.normal*.009f);
                normals.Add(hit.normal);
                float alpha=(1-Mathf.SmoothStep(.18f,1,t))*(.36f+.18f*(float)rng.NextDouble());
                colors.Add(new Color(.12f,.19f,.055f,alpha));
            }
            for(int r=1;r<=rings;r++) for(int j=0;j<slices;j++)
            {
                int b=start+(r-1)*slices+j,c=start+(r-1)*slices+(j+1)%slices,d=start+r*slices+j,e=start+r*slices+(j+1)%slices;
                foreach(var tri in new[]{new[]{b,d,e},new[]{b,e,c}})
                {
                    var cross=Vector3.Cross(vertices[tri[1]]-vertices[tri[0]],vertices[tri[2]]-vertices[tri[0]]);
                    if(cross.sqrMagnitude<1e-12) continue;
                    if(Vector3.Dot(cross,n)<0) Array.Reverse(tri);
                    triangles.AddRange(tri);
                }
            }
        }
        foreach(var p in ground) Patch(p.p,Vector3.up,p.radius,p.radius*.7f,false);
        foreach(var p in walls) Patch(p.p,p.normal,1.55f,.48f,true);
        var mesh=new Mesh {name="CaveMossSurfaceBlend"};
        mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetColors(colors);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
        string path=$"{Models}/CaveMossSurfaceBlend.asset";
        var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(existing){EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);mesh=existing;EditorUtility.SetDirty(mesh);}
        else AssetDatabase.CreateAsset(mesh,path);
        var go=new GameObject("Moss_SurfaceTransitions",typeof(MeshFilter),typeof(MeshRenderer));
        go.transform.SetParent(root,false);go.GetComponent<MeshFilter>().sharedMesh=mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial=material;RendererSettings(go.GetComponent<MeshRenderer>());
    }

    [MenuItem("Golf Prototype/Rebuild Cave Vegetation")]
    public static void Rebuild()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Rebuild vegetation outside Play Mode");
        var scene=EditorSceneManager.GetActiveScene();
        var cave=GameObject.Find("Cave_Root");
        if(!cave) throw new InvalidOperationException("Cave_Root missing");
        MeshCollider shell=null;
        foreach(var col in cave.GetComponentsInChildren<MeshCollider>()) if(col.name=="Cave_Shell") shell=col;
        if(!shell) throw new InvalidOperationException("Cave_Shell collider missing");
        Physics.SyncTransforms();Build(cave.transform,shell);
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
    }
}
