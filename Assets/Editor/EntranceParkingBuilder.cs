using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using GolfPrototype;

/// <summary>
/// Builds and configures the expanded North-East Entrance Gate, Asphalt Parking Lot,
/// 13 colorful Stylized Parked Cars, Classic Streetlamps + String Lights, and the
/// Interactive Parking Lot Café (Büfe Karavanı + Umbrella Picnic Table + Chalkboard Menu).
/// - All materials use URP/Lit with GPU Instancing enabled for silky 60+ FPS.
/// - All parking/lamp lights use LightShadows.None to preserve URP Shadow Atlas budget.
/// - All road/parking/patio walkable meshes use Layer 10 ("Ground") so both Player and Golf Cart drive cleanly!
/// </summary>
public static class EntranceParkingBuilder
{
    private const string ModelsFolder = "Assets/Models/EntranceParking";
    private const string VehiclePackPrefabsFolder = "Assets/Stylized Vehicles Pack Free/Prefabs";
    private const string VehiclePalettesFolder = "Assets/Textures/EntranceParking/VehiclePalettes";
    private const string LowRoadTexturesFolder = "Assets/Textures/EntranceParking/LowRoad";
    private const string GateTexturesFolder = "Assets/Textures/EntranceParking/GateTextures";
    private const string MaterialsFolder = "Assets/Materials/EntranceParking";
    private const string TexturesFolder = "Assets/Textures/EntranceParking";
    private const string RootName = "Entrance_Parking_Root";

    private const float PadY = 2.60f;
    private const float ShiftX = -22.5f;
    private const float ShiftZ = -10.5f;

    private static Vector3 RelocPos(float x, float y, float z) => new Vector3(x + ShiftX, y, z + ShiftZ);

