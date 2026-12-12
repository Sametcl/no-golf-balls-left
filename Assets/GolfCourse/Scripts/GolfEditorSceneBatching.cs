using UnityEngine;

/// <summary>Match player static batching in Editor Play Mode without changing models.</summary>
[DefaultExecutionOrder(-200), DisallowMultipleComponent]
public sealed class GolfEditorSceneBatching : MonoBehaviour
{
    void Awake()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) return;
        var candidates = new System.Collections.Generic.List<GameObject>();
        foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
        {
            if (!renderer.gameObject.isStatic || renderer.isPartOfStaticBatch || !renderer.enabled) continue;
            if (renderer.name.StartsWith("River_") || renderer.name.StartsWith("DistantForestCards_")) continue;
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) continue;
            candidates.Add(renderer.gameObject);
        }
        if (candidates.Count > 1) StaticBatchingUtility.Combine(candidates.ToArray(), gameObject);
#endif
    }

#if UNITY_EDITOR
    int editorLimit;

    // Avoid saturating the GPU with frames the display cannot present.
    // Respect any existing cap and leave standalone and batch runs untouched.
    void OnEnable()
    {
        if (!Application.isPlaying || Application.isBatchMode ||
            QualitySettings.vSyncCount != 0 || Application.targetFrameRate != -1) return;
        var hz = Screen.currentResolution.refreshRateRatio.value;
        if (hz < 59 || hz > 500) return;
        editorLimit = Mathf.RoundToInt((float)hz);
        Application.targetFrameRate = editorLimit;
    }

    void OnDisable()
    {
        if (editorLimit > 0 && Application.targetFrameRate == editorLimit)
            Application.targetFrameRate = -1;
        editorLimit = 0;
    }
#endif
}
