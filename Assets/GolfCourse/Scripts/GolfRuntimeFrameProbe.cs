using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Only runs in the separate performance build with its explicit flag.</summary>
public sealed class GolfRuntimeFrameProbe : MonoBehaviour
{
    public ScriptableRendererData rendererData;
    [Serializable] public class Stats { public double median, p95, max; }
    [Serializable] public class Phase
    {
        public string name; public int frames, renders;
        public Stats frameMs, mainMs, playerMs, gpuMs, gcBytes, drawCalls, triangles;
    }
    [Serializable] public class Report
    {
        public string device, api, resolution; public bool frameTimingEnabled;
        public long graphicsMemoryMB, managedMemoryMB;
        public Phase[] phases;
    }
    string output;
    Camera camera;
    GolfCapsulePlayer player;
    GolfWaterVolume water;
    MeshRenderer[] trees, waterMeshes;
    UniversalAdditionalCameraData cameraData;
    UniversalRenderPipelineAsset pipeline;
    Light sun;
    LightShadows originalShadows;
    bool originalPost;
    float originalShadowDistance;
    bool[] originalFeatures;
    RenderTexture target;
    UniversalRenderPipeline.SingleCameraRequest renderRequest;
    ProfilerRecorder mainRecorder, playerRecorder, gcRecorder, drawRecorder, triangleRecorder;
    readonly List<Phase> results = new();
    readonly List<double> frame = new(), main = new(), loops = new(), gpu = new(), gc = new(), draws = new(), tris = new();
    readonly FrameTiming[] timings = new FrameTiming[1];
    int phase = -1, tick, renders;
    float phaseTime;
    readonly string[] phases = { "baseline_valley", "baseline_shop", "baseline_river", "no_ssao_valley", "no_shadows_valley", "no_trees_valley", "no_post_valley", "low_shadow_ssao_valley", "baseline_repeat_valley" };

