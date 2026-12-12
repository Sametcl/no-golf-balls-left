using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Bounded, opt-in recordings from real editor Play Mode frames.</summary>
[InitializeOnLoad]
public static class GolfGameplayDiagnostics
{
    [Serializable] public class Stats { public double median, p95, max; }
    [Serializable] public class MarkerStats { public string name; public Stats milliseconds; }
    class Marker
    {
        public string name; public ProfilerRecorder recorder; public readonly List<double> samples = new();
    }
    [Serializable] public class Report
    {
        public string source, scene, graphicsDevice;
        public string project;
        public bool playing, paused;
        public int frames, gameRenders, width, height, waterComponents, mainFrameCount;
        public Vector3 cameraPosition;
        public Stats frameMs, mainThreadMs, playerLoopMs, renderThreadMs, gcAllocatedBytes;
        public int[] cameraRendersPerFrame;
        public MarkerStats[] markers;
    }
    static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/Previews"));
    static ProfilerRecorder main, playerLoop, renderThread, alloc;
    static readonly List<double> frames = new(), mains = new(), players = new(), renders = new(), allocations = new();
    static readonly Dictionary<Camera, int> cameraCounts = new();
    static readonly List<Marker> markers = new();
    static bool active;
    static double nextCheck, started;
    static string request;
    static int lastFrame, renderCount;
    static bool oldBackground;
    static GolfGameplayDiagnostics()
    {
        if (!Application.dataPath.Replace('\\', '/').Contains("/No Golf Balls Left/Assets")) return;
        EditorApplication.update += Tick;
        RenderPipelineManager.beginCameraRendering += CameraFrame;
        AssemblyReloadEvents.beforeAssemblyReload += StopRecorders;
    }
    static void CameraFrame(ScriptableRenderContext context, Camera camera)
    {
        if (!active) return;
        cameraCounts.TryGetValue(camera, out int count); cameraCounts[camera] = count + 1;
        if (camera.cameraType == CameraType.Game) renderCount++;
    }
    static void Start(string name)
    {
        StopRecorders(); frames.Clear(); mains.Clear(); players.Clear(); renders.Clear(); allocations.Clear(); cameraCounts.Clear();
        main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
        playerLoop = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "PlayerLoop", 1);
        renderThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Render Thread", 1);
        alloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
        var available = new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
        Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(available);
        foreach (var handle in available)
        {
            var description = Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(handle);
            string n = description.Name;
            if (!(n.Contains("Shader.CreateGPUProgram") || n.Contains("Shader.Parse") || n == "GC.Collect"
                || n.Contains("GarbageCollectAssets") || n.Contains("Gfx.WaitForPresent") || n == "Semaphore.WaitForSignal")) continue;
            markers.Add(new Marker { name = n, recorder = ProfilerRecorder.StartNew(description.Category, n, 1) });
        }
        request = name; active = true; lastFrame = Time.frameCount; renderCount = 0; started = EditorApplication.timeSinceStartup;
        oldBackground = Application.runInBackground; Application.runInBackground = true;
    }
    static Stats Summarize(List<double> values)
    {
        if (values.Count == 0) return new Stats();
        var sorted = values.OrderBy(x => x).ToArray();
        return new Stats { median = sorted[sorted.Length / 2], p95 = sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * .95))], max = sorted[^1] };
    }
    static void Save()
    {
        var camera = Camera.main;
        var report = new Report { source = request, playing = EditorApplication.isPlaying, paused = EditorApplication.isPaused,
            scene = EditorSceneManager.GetActiveScene().path, project = Application.dataPath, graphicsDevice = SystemInfo.graphicsDeviceName, mainFrameCount = Time.frameCount,
            frames = frames.Count, gameRenders = renderCount, width = camera == null ? 0 : camera.pixelWidth, height = camera == null ? 0 : camera.pixelHeight,
            cameraPosition = camera == null ? Vector3.zero : camera.transform.position,
            waterComponents = UnityEngine.Object.FindObjectsByType<GolfWaterVolume>(FindObjectsSortMode.None).Length,
            frameMs = Summarize(frames), mainThreadMs = Summarize(mains), playerLoopMs = Summarize(players), renderThreadMs = Summarize(renders), gcAllocatedBytes = Summarize(allocations),
            cameraRendersPerFrame = cameraCounts.Values.ToArray(),
            markers = markers.Select(m => new MarkerStats { name = m.name, milliseconds = Summarize(m.samples) }).ToArray() };
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, request + ".json"), JsonUtility.ToJson(report, true));
        File.WriteAllText(Path.Combine(Folder, request + "-cameras.json"), string.Join("\n", cameraCounts.Select(kv => kv.Key.cameraType + ":" + kv.Key.name + "=" + kv.Value)));
        StopRecorders();
    }
    static void StopRecorders()
    {
        if (active) Application.runInBackground = oldBackground;
        active = false; main.Dispose(); playerLoop.Dispose(); renderThread.Dispose(); alloc.Dispose();
        foreach (var marker in markers) marker.recorder.Dispose(); markers.Clear();
    }
    static void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        if (!active)
        {
            if (now < nextCheck) return;
            nextCheck = now + 1;
            string applyPath = Path.Combine(Folder, "performance-apply-request.txt");
            if (File.Exists(applyPath) && !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && !EditorApplication.isUpdating)
            {
                File.Delete(applyPath);
                try
                {
                    GolfPerformanceSetup.Apply();
                    SessionState.SetString("Golf.LivePerformancePending", "live-main-optimized");
                    EditorApplication.EnterPlaymode();
                }
                catch (Exception error) { File.WriteAllText(Path.Combine(Folder, "performance-apply-error.txt"), error.ToString()); Debug.LogException(error); }
                return;
            }
            string pending = SessionState.GetString("Golf.LivePerformancePending", "");
            if (!string.IsNullOrEmpty(pending) && EditorApplication.isPlaying && !EditorApplication.isPaused)
            {
                SessionState.SetString("Golf.LivePerformancePending", ""); Start(pending); return;
            }
            string path = Path.Combine(Folder, "live-performance-request.txt");
            if (!File.Exists(path)) return;
            string name = File.ReadAllText(path).Trim(); File.Delete(path);
            if (string.IsNullOrWhiteSpace(name)) return;
            Start(name);
            if (!EditorApplication.isPlaying || EditorApplication.isPaused)
            {
                SessionState.SetString("Golf.LivePerformancePending", name); Save();
            }
            return;
        }
        if (Time.frameCount != lastFrame)
        {
            lastFrame = Time.frameCount;
            if (now - started > 1)
            {
                frames.Add(Time.unscaledDeltaTime * 1000);
                mains.Add(main.Valid ? main.LastValue / 1000000.0 : 0);
                players.Add(playerLoop.Valid ? playerLoop.LastValue / 1000000.0 : 0);
                renders.Add(renderThread.Valid ? renderThread.LastValue / 1000000.0 : 0);
                allocations.Add(alloc.Valid ? alloc.LastValue : 0);
                foreach (var marker in markers) marker.samples.Add(marker.recorder.Valid ? marker.recorder.LastValue / 1000000.0 : 0);
            }
        }
        if ((frames.Count >= 2000 && now - started >= 12) || now - started > 35 || !EditorApplication.isPlaying) Save();
    }
}
