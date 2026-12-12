using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>The water body, including camera sampling and underwater rendering.</summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class GolfWaterVolume : MonoBehaviour
{
    [SerializeField] MeshFilter surface;
    [SerializeField] Volume underwaterColor;
    public static GolfWaterVolume Active { get; private set; }
    MeshRenderer interior;
    static bool interiorWarmed;
    static readonly int UnderwaterId = Shader.PropertyToID("_GolfCameraUnderwater");
    Vector3[] vertices;
    int[] triangles;
    readonly Dictionary<Vector2Int, List<int>> cells = new();
    const float CellSize = 8;
    struct FogState
    {
        public bool enabled;
        public FogMode mode;
        public Color color;
        public float density, start, end;
    }
    readonly Dictionary<Camera, FogState> fogStates = new();
    bool colorInitialized;

    public void Configure(MeshFilter waterSurface, Volume colorVolume)
    {
        surface = waterSurface; underwaterColor = colorVolume; Invalidate();
    }
    void OnEnable()
    {
        Active = this;
        interior = GetComponent<MeshRenderer>();
        if (interior != null) interior.enabled = false;
        RenderPipelineManager.beginCameraRendering += BeginCamera;
        RenderPipelineManager.endCameraRendering += EndCamera;
        Invalidate();
        if (Application.isPlaying)
        {
            BuildGrid();
            if (!interiorWarmed && interior != null && interior.sharedMaterial != null)
            {
                var shader = interior.sharedMaterial.shader;
                if (shader != null && shader.name == "Golf/Water Volume Interior")
                {
                    var variants = new ShaderVariantCollection();
                    variants.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.ScriptableRenderPipeline));
                    variants.WarmUp(); Destroy(variants); interiorWarmed = true;
                }
            }
        }
    }
    void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeginCamera;
        RenderPipelineManager.endCameraRendering -= EndCamera;
        if (Active == this) Active = null;
        if (interior != null) interior.enabled = false;
        if (underwaterColor != null) underwaterColor.weight = 0;
        Shader.SetGlobalFloat(UnderwaterId, 0);
    }
    void Invalidate() { vertices = null; triangles = null; cells.Clear(); colorInitialized = false; }
    void OnValidate() => Invalidate();
    void BuildGrid()
    {
        if (surface == null || surface.sharedMesh == null) return;
        var mesh = surface.sharedMesh; vertices = mesh.vertices; triangles = mesh.triangles;
        for (int i = 0; i < vertices.Length; i++) vertices[i] = surface.transform.TransformPoint(vertices[i]);
        for (int i = 0; i < triangles.Length; i += 3)
        {
            var a = vertices[triangles[i]]; var b = vertices[triangles[i + 1]]; var c = vertices[triangles[i + 2]];
            var min = Cell(Vector3.Min(a, Vector3.Min(b, c))); var max = Cell(Vector3.Max(a, Vector3.Max(b, c)));
            for (int x = min.x; x <= max.x; x++) for (int z = min.y; z <= max.y; z++)
            {
                var key = new Vector2Int(x, z);
                if (!cells.TryGetValue(key, out var list)) cells[key] = list = new List<int>();
                list.Add(i);
            }
        }
    }
    static Vector2Int Cell(Vector3 p) => new(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.z / CellSize));
    public bool TryGetSurfaceHeight(Vector3 position, out float height)
    {
        height = 0;
        if (vertices == null) BuildGrid();
        if (vertices == null || !cells.TryGetValue(Cell(position), out var list)) return false;
        foreach (int i in list)
        {
            var a = vertices[triangles[i]]; var b = vertices[triangles[i + 1]]; var c = vertices[triangles[i + 2]];
            float denominator = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(denominator) < .000001f) continue;
            float u = ((b.z - c.z) * (position.x - c.x) + (c.x - b.x) * (position.z - c.z)) / denominator;
            float v = ((c.z - a.z) * (position.x - c.x) + (a.x - c.x) * (position.z - c.z)) / denominator;
            if (u < -.0001f || v < -.0001f || u + v > 1.0001f) continue;
            height = a.y * u + b.y * v + c.y * (1 - u - v); return true;
        }
        return false;
    }
    public bool IsUnderwater(Vector3 position) => TryGetSurfaceHeight(position, out var height) && position.y < height - .035f;

    // Only the western reach of this water body runs under the cave roof.
    public static float RiverDaylight(float x) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-92, -67, x));

    void BeginCamera(ScriptableRenderContext context, Camera camera)
    {
        bool submerged = IsUnderwater(camera.transform.position);
        Shader.SetGlobalFloat(UnderwaterId, submerged ? 1 : 0);
        if (interior != null && interior.enabled != submerged) interior.enabled = submerged;
        float desiredWeight = submerged ? 1 : 0;
        if (underwaterColor != null && (!colorInitialized || underwaterColor.weight != desiredWeight))
        {
            underwaterColor.weight = desiredWeight;
            if (camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
                VolumeManager.instance.Update(camera.transform, data.volumeLayerMask);
            colorInitialized = true;
        }
        if (!submerged) return;
        fogStates[camera] = new FogState { enabled = RenderSettings.fog, mode = RenderSettings.fogMode, color = RenderSettings.fogColor, density = RenderSettings.fogDensity,
            start = RenderSettings.fogStartDistance, end = RenderSettings.fogEndDistance };
        // Retain the scene's linear-fog shader variant during water entry.
        // Only constants change; entering water does not compile/switch every
        // scene material to an EXP2 fog shader.
        RenderSettings.fog = true;
        RenderSettings.fogStartDistance = .25f; RenderSettings.fogEndDistance = 22;
        float daylight = RiverDaylight(camera.transform.position.x);
        RenderSettings.fogColor = Color.Lerp(Color.black, new Color(.025f, .25f, .29f), daylight);
    }
    void EndCamera(ScriptableRenderContext context, Camera camera)
    {
        if (fogStates.TryGetValue(camera, out var state))
        {
            RenderSettings.fog = state.enabled; RenderSettings.fogMode = state.mode;
            RenderSettings.fogColor = state.color; RenderSettings.fogDensity = state.density; fogStates.Remove(camera);
            RenderSettings.fogStartDistance = state.start; RenderSettings.fogEndDistance = state.end;
        }
        Shader.SetGlobalFloat(UnderwaterId, 0);
    }
}
