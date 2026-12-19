using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Mirrors only the entrance boulders across the authored portal centre.</summary>
[InitializeOnLoad]
public static class CaveEntranceSymmetryBuilder
{
    public const string SourcePath = "Assets/Models/GolfEnvironment_Custom.fbx";
    public const string TargetName = "Cave_Rock_Entrance_Stylized";
    public const string Folder = "Assets/Models/Cave/EntranceSymmetry";
    public const string MeshPath = Folder + "/Mesh_CaveEntranceSymmetric.asset";
    public const string StampPath = Folder + "/EntranceSymmetry.txt";
    public const float CentreZ = -24.5f;
    static bool queued;
    static bool rebuilt;

    static CaveEntranceSymmetryBuilder()
    {
        ScheduleRefresh();
        EditorApplication.playModeStateChanged += state => { if (state == PlayModeStateChange.EnteredEditMode) ScheduleRefresh(); };
    }

    public static void ScheduleRefresh()
    {
        if (Application.isBatchMode || queued) return;
        queued = true;
        EditorApplication.delayCall += () =>
        {
            queued = false;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { ScheduleRefresh(); return; }
            if (!File.Exists(MeshPath) || !File.Exists(Folder + "/EntranceReady.txt")) return;
            foreach (var root in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                         .Where(t => t.parent == null && t.gameObject.scene.path == "Assets/Scenes/GolfPrototype.unity"))
                Apply(root.gameObject);
        };
    }

    [MenuItem("Golf Prototype/Fix Cave Entrance Symmetry")]
    public static void FixActiveScene()
    {
        BuildOrLoadMesh(true);
        foreach (var root in EditorSceneManager.GetActiveScene().GetRootGameObjects()) Apply(root);
        Physics.SyncTransforms();
    }

