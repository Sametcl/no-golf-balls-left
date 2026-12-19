using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Burys the exposed right mouth lining beneath the entrance boulders.</summary>
public static class CaveEntranceShellFitBuilder
{
    public const string SourcePath="Assets/Models/Cave/SurfaceContinuity/Mesh_CaveWalkwayRelief.asset";
    public const string MeshPath=CaveEntranceSymmetryBuilder.Folder+"/Mesh_CaveEntranceLining.asset";
    const string StampPath=CaveEntranceSymmetryBuilder.Folder+"/EntranceLining.txt";
    public const string BlockerSourcePath="Assets/Models/Cave/ApprovedPlatform/Mesh_ApprovedIslandBlocker.asset";
    public const string BlockerMeshPath=CaveEntranceSymmetryBuilder.Folder+"/Mesh_CaveEntranceBacking.asset";
    struct Vertex
    {
        public Vector3 p,n;public Vector2 uv,uv2;public Vector4 t;public Color c;
        public static Vertex Lerp(Vertex a,Vertex b,float f)=>new Vertex{p=Vector3.LerpUnclamped(a.p,b.p,f),n=Vector3.LerpUnclamped(a.n,b.n,f).normalized,uv=Vector2.LerpUnclamped(a.uv,b.uv,f),uv2=Vector2.LerpUnclamped(a.uv2,b.uv2,f),t=Vector4.LerpUnclamped(a.t,b.t,f),c=Color.LerpUnclamped(a.c,b.c,f)};
    }
    public static bool Apply(MeshFilter entrance)
    {
        // Restore intact, unsliced Cave_Shell (Mesh_CaveWalkwayRelief) & Cave_Outer_Blocker (Mesh_ApprovedIslandBlocker)
        // so BOTH left and right tunnel walls are 100% continuous, smooth, and watertight (eliminating the old
        // box-clipped South-wall ribbon gap!).
        var cave=GameObject.Find("Cave_Root");if(!cave)return false;
        bool changed=false;
        foreach(var f in cave.GetComponentsInChildren<MeshFilter>(true))
        {
            if(f.name=="Cave_Shell") changed|=RestoreIntactSurface(f, SourcePath, MeshPath);
            if(f.name=="Cave_Outer_Blocker") changed|=RestoreIntactSurface(f, BlockerSourcePath, BlockerMeshPath);
        }
        return changed;
    }

