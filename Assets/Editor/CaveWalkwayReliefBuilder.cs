using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GolfPrototype;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Bakes centimetre-scale relief into the existing dry dirt walkway, without props.</summary>
public static class CaveWalkwayReliefBuilder
{
    public const string SourcePath = "Assets/Models/Cave/SurfaceContinuity/Mesh_SmoothCaveBanks.asset";
    public const string MeshPath = "Assets/Models/Cave/SurfaceContinuity/Mesh_CaveWalkwayRelief.asset";
    const string StampPath = "Assets/Models/Cave/SurfaceContinuity/CaveWalkwayRelief.txt";
    const float MaxEdge = .48f;
    public const float MaxHeight = .04f;
    static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));
    static long Edge(int a,int b) => ((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);
    static float Fade(float a,float b,float value) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,value));

    public static void Apply(Transform cave,MeshRenderer shell,int dirtSlot)
    {
        var source=AssetDatabase.LoadAssetAtPath<Mesh>(SourcePath);
        if(!source)throw new InvalidOperationException("The original smooth cave bank mesh is required for ground relief.");
        var filter=shell.GetComponent<MeshFilter>();var collider=shell.GetComponent<MeshCollider>();
        if(!filter||!collider)throw new InvalidOperationException("Cave shell mesh/collider missing.");
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cave/Cave_Shell.prefab");
        var authoredMesh=prefab?prefab.GetComponentInChildren<MeshFilter>().sharedMesh:null;
        bool entranceFitted=AssetDatabase.GetAssetPath(filter.sharedMesh)==CaveEntranceShellFitBuilder.MeshPath;
        if(filter.sharedMesh!=source && AssetDatabase.GetAssetPath(filter.sharedMesh)!=MeshPath && filter.sharedMesh!=authoredMesh && !entranceFitted)
            throw new InvalidOperationException("Unrecognized cave mesh; refusing to replace an externally edited floor.");
        var contactRoots=new[]{cave.Find("Props"),cave.Find("Furniture"),cave.Find("StonePlatform")}.Where(t=>t).ToArray();
        var keepouts=cave.GetComponentsInChildren<Collider>()
            .Where(c=>contactRoots.Any(root=>c.transform.IsChildOf(root))&&c.enabled&&!c.isTrigger&&c.bounds.min.y<4.05f&&c.bounds.max.y>3.45f)
            .Select(c=>c.bounds).OrderBy(b=>b.center.x).ThenBy(b=>b.center.z).ToArray();
        string signature=AssetDatabase.GetAssetDependencyHash(SourcePath)+"|"+shell.transform.localToWorldMatrix.ToString("R")+"|dry-relief-v2|"+dirtSlot;
        foreach(var b in keepouts)signature+="|"+b.center.ToString("R")+b.size.ToString("R");
        var result=AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if(!result||!File.Exists(StampPath)||File.ReadAllText(StampPath)!=signature)
        {
            var mesh=Build(source,shell.transform,dirtSlot,keepouts);
            if(!result){result=mesh;AssetDatabase.CreateAsset(result,MeshPath);}
            else{EditorUtility.CopySerialized(mesh,result);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(result);}
            File.WriteAllText(StampPath,signature);AssetDatabase.ImportAsset(StampPath);
        }
        if(filter.sharedMesh!=result){filter.sharedMesh=result;PrefabUtility.RecordPrefabInstancePropertyModifications(filter);}
        if(collider.sharedMesh!=result){collider.sharedMesh=null;collider.sharedMesh=result;PrefabUtility.RecordPrefabInstancePropertyModifications(collider);}
        if(entranceFitted)
        {
            var map=GameObject.Find("GolfEnvironment_CustomMap");
            var entrance=map?CaveEntranceSymmetryBuilder.FindEntrance(map.transform):null;
            if(entrance)CaveEntranceShellFitBuilder.Apply(entrance);
        }
        Physics.SyncTransforms();
    }

    static Mesh Build(Mesh source,Transform transform,int dirtSlot,Bounds[] keepouts)
    {
        var vertices=source.vertices.ToList();var normals=source.normals.ToList();var uv=source.uv.ToList();
        if(normals.Count!=vertices.Count||uv.Count!=vertices.Count)throw new InvalidOperationException("Expected authored cave normals and UVs.");
        var triangles=Enumerable.Range(0,source.subMeshCount).Select(source.GetTriangles).ToArray();
        var originalDirt=triangles[dirtSlot];
        var counts=new Dictionary<long,int>();var representatives=new Dictionary<Vector3Int,int>();
        int PositionId(int i){var key=Key(vertices[i]);if(!representatives.TryGetValue(key,out int id)){id=representatives.Count;representatives[key]=id;}return id;}
        var boundaryEnds=new Dictionary<long,(Vector3 a,Vector3 b)>();
        for(int i=0;i<originalDirt.Length;i+=3)
            for(int j=0;j<3;j++)
            {
                int a=originalDirt[i+j],b=originalDirt[i+(j+1)%3];long key=Edge(PositionId(a),PositionId(b));
                counts.TryGetValue(key,out int count);counts[key]=count+1;
                boundaryEnds[key]=(transform.TransformPoint(vertices[a]),transform.TransformPoint(vertices[b]));
            }
        var boundary=boundaryEnds.Where(p=>counts[p.Key]==1).Select(p=>p.Value).ToArray();
        var protectedPositions=new HashSet<Vector3Int>();
        for(int sub=0;sub<triangles.Length;sub++)if(sub!=dirtSlot)foreach(int i in triangles[sub])protectedPositions.Add(Key(vertices[i]));
        float Weight(Vector3 local,Vector3 normal)
        {
            Vector3 p=transform.TransformPoint(local);
            if(p.y<=CaveHall.WaterLevel+.40f||p.y>4.05f||protectedPositions.Contains(Key(local)))return 0;
            float w=Fade(CaveHall.WaterLevel+.40f,CaveHall.WaterLevel+.70f,p.y)*Fade(.60f,.95f,transform.TransformDirection(normal).normalized.y);
            if(w<=0)return 0;
            float distance=float.MaxValue;
            foreach(var edge in boundary)
            {
                var a=new Vector2(edge.a.x,edge.a.z);var b=new Vector2(edge.b.x,edge.b.z);var q=new Vector2(p.x,p.z);
                var ab=b-a;float t=ab.sqrMagnitude>1e-8f?Mathf.Clamp01(Vector2.Dot(q-a,ab)/ab.sqrMagnitude):0;
                distance=Mathf.Min(distance,Vector2.Distance(q,a+t*ab));
            }
            w*=Fade(0,.65f,distance);
            foreach(var b in keepouts)
            {
                float dx=Mathf.Max(b.min.x-p.x,0,p.x-b.max.x),dz=Mathf.Max(b.min.z-p.z,0,p.z-b.max.z);
                w*=Fade(.08f,.48f,Mathf.Sqrt(dx*dx+dz*dz));
            }
            return w;
        }
        var weights=vertices.Select((v,i)=>Weight(v,normals[i])).ToList();
        var dirt=originalDirt.ToList();
        // Split every incident dirt triangle along marked edges, preserving continuous seams.
        for(int pass=0;pass<5;pass++)
        {
            var positionIds=new Dictionary<Vector3Int,int>();var ids=new int[vertices.Count];
            for(int i=0;i<vertices.Count;i++){var key=Key(vertices[i]);if(!positionIds.TryGetValue(key,out int id)){id=positionIds.Count;positionIds[key]=id;}ids[i]=id;}
            var split=new HashSet<long>();
            for(int i=0;i<dirt.Count;i+=3)
            {
                int a=dirt[i],b=dirt[i+1],c=dirt[i+2];
                if(Mathf.Max(weights[a],weights[b],weights[c])<.001f && Weight((vertices[a]+vertices[b]+vertices[c])/3,(normals[a]+normals[b]+normals[c]).normalized)<.001f)continue;
                foreach(var pair in new[]{(a,b),(b,c),(c,a)})
                    if(transform.TransformVector(vertices[pair.Item1]-vertices[pair.Item2]).sqrMagnitude>MaxEdge*MaxEdge)
                        split.Add(Edge(ids[pair.Item1],ids[pair.Item2]));
            }
            if(split.Count==0)break;
            var mids=new Dictionary<long,int>();
            int Add(Vector3 p,Vector3 n,Vector2 u)
            {
                int i=vertices.Count;vertices.Add(p);normals.Add(n);uv.Add(u);weights.Add(Weight(p,n));return i;
            }
            int Mid(int a,int b)
            {
                long key=Edge(a,b);if(mids.TryGetValue(key,out int i))return i;
                i=Add((vertices[a]+vertices[b])*.5f,(normals[a]+normals[b]).normalized,(uv[a]+uv[b])*.5f);mids[key]=i;return i;
            }
            var next=new List<int>();
            for(int i=0;i<dirt.Count;i+=3)
            {
                int a=dirt[i],b=dirt[i+1],c=dirt[i+2];bool ab=split.Contains(Edge(ids[a],ids[b])),bc=split.Contains(Edge(ids[b],ids[c])),ca=split.Contains(Edge(ids[c],ids[a]));
                if(!ab&&!bc&&!ca){next.AddRange(new[]{a,b,c});continue;}
                if(ab&&bc&&ca){int m=Mid(a,b),n=Mid(b,c),p=Mid(c,a);next.AddRange(new[]{a,m,p,m,b,n,p,n,c,m,n,p});}
                else if(ab&&bc){int m=Mid(a,b),n=Mid(b,c);next.AddRange(new[]{b,n,m,a,m,c,m,n,c});}
                else if(bc&&ca){int n=Mid(b,c),p=Mid(c,a);next.AddRange(new[]{c,p,n,b,n,a,n,p,a});}
                else if(ca&&ab){int p=Mid(c,a),m=Mid(a,b);next.AddRange(new[]{a,m,p,c,p,b,p,m,b});}
                else if(ab){int m=Mid(a,b);next.AddRange(new[]{a,m,c,m,b,c});}
                else if(bc){int n=Mid(b,c);next.AddRange(new[]{b,n,a,n,c,a});}
                else{int p=Mid(c,a);next.AddRange(new[]{c,p,b,p,a,b});}
            }
            dirt=next;
            if(dirt.Count/3>50000)throw new InvalidOperationException("Ground relief exceeded its geometry budget.");
        }
        triangles[dirtSlot]=dirt.ToArray();
        var rest=vertices.ToArray();var dirtVertices=new HashSet<int>(dirt);
        float Signed(float x,float z)=>Mathf.Clamp((Mathf.PerlinNoise(x,z)-.5f)*3.2f,-1,1);
        foreach(int i in dirtVertices)
        {
            if(weights[i]<=0)continue;
            var p=transform.TransformPoint(rest[i]);
            float noise=.75f*Signed(p.x*.92f+42.3f,p.z*.92f+87.6f)+.25f*Signed(p.x*1.75f+109.7f,p.z*1.75f+36.4f);
            p.y+=noise*MaxHeight*weights[i];vertices[i]=transform.InverseTransformPoint(p);
        }
        var accumulated=new Dictionary<Vector3Int,Vector3>();
        foreach(var list in triangles)for(int j=0;j<list.Length;j+=3)
        {
            int a=list[j],b=list[j+1],c=list[j+2];var n=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
            foreach(int i in new[]{a,b,c}){var key=Key(rest[i]);accumulated.TryGetValue(key,out var sum);accumulated[key]=sum+n;}
        }
        foreach(int i in dirtVertices)if(weights[i]>0 && accumulated.TryGetValue(Key(rest[i]),out var n))
            normals[i]=Vector3.Slerp(normals[i],n.normalized,weights[i]).normalized;
        var mesh=new Mesh{name="Mesh_CaveWalkwayRelief",indexFormat=IndexFormat.UInt32};
        mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uv);mesh.subMeshCount=triangles.Length;
        for(int i=0;i<triangles.Length;i++)mesh.SetTriangles(triangles[i],i);
        mesh.RecalculateBounds();return mesh;
    }
}
