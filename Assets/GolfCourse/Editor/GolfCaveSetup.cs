using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class GolfCaveSetup
{
    const string Model = "Assets/GolfCourse/Models/RiverCave.fbx";

    static GameObject Child(Transform parent, string name)
    {
        var existing = parent.Find(name);
        if (existing) return existing.gameObject;
        var child = new GameObject(name);
        child.transform.SetParent(parent, false);
        return child;
    }

    public static void Install(GameObject root)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
        if (importer.materialImportMode != ModelImporterMaterialImportMode.None || importer.importAnimation || !importer.isReadable)
        {
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.isReadable = true;
            importer.SaveAndReimport();
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Model);
        var cave = Child(root.transform, "WestRiverCave");
        foreach (var part in new[] { "Cave_Rock", "Cave_WaterShade", "Cave_Rough_Meadow", "Cave_Rough_Lime", "Cave_Rough_Fern" })
        {
            bool rock = part == "Cave_Rock";
            bool turf = part.StartsWith("Cave_Rough_");
            var source = model.GetComponentsInChildren<MeshFilter>().Single(f => f.name == part);
            var mesh = source.sharedMesh;
            string path = "Assets/GolfCourse/Materials/" + (turf ? part.Substring(5) : part) + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (turf)
            {
                if (!mat) throw new InvalidOperationException("Missing course turf " + path);
            }
            else
            {
                if (!mesh.HasVertexAttribute(VertexAttribute.Color)) throw new InvalidOperationException("Missing CaveTint on " + part);
                var shader = Shader.Find(rock ? "Golf/Cave Stone" : "Golf/Cave Water Shade");
                if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Missing shader for " + part);
                if (!mat) AssetDatabase.CreateAsset(mat = new Material(shader), path);
                if (mat.shader != shader) { mat.shader = shader; EditorUtility.SetDirty(mat); }
            }
            var obj = Child(cave.transform, part);
            obj.transform.localPosition = source.transform.localPosition;
            obj.transform.localRotation = source.transform.localRotation;
            obj.transform.localScale = source.transform.localScale;
            if (!obj.TryGetComponent<MeshFilter>(out var filter)) filter = obj.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            if (!obj.TryGetComponent<MeshRenderer>(out var renderer)) renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = turf ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = turf;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            if (rock || turf)
            {
                if (!obj.TryGetComponent<MeshCollider>(out var collider)) collider = obj.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
            }
        }
    }

    public static void Verify()
    {
        GolfSurfaceImport.Apply();
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        Physics.SyncTransforms();
        var root = GameObject.Find("GolfEnvironment");
        if (!root.GetComponent<GolfEditorSceneBatching>()) throw new InvalidOperationException("Missing batching script");
        var rock = GameObject.Find("Cave_Rock").GetComponent<MeshCollider>();
        Debug.Log("GOLF_CAVE bounds " + rock.bounds);
        var camera = Camera.main;
        camera.orthographic = false;
        camera.fieldOfView = 65;
        void View(string file, Vector3 eye, Vector3 target)
        {
            camera.transform.position = eye;
            camera.transform.LookAt(target);
            GolfSurfaceImport.Capture(camera, "cave-" + file + ".png", 1344, 720);
        }
        View("bridge",new Vector3(-58.55f,6.65f,21.35f),new Vector3(-72,7.95f,25));
        View("entrance",new Vector3(-63,4.9f,22),new Vector3(-75,6.35f,26));
        View("inside",new Vector3(-77,4.55f,26.8f),new Vector3(-99,4,29));
        View("deep",new Vector3(-94,4.1f,29),new Vector3(-101,4,28));
        View("exit",new Vector3(-84,4.15f,28),new Vector3(-64,5,22));
        View("rear",new Vector3(-122,21,37),new Vector3(-103,7,28));
        View("turf",new Vector3(-80,23,44),new Vector3(-89,14,25));
        View("cross",new Vector3(-82,18.3f,40),new Vector3(-87,14,18));
        View("tree",new Vector3(-51,12.6f,100),new Vector3(-44.2f,10.4f,106.8f));
        View("pine",new Vector3(-26,12,115),new Vector3(-26,11,127));
        var delta = GameObject.Find("Tree_053").transform.position - GameObject.Find("Rock_Boulder_024").transform.position;
        if (new Vector2(delta.x, delta.z).magnitude < 7) throw new InvalidOperationException("Pine too close to boulder");
        var ground = GameObject.Find("Ground_Fairway_Rough_Greens").GetComponent<MeshCollider>();
        var tree = GameObject.Find("Tree_066").GetComponent<MeshFilter>();
        var points = tree.sharedMesh.vertices.Select(v => tree.transform.TransformPoint(v)).ToArray();
        float low = points.Min(v => v.y);
        foreach (var v in points.Where(v => v.y <= low + .16f))
            if (!ground.Raycast(new Ray(v + Vector3.up*10, Vector3.down), out var soil, 20) || soil.point.y < v.y - .005f)
                throw new InvalidOperationException("Floating root at " + v);
        var grass = rock.transform.parent.GetComponentsInChildren<MeshCollider>().Where(c=>c.name.StartsWith("Cave_Rough_")).ToArray();
        for (int x = -105; x >= -110; x--)
            for (int z = 21; z <= 34; z++)
                if (!grass.Any(c=>c.Raycast(new Ray(new Vector3(x,35,z), Vector3.down), out var roof, 32) && roof.point.y >= 5))
                    throw new InvalidOperationException($"Missing cave back at {x}, {z}");
        foreach(var b in GameObject.Find("GolfPerimeterFence").GetComponentsInChildren<BoxCollider>())
            if (b.bounds.max.y < 34.9f) throw new InvalidOperationException(b.name);
        View("submerged",new Vector3(-94,2.55f,29),new Vector3(-101,2,28));
        if (!rock.Raycast(new Ray(new Vector3(-75,4.3f,28),Vector3.left),out var hit,32) || hit.point.x > -99)
            throw new InvalidOperationException("Cave passage or end wall collision " + hit.point);
        GolfLayoutSetup.ValidateGeometry(root);
        GolfBoundarySetup.Validate();
        Debug.Log("GOLF_CAVE_VERIFIED");
    }

    public static void VerifyAndPlay()
    {
        Verify();
        SessionState.SetBool("GolfBoundary.VerifyRequested", true);
        SessionState.SetBool("GolfPlayer.VerifyRequested", true);
        EditorApplication.EnterPlaymode();
    }
}
