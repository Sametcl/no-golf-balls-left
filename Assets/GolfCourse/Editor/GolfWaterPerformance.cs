using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class GolfWaterPerformance
{
    [Serializable] public class Sample { public string view; public double medianMs, p95Ms; }
    [Serializable] public class Result { public string label, method, device; public Sample[] samples; public double aboveHookUs, submergedHookUs, firstSubmergedMs; }
    public static void Before() => Measure("before");
    public static void After() => Measure("after");

    static void Measure(string label)
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
        var camera = Camera.main; var layout = GolfCourseLayout.Read();
        var water = UnityEngine.Object.FindFirstObjectByType<GolfWaterVolume>();
        var p = layout.riverSamples[layout.riverSamples.Length / 2]; water.TryGetSurfaceHeight(p, out float height);
        var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); target.Create();
        var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
        bool asyncShaders = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
        void Frame()
        {
            RenderPipeline.SubmitRenderRequest(camera, request);
            var readback = AsyncGPUReadback.Request(target, 0); readback.WaitForCompletion();
            if (readback.hasError) throw new InvalidOperationException("GPU timing fence/readback failed.");
        }
        Sample Render(string name, Vector3 eye, Vector3 forward)
        {
            camera.transform.position = eye; camera.transform.rotation = Quaternion.LookRotation(forward);
            for (int i = 0; i < 8; i++) Frame();
            double[] ms = new double[40];
            for (int i = 0; i < ms.Length; i++) { long start = Stopwatch.GetTimestamp(); Frame(); ms[i] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency; }
            Array.Sort(ms); return new Sample { view = name, medianMs = ms[ms.Length / 2], p95Ms = ms[(int)(ms.Length * .95)] };
        }
        double Hooks(Vector3 eye)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var begin = (Action<ScriptableRenderContext, Camera>)Delegate.CreateDelegate(typeof(Action<ScriptableRenderContext, Camera>), water, typeof(GolfWaterVolume).GetMethod("BeginCamera", flags));
            var end = (Action<ScriptableRenderContext, Camera>)Delegate.CreateDelegate(typeof(Action<ScriptableRenderContext, Camera>), water, typeof(GolfWaterVolume).GetMethod("EndCamera", flags));
            camera.transform.position = eye;
            for (int i = 0; i < 30; i++) { begin(default, camera); end(default, camera); }
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < 2000; i++) { begin(default, camera); end(default, camera); }
            return (Stopwatch.GetTimestamp() - start) * 1000000.0 / Stopwatch.Frequency / 2000;
        }
        try
        {
            var above = new Vector3(p.x, height + 1.7f, p.z); var below = new Vector3(p.x, height - .7f, p.z);
            var list = new System.Collections.Generic.List<Sample>();
            list.Add(Render("river_above", above, new Vector3(15, -2, 22)));
            camera.transform.position = below;
            long firstStart = Stopwatch.GetTimestamp(); Frame();
            double firstSubmerged = (Stopwatch.GetTimestamp() - firstStart) * 1000.0 / Stopwatch.Frequency;
            list.Add(Render("river_submerged", below, new Vector3(15, -.3f, 22)));
            double[] transitions = new double[40];
            for (int i = 0; i < transitions.Length; i++)
            {
                camera.transform.position = i % 2 == 0 ? above : below;
                long start = Stopwatch.GetTimestamp(); Frame(); transitions[i] = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            }
            Array.Sort(transitions);
            list.Add(new Sample { view = "water_entry_exit", medianMs = transitions[20], p95Ms = transitions[38] });
            var renderer = GameObject.Find("River_Water_Surface").GetComponent<MeshRenderer>(); renderer.enabled = false;
            list.Add(Render("river_above_surface_disabled", above, new Vector3(15, -2, 22))); renderer.enabled = true;
            var result = new Result { label = label, device = SystemInfo.graphicsDeviceName,
                method = "1280x720, 8 warmups + 40 synchronized renders; CPU submission + GPU completion/readback. Comparison timings, not game FPS.",
                samples = list.ToArray(), aboveHookUs = Hooks(above), submergedHookUs = Hooks(below), firstSubmergedMs = firstSubmerged };
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Art/Previews"));
            File.WriteAllText(Path.Combine(folder, "water-performance-" + label + ".json"), JsonUtility.ToJson(result, true));
            UnityEngine.Debug.Log("GOLF_WATER_PERFORMANCE " + JsonUtility.ToJson(result));
        }
        finally { ShaderUtil.allowAsyncCompilation = asyncShaders; target.Release(); UnityEngine.Object.DestroyImmediate(target); }
    }
}
