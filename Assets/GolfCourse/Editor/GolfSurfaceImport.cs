using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Import corrected Blender surfaces while retaining configured scenery and materials.</summary>
[InitializeOnLoad]
public static class GolfSurfaceImport
{
    const string Model = "Assets/GolfCourse/Models/GolfEnvironment.fbx";
    const string Prefab = "Assets/GolfCourse/Prefabs/GolfEnvironment.prefab";
    static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/Previews"));
    static double nextCheck;
    static GolfSurfaceImport()
    {
        if (Application.dataPath.Replace('\\','/').Contains("/No Golf Balls Left/Assets"))
            EditorApplication.update += CheckRequest;
    }
    static void CheckRequest()
    {
        if (EditorApplication.timeSinceStartup < nextCheck) return;
        nextCheck = EditorApplication.timeSinceStartup + 1;
        string request = Path.Combine(Folder, "surface-import-request.txt");
        if (!File.Exists(request) || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(request);
        try { Apply(); }
        catch (Exception error) { File.WriteAllText(Path.Combine(Folder,"surface-import-error.txt"),error.ToString()); Debug.LogException(error); }
    }
    [MenuItem("Golf Course/Import Corrected Blender Surfaces")]
    public static void Apply()
    {
        AssetDatabase.ImportAsset(Model, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        var sources = model.GetComponentsInChildren<MeshFilter>(true).ToDictionary(f=>f.name);
        var root = PrefabUtility.LoadPrefabContents(Prefab);
        int rebound = 0;
        try
        {
            GolfCaveSetup.Install(root);
            GolfBoundarySetup.SecurePerimeter(root);
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name.StartsWith("Tree_") && sources.TryGetValue(filter.name, out var tree))
                    filter.transform.localPosition = tree.transform.localPosition;
                bool corrected = filter.name == "Ground_Fairway_Rough_Greens" || filter.name == "Paths_And_Fences" || filter.name.StartsWith("Bunker_")
                    || filter.name == "Backdrop_Continuous_Terrain" || filter.name == "Backdrop_Distant_Valley_Floor";
                if (!corrected && filter.sharedMesh != null) continue;
                if (!sources.TryGetValue(filter.name,out var source) || !source.sharedMesh) throw new InvalidOperationException("Missing Blender mesh " + filter.name);
                var mesh = source.sharedMesh;
                filter.sharedMesh = mesh;
                var collider = filter.GetComponent<MeshCollider>();
                if (collider != null) collider.sharedMesh = mesh;
                rebound++;
            }
            if (root.GetComponentsInChildren<MeshFilter>(true).Any(f=>f.sharedMesh == null)) throw new InvalidOperationException("A scenery mesh is missing.");
            PrefabUtility.SaveAsPrefabAsset(root, Prefab, out bool saved);
            if (!saved) throw new InvalidOperationException("Failed to save " + Prefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
        File.WriteAllText(Path.Combine(Folder,Application.isBatchMode?"surface-import-clone.txt":"surface-import-main.txt"),
            $"Corrected Blender FBX imported; {rebound} mesh/collision references updated; configured materials retained.\n");
        Debug.Log("GOLF_SURFACES_IMPORTED " + rebound);
    }
    public static void Verify()
    {
        Apply();
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity",OpenSceneMode.Single);
        Physics.SyncTransforms();
        var ground = GameObject.Find("Ground_Fairway_Rough_Greens").GetComponent<MeshFilter>();
        var path = GameObject.Find("Paths_And_Fences").GetComponent<MeshFilter>();
        var groundCollider = ground.GetComponent<MeshCollider>(); var pathCollider = path.GetComponent<MeshCollider>();
        if (groundCollider.sharedMesh != ground.sharedMesh || pathCollider.sharedMesh != path.sharedMesh) throw new InvalidOperationException("Surface collision is stale.");
        var groundPoints = new HashSet<Vector3Int>(ground.sharedMesh.vertices.Select(v=>Key(ground.transform.TransformPoint(v))));
        int seam = path.sharedMesh.vertices.Select(v=>Key(path.transform.TransformPoint(v))).Distinct().Count(groundPoints.Contains);
        if (seam < 100) throw new InvalidOperationException("Path seam is not joined to terrain.");
        var vertices = path.sharedMesh.vertices; var triangles = path.sharedMesh.triangles;
        int checkedFaces = 0;
        for (int i=0;i<triangles.Length;i+=3)
        {
            var local = (vertices[triangles[i]]+vertices[triangles[i+1]]+vertices[triangles[i+2]])/3;
            var p = path.transform.TransformPoint(local); var ray = new Ray(p+Vector3.up*20,Vector3.down);
            if (!pathCollider.Raycast(ray,out var hit,40) || Mathf.Abs(hit.point.y-p.y)>.002f) throw new InvalidOperationException("Path collision gap at " + p);
            if (groundCollider.Raycast(ray,out var under,40) && Mathf.Abs(under.point.y-p.y)<.02f) throw new InvalidOperationException("Overlapping ground/path faces at " + p);
            checkedFaces++;
        }
        var a = GameObject.Find("Bunker_03_Sculpted_Sand").GetComponent<Renderer>().bounds;
        var b = GameObject.Find("Bunker_05_Sculpted_Sand").GetComponent<Renderer>().bounds;
        if (a.Intersects(b)) throw new InvalidOperationException("Bunker bounds still overlap.");
        File.WriteAllText(Path.Combine(Folder,"surface-import-validation.txt"),$"Unity FBX and prefab: passed\nShared ground/path seam positions: {seam}\nPath collision and absent overlapping ground: {checkedFaces} triangles passed\nBunkers 03 and 05: separated bounds passed\n");
        var camera = Camera.main; var position = camera.transform.position; var rotation = camera.transform.rotation;
        float fov = camera.fieldOfView; bool orthographic = camera.orthographic;
        camera.orthographic = false; camera.fieldOfView = 68;
        camera.transform.position = new Vector3(-56,8.2f,87); camera.transform.LookAt(new Vector3(-66,10,104));
        Capture(camera,"shop-path-seam-unity.png");
        camera.transform.position = new Vector3(-32,65,35); camera.transform.LookAt(new Vector3(-44,3,71));
        Capture(camera,"bunkers-separated-unity.png");
        camera.transform.SetPositionAndRotation(position,rotation); camera.fieldOfView=fov; camera.orthographic=orthographic;
        Debug.Log("GOLF_SURFACE_IMPORT_VALIDATED");
    }
    static Vector3Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x*10000),Mathf.RoundToInt(p.y*10000),Mathf.RoundToInt(p.z*10000));
    public static void VerifySmoothAndClean()
    {
        Verify();
        var root = GameObject.Find("GolfEnvironment");
        GolfLayoutSetup.ValidateGeometry(root);
        var ground = GameObject.Find("Ground_Fairway_Rough_Greens").GetComponent<MeshFilter>();
        var path = GameObject.Find("Paths_And_Fences").GetComponent<MeshFilter>();
        var vertexNormals = ground.sharedMesh.normals; var pathNormals = path.sharedMesh.normals;
        var groundByPosition = new Dictionary<Vector3Int,Vector3>();
        var groundVertices = ground.sharedMesh.vertices;
        for (int i=0;i<groundVertices.Length;i++) groundByPosition[Key(ground.transform.TransformPoint(groundVertices[i]))] = ground.transform.TransformDirection(vertexNormals[i]).normalized;
        float maximumAngle = 0; int seamChecks = 0;
        var pathVertices = path.sharedMesh.vertices;
        for (int i=0;i<pathVertices.Length;i++)
            if (groundByPosition.TryGetValue(Key(path.transform.TransformPoint(pathVertices[i])),out var normal))
            {
                maximumAngle = Mathf.Max(maximumAngle,Vector3.Angle(normal,path.transform.TransformDirection(pathNormals[i]).normalized)); seamChecks++;
            }
        if (maximumAngle > .2f || seamChecks < 100) throw new InvalidOperationException("Terrain/path smooth normals do not match: " + maximumAngle);
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
        var ao = renderer.rendererFeatures.First(f=>f.GetType().Name=="ScreenSpaceAmbientOcclusion");
        var camera = Camera.main; var position = camera.transform.position; var rotation = camera.transform.rotation; float fov = camera.fieldOfView;
        var shrub = root.GetComponentsInChildren<MeshRenderer>().First(r=>r.name=="GolfStore_Building");
        var center = shrub.bounds.center;
        camera.fieldOfView=65; camera.transform.position=center+new Vector3(1.8f,1.4f,-2.2f); camera.transform.LookAt(center+new Vector3(0,-.25f,.2f));
        ao.SetActive(true); Capture(camera,"contact-noise-before-unity.png");
        ao.SetActive(false); Capture(camera,"contact-noise-clean-unity.png");
        EditorUtility.SetDirty(ao); EditorUtility.SetDirty(renderer); AssetDatabase.SaveAssets();
        Physics.Raycast(new Ray(new Vector3(-36,200,8),Vector3.down),out var bank,300);
        camera.transform.position=bank.point+Vector3.up*1.7f; camera.transform.LookAt(new Vector3(-19,4.3f,31));
        Capture(camera,"river-smooth-transitions-unity.png");
        camera.transform.position=new Vector3(28,10,-100); camera.transform.LookAt(new Vector3(0,5,105));
        Capture(camera,"course-smooth-transitions-unity.png");
        camera.transform.SetPositionAndRotation(position,rotation); camera.fieldOfView=fov;
        File.WriteAllText(Path.Combine(Folder,"smooth-clean-validation.txt"),$"Blender smooth normals imported\nShared terrain/path normal samples: {seamChecks}; max angle {maximumAngle:F4} degrees\nOriginal collision geometry and shoreline/river depth: passed\nScreen-space ambient occlusion: disabled after matched-camera noise comparison\nNo added terrain triangles or moved vertices\n");
        Debug.Log("GOLF_SMOOTH_AND_CLEAN_VALIDATED");
    }
    public static void VerifyFairwayEdge()
    {
        Verify();
        GolfLayoutSetup.ValidateGeometry(GameObject.Find("GolfEnvironment"));
        var camera=Camera.main; var position=camera.transform.position; var rotation=camera.transform.rotation;
        bool ortho=camera.orthographic; float size=camera.orthographicSize; float fov=camera.fieldOfView;
        camera.orthographic=true; camera.orthographicSize=101;
        camera.transform.position=new Vector3(77,220,-28); camera.transform.LookAt(new Vector3(77,0,-28),Vector3.forward);
        Capture(camera,"east-fairway-smooth-top-unity.png",900,1400);
        camera.orthographic=false; camera.fieldOfView=58;
        camera.transform.position=new Vector3(131,80,-123); camera.transform.LookAt(new Vector3(76,6,-30));
        Capture(camera,"east-fairway-smooth-unity.png");
        camera.transform.SetPositionAndRotation(position,rotation);camera.orthographic=ortho;camera.orthographicSize=size;camera.fieldOfView=fov;
        File.WriteAllText(Path.Combine(Folder,"east-fairway-unity-validation.txt"),"Corrected fairway boundary imported\nPath seams and collision: passed\nBunkers remain separated\nRiver depth, shore contact and bridge clearances: passed\n");
        Debug.Log("GOLF_FAIRWAY_EDGE_VALIDATED");
    }
    internal static void Capture(Camera camera,string file,int width=1400,int height=900)
    {
        var target = new RenderTexture(width,height,24); target.Create();
        var texture = new Texture2D(width,height,TextureFormat.RGB24,false);
        var previous = RenderTexture.active; bool async = ShaderUtil.allowAsyncCompilation;
        try
        {
            ShaderUtil.allowAsyncCompilation=false;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination=target };
            RenderPipeline.SubmitRenderRequest(camera,request); RenderPipeline.SubmitRenderRequest(camera,request);
            RenderTexture.active=target; texture.ReadPixels(new Rect(0,0,width,height),0,0); texture.Apply();
            File.WriteAllBytes(Path.Combine(Folder,file),texture.EncodeToPNG());
        }
        finally { ShaderUtil.allowAsyncCompilation=async; RenderTexture.active=previous; target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(texture); }
    }
}