    static bool RestoreIntactSurface(MeshFilter shell, string intactPath, string slicedPath)
    {
        var intact = AssetDatabase.LoadAssetAtPath<Mesh>(intactPath);
        if (!intact) return false;
        if (shell.sharedMesh == intact) return false;
        var sliced = AssetDatabase.LoadAssetAtPath<Mesh>(slicedPath);
        if (shell.sharedMesh != sliced && AssetDatabase.GetAssetPath(shell.sharedMesh) != slicedPath) return false;

        if (!Application.isBatchMode && !EditorApplication.isPlaying) Undo.RecordObject(shell, "Restore intact cave tunnel wall");
        shell.sharedMesh = intact;
        PrefabUtility.RecordPrefabInstancePropertyModifications(shell);
        foreach (var collider in shell.GetComponents<MeshCollider>())
        {
            if (collider.sharedMesh == intact) continue;
            if (!Application.isBatchMode && !EditorApplication.isPlaying) Undo.RecordObject(collider, "Restore intact cave tunnel collider");
            collider.sharedMesh = null;
            collider.sharedMesh = intact;
            PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
        }
        return true;
    }
    static bool ApplySurface(MeshFilter shell,string sourcePath,string meshPath,string stampPath)
    {
        var source=AssetDatabase.LoadAssetAtPath<Mesh>(sourcePath);if(!source)return false;
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        // Respect a different surface implementation if another author has replaced it.
        if(shell.sharedMesh!=source&&shell.sharedMesh!=mesh)return false;
        string signature=AssetDatabase.GetAssetDependencyHash(sourcePath)+"|mouth-mirror-v7";
        bool rebuilt=!mesh||!File.Exists(stampPath)||File.ReadAllText(stampPath)!=signature;
        if(rebuilt)
        {
            var copy=UnityEngine.Object.Instantiate(source);copy.name="CaveEntrance_LiningFit_Local";
            var p=source.vertices;var n=source.normals;var uv=source.uv;var uv2=source.uv2;var t=source.tangents;var c=source.colors;
            var verts=new List<Vertex>();for(int i=0;i<p.Length;i++)verts.Add(new Vertex{p=p[i],n=n.Length==p.Length?n[i]:Vector3.up,uv=uv.Length==p.Length?uv[i]:Vector2.zero,uv2=uv2.Length==p.Length?uv2[i]:Vector2.zero,t=t.Length==p.Length?t[i]:new Vector4(1,0,0,1),c=c.Length==p.Length?c[i]:Color.white});
            // Trim only the exposed right lining in front of the rock collar. Original
            // faces outside this box retain their exact vertex data and triangle indices.
            var planes=new[]{new Plane(Vector3.right,new Vector3(60,0,0)),new Plane(Vector3.left,new Vector3(80,0,0)),new Plane(Vector3.up,new Vector3(0,3.12f,0)),new Plane(Vector3.down,new Vector3(0,15,0)),new Plane(Vector3.forward,new Vector3(0,0,-38.5f)),new Plane(Vector3.back,new Vector3(0,0,-26.4f))};
            bool backing=sourcePath==BlockerSourcePath;
            if(backing)planes[2]=new Plane(Vector3.up,new Vector3(0,-10,0));
            var patchPlanes=planes.ToList();
            if(backing)patchPlanes.Add(new Plane(Vector3.up,new Vector3(0,3.12f,0)));
            for(int step=0;step<=12;step++)
            {
                float angle=step*Mathf.PI/24;float cos=Mathf.Cos(angle),sin=Mathf.Sin(angle);
                var normal=new Vector3(0,-sin/14.3f,cos/10.7f);float distance=1-cos*CaveEntranceSymmetryBuilder.CentreZ/10.7f+sin*.6f/14.3f;
                patchPlanes.Add(new Plane(normal.normalized,distance/normal.magnitude));
            }
            List<int> Clip(List<int> input,Plane plane,bool inside)
            {
                var output=new List<int>();if(input.Count==0)return output;int prev=input[input.Count-1];float pd=plane.GetDistanceToPoint(shell.transform.TransformPoint(verts[prev].p));bool pi=inside?pd>=0:pd<=0;
                foreach(int cur in input)
                {
                    float cd=plane.GetDistanceToPoint(shell.transform.TransformPoint(verts[cur].p));bool ci=inside?cd>=0:cd<=0;
                    if(ci!=pi){int id=verts.Count;verts.Add(Vertex.Lerp(verts[prev],verts[cur],pd/(pd-cd)));output.Add(id);}
                    if(ci)output.Add(cur);prev=cur;pd=cd;pi=ci;
                }
                return output;
            }
            var lists=new List<int>[source.subMeshCount];int changed=0;
            for(int sub=0;sub<lists.Length;sub++)
            {
                lists[sub]=new List<int>();var tris=source.GetTriangles(sub);
                void Add(List<int> poly){for(int j=1;j+1<poly.Count;j++)if(Vector3.Cross(verts[poly[j]].p-verts[poly[0]].p,verts[poly[j+1]].p-verts[poly[0]].p).sqrMagnitude>1e-12f)lists[sub].AddRange(new[]{poly[0],poly[j],poly[j+1]});}
                for(int i=0;i<tris.Length;i+=3)
                {
                    var original=new List<int>{tris[i],tris[i+1],tris[i+2]};var inner=original;
                    if(planes.Any(plane=>original.All(id=>plane.GetDistanceToPoint(shell.transform.TransformPoint(verts[id].p))<0))){lists[sub].AddRange(original);continue;}
                    foreach(var plane in planes)inner=Clip(inner,plane,true);
                    if(inner.Count<3){lists[sub].AddRange(original);continue;}
                    inner=original;
                    foreach(var plane in planes){Add(Clip(inner,plane,false));inner=Clip(inner,plane,true);}
                    changed++;
                }
                // Restore a continuous lining using the intact opposite mouth.
                // This closes the collar without retaining the old protruding spikes.
                Vertex Mirror(int id)
                {
                    var v=verts[id];var wp=shell.transform.TransformPoint(v.p);wp.z=2*CaveEntranceSymmetryBuilder.CentreZ-wp.z;v.p=shell.transform.InverseTransformPoint(wp);
                    var wn=shell.transform.TransformDirection(v.n);wn.z=-wn.z;v.n=shell.transform.InverseTransformDirection(wn);
                    var wt=shell.transform.TransformDirection(new Vector3(v.t.x,v.t.y,v.t.z));wt.z=-wt.z;wt=shell.transform.InverseTransformDirection(wt);v.t=new Vector4(wt.x,wt.y,wt.z,-v.t.w);return v;
                }
                for(int i=0;i<tris.Length;i+=3)
                {
                    var mirrored=new[]{Mirror(tris[i]),Mirror(tris[i+1]),Mirror(tris[i+2])};
                    if(patchPlanes.Any(plane=>mirrored.All(v=>plane.GetDistanceToPoint(shell.transform.TransformPoint(v.p))<0)))continue;
                    var poly=new List<int>();foreach(var v in mirrored){poly.Add(verts.Count);verts.Add(v);}
                    foreach(var plane in patchPlanes)poly=Clip(poly,plane,true);
                    poly.Reverse();Add(poly);
                }
            }
            copy.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            copy.SetVertices(verts.Select(v=>v.p).ToList());copy.SetNormals(verts.Select(v=>v.n).ToList());if(uv.Length==p.Length)copy.SetUVs(0,verts.Select(v=>v.uv).ToList());if(t.Length==p.Length)copy.SetTangents(verts.Select(v=>v.t).ToList());
            if(uv2.Length==p.Length)copy.SetUVs(1,verts.Select(v=>v.uv2).ToList());if(c.Length==p.Length)copy.SetColors(verts.Select(v=>v.c).ToList());
            for(int sub=0;sub<lists.Length;sub++)copy.SetTriangles(lists[sub],sub,false);copy.RecalculateBounds();
            if(mesh){EditorUtility.CopySerialized(copy,mesh);UnityEngine.Object.DestroyImmediate(copy);EditorUtility.SetDirty(mesh);}else{mesh=copy;AssetDatabase.CreateAsset(mesh,meshPath);}
            File.WriteAllText(stampPath,signature);AssetDatabase.SaveAssets();Debug.Log("Entrance mouth lining trimmed faces: "+changed);
        }
        bool updated=shell.sharedMesh!=mesh||rebuilt;
        CaveEntranceSymmetryBuilder.RefreshMeshBuffers(mesh);
        if(updated){if(!Application.isBatchMode&&!EditorApplication.isPlaying)Undo.RecordObject(shell,"Fit entrance lining");shell.sharedMesh=mesh;PrefabUtility.RecordPrefabInstancePropertyModifications(shell);}
        foreach(var collider in shell.GetComponents<MeshCollider>())
        {
            if(collider.sharedMesh==mesh&&!rebuilt)continue;
            if(!Application.isBatchMode&&!EditorApplication.isPlaying)Undo.RecordObject(collider,"Fit entrance lining collider");
            collider.sharedMesh=null;collider.sharedMesh=mesh;PrefabUtility.RecordPrefabInstancePropertyModifications(collider);updated=true;
        }
        return updated;
    }
}
