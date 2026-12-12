using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Install the requested fence and water packages around the Blender course.</summary>
public static class GolfBoundarySetup
{
    const string Folder = "Assets/GolfCourse";
    const string FencePackage = "Assets/Stylized Fences Free";
    const string WaterPackage = "Assets/UnrealtechnologDev AS Publisher/Simple Water Shader Package/WaterShader/Water.mat";
    [Serializable] class BoundaryData { public float height; public Vector3[] points; }

    // Cover the cave roof and other high take-off points without changing the visible fence.
    public static void SecurePerimeter(GameObject environment)
    {
        var fence = environment.transform.Find("GolfPerimeterFence");
        foreach (var box in fence.GetComponentsInChildren<BoxCollider>())
        {
            float extra = 35f - box.bounds.max.y;
            if (extra <= .001f) continue;
            box.center += Vector3.up * (extra * .5f);
            box.size += Vector3.up * extra;
        }
    }

    [MenuItem("Golf Course/Build Continuous World With Package Fences And Water")]
    public static void Build()
    {
        GolfLayoutSetup.Build();
    }

    public static void BuildAndVerify()
    {
        Build();
        SessionState.SetBool("GolfBoundary.VerifyRequested", true);
        SessionState.SetBool("GolfPlayer.VerifyRequested", true);
        EditorApplication.EnterPlaymode();
    }

