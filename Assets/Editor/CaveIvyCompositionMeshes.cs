using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shared placement meshes derived from the supplied leaf geometry and UVs.</summary>
public static class CaveIvyCompositionMeshes
{
    public static Mesh Leaves(Mesh source,int slot,string name,int lod)
    {
        string folder=CaveSuppliedIvyBuilder.Models+"/PlacementMeshes";
        Directory.CreateDirectory(folder);
        var vertices=source.vertices;var normals=source.normals;var uv=source.uv;var tangents=source.tangents;
        var indices=source.GetTriangles(slot);var remap=new Dictionary<int,int>();
        var positions=new List<Vector3>();var ns=new List<Vector3>();var ts=new List<Vector4>();var uvs=new List<Vector2>();
        bool canopy=name.StartsWith("Ivy_Canopy_");bool ground=name.StartsWith("Ivy_Ground_");
        var groundTransform=Matrix4x4.TRS(Vector3.zero,Quaternion.Euler(180,0,0),new Vector3(1,.27f,1));
        var groundNormal=groundTransform.inverse.transpose;
        for(int i=0;i<indices.Length;i++)
        {
            int original=indices[i];
            if(!remap.TryGetValue(original,out int mapped))
            {
                mapped=positions.Count;remap.Add(original,mapped);
                var p=vertices[original];var n=normals[original];
                var tangent=tangents.Length==vertices.Length?tangents[original]:new Vector4(1,0,0,1);
                Vector3 t=new Vector3(tangent.x,tangent.y,tangent.z);
                if(canopy)
                {
                    // Shared roof curvature: outer (+Z) leaves follow the lowered vault edge.
                    float dx=-.02f*p.x,dz=-.37f-.02f*p.z;
                    p.y+=-.37f*p.z-.01f*(p.x*p.x+p.z*p.z);
                    n=new Vector3(n.x-dx*n.y,n.y,n.z-dz*n.y).normalized;
                    t=new Vector3(t.x,t.y+dx*t.x+dz*t.z,t.z).normalized;
                }
                if(ground){p=groundTransform.MultiplyPoint3x4(p);n=groundNormal.MultiplyVector(n).normalized;t=groundTransform.MultiplyVector(t).normalized;}
                positions.Add(p);ns.Add(n);ts.Add(new Vector4(t.x,t.y,t.z,tangent.w));uvs.Add(uv[original]);
            }
            indices[i]=mapped;
        }
        var mesh=new Mesh{name=name+"_Leaves_LOD"+lod,indexFormat=IndexFormat.UInt32};
        mesh.SetVertices(positions);mesh.SetNormals(ns);mesh.SetTangents(ts);mesh.SetUVs(0,uvs);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
        string path=folder+"/"+mesh.name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(!existing){AssetDatabase.CreateAsset(mesh,path);return mesh;}
        EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);EditorUtility.SetDirty(existing);return existing;
    }
}
