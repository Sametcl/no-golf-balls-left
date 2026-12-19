using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GolfPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class CaveSurfaceContinuityBuilder
{
    const string Folder = "Assets/Models/Cave/SurfaceContinuity/";
    const string Mats = "Assets/Materials/Cave/SurfaceContinuity/";
    static readonly float[] X = { -2.2f, -1f, -.28f, .32f, .82f };
    static readonly float[] Y = { .26f, 1.65f, 2.84f, 3.46f, 3.75f };
    public static float BankHeight(float offset)
    {
        if (offset <= X[0]) return Y[0];
        if (offset >= X[4]) return Y[4];
        float Slope(int i)
        {
            if (i == 0 || i == 4) return 0;
            float a = (Y[i] - Y[i - 1]) / (X[i] - X[i - 1]);
            float b = (Y[i + 1] - Y[i]) / (X[i + 1] - X[i]);
            return 2 * a * b / (a + b);
        }
        int index = 0;while (offset > X[index + 1]) index++;
        float h = X[index + 1] - X[index], t = (offset - X[index]) / h;
        return (2*t*t*t-3*t*t+1)*Y[index] + (t*t*t-2*t*t+t)*h*Slope(index)
             + (-2*t*t*t+3*t*t)*Y[index+1] + (t*t*t-t*t)*h*Slope(index+1);
    }
    static float Offset(Vector3 world)
    {
        Vector2 radial = new Vector2(world.x, world.z) - CaveHall.Center;
        float angle = Mathf.Atan2(radial.y, radial.x);
        return radial.magnitude - CaveHall.ShoreRadius(angle);
    }
    static Vector3 Curve(Vector3 world)
    {
        float offset = Offset(world);
        if (world.y > 4.2f || offset < X[0] || offset > X[4]) return world;
        Vector2 radial = new Vector2(world.x, world.z) - CaveHall.Center;
        float angle = Mathf.Atan2(radial.y, radial.x);if (angle < 0) angle += Mathf.PI * 2;
        float inlet = Mathf.Clamp01((8 - Mathf.Abs(angle * 96 / (Mathf.PI * 2) - 48)) / 4);
        inlet = inlet * inlet * (3 - 2 * inlet);
        world.y = Mathf.Lerp(world.y, BankHeight(offset), 1 - inlet);
        return world;
    }
    static long Edge(int a, int b) => ((long)Math.Min(a,b) << 32) | (uint)Math.Max(a,b);
    static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));
    static Mesh SmoothBank(Mesh source, Transform transform)
    {
        string path = Folder + "Mesh_SmoothCaveBanks.asset", stamp = Folder + "SmoothCaveBanks.txt";
        string signature = AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(source)) + "|" + transform.localToWorldMatrix.ToString("R") + "|banks-v1";
        var result = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (result && File.Exists(stamp) && File.ReadAllText(stamp) == signature) return result;
        var vertices = source.vertices.ToList();var uv = source.uv.ToList();var normals = source.normals.ToList();
        if (uv.Count != vertices.Count) uv = Enumerable.Repeat(Vector2.zero,vertices.Count).ToList();
        if (normals.Count != vertices.Count) normals = Enumerable.Repeat(Vector3.up,vertices.Count).ToList();
        var triangles = Enumerable.Range(0,source.subMeshCount).Select(i=>source.GetTriangles(i).ToList()).ToArray();
        for (int pass = 0; pass < 2; pass++)
        {
            var positionIds = new Dictionary<Vector3Int,int>();var ids = new int[vertices.Count];
            for(int i=0;i<vertices.Count;i++)
            {
                var key=Key(vertices[i]);if(!positionIds.TryGetValue(key,out int id)){id=positionIds.Count;positionIds[key]=id;}ids[i]=id;
            }
            var split = new HashSet<long>();
            foreach(var list in triangles)for(int i=0;i<list.Count;i+=3)
            {
                int a=list[i],b=list[i+1],c=list[i+2];Vector3 center=transform.TransformPoint((vertices[a]+vertices[b]+vertices[c])/3);
                if(transform.TransformPoint(vertices[a]).y>4.2f||transform.TransformPoint(vertices[b]).y>4.2f||transform.TransformPoint(vertices[c]).y>4.2f)continue;
                float offset=Offset(center);if(offset < -2.35f || offset > .95f)continue;
                split.Add(Edge(ids[a],ids[b]));split.Add(Edge(ids[b],ids[c]));split.Add(Edge(ids[c],ids[a]));
            }
            var mids = new Dictionary<long,int>();
            int Mid(int a,int b)
            {
                long key=Edge(a,b);if(mids.TryGetValue(key,out int index))return index;
                index=vertices.Count;vertices.Add((vertices[a]+vertices[b])*.5f);uv.Add((uv[a]+uv[b])*.5f);normals.Add((normals[a]+normals[b]).normalized);mids[key]=index;return index;
            }
            for(int sub=0;sub<triangles.Length;sub++)
            {
                var next=new List<int>();var list=triangles[sub];
                for(int i=0;i<list.Count;i+=3)
                {
                    int a=list[i],b=list[i+1],c=list[i+2];bool ab=split.Contains(Edge(ids[a],ids[b])),bc=split.Contains(Edge(ids[b],ids[c])),ca=split.Contains(Edge(ids[c],ids[a]));
                    if(!ab&&!bc&&!ca){next.AddRange(new[]{a,b,c});continue;}
                    if(ab&&bc&&ca)
                    {
                        int m=Mid(a,b),n=Mid(b,c),p=Mid(c,a);next.AddRange(new[]{a,m,p,m,b,n,p,n,c,m,n,p});
                    }
                    else
                    {
                        var boundary=new List<int>{a};if(ab)boundary.Add(Mid(a,b));boundary.Add(b);if(bc)boundary.Add(Mid(b,c));boundary.Add(c);if(ca)boundary.Add(Mid(c,a));
                        int center=vertices.Count;vertices.Add((vertices[a]+vertices[b]+vertices[c])/3);uv.Add((uv[a]+uv[b]+uv[c])/3);normals.Add((normals[a]+normals[b]+normals[c]).normalized);
                        for(int j=0;j<boundary.Count;j++)next.AddRange(new[]{boundary[j],boundary[(j+1)%boundary.Count],center});
                    }
                }
                triangles[sub]=next;
            }
        }
        for(int i=0;i<vertices.Count;i++)vertices[i]=transform.InverseTransformPoint(Curve(transform.TransformPoint(vertices[i])));
        var accumulated=new Dictionary<Vector3Int,Vector3>();
        foreach(var list in triangles)for(int i=0;i<list.Count;i+=3)
        {
            int a=list[i],b=list[i+1],c=list[i+2];Vector3 normal=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
            foreach(int index in new[]{a,b,c}){var key=Key(vertices[index]);accumulated.TryGetValue(key,out var old);accumulated[key]=old+normal;}
        }
        for(int i=0;i<vertices.Count;i++)
        {
            Vector3 p=transform.TransformPoint(vertices[i]);float offset=Offset(p);
            if(p.y<4.2f&&offset>-3.0f&&offset<1.3f)normals[i]=accumulated[Key(vertices[i])].normalized;
        }
        var mesh=new Mesh{name="SmoothCaveBanks",indexFormat=IndexFormat.UInt32};
        mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.subMeshCount=triangles.Length;
        for(int i=0;i<triangles.Length;i++)mesh.SetTriangles(triangles[i],i);mesh.RecalculateBounds();
        if(!result){result=mesh;AssetDatabase.CreateAsset(result,path);}else{EditorUtility.CopySerialized(mesh,result);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(result);}
        File.WriteAllText(stamp,signature);AssetDatabase.ImportAsset(stamp);return result;
    }
    static Material GroundMaterial(string sourceName,Material bed)
    {
        string path=Mats+sourceName+"_Continuous.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        var source=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cave/"+sourceName+".mat");
        if(!material){material=new Material(source);AssetDatabase.CreateAsset(material,path);}
        material.CopyPropertiesFromMaterial(source);
        material.shader=Shader.Find("Golf/Cave Ground Transition");material.enableInstancing=true;
        material.SetTexture("_BedMap",bed.GetTexture("_BaseMap"));material.SetTexture("_BedBumpMap",bed.GetTexture("_BumpMap"));material.SetTexture("_BedAOMap",bed.GetTexture("_OcclusionMap"));
        material.SetFloat("_BedTileScale",bed.GetFloat("_TileScale"));material.SetFloat("_BedBumpScale",bed.GetFloat("_BumpScale"));
        material.SetFloat("_WaterLevel",CaveHall.WaterLevel);material.SetFloat("_UnderwaterBedTopY",3.70f);material.SetFloat("_UnderwaterBedBotY",1.80f);material.SetFloat("_UnderwaterBedBlend",1);
        material.SetColor("_UnderwaterBedColor",bed.GetColor("_UnderwaterBedColor"));material.SetFloat("_CaveInteriorGIOcclusion",.88f);
        EditorUtility.SetDirty(material);return material;
    }
    public static void Apply(Transform cave)
    {
        Directory.CreateDirectory(Folder);Directory.CreateDirectory(Mats);AssetDatabase.Refresh();
        var shell=cave.GetComponentsInChildren<MeshCollider>().First(c=>c.name=="Cave_Shell");
        var source=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Models/Cave/ApprovedPlatform/Mesh_ApprovedIslandShell.asset");
        if(!source)source=shell.sharedMesh;
        var mesh=SmoothBank(source,shell.transform);shell.sharedMesh=null;shell.sharedMesh=mesh;
        var filter=shell.GetComponent<MeshFilter>();filter.sharedMesh=mesh;
        var bed=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Cave/Mat_Cave_RiverbedGravel.mat");
        // Imported submesh order is Dirt / RiverbedGravel / Rock, not the order
        // of our material declarations. Preserve the source prefab's slot mapping.
        var original=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/Cave_Shell.prefab");
        var slots=original.GetComponentInChildren<MeshRenderer>().sharedMaterials;
        if(slots.Length!=mesh.subMeshCount || slots.Any(m=>!m ||
            (m.name!="Mat_Cave_Dirt" && m.name!="Mat_Cave_RiverbedGravel" && m.name!="Mat_Cave_Rock")))
            throw new InvalidOperationException("Cave shell source material slots do not match its submeshes");
        var renderer=shell.GetComponent<MeshRenderer>();
        renderer.sharedMaterials=slots.Select(m=>GroundMaterial(m.name,bed)).ToArray();
        PrefabUtility.RecordPrefabInstancePropertyModifications(filter);PrefabUtility.RecordPrefabInstancePropertyModifications(shell);PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        foreach(var r in cave.GetComponentsInChildren<Renderer>(true))if(r.name.IndexOf("Stalactite",StringComparison.OrdinalIgnoreCase)>=0)
        {
            r.shadowCastingMode=ShadowCastingMode.Off;PrefabUtility.RecordPrefabInstancePropertyModifications(r);
        }
        foreach(var c in cave.GetComponentsInChildren<GoldenBallShowcaseController>(true)){c.fadeDomeOnRise=false;PrefabUtility.RecordPrefabInstancePropertyModifications(c);}
        if(CaveGroundTextureBuilder.Available)CaveGroundTextureBuilder.Apply(cave);
        AssetDatabase.SaveAssets();Physics.SyncTransforms();
    }
    public static void UpdateShowcasePrefabs()
    {
        foreach(string path in new[]{"Assets/Prefabs/Cave/GoldenBallShowcase.prefab","Assets/Prefabs/Cave/Reference/ReferenceGoldenBallShowcase.prefab"})
        {
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.GetComponent<GoldenBallShowcaseController>().fadeDomeOnRise=false;
                PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }
    }
    [MenuItem("Golf Prototype/Fix Cave Floor And Dome")]
    public static void Rebuild()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Run outside Play Mode");
        var cave=GameObject.Find("Cave_Root");Apply(cave.transform);EditorSceneManager.MarkSceneDirty(cave.scene);EditorSceneManager.SaveScene(cave.scene);
    }
}