    void Awake()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-golf-runtime-report");
        if (index < 0 || index + 1 >= args.Length) { enabled = false; return; }
        output = args[index + 1];
        Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        camera = Camera.main; cameraData = camera.GetUniversalAdditionalCameraData();
        player = FindFirstObjectByType<GolfCapsulePlayer>(); player.enabled = false; player.CaptureMouse(false);
        water = FindFirstObjectByType<GolfWaterVolume>();
        var all = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        trees = all.Where(r => r.name.StartsWith("Tree_") || r.name.StartsWith("Backdrop_NearPine_") || r.name.StartsWith("DistantForestCards_")).ToArray();
        waterMeshes = all.Where(r => r.name.StartsWith("River_Water_") || r.name.StartsWith("River_Volume_")).ToArray();
        sun = RenderSettings.sun; originalShadows = sun.shadows; originalPost = cameraData.renderPostProcessing;
        pipeline = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
        originalShadowDistance = pipeline.shadowDistance;
        originalFeatures = rendererData.rendererFeatures.Select(f => f.isActive).ToArray();
        target = new RenderTexture(1920, 768, 24); target.Create(); camera.targetTexture = target;
        camera.enabled = false;
        renderRequest = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
        mainRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
        playerRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "PlayerLoop", 1);
        gcRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
        drawRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 1);
        triangleRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 1);
        RenderPipelineManager.beginCameraRendering += OnRender;
        NextPhase();
    }
    void OnRender(ScriptableRenderContext context, Camera c) { if (c == camera) renders++; }
    void Restore()
    {
        sun.shadows = originalShadows; cameraData.renderPostProcessing = originalPost;
        foreach (var tree in trees) tree.enabled = true;
        for (int i = 0; i < rendererData.rendererFeatures.Count; i++) rendererData.rendererFeatures[i].SetActive(originalFeatures[i]);
        foreach (var r in waterMeshes) if (r.name.StartsWith("River_Water_")) r.enabled = true;
        pipeline.shadowDistance = originalShadowDistance;
    }
    void NextPhase()
    {
        if (phase >= 0)
        {
            results.Add(new Phase { name = phases[phase], frames = frame.Count, renders = renders,
                frameMs = Summarize(frame), mainMs = Summarize(main), playerMs = Summarize(loops), gpuMs = Summarize(gpu),
                gcBytes = Summarize(gc), drawCalls = Summarize(draws), triangles = Summarize(tris) });
        }
        phase++;
        if (phase == phases.Length) { Complete(); return; }
        Restore(); tick = 0; renders = 0; phaseTime = 0;
        frame.Clear(); main.Clear(); loops.Clear(); gpu.Clear(); gc.Clear(); draws.Clear(); tris.Clear();
        string name = phases[phase];
        if (name == "no_ssao_valley" || name == "low_shadow_ssao_valley") foreach (var f in rendererData.rendererFeatures) f.SetActive(false);
        if (name == "no_shadows_valley") sun.shadows = LightShadows.None;
        if (name == "no_trees_valley") foreach (var tree in trees) tree.enabled = false;
        if (name == "no_post_valley") cameraData.renderPostProcessing = false;
        if (name == "low_shadow_ssao_valley") { sun.shadows = LightShadows.Hard; pipeline.shadowDistance = 40; }
    }
    static Stats Summarize(List<double> data)
    {
        if (data.Count == 0) return new Stats(); var sorted = data.OrderBy(x => x).ToArray();
        return new Stats { median = sorted[sorted.Length / 2], p95 = sorted[(int)(sorted.Length * .95)], max = sorted[^1] };
    }
    void Update()
    {
        if (string.IsNullOrEmpty(output)) return;
        phaseTime += Time.unscaledDeltaTime;
        string name = phases[phase];
        if (name == "baseline_shop")
        {
            camera.transform.position = new Vector3(-65, 8.52f, 93); camera.transform.LookAt(new Vector3(-65, 15, 116));
        }
        else if (name == "baseline_river")
        {
            var p = new Vector3(7, 4, 43); water.TryGetSurfaceHeight(p, out float h);
            camera.transform.position = new Vector3(7, h + .4f, 43); camera.transform.rotation = Quaternion.Euler(-2, 10 + 20 * Mathf.Sin(phaseTime * .6f), 0);
        }
        else
        {
            camera.transform.position = new Vector3(28, 10, -100); camera.transform.rotation = Quaternion.Euler(2, -8 + 15 * Mathf.Sin(phaseTime * .6f), 0);
        }
        FrameTimingManager.CaptureFrameTimings(); tick++;
        if (tick > 100)
        {
            frame.Add(Time.unscaledDeltaTime * 1000); main.Add(mainRecorder.Valid ? mainRecorder.LastValue / 1000000.0 : 0);
            loops.Add(playerRecorder.Valid ? playerRecorder.LastValue / 1000000.0 : 0); gc.Add(gcRecorder.Valid ? gcRecorder.LastValue : 0);
            draws.Add(drawRecorder.Valid ? drawRecorder.LastValue : 0); tris.Add(triangleRecorder.Valid ? triangleRecorder.LastValue : 0);
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) gpu.Add(timings[0].gpuFrameTime);
        }
        if (tick >= 400) NextPhase();
    }
    void LateUpdate()
    {
        if (string.IsNullOrEmpty(output) || !enabled) return;
        // A hidden/minimized Windows player skips its automatic display loop.
        // Explicitly submit and finish the real scene render each PlayerLoop.
        RenderPipeline.SubmitRenderRequest(camera, renderRequest);
        var fence = AsyncGPUReadback.Request(target, 0); fence.WaitForCompletion();
        if (fence.hasError) throw new InvalidOperationException("Frame probe GPU completion failed.");
    }
    void Complete()
    {
        var report = new Report { device = SystemInfo.graphicsDeviceName, api = SystemInfo.graphicsDeviceType.ToString(), resolution = "1920x768 offscreen camera; uncapped real PlayerLoop",
            frameTimingEnabled = FrameTimingManager.IsFeatureEnabled(), graphicsMemoryMB = Profiler.GetAllocatedMemoryForGraphicsDriver() / (1024 * 1024),
            managedMemoryMB = Profiler.GetMonoUsedSizeLong() / (1024 * 1024), phases = results.ToArray() };
        Directory.CreateDirectory(Path.GetDirectoryName(output)); File.WriteAllText(output, JsonUtility.ToJson(report, true));
        Application.Quit(0); enabled = false;
    }
    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= OnRender;
        mainRecorder.Dispose(); playerRecorder.Dispose(); gcRecorder.Dispose(); drawRecorder.Dispose(); triangleRecorder.Dispose();
        if (target != null) { target.Release(); Destroy(target); }
    }
}
