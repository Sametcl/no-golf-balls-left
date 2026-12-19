using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Grades the right entrance grass against the opposite bank with broad soft falloff.</summary>
public static class CaveEntranceGroundRevealBuilder
{
    public const string GroundName = "Ground_Fairway_Rough_Greens";
    public const string MeshPath = CaveEntranceSymmetryBuilder.Folder + "/Mesh_CaveEntranceGrassReveal.asset";
    public const string StatePath = CaveEntranceSymmetryBuilder.Folder + "/EntranceGrassReveal.json";
    public const float WaterFloor = 3.12f;
    [Serializable] public class State
    {
        public string signature, sourceGuid, sourcePath, sourceName;
        public long sourceId;
        public int originalVertices, outputVertices, loweredVertices;
        public float maximumLowering;
    }
    struct V
    {
        public Vector3 p,n; public Vector2 uv,uv2; public Vector4 tangent; public Color color;
        public static V Lerp(V a,V b,float t)=>new V{p=Vector3.LerpUnclamped(a.p,b.p,t),n=Vector3.LerpUnclamped(a.n,b.n,t).normalized,uv=Vector2.LerpUnclamped(a.uv,b.uv,t),uv2=Vector2.LerpUnclamped(a.uv2,b.uv2,t),tangent=Vector4.LerpUnclamped(a.tangent,b.tangent,t),color=Color.LerpUnclamped(a.color,b.color,t)};
    }
    static float Smooth(float a,float b,float v){float t=Mathf.Clamp01((v-a)/(b-a));return t*t*(3-2*t);}
    public static float Weight(Vector3 p)
    {
        float side=CaveEntranceSymmetryBuilder.CentreZ-p.z;
        return Smooth(50,60,p.x)*(1-Smooth(70.5f,80,p.x))*Smooth(1,4,side)*(1-Smooth(8.5f,12.5f,side))*Smooth(3.15f,3.5f,p.y)*(1-Smooth(12.5f,15,p.y));
    }
    static bool InRegion(Vector3 a,Vector3 b,Vector3 c)
    {
        float z=CaveEntranceSymmetryBuilder.CentreZ;
        return Mathf.Max(a.x,b.x,c.x)>50&&Mathf.Min(a.x,b.x,c.x)<80&&Mathf.Max(a.z,b.z,c.z)>z-17&&Mathf.Min(a.z,b.z,c.z)<z-1&&Mathf.Max(a.y,b.y,c.y)>3.15f&&Mathf.Min(a.y,b.y,c.y)<15;
    }
    static long Edge(int a,int b)=>((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);
    static Vector3Int Key(Vector3 p)=>new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));

    public static Mesh ResolveSource(MeshFilter filter,State state,Mesh existing)
    {
        if(filter.sharedMesh!=existing)return filter.sharedMesh;
        if(state!=null&&!string.IsNullOrEmpty(state.sourceGuid))
        {
            string path=AssetDatabase.GUIDToAssetPath(state.sourceGuid);
            var source=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault(m=>{AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m,out string g,out long id);return id==state.sourceId;});
            if(source)return source;
        }
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(CaveEntranceSymmetryBuilder.SourcePath);
        return model.GetComponentsInChildren<MeshFilter>(true).First(f=>f.name==GroundName).sharedMesh;
    }

    public static Mesh Build(MeshFilter filter,out bool rebuilt)
    {
        rebuilt=false;var existing=AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        State state=File.Exists(StatePath)?JsonUtility.FromJson<State>(File.ReadAllText(StatePath)):null;
        var source=ResolveSource(filter,state,existing);string path=AssetDatabase.GetAssetPath(source);
        string signature=AssetDatabase.GetAssetDependencyHash(path)+"|"+source.name+"|"+filter.transform.localToWorldMatrix.ToString("R")+"|entrance-grass-grade-v6";
        if(existing&&state!=null&&state.signature==signature)return existing;
        var positions=source.vertices;var normals=source.normals;var uv=source.uv;var uv2=source.uv2;var tangents=source.tangents;var colors=source.colors;
        var vertices=new List<V>(positions.Length);
        for(int i=0;i<positions.Length;i++)vertices.Add(new V{p=positions[i],n=normals.Length==positions.Length?normals[i]:Vector3.up,uv=uv.Length==positions.Length?uv[i]:Vector2.zero,uv2=uv2.Length==positions.Length?uv2[i]:Vector2.zero,tangent=tangents.Length==positions.Length?tangents[i]:new Vector4(1,0,0,1),color=colors.Length==positions.Length?colors[i]:Color.white});
        var tris=Enumerable.Range(0,source.subMeshCount).Select(s=>source.GetTriangles(s).ToList()).ToArray();
        var toWorld=filter.transform.localToWorldMatrix;var toLocal=toWorld.inverse;
        for(int pass=0;pass<8;pass++)
        {
            var pointIds=new Dictionary<Vector3Int,int>();var ids=new int[vertices.Count];var world=new Vector3[vertices.Count];
            for(int i=0;i<vertices.Count;i++){world[i]=toWorld.MultiplyPoint3x4(vertices[i].p);var k=Key(world[i]);if(!pointIds.TryGetValue(k,out int id)){id=pointIds.Count;pointIds[k]=id;}ids[i]=id;}
            var split=new HashSet<long>();
            foreach(var list in tris)for(int i=0;i<list.Count;i+=3)
            {
                int a=list[i],b=list[i+1],c=list[i+2];if(!InRegion(world[a],world[b],world[c]))continue;
                foreach(var edge in new[]{(a,b),(b,c),(c,a)})
                {
                    var d=world[edge.Item1]-world[edge.Item2];if(d.sqrMagnitude>.36f)split.Add(Edge(ids[edge.Item1],ids[edge.Item2]));
                }
            }
            if(split.Count==0)break;
            var mids=new Dictionary<long,int>();
            int Mid(int a,int b){long key=Edge(a,b);if(mids.TryGetValue(key,out int id))return id;id=vertices.Count;vertices.Add(V.Lerp(vertices[a],vertices[b],.5f));mids[key]=id;return id;}
            for(int sub=0;sub<tris.Length;sub++)
            {
                var list=tris[sub];var next=new List<int>(list.Count+split.Count*3);
                for(int i=0;i<list.Count;i+=3)
                {
                    int a=list[i],b=list[i+1],c=list[i+2];bool ab=split.Contains(Edge(ids[a],ids[b])),bc=split.Contains(Edge(ids[b],ids[c])),ca=split.Contains(Edge(ids[c],ids[a]));
                    if(!ab&&!bc&&!ca){next.AddRange(new[]{a,b,c});continue;}
                    var polygon=new List<int>{a};if(ab)polygon.Add(Mid(a,b));polygon.Add(b);if(bc)polygon.Add(Mid(b,c));polygon.Add(c);if(ca)polygon.Add(Mid(c,a));
                    int center=vertices.Count;vertices.Add(V.Lerp(V.Lerp(vertices[a],vertices[b],.5f),vertices[c],1f/3));
                    for(int j=0;j<polygon.Count;j++)next.AddRange(new[]{polygon[j],polygon[(j+1)%polygon.Count],center});
                }
                tris[sub]=next;
            }
            if(vertices.Count>positions.Length+50000)throw new InvalidOperationException("Entrance terrain subdivision budget exceeded.");
        }
        var helper=new GameObject("Temporary entrance ground sampler"){hideFlags=HideFlags.HideAndDontSave};helper.transform.SetParent(filter.transform,false);
        int changed=0;float maxDrop=0;var affected=new HashSet<Vector3Int>();
        try
        {
            var sampler=helper.AddComponent<MeshCollider>();sampler.sharedMesh=source;Physics.SyncTransforms();
            for(int i=0;i<vertices.Count;i++)
            {
                var v=vertices[i];var p=toWorld.MultiplyPoint3x4(v.p);float weight=Weight(p);if(weight<=0)continue;
                var ray=new Ray(new Vector3(p.x,60,2*CaveEntranceSymmetryBuilder.CentreZ-p.z),Vector3.down);
                if(!sampler.Raycast(ray,out var hit,100))continue;
                float target=Mathf.Max(WaterFloor,hit.point.y);float drop=Mathf.Max(0,p.y-target)*weight;if(drop<.00001f)continue;
                p.y-=drop;v.p=toLocal.MultiplyPoint3x4(p);vertices[i]=v;affected.Add(Key(p));changed++;maxDrop=Mathf.Max(maxDrop,drop);
            }
        }
        finally{UnityEngine.Object.DestroyImmediate(helper);}
        var sums=new Dictionary<Vector3Int,Vector3>();
        foreach(var list in tris)for(int i=0;i<list.Count;i+=3)
        {
            int a=list[i],b=list[i+1],c=list[i+2];var pa=toWorld.MultiplyPoint3x4(vertices[a].p);var pb=toWorld.MultiplyPoint3x4(vertices[b].p);var pc=toWorld.MultiplyPoint3x4(vertices[c].p);
            var normal=Vector3.Cross(pb-pa,pc-pa);var originalNormal=toLocal.transpose.MultiplyVector(vertices[a].n+vertices[b].n+vertices[c].n);if(Vector3.Dot(normal,originalNormal)<0)normal=-normal;
            foreach(var p in new[]{pa,pb,pc}){var key=Key(p);if(!affected.Contains(key))continue;sums.TryGetValue(key,out var sum);sums[key]=sum+normal;}
        }
        for(int i=0;i<vertices.Count;i++)
        {
            var v=vertices[i];if(!sums.TryGetValue(Key(toWorld.MultiplyPoint3x4(v.p)),out var n)||n.sqrMagnitude<1e-12f)continue;
            v.n=toWorld.transpose.MultiplyVector(n.normalized).normalized;var t=new Vector3(v.tangent.x,v.tangent.y,v.tangent.z);t=(t-v.n*Vector3.Dot(t,v.n)).normalized;v.tangent=new Vector4(t.x,t.y,t.z,v.tangent.w);vertices[i]=v;
        }
        var mesh=new Mesh{name="CaveEntrance_GrassReveal_Local",indexFormat=IndexFormat.UInt32,subMeshCount=tris.Length};
        mesh.SetVertices(vertices.Select(v=>v.p).ToList());mesh.SetNormals(vertices.Select(v=>v.n).ToList());mesh.SetUVs(0,vertices.Select(v=>v.uv).ToList());mesh.SetTangents(vertices.Select(v=>v.tangent).ToList());
        if(uv2.Length==positions.Length)mesh.SetUVs(1,vertices.Select(v=>v.uv2).ToList());if(colors.Length==positions.Length)mesh.SetColors(vertices.Select(v=>v.color).ToList());
        for(int sub=0;sub<tris.Length;sub++)mesh.SetTriangles(tris[sub],sub,false);mesh.RecalculateBounds();
        if(existing){EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);mesh=existing;EditorUtility.SetDirty(mesh);}else AssetDatabase.CreateAsset(mesh,MeshPath);
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long sourceId);
        state=new State{signature=signature,sourceGuid=guid,sourceId=sourceId,sourceName=source.name,sourcePath=path,originalVertices=positions.Length,outputVertices=vertices.Count,loweredVertices=changed,maximumLowering=maxDrop};
        File.WriteAllText(StatePath,JsonUtility.ToJson(state,true));AssetDatabase.SaveAssets();rebuilt=true;return mesh;
    }

    public static bool Apply(GameObject mapRoot)
    {
        var filter=mapRoot.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>f.name==GroundName);if(!filter)return false;
        var mesh=Build(filter,out bool rebuilt);bool changed=filter.sharedMesh!=mesh||rebuilt;
        CaveEntranceSymmetryBuilder.RefreshMeshBuffers(mesh);
        if(changed){if(!Application.isBatchMode&&!EditorApplication.isPlaying)Undo.RecordObject(filter,"Reveal entrance rocks");filter.sharedMesh=mesh;PrefabUtility.RecordPrefabInstancePropertyModifications(filter);}
        foreach(var collider in filter.GetComponents<MeshCollider>())
        {
            if(collider.sharedMesh==mesh&&!rebuilt)continue;
            if(!Application.isBatchMode&&!EditorApplication.isPlaying)Undo.RecordObject(collider,"Match entrance grass collider");
            collider.sharedMesh=null;collider.sharedMesh=mesh;PrefabUtility.RecordPrefabInstancePropertyModifications(collider);changed=true;
        }
        changed|=ClearMouthReeds(mapRoot);
        if(changed&&!EditorApplication.isPlaying)EditorSceneManager.MarkSceneDirty(filter.gameObject.scene);return changed;
    }

    static bool ClearMouthReeds(GameObject root)
    {
        const string meshPath=CaveEntranceSymmetryBuilder.Folder+"/Mesh_CaveEntranceReedsClear.asset";
        const string stampPath=CaveEntranceSymmetryBuilder.Folder+"/EntranceReeds.txt";
        var filter=root.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>f.name=="Merged_Reeds");if(!filter)return false;
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(CaveEntranceSymmetryBuilder.SourcePath);
        var authored=model.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>f.name==filter.name);if(!authored)return false;
        var source=authored.sharedMesh;var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if(filter.sharedMesh!=source&&filter.sharedMesh!=mesh)return false;
        string signature=AssetDatabase.GetAssetDependencyHash(CaveEntranceSymmetryBuilder.SourcePath)+"|mouth-reeds-v1";
        if(!mesh||!File.Exists(stampPath)||!File.ReadAllText(stampPath).StartsWith(signature+"\n",StringComparison.Ordinal))
        {
            var copy=UnityEngine.Object.Instantiate(source);copy.name="CaveEntrance_ReedsCleared";var p=source.vertices;int removed=0;
            for(int sub=0;sub<source.subMeshCount;sub++)
            {
                var old=source.GetTriangles(sub);var kept=new List<int>();
                for(int i=0;i<old.Length;i+=3)
                {
                    var center=filter.transform.TransformPoint((p[old[i]]+p[old[i+1]]+p[old[i+2]])/3);float side=CaveEntranceSymmetryBuilder.CentreZ-center.z;
                    if(center.x>65&&center.x<74&&side>3.5f&&side<11.5f&&center.y>3.5f&&center.y<14){removed++;continue;}
                    kept.Add(old[i]);kept.Add(old[i+1]);kept.Add(old[i+2]);
                }
                copy.SetTriangles(kept,sub,false);
            }
            if(removed==0){UnityEngine.Object.DestroyImmediate(copy);return false;}
            CaveEntranceSymmetryBuilder.RefreshMeshBuffers(copy);
            if(mesh){EditorUtility.CopySerialized(copy,mesh);UnityEngine.Object.DestroyImmediate(copy);EditorUtility.SetDirty(mesh);}else{mesh=copy;AssetDatabase.CreateAsset(mesh,meshPath);}
            File.WriteAllText(stampPath,signature+"\nRemoved faces: "+removed);AssetDatabase.SaveAssets();Debug.Log("Reed faces cleared inside entrance rocks: "+removed);
        }
        CaveEntranceSymmetryBuilder.RefreshMeshBuffers(mesh);
        if(filter.sharedMesh==mesh)return false;
        if(!Application.isBatchMode&&!EditorApplication.isPlaying)Undo.RecordObject(filter,"Clear reeds inside entrance rocks");
        filter.sharedMesh=mesh;PrefabUtility.RecordPrefabInstancePropertyModifications(filter);return true;
    }
}