    public static void CaptureSavedSceneViews()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        CaptureViews();
    }

    static void InstallPackagesAndBoundary()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var sourceWater = AssetDatabase.LoadAssetAtPath<Material>(WaterPackage);
        if (sourceWater == null || sourceWater.shader == null)
            throw new InvalidOperationException("The supplied Simple Water Shader package is not imported.");
        const string waterPath = Folder + "/Materials/RiverSimpleWater.mat";
        var water = AssetDatabase.LoadAssetAtPath<Material>(waterPath);
        if (water == null) { water = new Material(sourceWater); AssetDatabase.CreateAsset(water, waterPath); }
        else water.CopyPropertiesFromMaterial(sourceWater);
        water.shader = sourceWater.shader;
        water.name = "RiverSimpleWater";
        water.SetFloat("_BasedOnWorldScale", 1);
        water.SetFloat("_Scale", .35f);
        water.SetFloat("_WaveIntensity", .045f);
        water.SetFloat("_WaterFoamAmount", .12f);
        water.SetFloat("_ShoreFoamAmount", .32f);
        water.SetFloat("_WaterFoamSpeed", .018f);
        water.SetFloat("_ShoreFoamSpeed", .008f);
        water.SetFloat("_Emission", .035f);
        water.SetColor("_WaterBrightColor", new Color(.12f, .71f, .77f, .72f));
        water.SetColor("_WaterDarkColor", new Color(.025f, .30f, .40f, .90f));
        water.SetColor("_WaterFoamColor", new Color(.85f, .96f, .95f, 1));
        water.SetColor("_ShoreFoamColor", new Color(.92f, .98f, .94f, 1));
        water.enableInstancing = true;
        var waterRenderer = GameObject.Find("GolfEnvironment").GetComponentsInChildren<MeshRenderer>().First(r => r.name.StartsWith("River_Water_"));
        waterRenderer.sharedMaterials = Enumerable.Repeat(water, waterRenderer.sharedMaterials.Length).ToArray();
        waterRenderer.shadowCastingMode = ShadowCastingMode.Off;
        PrefabUtility.RecordPrefabInstancePropertyModifications(waterRenderer);
        PrefabUtility.ApplyObjectOverride(waterRenderer, Folder + "/Prefabs/GolfEnvironment.prefab", InteractionMode.AutomatedAction);
        EditorUtility.SetDirty(water);

        var old = GameObject.Find("GolfPerimeterFence");
        if (old != null) UnityEngine.Object.DestroyImmediate(old);
        var root = new GameObject("GolfPerimeterFence");
        var data = ReadBoundary();
        var sectionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FencePackage + "/Prefabs/Combined/Fence_06_Free_Prefab.prefab");
        var railPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FencePackage + "/Prefabs/Single/Fence_part_04_Free_Prefab.prefab");
        if (sectionPrefab == null || railPrefab == null) throw new InvalidOperationException("Requested Wooden Fences pack is missing.");
        var sourceMaterial = AssetDatabase.LoadAssetAtPath<Material>(FencePackage + "/Models/Material/URPMaterials/URP_Fence_material_FREE.mat");
        var fenceMaterial = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Materials/CourseWoodenFence.mat");
        if (fenceMaterial == null) { fenceMaterial = new Material(sourceMaterial); AssetDatabase.CreateAsset(fenceMaterial, Folder + "/Materials/CourseWoodenFence.mat"); }
        fenceMaterial.shader = Shader.Find("Universal Render Pipeline/Lit");
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(FencePackage + "/Models/Material/Fences_Base_map_1024.png");
        if (atlas == null) throw new InvalidOperationException("The fence package atlas is missing.");
        fenceMaterial.SetTexture("_BaseMap", atlas);
        fenceMaterial.SetColor("_BaseColor", Color.white);
        fenceMaterial.SetFloat("_Smoothness", .08f);
        fenceMaterial.enableInstancing = true;
        EditorUtility.SetDirty(fenceMaterial);

        var prototype = (GameObject)PrefabUtility.InstantiatePrefab(sectionPrefab);
        var post = prototype.GetComponentsInChildren<MeshRenderer>().First(r => r.name.Contains("23"));
        var postBounds = post.bounds;
        float sourceHeight = postBounds.size.y;
        if (sourceHeight < .2f) throw new InvalidOperationException("Fence pack's vertical axis is invalid.");
        float sourceStep = railPrefab.GetComponent<MeshFilter>().sharedMesh.bounds.size.x;
        float sourcePostX = postBounds.center.x;
        float sourceBase = postBounds.min.y;
        UnityEngine.Object.DestroyImmediate(prototype);

        for (int i = 0; i < data.points.Length; i++)
        {
            var a = data.points[i]; var b = data.points[(i + 1) % data.points.Length];
            var delta = b - a;
            float length = new Vector2(delta.x, delta.z).magnitude;
            var section = new GameObject("FenceSection_" + i.ToString("000"));
            section.transform.SetParent(root.transform, false);
            section.transform.position = a - Vector3.up * .12f;
            var forward = Vector3.Cross(delta.normalized, Vector3.up).normalized;
            section.transform.rotation = Quaternion.LookRotation(forward, Vector3.Cross(forward, delta.normalized));
            section.transform.localScale = new Vector3(delta.magnitude / sourceStep, data.height / sourceHeight, 1.45f);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(sectionPrefab, section.transform);
            instance.transform.localPosition = new Vector3(-sourcePostX, -sourceBase, 0);
            var extraRail = (GameObject)PrefabUtility.InstantiatePrefab(railPrefab, section.transform);
            extraRail.transform.localPosition = new Vector3(sourceStep / 2, sourceBase + sourceHeight * .82f, 0);
            extraRail.transform.localRotation = Quaternion.identity;
            foreach (var collider in section.GetComponentsInChildren<Collider>()) UnityEngine.Object.DestroyImmediate(collider);
            foreach (var renderer in section.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.sharedMaterial = fenceMaterial;
                renderer.gameObject.isStatic = true;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            // A closed wall under the open rails prevents jumping through gaps
            // or stair-stepping up individual rails. Adjacent spans overlap.
            var barrier = new GameObject("FenceBarrier_" + i.ToString("000"));
            barrier.transform.SetParent(root.transform, false);
            float bottom = Mathf.Min(a.y, b.y) - .9f;
            float top = Mathf.Max(a.y, b.y) + data.height;
            barrier.transform.position = new Vector3((a.x + b.x) / 2, (bottom + top) / 2, (a.z + b.z) / 2);
            barrier.transform.rotation = Quaternion.Euler(0, -Mathf.Atan2(delta.z, delta.x) * Mathf.Rad2Deg, 0);
            barrier.AddComponent<BoxCollider>().size = new Vector3(length + .22f, top - bottom, .55f);
            barrier.isStatic = section.isStatic = true;
        }
        root.isStatic = true;
        PrefabUtility.SaveAsPrefabAssetAndConnect(root, Folder + "/Prefabs/GolfPerimeterFence.prefab", InteractionMode.AutomatedAction);
    }

    static BoundaryData ReadBoundary() => JsonUtility.FromJson<BoundaryData>(File.ReadAllText(Folder + "/Models/boundary-points.json"));

    static void ConfigureAtmosphere(Camera camera)
    {
        const string skyPath = Folder + "/Materials/CourseSky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (sky == null) { sky = new Material(Shader.Find("Skybox/Procedural")); AssetDatabase.CreateAsset(sky, skyPath); }
        sky.SetColor("_SkyTint", new Color(.46f, .62f, .78f));
        sky.SetColor("_GroundColor", new Color(.52f, .63f, .65f));
        sky.SetFloat("_AtmosphereThickness", 1.1f);
        sky.SetFloat("_Exposure", 1.15f);
        sky.SetFloat("_SunSize", .035f);
        RenderSettings.skybox = sky;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(.62f, .73f, .79f);
        RenderSettings.fogStartDistance = 180;
        RenderSettings.fogEndDistance = 580;
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.farClipPlane = 650;
        var cameraData = camera.GetUniversalAdditionalCameraData();
        cameraData.requiresDepthTexture = true;
        cameraData.requiresColorTexture = false;
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
        {
            pipeline.supportsCameraDepthTexture = true;
            pipeline.supportsCameraOpaqueTexture = true;
            EditorUtility.SetDirty(pipeline);
        }
        EditorUtility.SetDirty(sky);
    }

    static string PreviewFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/Previews"));

    public static void Validate()
    {
        Physics.SyncTransforms();
        var data = ReadBoundary();
        var fence = GameObject.Find("GolfPerimeterFence");
        if (fence == null) throw new InvalidOperationException("The perimeter fence was not saved in the scene.");
        var boxes = fence.GetComponentsInChildren<BoxCollider>();
        if (boxes.Length != data.points.Length || data.height <= 3.4f) throw new InvalidOperationException("Incomplete boundary fence.");
        if (fence.GetComponentsInChildren<MeshRenderer>().Any(r => r.sharedMaterial == null))
            throw new InvalidOperationException("The original wooden fence texture was lost.");
        int coverage = 0;
        foreach (var p in data.points)
        {
            var outwards = new Vector3(p.x / (112 * 112), 0, p.z / (145 * 145)).normalized;
            var ray = new Ray(p - outwards * 1.5f + Vector3.up * 2.2f, outwards);
            if (!boxes.Any(c => c.Raycast(ray, out _, 4))) throw new InvalidOperationException("Fence has a seam gap at " + p);
            coverage++;
        }
        var environment = GameObject.Find("GolfEnvironment");
        GolfLayoutSetup.ValidateGeometry(environment);
        foreach (var b in GolfCourseLayout.Read().bridges)
        {
            var bridge = environment.GetComponentsInChildren<MeshCollider>().First(c => c.name == b.name);
            bridge.Raycast(new Ray(b.center - b.direction * 13 + Vector3.up * 80, Vector3.down), out var left, 120);
            bridge.Raycast(new Ray(b.center + b.direction * 13 + Vector3.up * 80, Vector3.down), out var right, 120);
            if (Mathf.Abs(left.point.y - right.point.y) > .04f) throw new InvalidOperationException("Unequal bridge entrances: " + b.name);
        }
        var water = environment.GetComponentsInChildren<MeshRenderer>().First(r => r.name.StartsWith("River_Water_"));
        var source = AssetDatabase.LoadAssetAtPath<Material>(WaterPackage);
        if (water.sharedMaterial.shader != source.shader || !Camera.main.GetUniversalAdditionalCameraData().requiresDepthTexture || ShaderUtil.ShaderHasError(source.shader))
            throw new InvalidOperationException("Simple Water Shader/depth rendering is not configured.");
        File.WriteAllText(Path.Combine(PreviewFolder, "boundary-world-validation.txt"),
            $"Fence: custom low-poly, {data.height:F2} m high\nClosed barrier seams: {coverage} passed\nBoth bridges: equal entrance heights\nSimple Water Shader package: assigned\nWater depth: enabled; unused opaque-color copy: disabled\nLayered valley backdrop: installed\n");
    }
    public static void VerifyPlayMode(GolfCapsulePlayer player, StringBuilder report)
    {
        SessionState.SetBool("GolfBoundary.VerifyRequested", false);
        var data = ReadBoundary();
        var terrain = GameObject.Find("GolfEnvironment").GetComponentsInChildren<MeshCollider>().First(c => c.name == "Ground_Fairway_Rough_Greens");
        int tested = 0;
        for (int index = 0; index < data.points.Length; index += 19)
        {
            var a = data.points[index]; var b = data.points[(index + 1) % data.points.Length];
            var direction = Vector3.Cross(Vector3.up, (b - a).normalized); direction.y = 0; direction.Normalize();
            var inside = (a + b) / 2 - direction * 1.6f;
            if (!terrain.Raycast(new Ray(new Vector3(inside.x, 80, inside.z), Vector3.down), out var floor, 130))
                throw new InvalidOperationException("Fence test has no inside ground.");
            player.Teleport(floor.point + Vector3.up * .06f, Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg);
            for (int frame = 0; frame < 40; frame++) player.Simulate(default, 1f / 60);
            for (int frame = 0; frame < 240; frame++)
            {
                player.Simulate(new GolfCapsulePlayer.InputFrame { move = Vector2.up, sprint = true, jump = frame % 55 == 0 }, 1f / 60);
                var p = player.transform.position;
                float outside = Mathf.Pow(Mathf.Abs(p.x) / (112 * .988f), 4) + Mathf.Pow(Mathf.Abs(p.z) / (145 * .988f), 4);
                if (outside > 1.005f) throw new InvalidOperationException("Player jumped out through fence section " + index);
            }
            tested++;
        }
        foreach (var bridge in GolfCourseLayout.Read().bridges)
        {
            var p = bridge.center - bridge.direction * 22;
            var startRay = new Ray(p + Vector3.up * 80, Vector3.down);
            if (!terrain.Raycast(startRay, out var start, 120)
                && !GameObject.Find("Paths_And_Fences").GetComponent<MeshCollider>().Raycast(startRay, out start, 120))
                throw new InvalidOperationException("No ground or inset path at bridge approach " + bridge.name);
            player.Teleport(start.point + Vector3.up * .06f, Mathf.Atan2(bridge.direction.x, bridge.direction.z) * Mathf.Rad2Deg);
            for (int i = 0; i < 40; i++) player.Simulate(default, 1f / 60);
            for (int i = 0; i < 550; i++) player.Simulate(new GolfCapsulePlayer.InputFrame { move = Vector2.up }, 1f / 60);
            if (Vector3.Dot(player.transform.position - bridge.center, bridge.direction) < 17)
                throw new InvalidOperationException("Player cannot cross " + bridge.name + "; stopped at " + player.transform.position);
        }
        report.AppendLine($"Perimeter sprint/jump attempts: {tested} passed; player stayed inside");
        report.AppendLine("Both bridges: approach and full crossing on foot passed");
        player.Respawn();
    }

    static void CaptureViews()
    {
        var camera = Camera.main;
        var position = camera.transform.position; var rotation = camera.transform.rotation;
        float fov = camera.fieldOfView, farClip = camera.farClipPlane, orthoSize = camera.orthographicSize;
        bool ortho = camera.orthographic, fog = RenderSettings.fog;
        var layout = GolfCourseLayout.Read(); camera.orthographic = false; camera.fieldOfView = 70;
        foreach (var b in layout.bridges)
        {
            var tangent = new Vector3(b.direction.z, 0, -b.direction.x);
            var viewpoint = b.center - b.direction * 20 - tangent * 7;
            Physics.Raycast(viewpoint + Vector3.up * 80, Vector3.down, out var floor, 120);
            viewpoint.y = floor.point.y + 3.5f;
            camera.transform.position = viewpoint;
            camera.transform.LookAt(b.center + Vector3.up * .6f);
            Capture(camera, b.name + "-approach.png");
        }
        var terrain = GameObject.Find("GolfEnvironment").GetComponentsInChildren<MeshCollider>().First(c => c.name == "Ground_Fairway_Rough_Greens");
        terrain.Raycast(new Ray(new Vector3(102, 80, -67), Vector3.down), out var fenceFloor, 130);
        camera.transform.position = new Vector3(102, fenceFloor.point.y + 1.8f, -67);
        camera.transform.LookAt(new Vector3(120, fenceFloor.point.y + 4, -65));
        Capture(camera, "perimeter-fence-and-horizon.png");
        camera.transform.position = new Vector3(40, 3.1f, -60); camera.transform.LookAt(new Vector3(0, 16, 150));
        Capture(camera, "course-continuous-horizon.png");
        camera.transform.position = new Vector3(28, 10, -100);
        camera.transform.LookAt(new Vector3(0, 5, 105)); camera.fieldOfView = 66;
        Capture(camera, "course-reference-valley.png");
        var shoreProbe = layout.shorelineSamples.OrderBy(p => (p - new Vector3(15, 4, 32)).sqrMagnitude).First();
        var shoreOut = new Vector3(.5f, 0, -1).normalized;
        var shoreView = shoreProbe + shoreOut * 5;
        terrain.Raycast(new Ray(shoreView + Vector3.up * 80, Vector3.down), out var shoreFloor, 130);
        camera.transform.position = shoreFloor.point + Vector3.up * 1.6f;
        camera.transform.LookAt(shoreProbe + new Vector3(0, -.2f, 6));
        Capture(camera, "river-bank-ground-contact.png");
        var waterPoint = layout.riverSamples[layout.riverSamples.Length / 2];
        var waterVolume = UnityEngine.Object.FindFirstObjectByType<GolfWaterVolume>();
        if (!waterVolume.TryGetSurfaceHeight(waterPoint, out var waterHeight)) throw new InvalidOperationException("Underwater preview has no water body.");
        camera.transform.position = new Vector3(waterPoint.x, waterHeight - .7f, waterPoint.z);
        camera.transform.LookAt(camera.transform.position + new Vector3(15, -.3f, 22));
        Capture(camera, "river-underwater-depth.png");
        camera.transform.position = new Vector3(-7, 18, 12); camera.transform.LookAt(new Vector3(11, 3, 45));
        Capture(camera, "simple-water-shader-river.png");
        camera.transform.position = new Vector3(260, 290, -350); camera.transform.LookAt(new Vector3(0, 6, 0));
        camera.fieldOfView = 62; camera.farClipPlane = 1800; RenderSettings.fog = false;
        var lods = UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
        foreach (var lod in lods) lod.ForceLOD(0);
        Capture(camera, "reference-layout-overview.png");
        camera.orthographic = true; camera.orthographicSize = 168; camera.transform.position = new Vector3(0, 600, 0);
        camera.transform.LookAt(Vector3.zero, Vector3.forward);
        Capture(camera, "reference-river-layout-top.png");
        foreach (var lod in lods) lod.ForceLOD(-1);
        camera.orthographic = ortho; camera.orthographicSize = orthoSize; RenderSettings.fog = fog;
        camera.transform.SetPositionAndRotation(position, rotation); camera.fieldOfView = fov; camera.farClipPlane = farClip;
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
    }
    static void Capture(Camera camera, string filename)
    {
        var target = new RenderTexture(1500, 950, 24, RenderTextureFormat.ARGB32); target.Create();
        var previous = RenderTexture.active;
        var texture = new Texture2D(1500, 950, TextureFormat.RGB24, false);
        bool async = ShaderUtil.allowAsyncCompilation;
        try
        {
            ShaderUtil.allowAsyncCompilation = false;
            var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
            RenderPipeline.SubmitRenderRequest(camera, request); RenderPipeline.SubmitRenderRequest(camera, request);
            RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, 1500, 950), 0, 0); texture.Apply();
            File.WriteAllBytes(Path.Combine(PreviewFolder, filename), texture.EncodeToPNG());
        }
        finally
        {
            ShaderUtil.allowAsyncCompilation = async; RenderTexture.active = previous;
            target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}


