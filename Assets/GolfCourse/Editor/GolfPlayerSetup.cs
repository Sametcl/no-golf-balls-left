using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class GolfPlayerSetup
{
    const string Player = "Assets/GolfCourse/Prefabs/GolfPlayer.prefab";
    const string Environment = "Assets/GolfCourse/Prefabs/GolfEnvironment.prefab";

    static GameObject Attach(string name, Transform parent)
    {
        var existing = parent.Find(name);
        if (existing) return existing.gameObject;
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/" + name + ".prefab");
        return (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
    }

    static void Save(string path, Action<GameObject> edit)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            edit(root);
            PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
            if (!saved) throw new InvalidOperationException("Could not save " + path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static void Install()
    {
        var layout = GolfCourseLayout.Read();
        Save(Environment, root =>
        {
            var shop = root.transform.Find("Shop");
            for (int i = shop.childCount - 1; i >= 0; i--)
            {
                var part = shop.GetChild(i);
                if (part.name.StartsWith("Shop_")) Object.DestroyImmediate(part.gameObject);
            }
            var store = Attach("GolfStore", shop);
            // Scale about the bottom step, so the approach stays on the same grade.
            const float storeScale = 1.15f;
            store.transform.localScale = Vector3.one * storeScale;
            store.transform.SetPositionAndRotation(layout.shop + new Vector3(0, .01f, -9 + 3.48f * (storeScale - 1)), Quaternion.Euler(0,180,0));
            PrefabUtility.RecordPrefabInstancePropertyModifications(store.transform);
            // The garage and front steps extend beyond the old level building pad.
            void Foundation(string name, Vector3 offset, Vector3 size)
            {
                var block = shop.Find(name);
                if (!block)
                {
                    block = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                    block.name = name;
                    block.SetParent(shop, false);
                }
                block.position = store.transform.TransformPoint(offset - Vector3.up * (size.y * .5f));
                block.localScale = size * storeScale;
                block.gameObject.isStatic = true;
                block.GetComponent<MeshRenderer>().sharedMaterial =
                    AssetDatabase.LoadAssetAtPath<Material>("Assets/GolfCourse/Materials/Env_Foundation_Stone.mat");
            }
            Foundation("StoreFooting", new Vector3(-1.78f,.018f,0), new Vector3(12.05f,2,4.47f));
            Foundation("EntranceFooting", new Vector3(0,.025f,2.84f), new Vector3(2.92f,1,1.19f));
            Foundation("EntryStone", new Vector3(0,.022f,3.66f), new Vector3(3.04f,1,.44f));
        });
        Save(Player, player =>
        {
            var capsule = player.transform.Find("CapsuleBody");
            if (capsule) Object.DestroyImmediate(capsule.gameObject);
            var model = Attach("GolfCharacter", player.transform);
            var duplicate = model.GetComponent<CharacterController>();
            var motor = player.GetComponent<CharacterController>();
            if (duplicate)
            {
                motor.height = duplicate.height;
                motor.radius = duplicate.radius;
                motor.center = duplicate.center;
                motor.skinWidth = duplicate.skinWidth;
                Object.DestroyImmediate(duplicate);
            }
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = player.layer;
                PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
            }
            var body = model.GetComponentInChildren<SkinnedMeshRenderer>();
            body.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            PrefabUtility.RecordPrefabInstancePropertyModifications(body);
            player.GetComponent<GolfCapsulePlayer>().Configure(null, body, Physics.DefaultRaycastLayers & ~(1 << player.layer));
        });
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Golf Course/Install Golf Store And Animated Player")]
    public static void Build()
    {
        Install();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        var player = Object.FindFirstObjectByType<GolfCapsulePlayer>();
        if (!player)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Player);
            player = ((GameObject)PrefabUtility.InstantiatePrefab(asset)).GetComponent<GolfCapsulePlayer>();
        }
        var body = player.GetComponentInChildren<SkinnedMeshRenderer>();
        player.Configure(Camera.main, body, Physics.DefaultRaycastLayers & ~(1 << player.gameObject.layer));
        PrefabUtility.RecordPrefabInstancePropertyModifications(player);
        EditorSceneManager.SaveScene(scene);
    }

    public static void BuildAndVerify()
    {
        Install();
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        Physics.SyncTransforms();
        GolfBoundarySetup.Validate();
        SessionState.SetBool("GolfBoundary.VerifyRequested", true);
        SessionState.SetBool("GolfPlayer.VerifyRequested", true);
        EditorApplication.EnterPlaymode();
    }
}