    public static MeshFilter FindEntrance(Transform root) => root.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name == TargetName);

    struct Vertex
    {
        public Vector3 p, n;
        public Vector2 uv;
        public Vector4 tangent;
        public Color color;
    }

    struct Point
    {
        public Vertex vertex;
        public int original;
        public long edge;
        public Point(Vertex v, int i, long e = -1) { vertex = v; original = i; edge = e; }
    }

    public static Mesh BuildOrLoadMesh(bool force = false)
    {
        rebuilt = false;
        string signature = AssetDatabase.GetAssetDependencyHash(SourcePath) + "|entrance-left-positive-z|" + CentreZ.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|v1";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (!force && existing && File.Exists(StampPath) && File.ReadAllText(StampPath) == signature) return existing;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
        var filter = prefab ? FindEntrance(prefab.transform) : null;
        if (!filter || !filter.sharedMesh) throw new InvalidOperationException("Original cave entrance mesh not found.");
        var source = filter.sharedMesh;
        var toWorld = filter.transform.localToWorldMatrix;
        var toLocal = toWorld.inverse;
        var positions = source.vertices;
        var normals = source.normals;
        var uv = source.uv;
        var tangents = source.tangents;
        var colors = source.colors;
        bool hasNormals = normals.Length == positions.Length, hasTangents = tangents.Length == positions.Length;
        var src = new Vertex[positions.Length];
        float minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
        for (int i = 0; i < src.Length; i++)
        {
            src[i] = new Vertex { p = positions[i], n = hasNormals ? normals[i] : Vector3.up,
                uv = uv.Length == positions.Length ? uv[i] : Vector2.zero,
                tangent = hasTangents ? tangents[i] : new Vector4(1, 0, 0, 1), color = colors.Length == positions.Length ? colors[i] : Color.white };
            float z = toWorld.MultiplyPoint3x4(positions[i]).z;
            minZ = Mathf.Min(minZ, z); maxZ = Mathf.Max(maxZ, z);
        }
        if (minZ > CentreZ - 4 || maxZ < CentreZ + 4) throw new InvalidOperationException("Portal centre is outside the original entrance bounds.");
        var verts = new List<Vertex>();
        var sourceIndices = Enumerable.Repeat(-1, src.Length).ToArray();
        var edgeIndices = new Dictionary<long, int>();
        var triangles = Enumerable.Range(0, source.subMeshCount).Select(_ => new List<int>()).ToArray();
        float Distance(Point p) => toWorld.MultiplyPoint3x4(p.vertex.p).z - CentreZ;
        Point Intersection(Point a, Point b)
        {
            float da = Distance(a), db = Distance(b), t = Mathf.Clamp01(da / (da - db));
            if (t < .0000001f) return a;
            if (t > .9999999f) return b;
            var world = toWorld.MultiplyPoint3x4(Vector3.LerpUnclamped(a.vertex.p, b.vertex.p, t)); world.z = CentreZ;
            var v = new Vertex { p = toLocal.MultiplyPoint3x4(world), n = Vector3.LerpUnclamped(a.vertex.n, b.vertex.n, t).normalized,
                uv = Vector2.LerpUnclamped(a.vertex.uv, b.vertex.uv, t), tangent = Vector4.LerpUnclamped(a.vertex.tangent, b.vertex.tangent, t),
                color = Color.LerpUnclamped(a.vertex.color, b.vertex.color, t) };
            long edge = ((long)Math.Min(a.original, b.original) << 32) | (uint)Math.Max(a.original, b.original);
            return new Point(v, -1, edge);
        }
        int Index(Point p)
        {
            if (p.original >= 0 && sourceIndices[p.original] >= 0) return sourceIndices[p.original];
            if (p.original < 0 && edgeIndices.TryGetValue(p.edge, out int found)) return found;
            int index = verts.Count; verts.Add(p.vertex);
            if (p.original >= 0) sourceIndices[p.original] = index; else edgeIndices[p.edge] = index;
            return index;
        }
        for (int sub = 0; sub < triangles.Length; sub++)
        {
            var input = source.GetTriangles(sub);
            for (int i = 0; i < input.Length; i += 3)
            {
                var polygon = new[] { new Point(src[input[i]], input[i]), new Point(src[input[i + 1]], input[i + 1]), new Point(src[input[i + 2]], input[i + 2]) };
                var clipped = new List<Point>(4);
                var previous = polygon[2]; bool wasInside = Distance(previous) >= 0;
                foreach (var current in polygon)
                {
                    bool inside = Distance(current) >= 0;
                    if (inside != wasInside) clipped.Add(Intersection(previous, current));
                    if (inside) clipped.Add(current);
                    previous = current; wasInside = inside;
                }
                for (int j = 1; j + 1 < clipped.Count; j++)
                {
                    if (Vector3.Cross(clipped[j].vertex.p - clipped[0].vertex.p, clipped[j + 1].vertex.p - clipped[0].vertex.p).sqrMagnitude < 1e-14f) continue;
                    triangles[sub].Add(Index(clipped[0])); triangles[sub].Add(Index(clipped[j])); triangles[sub].Add(Index(clipped[j + 1]));
                }
            }
        }
        int halfCount = verts.Count;
        for (int i = 0; i < halfCount; i++)
        {
            Vertex v = verts[i]; var world = toWorld.MultiplyPoint3x4(v.p); world.z = 2 * CentreZ - world.z; v.p = toLocal.MultiplyPoint3x4(world);
            var n = toLocal.transpose.MultiplyVector(v.n); n.z = -n.z; v.n = toWorld.transpose.MultiplyVector(n).normalized;
            var tangent = toWorld.MultiplyVector(new Vector3(v.tangent.x, v.tangent.y, v.tangent.z)); tangent.z = -tangent.z;
            tangent = toLocal.MultiplyVector(tangent).normalized; v.tangent = new Vector4(tangent.x, tangent.y, tangent.z, -v.tangent.w);
            verts.Add(v);
        }
        foreach (var list in triangles)
        {
            int count = list.Count;
            for (int i = 0; i < count; i += 3) { list.Add(list[i] + halfCount); list.Add(list[i + 2] + halfCount); list.Add(list[i + 1] + halfCount); }
        }
        var mesh = new Mesh { name = "CaveEntrance_Symmetric_LeftAuthored", indexFormat = IndexFormat.UInt32, subMeshCount = triangles.Length };
        mesh.SetVertices(verts.Select(v => v.p).ToList()); mesh.SetNormals(verts.Select(v => v.n).ToList());
        mesh.SetUVs(0, verts.Select(v => v.uv).ToList()); mesh.SetColors(verts.Select(v => v.color).ToList()); mesh.SetTangents(verts.Select(v => v.tangent).ToList());
        for (int sub = 0; sub < triangles.Length; sub++) mesh.SetTriangles(triangles[sub], sub, false);
        if (!hasNormals) mesh.RecalculateNormals(); if (!hasTangents) mesh.RecalculateTangents(); mesh.RecalculateBounds();
        EnsureFolder(Folder);
        if (existing) { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; EditorUtility.SetDirty(mesh); }
        else AssetDatabase.CreateAsset(mesh, MeshPath);
        File.WriteAllText(StampPath, signature); AssetDatabase.SaveAssets(); rebuilt = true;
        return mesh;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/'); EnsureFolder(path.Substring(0, slash)); AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }

    public static bool Apply(GameObject mapRoot)
    {
        // Cave_Rock_Entrance_Stylized, Cave_Entrance_Moss, Cave_Entrance_Vines, and Ground_Fairway_Rough_Greens
        // are now directly authored in Blender (build_cave_entrance_reference.py) to match the 4-angle reference 1:1.
        // Do NOT overwrite Cave_Rock_Entrance_Stylized or re-grade Ground_Fairway_Rough_Greens here!
        var filter = FindEntrance(mapRoot.transform); if (!filter) return false;
        bool changed = CaveEntranceShellFitBuilder.Apply(filter);
        if (changed && !EditorApplication.isPlaying) EditorSceneManager.MarkSceneDirty(filter.gameObject.scene);
        return changed;
    }

    // CopySerialized can leave the renderer's native vertex/index buffers stale.
    // Rebuild both buffers while retaining the asset identity used by scene overrides.
    public static void RefreshMeshBuffers(Mesh mesh)
    {
        var p=mesh.vertices;var n=mesh.normals;var t=mesh.tangents;var c=mesh.colors;
        var uv=new List<Vector4>[8];for(int channel=0;channel<8;channel++){uv[channel]=new List<Vector4>();mesh.GetUVs(channel,uv[channel]);}
        var indices=Enumerable.Range(0,mesh.subMeshCount).Select(mesh.GetTriangles).ToArray();
        mesh.Clear(false);mesh.indexFormat=IndexFormat.UInt32;mesh.vertices=p;
        if(n.Length==p.Length)mesh.normals=n;if(t.Length==p.Length)mesh.tangents=t;if(c.Length==p.Length)mesh.colors=c;
        for(int channel=0;channel<8;channel++)if(uv[channel].Count==p.Length)mesh.SetUVs(channel,uv[channel]);
        mesh.subMeshCount=indices.Length;for(int sub=0;sub<indices.Length;sub++)mesh.SetTriangles(indices[sub],sub,false);
        mesh.RecalculateBounds();mesh.UploadMeshData(false);
    }
}

public sealed class CaveEntranceSymmetryImportRefresh : AssetPostprocessor
{
    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (imported.Any(p => p.StartsWith(CaveEntranceSymmetryBuilder.Folder + "/", StringComparison.Ordinal)) || imported.Contains(CaveEntranceSymmetryBuilder.SourcePath)) CaveEntranceSymmetryBuilder.ScheduleRefresh();
    }
}