    [MenuItem("Golf Prototype/Rebuild Entrance Gate, Parking & Cafe")]
    public static void RebuildInActiveScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[EntranceParkingBuilder] Play Mode aktifken sahne güncellenemez. Önce Play Mode'dan çıkın.");
            return;
        }

        AssetDatabase.Refresh();
        var mapObj = GameObject.Find("GolfEnvironment_CustomMap");
        BuildEntranceAndParking(mapObj);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
    }

    public static void BuildEntranceAndParking(GameObject mapInstance)
    {
        // Clean up any previous root cleanly
        var existing = GameObject.Find(RootName);
        if (existing != null) Object.DestroyImmediate(existing);

        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "EntranceParking");
        EnsureFolder("Assets", "Textures");
        EnsureFolder("Assets/Textures", "EntranceParking");

        // Ensure crisp Chalkboard Menu texture exists on disk & is imported cleanly
        Texture2D chalkboardTex = EnsureChalkboardMenuTexture();
        var matLibrary = BuildSharedMaterialLibrary(chalkboardTex);
        var vehiclePackMats = BuildVehiclePackPaletteMaterials(out Material vehGlassMat, out Material vehHeadlightMat);

        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer < 0) groundLayer = 10;

        const StaticEditorFlags staticFlags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic;

        var root = new GameObject(RootName);
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;

        var roadsParent = CreateGroup(root.transform, "RoadsAndLot");
        var gateParent  = CreateGroup(root.transform, "GateAndGuardhouse");
        var carsParent  = CreateGroup(root.transform, "ParkedCars");
        var cafeParent  = CreateGroup(root.transform, "CafePatio");
        var lightParent = CreateGroup(root.transform, "Lighting");

        // ------------------------------------------------------------------
        // 1. ASPHALT ROADS, CONCRETE CURBS, STALL STRIPES, CAFE PATIO & FENCE
        // ------------------------------------------------------------------
        GameObject asphaltObj = InstantiateModel("ParkingLot_Asphalt.fbx", "ParkingLot_Asphalt", roadsParent, Vector3.zero, Quaternion.identity);
        if (asphaltObj != null)
        {
            RemapMaterials(asphaltObj, matLibrary);
            foreach (Transform t in asphaltObj.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, staticFlags);
                var mf = t.GetComponent<MeshFilter>();
                var mr = t.GetComponent<MeshRenderer>();
                if (mf == null || mf.sharedMesh == null) continue;

                string ln = t.name.ToLowerInvariant();
                if (ln.Contains("stall_lines"))
                {
                    // Pure visual painted lines — no collider, no shadow casting
                    if (mr != null) mr.shadowCastingMode = ShadowCastingMode.Off;
                    continue;
                }

                if (ln.Contains("asphalt") || ln.Contains("curb") || ln.Contains("tilepad"))
                {
                    t.gameObject.layer = groundLayer;
                    if (mr != null && ln.Contains("asphalt")) mr.shadowCastingMode = ShadowCastingMode.Off;
                    var mc = t.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
                else if (ln.Contains("fence"))
                {
                    var mc = t.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
            }
        }

        // ------------------------------------------------------------------
        // 2. GRAND ENTRANCE GATE, GUARDHOUSE, FLANKING WALLS & BUSHES
        // ------------------------------------------------------------------
        GameObject gateObj = InstantiateModel("Entrance_Gate_Complex.fbx", "Entrance_Gate_Complex", gateParent, Vector3.zero, Quaternion.identity);
        if (gateObj != null)
        {
            RemapMaterials(gateObj, matLibrary);
            foreach (Transform t in gateObj.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, staticFlags);
                var mf = t.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var mc = t.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
            }
        }

        // 2b. Stylized Alpha-Card Garden Bushes (Prop_StylizedBush.fbx from user's stylized-bush asset!)
        Material stylizedBushMat = BuildStylizedBushCutoutMaterial();
        var bushPlacements = new (float x, float z, float yaw, Vector3 scale)[]
        {
            // Front-Left (beside left end-pillar & guardhouse)
            (28.5f, 152.75f,  15f, new Vector3(1.22f, 1.05f, 1.18f)),
            (29.7f, 152.55f, 118f, new Vector3(1.32f, 1.18f, 1.24f)),
            (30.8f, 152.45f, 232f, new Vector3(1.06f, 0.96f, 1.04f)),

            // Front-Right (along right flanking wooden wall & stone pillars)
            (47.1f, 152.65f,  42f, new Vector3(1.30f, 1.16f, 1.22f)),
            (48.6f, 152.50f, 165f, new Vector3(1.44f, 1.28f, 1.32f)),
            (50.3f, 152.55f, 280f, new Vector3(1.36f, 1.20f, 1.26f)),
            (51.9f, 152.70f,  88f, new Vector3(1.18f, 1.05f, 1.14f)),

            // Outer North Side (behind left & right flanking walls)
            (29.1f, 155.15f, 204f, new Vector3(1.28f, 1.12f, 1.20f)),
            (48.1f, 155.15f,  64f, new Vector3(1.35f, 1.18f, 1.26f)),
            (51.1f, 155.15f, 315f, new Vector3(1.26f, 1.10f, 1.20f)),
        };
        for (int bi = 0; bi < bushPlacements.Length; bi++)
        {
            var bp = bushPlacements[bi];
            SpawnStylizedBushInstance(
                $"Gate_StylizedBush_{bi + 1:00}",
                gateParent,
                RelocPos(bp.x, PadY - 0.03f, bp.z),
                bp.yaw,
                bp.scale,
                stylizedBushMat,
                staticFlags
            );
        }

        // 2c. Extra Stylized Bushes at User-Marked Spots (Parking NE Lamp Corner, Golf Store Planter Boxes & River Bridge Bank!)
        var extraBushesParent = CreateGroup(root.transform, "ScenicStylizedBushes");
        Physics.SyncTransforms();

        // (1) Parking Lot NE Corner Inset around Streetlamp_03 (Red X in Image 3!)
        var neCornerBushes = new (float oldX, float oldZ, float yaw, Vector3 scale)[]
        {
            (86.2f, 141.5f,  25f, new Vector3(1.26f, 1.14f, 1.22f)),
            (87.6f, 141.4f, 142f, new Vector3(1.18f, 1.06f, 1.15f)),
            (86.0f, 143.9f, 256f, new Vector3(1.24f, 1.10f, 1.20f)),
            (87.4f, 142.8f,  84f, new Vector3(1.12f, 1.02f, 1.10f)),
        };
        for (int i = 0; i < neCornerBushes.Length; i++)
        {
            var b = neCornerBushes[i];
            Vector3 wp = RelocPos(b.oldX, PadY, b.oldZ);
            wp.y = SampleTerrainGroundY(wp.x, wp.z, PadY) - 0.04f;
            SpawnStylizedBushInstance($"ParkingNE_StylizedBush_{i + 1:00}", extraBushesParent, wp, b.yaw, b.scale, stylizedBushMat, staticFlags);
        }

        // (2) Golf Store Front Wooden Planter Boxes — Left & Right of Store Entrance (Red Circles in Image 2!)
        var storePlanterBushes = new (float wx, float wy, float wz, float yaw, Vector3 scale)[]
        {
            // Right wooden planter box (ux = 59.60..61.97, uz = -110.57, soil top = 11.66)
            (60.12f, 11.52f, -110.57f,  18f, new Vector3(0.76f, 0.74f, 0.56f)),
            (60.78f, 11.54f, -110.55f, 134f, new Vector3(0.80f, 0.80f, 0.58f)),
            (61.44f, 11.52f, -110.58f, 252f, new Vector3(0.76f, 0.74f, 0.56f)),
            // Left wooden planter box (ux = 69.23..71.58, uz = -110.57, soil top = 11.66)
            (69.76f, 11.52f, -110.57f,  46f, new Vector3(0.76f, 0.74f, 0.56f)),
            (70.40f, 11.54f, -110.55f, 178f, new Vector3(0.80f, 0.80f, 0.58f)),
            (71.04f, 11.52f, -110.58f, 294f, new Vector3(0.76f, 0.74f, 0.56f)),
        };
        for (int i = 0; i < storePlanterBushes.Length; i++)
        {
            var b = storePlanterBushes[i];
            SpawnStylizedBushInstance($"StorePlanter_StylizedBush_{i + 1:00}", extraBushesParent, new Vector3(b.wx, b.wy, b.wz), b.yaw, b.scale, stylizedBushMat, staticFlags);
        }

        // ------------------------------------------------------------------
        // 3. 14 STYLIZED VEHICLES PACK CARS (Car2, Jeep2, MicroBus4, Sedan1 — SportCar2 EXCLUDED!)
        //    Realistically scaled using our in-game Golf Cart (1.56m W x 3.69m L x 2.09m H) as 1:1 reference:
        //      - Car2 (0.94):      2.57m W x 5.64m L x 1.80m H
        //      - Sedan1 (0.92):    2.79m W x 6.05m L x 1.71m H
        //      - Jeep2 (0.92):     2.98m W x 5.56m L x 2.36m H (taller than Golf Cart!)
        //      - MicroBus4 (0.90): 2.77m W x 6.25m L x 2.67m H (clearly taller & longer than Golf Cart!)
        // ------------------------------------------------------------------
        float lotFloorY = PadY + 0.045f;
        var carSpecs = new (string prefabName, float scale, float x, float z, float yaw, string colorKey)[]
        {
            // North Row (facing South into lot; 4.4m x 6.4m stalls at uz=140.0..146.4)
            ("Car2",      0.94f, 58.4f, 143.2f, 180f, "Purple"),
            ("Sedan1",    0.92f, 71.6f, 143.2f, 180f, "Cream"),
            ("MicroBus4", 0.90f, 76.0f, 143.2f, 180f, "Silver"),

            // Central Double Island — North row (facing North; uz=129.7..136.0)
            ("MicroBus4", 0.90f, 63.0f, 133.0f,   0f, "Mint"),
            ("Jeep2",     0.92f, 67.4f, 133.0f,   0f, "SkyBlue"),
            ("Car2",      0.94f, 71.8f, 133.0f,   0f, "Red"),

            // Central Double Island — South row (facing South; uz=123.4..129.7)
            ("Sedan1",    0.92f, 63.0f, 126.4f, 180f, "OceanBlue"),
            ("Jeep2",     0.92f, 67.4f, 126.4f, 180f, "Orange"),
            ("Sedan1",    0.92f, 71.8f, 126.4f, 180f, "White"),

            // East Row (facing West into aisle; ux=86.5..93.0)
            ("Sedan1",    0.92f, 89.7f, 134.8f, -90f, "Red"),
            ("Jeep2",     0.92f, 89.7f, 130.4f, -90f, "Yellow"),
            ("Sedan1",    0.92f, 89.7f, 121.6f, -90f, "ForestGreen"),

            // South Row (facing North beside Cafe Patio; uz=114.4..120.8)
            ("Car2",      0.94f, 74.8f, 117.6f,   0f, "Coral"),
            ("MicroBus4", 0.90f, 79.2f, 117.6f,   0f, "SkyBlue"),
        };

        for (int i = 0; i < carSpecs.Length; i++)
        {
            var spec = carSpecs[i];
            string goName = $"ParkedCar_{i + 1:00}_{spec.prefabName}_{spec.colorKey}";
            string prefabPath = $"{VehiclePackPrefabsFolder}/{spec.prefabName}.prefab";
            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefabAsset == null)
            {
                Debug.LogWarning($"[EntranceParkingBuilder] Araç prefabı bulunamadı: {prefabPath}");
                continue;
            }

            // Parent wrapper centered precisely on the parking stall with desired yaw!
            var carRoot = new GameObject(goName);
            carRoot.transform.SetParent(carsParent, false);
            Vector3 stallPos = RelocPos(spec.x, lotFloorY, spec.z);
            carRoot.transform.position = stallPos;
            carRoot.transform.rotation = Quaternion.Euler(0f, spec.yaw, 0f);

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset);
            visual.name = spec.prefabName + "_Visual";
            visual.transform.SetParent(carRoot.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one * spec.scale;

            // Remove any pre-existing colliders inside the pack prefab so we attach one crisp fitted BoxCollider
            foreach (var c in visual.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
            }

            // Convert ALL Built-in Standard materials on the pack vehicle to crisp GPU-instanced URP/Lit materials!
            vehiclePackMats.TryGetValue(spec.colorKey, out Material bodyPaletteMat);
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int mIdx = 0; mIdx < mats.Length; mIdx++)
                {
                    if (mats[mIdx] == null) continue;
                    string mn = mats[mIdx].name.ToLowerInvariant();
                    if (mn.Contains("glass"))
                    {
                        mats[mIdx] = vehGlassMat;
                        changed = true;
                    }
                    else if (mn.Contains("headlight") || mn.Contains("speciallight"))
                    {
                        mats[mIdx] = vehHeadlightMat;
                        changed = true;
                    }
                    else if (bodyPaletteMat != null)
                    {
                        mats[mIdx] = bodyPaletteMat;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }

            // Measure exact local-aligned bounds at identity rotation so we center XZ & plant tires flush on lotFloorY!
            Quaternion savedRot = carRoot.transform.rotation;
            carRoot.transform.rotation = Quaternion.identity;
            Bounds vb = ComputeLocalRenderBounds(visual);
            Vector3 localOffset = new Vector3(
                stallPos.x - vb.center.x,
                lotFloorY - vb.min.y,
                stallPos.z - vb.center.z
            );
            visual.transform.position += localOffset;
            carRoot.transform.rotation = savedRot;

            foreach (Transform t in carRoot.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, staticFlags);
            }

            // Crisp fitted BoxCollider matching the vehicle's exact scaled dimensions!
            var bc = carRoot.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, vb.size.y * 0.5f, 0f);
            bc.size = new Vector3(vb.size.x, vb.size.y, vb.size.z);
        }

        // ------------------------------------------------------------------
        // 4. INTERACTIVE CAFE CARAVAN (BÜFE), CHALKBOARD, PICNIC UMBRELLA & STRING LIGHTS
        // ------------------------------------------------------------------
        float patioY = PadY + 0.145f;

        // 4a. Retro Food Caravan (exact 1:1 4-view model; serving window faces +Z into parking lot!)
        GameObject caravanObj = InstantiateModel(
            "Prop_CafeCaravan.fbx",
            "Cafe_Caravan_Interactive",
            cafeParent,
            RelocPos(59.8f, patioY, 116.2f),
            Quaternion.identity
        );
        if (caravanObj != null)
        {
            RemapMaterials(caravanObj, matLibrary);
            foreach (Transform t in caravanObj.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, staticFlags);
            }

            // Solid chassis blocker collider covering caravan body + stairs/hitch cleanly
            var bodyCol = caravanObj.AddComponent<BoxCollider>();
            bodyCol.center = new Vector3(0.10f, 1.54f, 0.05f);
            bodyCol.size = new Vector3(5.35f, 3.05f, 2.75f);

            // Dedicated raycast target trigger box centered right across the Serving Window (+X side = left-center from lot!)
            var counterTarget = new GameObject("Cafe_ServingCounter_Target");
            counterTarget.transform.SetParent(caravanObj.transform, false);
            counterTarget.transform.localPosition = new Vector3(0.81f, 1.62f, 1.48f);
            var targetCol = counterTarget.AddComponent<BoxCollider>();
            targetCol.isTrigger = true;
            targetCol.size = new Vector3(2.15f, 1.45f, 0.95f);

            // Attach interactive Büfe controller
            var cafeCtrl = caravanObj.AddComponent<ParkingCafeInteractable>();
            cafeCtrl.interactDistance = 5.2f;
            cafeCtrl.counterLocalOffset = new Vector3(0.81f, 1.55f, 1.52f);
            cafeCtrl.counterTargetCollider = targetCol;
        }

        // 4b. A-Frame Chalkboard Menu Stand (placed right beside the entry door & steps, matching Reference Image 4!)
        GameObject boardObj = InstantiateModel(
            "Prop_MenuChalkboard.fbx",
            "Cafe_Menu_Chalkboard",
            cafeParent,
            RelocPos(56.75f, patioY, 117.75f),
            Quaternion.Euler(0f, -12f, 0f)
        );
        if (boardObj != null)
        {
            RemapMaterials(boardObj, matLibrary);
            foreach (Transform t in boardObj.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, staticFlags);
            }
            var bCol = boardObj.AddComponent<BoxCollider>();
            bCol.center = new Vector3(0f, 0.68f, 0f);
            bCol.size = new Vector3(0.88f, 1.36f, 0.56f);
        }

        // 4c. Wooden Picnic Table + Colorful 8-Stripe Umbrella (spacious East side of patio, clear of tow hitch!)
        GameObject picnicObj = InstantiateModel(
            "Prop_PicnicTableUmbrella.fbx",
            "Cafe_PicnicTable_Umbrella",
            cafeParent,
            RelocPos(67.1f, patioY, 116.8f),
            Quaternion.identity
        );
        if (picnicObj != null)
        {
            RemapMaterials(picnicObj, matLibrary);
            foreach (Transform t in picnicObj.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, staticFlags);
            }
            var pCol = picnicObj.AddComponent<BoxCollider>();
            pCol.center = new Vector3(0f, 0.44f, 0f);
            pCol.size = new Vector3(2.02f, 0.88f, 1.82f);
        }

        // 4d. Festive String Lights draped from Lamp Post to Caravan Roof (world-aligned!)
        GameObject stringObj = InstantiateModel(
            "Prop_CafeStringLights.fbx",
            "Cafe_StringLights",
            cafeParent,
            Vector3.zero,
            Quaternion.identity
        );
        if (stringObj != null)
        {
            RemapMaterials(stringObj, matLibrary);
            foreach (var r in stringObj.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ------------------------------------------------------------------
        // 5. CLASSIC BLACK STREETLAMPS + WARM SHADOWLESS LIGHTS (0 Shadow Atlas Cost!)
        // ------------------------------------------------------------------
        Vector3[] lampCoords =
        {
            RelocPos(56.8f, PadY, 123.3f),
            RelocPos(52.5f, PadY, 149.2f),
            RelocPos(85.6f, PadY, 143.0f),
            RelocPos(94.8f, PadY, 121.0f),
        };

        for (int i = 0; i < lampCoords.Length; i++)
        {
            GameObject lampObj = InstantiateModel(
                "Prop_StreetLamp.fbx",
                $"Parking_StreetLamp_{i + 1:00}",
                lightParent,
                lampCoords[i],
                Quaternion.identity
            );
            if (lampObj == null) continue;

            RemapMaterials(lampObj, matLibrary);
            foreach (Transform t in lampObj.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, staticFlags);
            }

            var cap = lampObj.AddComponent<CapsuleCollider>();
            cap.center = new Vector3(0f, 2.25f, 0f);
            cap.radius = 0.22f;
            cap.height = 4.5f;

            // Gentle warm glow — strictly No Shadows so URP Shadow Atlas stays warning-free!
            var lObj = new GameObject($"LampGlow_{i + 1:00}");
            lObj.transform.SetParent(lampObj.transform, false);
            lObj.transform.localPosition = new Vector3(0f, 4.18f, 0f);
            var lt = lObj.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = new Color(1.00f, 0.84f, 0.56f);
            lt.intensity = 3.2f;
            lt.range = 12.5f;
            lt.shadows = LightShadows.None;
        }

        // Warm welcoming awning glow right above the Büfe serving counter
        var cafeGlowObj = new GameObject("Cafe_CounterWarmLight");
        cafeGlowObj.transform.SetParent(lightParent, false);
        cafeGlowObj.transform.position = RelocPos(58.4f, patioY + 2.25f, 118.2f);
        var cafeLt = cafeGlowObj.AddComponent<Light>();
        cafeLt.type = LightType.Point;
        cafeLt.color = new Color(1.00f, 0.85f, 0.54f);
        cafeLt.intensity = 4.2f;
        cafeLt.range = 9.5f;
        cafeLt.shadows = LightShadows.None;

        AssetDatabase.SaveAssets();
        Debug.Log($"[EntranceParkingBuilder] Giriş Kapısı, Otopark ({carSpecs.Length} araç), 4 Sokak Lambası ve Etkileşimli Büfe Karavanı sahneye kuruldu.");
    }

    // =========================================================================
    // HELPERS: PREFAB LOADING, MATERIAL MAPPING & CHALKBOARD MENU GENERATION
    // =========================================================================
    private static Transform CreateGroup(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static GameObject InstantiateModel(string fbxFileName, string instanceName, Transform parent, Vector3 pos, Quaternion rot)
    {
        string path = $"{ModelsFolder}/{fbxFileName}";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null)
        {
            Debug.LogWarning($"[EntranceParkingBuilder] Model bulunamadı: {path}");
            return null;
        }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        inst.name = instanceName;
        inst.transform.SetParent(parent, false);
        inst.transform.position = pos;
        inst.transform.rotation = rot;
        inst.transform.localScale = Vector3.one;
        return inst;
    }

    private static void RemapMaterials(GameObject root, Dictionary<string, Material> lib)
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string rawName = mats[i].name;
                // Strip Unity " (Instance)" or Blender ".001" suffix cleanly
                int dotIdx = rawName.IndexOf('.');
                string cleanName = dotIdx > 0 ? rawName.Substring(0, dotIdx) : rawName;
                cleanName = cleanName.Replace(" (Instance)", "").Trim();

                if (lib.TryGetValue(cleanName, out Material mapped))
                {
                    mats[i] = mapped;
                    changed = true;
                }
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    private static void ReplaceMaterialBySubstring(GameObject root, string lowerSubstr, Material replacement)
    {
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] != null && mats[i].name.ToLowerInvariant().Contains(lowerSubstr))
                {
                    mats[i] = replacement;
                    changed = true;
                }
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    private static Dictionary<string, Material> BuildSharedMaterialLibrary(Texture2D chalkboardTex)
    {
        var lib = new Dictionary<string, Material>();

        // Parking Lot, Curved Road & Cafe Patio (2K PBR Travertine Sidewalk Pavers + 16x Anisotropic Filtering!)
        Texture2D asphaltTex     = ConfigureAndLoadLowRoadTexture("Asphalt015_1K_Color.jpeg", false, false, 1024);
        Texture2D patioColorTex  = ConfigureAndLoadLowRoadTexture("Tex_Cafe_BeigePavers_Albedo.png", false, false, 2048);
        Texture2D patioNormTex   = ConfigureAndLoadLowRoadTexture("Tex_Cafe_BeigePavers_Normal.png", true, true, 2048);
        Texture2D patioMetSmTex  = ConfigureAndLoadLowRoadTexture("Tex_Cafe_BeigePavers_MetallicSmoothness.png", false, true, 2048);
        Texture2D patioAoTex     = ConfigureAndLoadLowRoadTexture("Tex_Cafe_BeigePavers_AO.png", false, true, 2048);

        Material parkingAsphaltMat = GetOrCreateMat("Mat_Parking_Asphalt", new Color(0.51f, 0.51f, 0.51f), 0.14f, 0.00f);
        ApplyTexturesToMat(parkingAsphaltMat, asphaltTex, null, 0f);
        lib["Mat_Parking_Asphalt"]    = parkingAsphaltMat;
        lib["Mat_Road_MarkedAsphalt"] = parkingAsphaltMat;

        lib["Mat_Parking_Curb"]      = GetOrCreateMat("Mat_Parking_Curb",      new Color(0.80f, 0.79f, 0.76f), 0.18f, 0.00f);
        lib["Mat_Parking_LineWhite"] = GetOrCreateMat("Mat_Parking_LineWhite", new Color(0.95f, 0.95f, 0.93f), 0.22f, 0.00f);

        Material patioStoneMat = GetOrCreateMat("Mat_Cafe_StoneTile", Color.white, 1.0f, 0.00f);
        ApplyTexturesToMat(patioStoneMat, patioColorTex, patioNormTex, 0.85f);
        if (patioMetSmTex != null && patioStoneMat.HasProperty("_MetallicGlossMap"))
        {
            patioStoneMat.SetTexture("_MetallicGlossMap", patioMetSmTex);
            patioStoneMat.EnableKeyword("_METALLICSPECGLOSSMAP");
            if (patioStoneMat.HasProperty("_SmoothnessTextureChannel")) patioStoneMat.SetFloat("_SmoothnessTextureChannel", 0f);
        }
        if (patioAoTex != null && patioStoneMat.HasProperty("_OcclusionMap"))
        {
            patioStoneMat.SetTexture("_OcclusionMap", patioAoTex);
            if (patioStoneMat.HasProperty("_OcclusionStrength")) patioStoneMat.SetFloat("_OcclusionStrength", 0.72f);
        }
        Vector2 paverTile = new Vector2(1.05f, 1.05f);
        if (patioStoneMat.HasProperty("_BaseMap"))          patioStoneMat.SetTextureScale("_BaseMap", paverTile);
        if (patioStoneMat.HasProperty("_BumpMap"))          patioStoneMat.SetTextureScale("_BumpMap", paverTile);
        if (patioStoneMat.HasProperty("_MetallicGlossMap")) patioStoneMat.SetTextureScale("_MetallicGlossMap", paverTile);
        if (patioStoneMat.HasProperty("_OcclusionMap"))     patioStoneMat.SetTextureScale("_OcclusionMap", paverTile);
        EditorUtility.SetDirty(patioStoneMat);
        lib["Mat_Cafe_StoneTile"] = patioStoneMat;

        lib["Mat_Cafe_TileGrout"]    = GetOrCreateMat("Mat_Cafe_TileGrout",    new Color(0.19f, 0.18f, 0.17f), 0.10f, 0.00f);

        // Grand Gate, Guardhouse, Curbs, Wooden Fences & Lush Flowering Bushes (Hand-Painted PBR Albedo + Normal!)
        Texture2D woodAlbedo     = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_WoodPlank_Albedo.png", false, false, 1024);
        Texture2D woodNormal     = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_WoodPlank_Normal.png", true,  true,  1024);
        Texture2D logEndAlbedo   = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_LogEnd_Albedo.png",    false, false, 1024);
        Texture2D logEndNormal   = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_LogEnd_Normal.png",    true,  true,  1024);
        Texture2D shingleAlbedo  = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_Shingles_Albedo.png",  false, false, 1024);
        Texture2D shingleNormal  = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_Shingles_Normal.png",  true,  true,  1024);
        Texture2D stoneAlbedo    = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_StoneBlock_Albedo.png",false, false, 1024);
        Texture2D stoneNormal    = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_StoneBlock_Normal.png",true,  true,  1024);
        Texture2D stoneWallAlb   = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_StoneWall_Albedo.png", false, false, 1024);
        Texture2D stoneWallNorm  = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_StoneWall_Normal.png", true,  true,  1024);
        Texture2D bushAlbedo     = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_BushLeaves_Albedo.png",false, false, 1024);
        Texture2D bushNormal     = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_BushLeaves_Normal.png",true,  true,  1024);
        Texture2D ironAlbedo     = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_ForgedIron_Albedo.png",false, false, 1024);
        Texture2D ironNormal     = ConfigureAndLoadTex(GateTexturesFolder, "Tex_Gate_ForgedIron_Normal.png",true,  true,  1024);

        // Give concrete curbs subtle weathered limestone grain too!
        ApplyTexturesToMat(lib["Mat_Parking_Curb"], stoneAlbedo, stoneNormal, 0.42f);

        Material MatTex(string name, Color tint, float smooth, float metal, Texture2D alb, Texture2D nrm, float bump)
        {
            var m = GetOrCreateMat(name, tint, smooth, metal);
            ApplyTexturesToMat(m, alb, nrm, bump);
            return m;
        }

        lib["Mat_Stone_Light"]       = MatTex("Mat_Stone_Light",       new Color(0.86f, 0.81f, 0.72f), 0.14f, 0.00f, stoneAlbedo,   stoneNormal,   0.62f);
        lib["Mat_Stone_Mid"]         = MatTex("Mat_Stone_Mid",         new Color(0.72f, 0.66f, 0.58f), 0.12f, 0.00f, stoneAlbedo,   stoneNormal,   0.65f);
        lib["Mat_Stone_Warm"]        = MatTex("Mat_Stone_Warm",        new Color(0.80f, 0.71f, 0.58f), 0.14f, 0.00f, stoneAlbedo,   stoneNormal,   0.62f);
        lib["Mat_Stone_Mortar"]      = MatTex("Mat_Stone_Mortar",      new Color(0.50f, 0.46f, 0.41f), 0.08f, 0.00f, stoneAlbedo,   stoneNormal,   0.50f);
        lib["Mat_Stone_Cap"]         = MatTex("Mat_Stone_Cap",         new Color(0.89f, 0.85f, 0.78f), 0.16f, 0.00f, stoneAlbedo,   stoneNormal,   0.46f);
        lib["Mat_Booth_StoneBase"]   = MatTex("Mat_Booth_StoneBase",   new Color(0.98f, 0.96f, 0.93f), 0.14f, 0.00f, stoneWallAlb,  stoneWallNorm, 0.82f);
        lib["Mat_Booth_Shingles"]    = MatTex("Mat_Booth_Shingles",    new Color(0.98f, 0.96f, 0.94f), 0.18f, 0.00f, shingleAlbedo, shingleNormal, 0.86f);
        lib["Mat_Gate_TimberLog"]    = MatTex("Mat_Gate_TimberLog",    new Color(0.68f, 0.42f, 0.21f), 0.18f, 0.00f, woodAlbedo,    woodNormal,    0.70f);
        lib["Mat_Gate_Wood"]         = MatTex("Mat_Gate_Wood",         new Color(0.76f, 0.50f, 0.27f), 0.20f, 0.00f, woodAlbedo,    woodNormal,    0.66f);
        lib["Mat_Gate_WoodVertical"] = MatTex("Mat_Gate_WoodVertical", new Color(0.73f, 0.47f, 0.24f), 0.19f, 0.00f, woodAlbedo,    woodNormal,    0.68f);
        lib["Mat_Gate_WoodDark"]     = MatTex("Mat_Gate_WoodDark",     new Color(0.56f, 0.34f, 0.17f), 0.16f, 0.00f, woodAlbedo,    woodNormal,    0.68f);
        lib["Mat_Gate_SignBoard"]    = MatTex("Mat_Gate_SignBoard",    new Color(0.85f, 0.62f, 0.35f), 0.22f, 0.00f, woodAlbedo,    woodNormal,    0.60f);
        lib["Mat_Gate_LogEnd"]       = MatTex("Mat_Gate_LogEnd",       Color.white,                    0.18f, 0.00f, logEndAlbedo,  logEndNormal,  0.55f);
        lib["Mat_Iron_Dark"]         = MatTex("Mat_Iron_Dark",         new Color(0.18f, 0.19f, 0.21f), 0.48f, 0.72f, ironAlbedo,    ironNormal,    0.45f);
        lib["Mat_Booth_Glass"]       = GetOrCreateMat("Mat_Booth_Glass",       new Color(0.22f, 0.34f, 0.42f), 0.88f, 0.18f);
        lib["Mat_Bush_Leaf"]         = MatTex("Mat_Bush_Leaf",         new Color(0.45f, 0.58f, 0.38f), 0.14f, 0.00f, bushAlbedo,    bushNormal,    0.35f);
        lib["Mat_Bush_LeafMid"]      = MatTex("Mat_Bush_LeafMid",      new Color(0.76f, 0.92f, 0.66f), 0.16f, 0.00f, bushAlbedo,    bushNormal,    0.32f);
        lib["Mat_Bush_LeafBright"]   = MatTex("Mat_Bush_LeafBright",   new Color(1.00f, 1.00f, 0.86f), 0.18f, 0.00f, bushAlbedo,    bushNormal,    0.28f);
        lib["Mat_Bush_FlowerWhite"]  = GetOrCreateMat("Mat_Bush_FlowerWhite",  new Color(0.98f, 0.97f, 0.93f), 0.28f, 0.00f);
        lib["Mat_Bush_FlowerGold"]   = GetOrCreateMat("Mat_Bush_FlowerGold",   new Color(0.96f, 0.78f, 0.22f), 0.35f, 0.00f);

        // Cafe Caravan (Exact 1:1 Palette), Umbrella, Chalkboard & Streetlamps
        lib["Mat_Caravan_Cream"]       = GetOrCreateMat("Mat_Caravan_Cream",       new Color(0.95f, 0.91f, 0.78f), 0.42f, 0.02f);
        lib["Mat_Caravan_Yellow"]      = GetOrCreateMat("Mat_Caravan_Yellow",      new Color(0.93f, 0.68f, 0.17f), 0.44f, 0.03f);
        lib["Mat_Caravan_YellowLight"] = GetOrCreateMat("Mat_Caravan_YellowLight", new Color(0.96f, 0.79f, 0.30f), 0.44f, 0.02f);
        lib["Mat_Caravan_Accent"]      = GetOrCreateMat("Mat_Caravan_Accent",      new Color(0.92f, 0.46f, 0.56f), 0.44f, 0.02f);
        lib["Mat_Cafe_Wood"]           = GetOrCreateMat("Mat_Cafe_Wood",           new Color(0.76f, 0.54f, 0.32f), 0.24f, 0.00f);
        lib["Mat_Cafe_WoodDark"]       = GetOrCreateMat("Mat_Cafe_WoodDark",       new Color(0.48f, 0.33f, 0.20f), 0.20f, 0.00f);
        lib["Mat_Caravan_TrimTaupe"]   = GetOrCreateMat("Mat_Caravan_TrimTaupe",   new Color(0.58f, 0.52f, 0.44f), 0.28f, 0.00f);
        lib["Mat_Caravan_Steel"]       = GetOrCreateMat("Mat_Caravan_Steel",       new Color(0.70f, 0.72f, 0.74f), 0.55f, 0.48f);
        lib["Mat_Awning_Yellow"]       = GetOrCreateMat("Mat_Awning_Yellow",       new Color(0.96f, 0.76f, 0.24f), 0.22f, 0.00f);
        lib["Mat_Awning_White"]        = GetOrCreateMat("Mat_Awning_White",        new Color(0.98f, 0.97f, 0.93f), 0.22f, 0.00f);
        lib["Mat_Caravan_Interior"]    = GetOrCreateMat("Mat_Caravan_Interior",    new Color(0.28f, 0.22f, 0.17f), 0.14f, 0.00f);
        lib["Mat_Caravan_Glass"]       = GetOrCreateTransparentGlassMat("Mat_Caravan_Glass", new Color(0.55f, 0.68f, 0.74f, 0.28f), 0.92f);
        lib["Mat_Caravan_DoorGlass"]   = GetOrCreateMat("Mat_Caravan_DoorGlass",   new Color(0.24f, 0.29f, 0.32f), 0.86f, 0.12f);
        lib["Mat_Cafe_Chrome"]         = GetOrCreateMat("Mat_Cafe_Chrome",         new Color(0.86f, 0.88f, 0.90f), 0.78f, 0.82f);
        lib["Mat_Cafe_Cup"]            = GetOrCreateMat("Mat_Cafe_Cup",            new Color(0.97f, 0.96f, 0.93f), 0.50f, 0.00f);
        lib["Mat_Cafe_WarmGlow"]       = GetOrCreateMat("Mat_Cafe_WarmGlow",       new Color(1.00f, 0.78f, 0.30f), 0.35f, 0.00f, new Color(1.55f, 1.05f, 0.32f));
        lib["Mat_Lamp_Glow"]           = GetOrCreateMat("Mat_Lamp_Glow",           new Color(1.00f, 0.92f, 0.68f), 0.40f, 0.00f, new Color(1.90f, 1.50f, 0.78f));

        lib["Mat_Umbrella_Pole"]     = GetOrCreateMat("Mat_Umbrella_Pole",     new Color(0.88f, 0.89f, 0.91f), 0.62f, 0.65f);
        lib["Mat_Umbrella_Cyan"]     = GetOrCreateMat("Mat_Umbrella_Cyan",     new Color(0.22f, 0.78f, 0.86f), 0.24f, 0.00f);
        lib["Mat_Umbrella_White"]    = GetOrCreateMat("Mat_Umbrella_White",    new Color(0.98f, 0.97f, 0.94f), 0.24f, 0.00f);
        lib["Mat_Umbrella_Gold"]     = GetOrCreateMat("Mat_Umbrella_Gold",     new Color(0.97f, 0.78f, 0.22f), 0.24f, 0.00f);
        lib["Mat_Umbrella_Coral"]    = GetOrCreateMat("Mat_Umbrella_Coral",    new Color(0.94f, 0.38f, 0.36f), 0.24f, 0.00f);

        Material chalkMat = GetOrCreateMat("Mat_Cafe_Chalkboard", Color.white, 0.14f, 0.00f);
        if (chalkboardTex != null)
        {
            if (chalkMat.HasProperty("_BaseMap")) chalkMat.SetTexture("_BaseMap", chalkboardTex);
            else chalkMat.mainTexture = chalkboardTex;
            EditorUtility.SetDirty(chalkMat);
        }
        lib["Mat_Cafe_Chalkboard"] = chalkMat;

        // Shared Car Sub-materials
        lib["Mat_Car_Body"]      = GetOrCreateMat("Mat_Car_Body",      new Color(0.24f, 0.54f, 0.86f), 0.64f, 0.16f);
        lib["Mat_Car_Glass"]     = GetOrCreateMat("Mat_Car_Glass",     new Color(0.16f, 0.23f, 0.30f), 0.90f, 0.22f);
        lib["Mat_Car_Trim"]      = GetOrCreateMat("Mat_Car_Trim",      new Color(0.14f, 0.15f, 0.17f), 0.26f, 0.10f);
        lib["Mat_Car_Tire"]      = GetOrCreateMat("Mat_Car_Tire",      new Color(0.13f, 0.13f, 0.14f), 0.14f, 0.00f);
        lib["Mat_Car_Rim"]       = GetOrCreateMat("Mat_Car_Rim",       new Color(0.84f, 0.86f, 0.89f), 0.72f, 0.78f);
        lib["Mat_Car_Headlight"] = GetOrCreateMat("Mat_Car_Headlight", new Color(0.98f, 0.96f, 0.86f), 0.80f, 0.05f, new Color(0.45f, 0.42f, 0.30f));
        lib["Mat_Car_Taillight"] = GetOrCreateMat("Mat_Car_Taillight", new Color(0.88f, 0.16f, 0.14f), 0.75f, 0.05f, new Color(0.35f, 0.05f, 0.04f));

        return lib;
    }

    private static Texture2D ConfigureAndLoadLowRoadTexture(string fileName, bool isNormalMap, bool isLinearData = false, int maxSize = 1024)
    {
        return ConfigureAndLoadTex(LowRoadTexturesFolder, fileName, isNormalMap, isLinearData, maxSize);
    }

    private static Texture2D ConfigureAndLoadTex(string folder, string fileName, bool isNormalMap, bool isLinearData = false, int maxSize = 1024)
    {
        string texPath = $"{folder}/{fileName}";
        var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (importer != null)
        {
            bool dirty = false;
            TextureImporterType targetType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (importer.textureType != targetType) { importer.textureType = targetType; dirty = true; }
            bool wantSRGB = !isNormalMap && !isLinearData;
            if (!isNormalMap && importer.sRGBTexture != wantSRGB) { importer.sRGBTexture = wantSRGB; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (importer.filterMode != FilterMode.Trilinear) { importer.filterMode = FilterMode.Trilinear; dirty = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
            if (importer.anisoLevel != 16) { importer.anisoLevel = 16; dirty = true; }
            if (importer.maxTextureSize != maxSize) { importer.maxTextureSize = maxSize; dirty = true; }
            if (dirty) importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
    }

    private static void ApplyTexturesToMat(Material mat, Texture2D baseMap, Texture2D normalMap, float bumpScale)
    {
        if (mat == null) return;
        if (baseMap != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseMap);
            else mat.mainTexture = baseMap;
        }
        if (normalMap != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normalMap);
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
            mat.EnableKeyword("_NORMALMAP");
        }
        else
        {
            if (mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", null);
            mat.DisableKeyword("_NORMALMAP");
        }
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
    }

    private static Bounds ComputeLocalRenderBounds(GameObject root)
    {
        var rends = root.GetComponentsInChildren<Renderer>(true);
        if (rends.Length == 0) return new Bounds(root.transform.position, new Vector3(2f, 1.6f, 4.2f));
        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        return b;
    }

    private static Dictionary<string, Material> BuildVehiclePackPaletteMaterials(out Material glassMat, out Material headlightMat)
    {
        // Glossy tinted URP/Lit car window glass & warm headlights (replaces pack's Built-in Standard shaders!)
        glassMat = GetOrCreateMat("Mat_VehPack_Glass", new Color(0.16f, 0.25f, 0.34f, 1f), 0.94f, 0.26f);
        headlightMat = GetOrCreateMat("Mat_VehPack_Headlights", new Color(0.98f, 0.96f, 0.86f, 1f), 0.78f, 0.05f, new Color(0.55f, 0.50f, 0.36f));

        var dict = new Dictionary<string, Material>();
        string[] paletteKeys =
        {
            "Red", "Yellow", "Mint", "SkyBlue", "OceanBlue", "Purple",
            "Cream", "White", "Orange", "Silver", "ForestGreen", "Coral"
        };

        foreach (string key in paletteKeys)
        {
            string texPath = $"{VehiclePalettesFolder}/PixelColors_{key}.png";
            var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (importer != null)
            {
                bool dirty = false;
                if (importer.filterMode != FilterMode.Point) { importer.filterMode = FilterMode.Point; dirty = true; }
                if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (dirty) importer.SaveAndReimport();
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            var mat = GetOrCreateMat($"Mat_VehPack_{key}", Color.white, 0.54f, 0.10f);
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                else mat.mainTexture = tex;
                EditorUtility.SetDirty(mat);
            }
            dict[key] = mat;
        }

        return dict;
    }

    private static Material GetOrCreateMat(string matName, Color color, float smoothness, float metallic, Color? emissionColor = null)
    {
        string path = $"{MaterialsFolder}/{matName}.mat";
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("Standard");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(s) { name = matName };
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = s;
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        else mat.color = color;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

        if (emissionColor.HasValue && mat.HasProperty("_EmissionColor"))
        {
            mat.SetColor("_EmissionColor", emissionColor.Value);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            mat.DisableKeyword("_EMISSION");
        }

        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void SpawnStylizedBushInstance(
        string name, Transform parent, Vector3 worldPos, float yawDeg, Vector3 scale, Material bushMat, StaticEditorFlags staticFlags)
    {
        GameObject bushObj = InstantiateModel("Prop_StylizedBush.fbx", name, parent, worldPos, Quaternion.Euler(0f, yawDeg, 0f));
        if (bushObj == null) return;
        bushObj.transform.localScale = scale;
        foreach (var r in bushObj.GetComponentsInChildren<Renderer>(true))
        {
            var matsArr = r.sharedMaterials;
            for (int mi = 0; mi < matsArr.Length; mi++) matsArr[mi] = bushMat;
            r.sharedMaterials = matsArr;
        }
        foreach (Transform t in bushObj.GetComponentsInChildren<Transform>(true))
        {
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, staticFlags);
        }
    }

    private static float SampleTerrainGroundY(float wx, float wz, float fallbackY)
    {
        int mask = ~(1 << 4); // Ignore Water layer
        var hits = Physics.RaycastAll(new Vector3(wx, 80f, wz), Vector3.down, 160f, mask, QueryTriggerInteraction.Ignore);
        float bestY = float.NegativeInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            string hn = hits[i].collider.name.ToLowerInvariant();
            if (hn.Contains("tree") || hn.Contains("pine") || hn.Contains("bridge") || hn.Contains("lamp") || hn.Contains("fence"))
                continue;
            if (hits[i].point.y > bestY)
                bestY = hits[i].point.y;
        }
        return bestY > float.NegativeInfinity ? bestY : fallbackY;
    }

    private static Material BuildStylizedBushCutoutMaterial()
    {
        string texPath = $"{GateTexturesFolder}/Tex_StylizedBush_RGBA.png";
        var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (importer != null)
        {
            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (importer.filterMode != FilterMode.Trilinear) { importer.filterMode = FilterMode.Trilinear; dirty = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; dirty = true; }
            if (importer.anisoLevel != 16) { importer.anisoLevel = 16; dirty = true; }
            if (importer.maxTextureSize != 1024) { importer.maxTextureSize = 1024; dirty = true; }
            if (dirty) importer.SaveAndReimport();
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        var mat = GetOrCreateMat("Mat_StylizedBush_Cutout", Color.white, 0.08f, 0.00f);
        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            else mat.mainTexture = tex;
        }
        // Double-sided URP Alpha-Clipped foliage (crisp leaf silhouettes, real shadows, zero sorting artifacts!)
        if (mat.HasProperty("_Surface"))   mat.SetFloat("_Surface", 0f);
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
        if (mat.HasProperty("_Cutoff"))    mat.SetFloat("_Cutoff", 0.42f);
        if (mat.HasProperty("_Cull"))      mat.SetFloat("_Cull", 0f); // Render Face = Both
        mat.SetOverrideTag("RenderType", "TransparentCutout");
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.renderQueue = (int)RenderQueue.AlphaTest;
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material GetOrCreateTransparentGlassMat(string matName, Color tintAlpha, float smoothness)
    {
        var mat = GetOrCreateMat(matName, tintAlpha, smoothness, 0.06f);
        // Configure URP/Lit Transparent mode so kitchen interior is cleanly visible through all 3 caravan windows!
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    /// <summary>
    /// Generates a charming low-poly chalk-menu board texture (subtle dark slate with crisp chalk header,
    /// divider, coffee cup doodle, and menu lines) so the A-frame sidewalk sign looks authentic close up!
    /// </summary>
    private static Texture2D EnsureChalkboardMenuTexture()
    {
        string assetPath = $"{TexturesFolder}/Tex_Cafe_ChalkboardMenu.png";
        string fullPath = Path.Combine(Directory.GetCurrentDirectory(), assetPath);

        if (!File.Exists(fullPath))
        {
            const int w = 256;
            const int h = 320;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var bg = new Color32(34, 38, 40, 255);
            var chalk = new Color32(236, 234, 222, 255);
            var gold = new Color32(244, 196, 86, 255);
            var pixels = new Color32[w * h];
            var rng = new System.Random(101);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int n = rng.Next(-6, 7);
                    pixels[y * w + x] = new Color32(
                        (byte)Mathf.Clamp(bg.r + n, 20, 52),
                        (byte)Mathf.Clamp(bg.g + n, 24, 56),
                        (byte)Mathf.Clamp(bg.b + n, 26, 58),
                        255);
                }
            }

            void DrawRect(int x0, int y0, int rw, int rh, Color32 c)
            {
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(h, y0 + rh); y++)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(w, x0 + rw); x++)
                        pixels[y * w + x] = c;
            }

            // Chalk border frame
            DrawRect(14, 14, w - 28, 3, chalk);
            DrawRect(14, h - 17, w - 28, 3, chalk);
            DrawRect(14, 14, 3, h - 28, chalk);
            DrawRect(w - 17, 14, 3, h - 28, chalk);

            // Header bar ("BUFE" stylized chalk blocks + divider)
            DrawRect(42, h - 54, w - 84, 14, gold);
            DrawRect(30, h - 72, w - 60, 3, chalk);

            // Stylized chalk menu rows (4 items with price dots on right!)
            int[] rowYs = { h - 108, h - 148, h - 188, h - 228 };
            int[] titleLens = { 96, 118, 108, 112 };
            for (int i = 0; i < rowYs.Length; i++)
            {
                DrawRect(32, rowYs[i], titleLens[i], 9, chalk);
                DrawRect(32, rowYs[i] - 14, titleLens[i] - 24, 5, new Color32(180, 185, 178, 255));
                DrawRect(w - 64, rowYs[i], 32, 9, gold);
            }

            // Cute stylized coffee cup doodle at bottom center
            DrawRect(108, 34, 40, 26, chalk);
            DrawRect(148, 40, 8, 14, chalk);
            DrawRect(98, 28, 60, 5, gold);
            DrawRect(118, 66, 4, 12, gold);
            DrawRect(132, 68, 4, 12, gold);

            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static void EnsureFolder(string parent, string folderName)
    {
        string path = $"{parent}/{folderName}";
        if (!AssetDatabase.IsValidFolder(path))
        {
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
