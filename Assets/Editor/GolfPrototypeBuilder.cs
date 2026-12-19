using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using GolfPrototype;
using HardArtcore.ShoreLine;
using HardArtcore.ShoreLine.Editor;

[InitializeOnLoad]
public static class GolfPrototypeBuilder
{
    private const string FbxAssetPath = "Assets/Models/GolfEnvironment_Custom.fbx";
    private const string UserStoreFbxPath = "Assets/Models/UserExports/GolfStore_Unity.fbx";
    private const string UserCharFbxPath = "Assets/Models/UserExports/GolfCharacter_Unity.fbx";
    private const string GolfCartFbxPath = "Assets/Models/GolfCart/GolfCart.fbx";
    private const string GolfCartTexFolder = "Assets/Models/GolfCart/Textures";
    private const string UserStoreTexFolder = "Assets/Models/UserExports/textures";
    private const string PlayerAnimatorPath = "Assets/Animations/GolfPlayerAnimator.controller";
    private const string SceneOutputPath = "Assets/Scenes/GolfPrototype.unity";
    private const string AutoBuildVersionKey = "GolfPrototype_SealCaveArchTopAndIntactTunnel_V179";
    private const string ToolsFolder = "Assets/Models/Tools";
    private const string GolfBallFbxPath = "Assets/Models/GolfBall/GolfBallLowPoly.fbx";
    private const string GolfBallNormalPath = "Assets/Models/GolfBall/Textures/NormalGolf.png";
    private const string Ground033Folder = "Assets/Models/Textures/Ground033";
    private const string HudIconsFolder = "Assets/Resources/UI/Icons";

    private const string ShoreLinePresetMatPath = "Assets/HardArtcore/ShoreLine/Materials/Presets/Water_Tropical.mat";
    private const string SimpleWaterMatPath = "Assets/UnrealtechnologDev AS Publisher/Simple Water Shader Package/WaterShader/Water.mat";
    private const string TexturesFolder = "Assets/Models/Textures";
    private const string ManifestAssetPath = "Assets/Models/Textures/material_texture_map.txt";

    static GolfPrototypeBuilder()
    {
        EditorApplication.delayCall += AutoBuildIfNeeded;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorApplication.delayCall += AutoBuildIfNeeded;
        }
    }

    private static void AutoBuildIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetBool(AutoBuildVersionKey, false) && System.IO.File.Exists(SceneOutputPath)) return;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(FbxAssetPath) == null) return;

        EditorPrefs.SetBool(AutoBuildVersionKey, true);
        BuildAndOpenScene();
    }

    [MenuItem("Golf Prototype/Build & Open Custom Map Scene")]
    public static void BuildAndOpenScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[GolfPrototypeBuilder] Play Mode aktifken sahne yeniden oluşturulamaz. Önce Play Mode'dan çıkın.");
            return;
        }
        AssetDatabase.Refresh();

        var fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxAssetPath);
        if (fbxPrefab == null)
        {
            Debug.LogError($"GolfEnvironment_Custom.fbx bulunamadı: {FbxAssetPath}");
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ------------------------------------------------------------------
        // 1. Skybox, Sun, Fog & URP Post-Processing Atmosphere
        // ------------------------------------------------------------------
        SetupAtmosphereLighting();

        try
        {
            SetupPostProcessingVolume();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("Post-Processing Volume kurulurken uyarı oluştu, sahne devam ediyor: " + ex.Message);
        }

        // ------------------------------------------------------------------
        // 2. Instantiate User's Copied Blender Map
        // ------------------------------------------------------------------
        var mapInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
        mapInstance.name = "GolfEnvironment_CustomMap";
        mapInstance.transform.position = Vector3.zero;
        mapInstance.transform.rotation = Quaternion.identity;

        // Ensure ShoreLine URP Renderer Feature is installed on all active renderers (Depth + Opaque for foam/refraction/caustics!)
        EnsureShoreLineRendererFeaturesInstalled();
        Material riverWaterMat = GetOrCreateTunedShoreLineWaterMaterial();
        if (riverWaterMat == null) riverWaterMat = GetOrCreateTunedSimpleWaterMaterial();

        var customMaterials = BuildCustomMapMaterials();
        Collider mainGroundCollider = null;
        Collider waterSurfaceCollider = null;
        var boundaryPoints = new List<(int index, Vector3 pos)>();
        var colliderRoot = new GameObject("Fast_Obstacle_Colliders");

        const StaticEditorFlags staticFlags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic;

        foreach (Transform child in mapInstance.GetComponentsInChildren<Transform>())
        {
            string n = child.name;
            string lowerName = n.ToLowerInvariant();

            // GolfStore_Custom is now embedded directly inside GolfMap_Master.blend -> let SetupUserGolfStore configure it cleanly!
            if (IsSelfOrDescendantOf(child, "golfstore_custom"))
            {
                continue;
            }

            // Remove Shopkeeper_NPC completely per user request (store door handles [E] interaction directly)
            if (lowerName.Contains("shopkeeper_npc"))
            {
                child.gameObject.SetActive(false);
                continue;
            }

            GameObjectUtility.SetStaticEditorFlags(child.gameObject, staticFlags);

            // Collect ordered boundary loop markers from Custom_Perimeter_Fence
            if (n.StartsWith("Marker_Boundary_"))
            {
                string numStr = n.Substring("Marker_Boundary_".Length);
                if (int.TryParse(numStr, out int bIdx))
                {
                    boundaryPoints.Add((bIdx, child.position));
                }
                continue;
            }

            // Create ultra-fast CapsuleCollider for each playable tree
            if (n.StartsWith("Marker_TreeCol_"))
            {
                Vector3 s = child.lossyScale;
                var cObj = new GameObject("TreeCol_" + n.Substring("Marker_TreeCol_".Length));
                cObj.transform.SetParent(colliderRoot.transform);
                cObj.transform.position = child.position;
                var cap = cObj.AddComponent<CapsuleCollider>();
                float width = Mathf.Min(Mathf.Abs(s.x), Mathf.Abs(s.z));
                cap.radius = Mathf.Clamp(width * 0.22f, 0.42f, 1.15f);
                cap.height = Mathf.Max(3.0f, Mathf.Abs(s.y));
                continue;
            }

            // Skip legacy coarse Marker_RockCol_* BoxColliders — Merged_Rocks now uses a millimeter-exact static MeshCollider
            // so the player & cart can get right up close to every boulder face without hitting invisible air boxes!
            if (n.StartsWith("Marker_RockCol_"))
            {
                continue;
            }

            var mf = child.GetComponent<MeshFilter>();
            var rend = child.GetComponent<Renderer>();
            if (mf == null || mf.sharedMesh == null) continue;

            string lower = n.ToLowerInvariant();

            if (rend != null)
            {
                foreach (var m in rend.sharedMaterials)
                {
                    if (m != null && !m.enableInstancing) m.enableInstancing = true;
                }
            }

            // Apply ShoreLine: Stylized Water for URP ONLY to actual water surface meshes + trigger collider for Buoyancy
            if (lower.StartsWith("water_") || lower.Contains("river_water"))
            {
                // Disable BatchingStatic on dynamic Gerstner-wave water surface so vertex waves & WaterSurface bounds work cleanly
                GameObjectUtility.SetStaticEditorFlags(child.gameObject, 0);

                if (rend != null)
                {
                    if (riverWaterMat != null) rend.sharedMaterial = riverWaterMat;
                    rend.shadowCastingMode = ShadowCastingMode.Off;
                    rend.receiveShadows = true;
                }

                // Attach official ShoreLine WaterSurface component (Asset mesh mode, OceanMode off) for wave bounds & WaterTuning sync
                var waterSurf = child.GetComponent<WaterSurface>();
                if (waterSurf == null) waterSurf = child.gameObject.AddComponent<WaterSurface>();
                waterSurf.OceanMode = false;
                waterSurf.MeshSource = MeshSource.Asset;
                waterSurf.RefreshWaveCache();

                // Non-blocking MeshCollider on Layer 4 ("Water") so Raycast hits exact river surface while CharacterController never bumps into it
                child.gameObject.layer = 4; // Built-in "Water" layer
                var wmc = child.gameObject.AddComponent<MeshCollider>();
                wmc.sharedMesh = mf.sharedMesh;
                waterSurfaceCollider = wmc;

                // Create Cull-Front underside water ceiling so looking UP from underwater shows shimmering sunlit water instead of empty void!
                var underMat = GetOrCreateUnderwaterSurfaceMat();
                if (underMat != null)
                {
                    var underObj = new GameObject("River_Water_Underside");
                    underObj.layer = 4;
                    underObj.transform.SetParent(child, false);
                    underObj.transform.localPosition = new Vector3(0f, -0.02f, 0f);
                    underObj.transform.localRotation = Quaternion.identity;
                    underObj.transform.localScale = Vector3.one;
                    var uMf = underObj.AddComponent<MeshFilter>();
                    uMf.sharedMesh = mf.sharedMesh;
                    var uMr = underObj.AddComponent<MeshRenderer>();
                    uMr.sharedMaterial = underMat;
                    uMr.shadowCastingMode = ShadowCastingMode.Off;
                    uMr.receiveShadows = false;
                }
                continue;
            }

            if (lower.Contains("river_volume"))
            {
                // Disable River_Volume_Interior so it does not intersect River_Water_Surface
                // and trigger false depth-based white foam patches in Simple Water Shader!
                child.gameObject.SetActive(false);
                continue;
            }

            // Apply multiplicative CaveWaterShade shader to Cave_WaterShade (no collider, no shadows)
            if (lower.Contains("cave_watershade"))
            {
                if (rend != null)
                {
                    rend.sharedMaterial = GetOrCreateCaveWaterShadeMat();
                    rend.shadowCastingMode = ShadowCastingMode.Off;
                }
                continue;
            }

            // Remap any textured materials from manifest + Cave_Rock vertex-color shader + legacy cave/glass materials
            if (rend != null)
            {
                var mats = rend.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string mName = mats[i].name;
                    if (customMaterials.TryGetValue(mName, out Material replacement))
                    {
                        mats[i] = replacement;
                        changed = true;
                    }
                    else if (mName.Contains("OuterSpruceCard_A"))
                    {
                        mats[i] = GetOrCreateOuterSpruceCardMat("OuterSpruceCard_A", "OuterSpruceCard_A.png");
                        changed = true;
                    }
                    else if (mName.Contains("OuterSpruceCard_B"))
                    {
                        mats[i] = GetOrCreateOuterSpruceCardMat("OuterSpruceCard_B", "OuterSpruceCard_B.png");
                        changed = true;
                    }
                    else if (mName.Contains("CaveEntranceStone"))
                    {
                        mats[i] = GetOrCreateCaveEntranceVertexColorMat("CaveEntranceStone", 0.11f);
                        changed = true;
                    }
                    else if (mName.Contains("CaveEntranceFoliage"))
                    {
                        mats[i] = GetOrCreateCaveEntranceVertexColorMat("CaveEntranceFoliage", 0.15f);
                        changed = true;
                    }
                    else if (mName.Contains("CaveRocksStylized"))
                    {
                        mats[i] = GetOrCreateCaveStylizedRockMat();
                        changed = true;
                    }
                    else if (mName.Contains("Cave_Rock"))
                    {
                        mats[i] = GetOrCreateCaveRockVertexColorMat();
                        changed = true;
                    }
                    else if (mName.Contains("Cave_WaterShade"))
                    {
                        mats[i] = GetOrCreateCaveWaterShadeMat();
                        changed = true;
                    }
                    else if (mName.Contains("Shop_Glass_Pane"))
                    {
                        mats[i] = GetOrCreateShopGlassMat();
                        changed = true;
                    }
                    else if (mName.Contains("Cave_Smooth_Gradient"))
                    {
                        mats[i] = GetOrCreateCaveGradientMat();
                        changed = true;
                    }
                    else if (mName.Contains("Cave_Pitch_Black"))
                    {
                        mats[i] = GetOrCreateUnlitBlackMat();
                        changed = true;
                    }
                    else if (IsGolfTurfMaterialName(mName))
                    {
                        var turfMat = GetOrCreateStylizedGolfTurfMat(mats[i]);
                        if (turfMat != null)
                        {
                            mats[i] = turfMat;
                            changed = true;
                        }
                    }
                    else if (IsPathDirtMaterialName(mName))
                    {
                        var pathMat = GetOrCreateStylizedPathDirtMat(mats[i]);
                        if (pathMat != null)
                        {
                            mats[i] = pathMat;
                            changed = true;
                        }
                    }
                    else if (IsBunkerSandMaterialName(mName))
                    {
                        var sandMat = GetOrCreateStylizedBunkerSandMat(mats[i]);
                        if (sandMat != null)
                        {
                            mats[i] = sandMat;
                            changed = true;
                        }
                    }
                }
                if (changed) rend.sharedMaterials = mats;
            }

            // Disable shadow casting on distant/minor merged geometry, pond/path pebbles & 798 outer fake pines for silky-smooth FPS
            if (lower.Contains("backdrop") || lower.Contains("terrain_outer") ||
                lower.Contains("merged_shrubs") || lower.Contains("merged_reeds") ||
                lower.Contains("merged_pond_pebbles") || lower.Contains("merged_path_pebbles") ||
                lower.Contains("merged_outer_fake_forest") ||
                lower.Contains("perimeter_terrain_seam_seal") ||
                lower.Contains("custom_perimeter_fence"))
            {
                if (rend != null) rend.shadowCastingMode = ShadowCastingMode.Off;
                continue;
            }

            // Invisible smooth arched bridge collision meshes (Bridge_01_SmoothCol, Bridge_02_SmoothCol):
            // Renderers hidden, silky-smooth MeshCollider on Ground layer -> ZERO plank-step cart jitter!
            if (lower.Contains("smoothcol"))
            {
                if (rend != null)
                {
                    rend.enabled = false;
                    rend.shadowCastingMode = ShadowCastingMode.Off;
                    rend.receiveShadows = false;
                }
                int gLayer = EnsureBoundaryLayer("Ground", 10);
                if (gLayer >= 0) child.gameObject.layer = gLayer;
                var smc = child.gameObject.AddComponent<MeshCollider>();
                smc.sharedMesh = mf.sharedMesh;
                continue;
            }

            // Visual wooden plank bridges (Bridge_Timber_Arch_01/02): keep purely visual (casts wood shadows)
            // because Bridge_*_SmoothCol handles smooth collision without individual plank-edge jitter!
            if (lower.Contains("bridge_timber_arch"))
            {
                continue;
            }

            // Walkable core terrain, expanded north lawn, bunkers, cup, bridges, shop, paths, courtyard, perimeter fences, cave & ALL rocks: exact MeshCollider
            if (lower.Contains("ground_fairway") || lower.Contains("ground_northexpansion") || lower.Contains("bunker") || lower.Contains("cup") ||
                lower.Contains("bridge") || lower.Contains("shop_architecture") ||
                lower.Contains("paths_and_fences") || lower.Contains("custom_shop_paths") ||
                lower.Contains("shop_gravel_courtyard") ||
                lower.Contains("perimeter_fence") || lower.Contains("river_rock_cave") ||
                lower.Contains("cave_rock") || lower.Contains("cave_rough") || lower.Contains("cave_riverbed") ||
                lower.Contains("merged_rocks"))
            {
                if ((lower.Contains("perimeter_fence") || lower.Contains("bunker")) && rend != null)
                {
                    // Bunkers still RECEIVE shadows from trees/player/cart/balls, but NEVER self-shadow their own bowl into black!
                    rend.shadowCastingMode = ShadowCastingMode.Off;
                }
                // Assign drivable ground, paths, cave roof, riverbed & bridges to dedicated "Ground" layer for clean wheel raycasting!
                if (lower.Contains("ground_fairway") || lower.Contains("ground_northexpansion") || lower.Contains("bunker") || lower.Contains("cup") ||
                    lower.Contains("bridge") || lower.Contains("paths_and_fences") ||
                    lower.Contains("custom_shop_paths") || lower.Contains("shop_gravel_courtyard") ||
                    lower.Contains("cave_rough") || lower.Contains("cave_riverbed"))
                {
                    int gLayer = EnsureBoundaryLayer("Ground", 10);
                    if (gLayer >= 0) child.gameObject.layer = gLayer;
                }
                var mc = child.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                if (lower.Contains("ground_fairway"))
                {
                    mainGroundCollider = mc;
                }
            }
        }

        // ------------------------------------------------------------------
        // 3. Build Waterfall FX (Native per-pixel alpine distance fog handles outer mist with ZERO flat-plane lines!)
        // ------------------------------------------------------------------
        CreateWaterfallFX(mapInstance.transform);

        // ------------------------------------------------------------------
        // 3b. Replace Map's Old Shop_Architecture with User's GolfStore_Unity.fbx
        // ------------------------------------------------------------------
        Physics.SyncTransforms();
        GameObject userStoreObj = SetupUserGolfStore(mapInstance, mainGroundCollider);

        // ------------------------------------------------------------------
        // 4. Spawn Player Right in Front of the Golf Store Courtyard (Facing the Course!)
        // ------------------------------------------------------------------
        Physics.SyncTransforms();
        Vector3 spawnPos = new Vector3(0f, 12f, -45f);
        Quaternion spawnRot = Quaternion.identity;

        var candidateStarts = new List<Vector3>();
        if (userStoreObj != null)
        {
            Bounds sbSpawn = ComputeHierarchyBounds(userStoreObj);
            Transform fdL = FindChildByNameContains(userStoreObj.transform, "door_front_left");
            Transform fdR = FindChildByNameContains(userStoreObj.transform, "door_front_right");
            float doorX = sbSpawn.center.x;
            if (fdL != null && fdR != null)
            {
                doorX = (ComputeHierarchyBounds(fdL.gameObject).center.x + ComputeHierarchyBounds(fdR.gameObject).center.x) * 0.5f;
            }
            // Spawn right in front of the Golf Store wooden entrance steps on the gravel courtyard
            candidateStarts.Add(new Vector3(doorX, 80f, sbSpawn.max.z + 4.8f));
            candidateStarts.Add(new Vector3(doorX, 80f, sbSpawn.max.z + 6.5f));
            spawnRot = Quaternion.identity; // Faces +Z straight out toward the golf valley & bridges!
        }
        candidateStarts.Add(new Vector3(0f, 80f, -45f));
        candidateStarts.Add(new Vector3(0f, 80f, 0f));

        foreach (var cand in candidateStarts)
        {
            if (Physics.Raycast(cand, Vector3.down, out RaycastHit anyHit, 200f, ~(1 << 4), QueryTriggerInteraction.Ignore))
            {
                spawnPos = anyHit.point + Vector3.up * 0.04f;
                break;
            }
            if (mainGroundCollider != null && mainGroundCollider.Raycast(new Ray(cand, Vector3.down), out RaycastHit hit, 200f))
            {
                spawnPos = hit.point + Vector3.up * 0.04f;
                break;
            }
        }

        // ------------------------------------------------------------------
        // 4b. Build Contour-Hugging Invisible BoundaryWalls (Zero-Friction, Layer: Boundary)
        //     + Out-of-Bounds Trigger & Polygon Fail-Safe (BoundaryResetZone)
        // ------------------------------------------------------------------
        BuildInvisibleBoundaryWall(mapInstance, boundaryPoints, spawnPos, spawnRot);

        // ------------------------------------------------------------------
        // 5. Player (User's Animated GolfCharacter_Unity.fbx + Walking/Run/Jump/Swim + FPS/TPS)
        // ------------------------------------------------------------------
        var playerObj = new GameObject("Player");
        playerObj.transform.position = spawnPos;
        playerObj.transform.rotation = spawnRot;

        var cc = playerObj.AddComponent<CharacterController>();
        cc.height = 1.72f;
        cc.radius = 0.28f;
        cc.skinWidth = 0.02f;
        // Center = height/2 + skinWidth so collision bottom sits at EXACTLY y = 0.000 (zero hovering!)
        cc.center = new Vector3(0f, cc.height * 0.5f + cc.skinWidth, 0f);
        cc.slopeLimit = 68f;
        cc.stepOffset = 0.55f;

        GameObject visualRoot;
        Animator charAnimator = null;
        Renderer playerBodyRend = null;

        ConfigureAndBuildPlayerCharacter(playerObj.transform, out visualRoot, out charAnimator, out playerBodyRend);

        var camPivot = new GameObject("CameraPivot");
        camPivot.transform.SetParent(playerObj.transform, false);
        camPivot.transform.localPosition = new Vector3(0f, 1.55f, 0f);

        var camObj = new GameObject("Main Camera");
        camObj.tag = "MainCamera";
        camObj.transform.SetParent(camPivot.transform, false);
        camObj.transform.localPosition = Vector3.zero;

        var cam = camObj.AddComponent<Camera>();
        cam.fieldOfView = 68f;
        cam.nearClipPlane = 0.08f; // Clean near clip preserves waterline & maximizes depth precision!
        cam.farClipPlane = 1200f;  // Tight far clip doubles Z-buffer precision across distant GolfStore & cliffs!
        cam.allowMSAA = true;
        var camData = camObj.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.requiresDepthOption = CameraOverrideOption.On;
        camData.requiresColorOption = CameraOverrideOption.On;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camData.antialiasingQuality = AntialiasingQuality.High;
        camData.stopNaN = true;
        camObj.AddComponent<AudioListener>();

        // Underwater atmosphere controller (switches fog & screen tint cleanly whenever camera dips under water!)
        var underwaterFx = camObj.AddComponent<UnderwaterCameraFX>();
        underwaterFx.waterSurfaceCollider = waterSurfaceCollider;

        // Localized moody cavern mist & ambient-dimming controller (strictly bounded to cave interior; yields cleanly underwater!)
        camObj.AddComponent<CaveAtmosphereFogZone>();

        // Build stylized low-poly CLOSED-CEILING Cave Atmosphere under Cave_Root (zero ceiling hole, zero god ray!)
        // Leaves outdoor River_Water_Surface 100% UNTOUCHED and unifies cave water onto the exact same ShoreLine system!
        CaveAtmosphereBuilder.BuildCaveAtmosphere(mapInstance);

        // Build expanded North-East Grand Entrance Gate, Asphalt Parking Lot, 13 Stylized Parked Cars & Interactive Büfe Café!
        EntranceParkingBuilder.BuildEntranceAndParking(mapInstance);

        // Ensure Player (Default layer 0) does NOT physically collide with Water layer (4),
        // while FPSController raycasts against waterSurfaceCollider for smooth buoyancy!
        Physics.IgnoreLayerCollision(0, 4, true);

        var fps = playerObj.AddComponent<FPSController>();
        fps.cameraPivot = camPivot.transform;
        fps.playerCamera = cam;
        fps.characterVisual = visualRoot;
        fps.characterAnimator = charAnimator;
        fps.waterSurfaceCollider = waterSurfaceCollider;
        fps.isThirdPerson = true; // Start in TPS so user immediately sees their animated GolfCharacter!

        // Native ShoreLine GPU water ripples, frothy waist foam ring, swimming V-wake & splash droplets!
        Material waterStampMat = GetOrCreateWaterInteractionStampMat();
        var playerWaterFx = playerObj.AddComponent<WaterBodyRipples>();
        playerWaterFx.waterSurfaceCollider = waterSurfaceCollider;
        playerWaterFx.stampMaterial = waterStampMat;
        playerWaterFx.bodyRadius = 0.48f;
        playerWaterFx.bodyHeight = 1.68f;
        playerWaterFx.collarFoamStrength = 0.50f;
        playerWaterFx.collarWaveAmp = 0.052f;
        playerWaterFx.wakeFoamStrength = 0.65f;
        playerWaterFx.wakeWaveAmp = 0.085f;
        playerWaterFx.wakeSpacingMeters = 0.48f;
        playerWaterFx.wakeLifetime = 3.0f;
        playerWaterFx.idleRippleInterval = 0f;
        playerWaterFx.spawnSplashDroplets = true;

        // ------------------------------------------------------------------
        // 5b. Faz 1 3D Tools Equipping + Collectable Golf Balls + HUD + Shop
        // ------------------------------------------------------------------
        ConfigureHudIconSprites();

        LoadOrBuildGolfBallAssets(out Mesh customGolfBallMesh, out Material customGolfBallMat);

        var toolCtrl = playerObj.AddComponent<PlayerToolController>();
        toolCtrl.fpsController       = fps;
        toolCtrl.customBallMesh      = customGolfBallMesh;
        toolCtrl.customBallMaterial  = customGolfBallMat;
        toolCtrl.prefabGolfClub      = LoadToolFbxAsset($"{ToolsFolder}/Tool_00_GolfClub.fbx");
        toolCtrl.prefabGrabber       = LoadToolFbxAsset($"{ToolsFolder}/Tool_01_Grabber.fbx");
        toolCtrl.prefabBeltPouch     = LoadToolFbxAsset($"{ToolsFolder}/Tool_01_BeltPouch.fbx");
        toolCtrl.prefabMiniRoller    = LoadToolFbxAsset($"{ToolsFolder}/Tool_02_MiniRoller.fbx");
        toolCtrl.prefabWaterScoopNet = LoadToolFbxAsset($"{ToolsFolder}/Tool_03_WaterScoopNet.fbx");
        toolCtrl.prefabMedRoller     = LoadToolFbxAsset($"{ToolsFolder}/Tool_04_MedRoller.fbx");

        var ballMgrObj = new GameObject("GolfBallFieldManager");
        var ballMgr = ballMgrObj.AddComponent<GolfBallFieldManager>();
        ballMgr.landBallCount      = 9100;
        ballMgr.waterBallCount     = 900;
        ballMgr.caveWaterBallCount = 130;
        ballMgr.caveLandBallCount  = 75;
        ballMgr.ballVisualRadius   = 0.078f;
        ballMgr.lod0Distance       = 24f;
        ballMgr.maxRenderDistance  = 165f;
        ballMgr.customBallMesh     = customGolfBallMesh;
        ballMgr.customBallMaterial = customGolfBallMat;

        var shopMgrObj = new GameObject("ShopManager");
        var wallet = shopMgrObj.AddComponent<PlayerWallet>();
        wallet.playerController = fps;
        wallet.playerBodyRenderer = playerBodyRend;
        shopMgrObj.AddComponent<GolfGameHUD>();
        shopMgrObj.AddComponent<GolfShopUI>();

        // Mağazaya girilmez: kapının önünde duran görevliyle [F] ile konuşularak alışveriş yapılır.
        if (userStoreObj != null)
        {
            SpawnShopAttendant(userStoreObj);
        }

        var esObj = new GameObject("EventSystem");
        esObj.AddComponent<EventSystem>();
        esObj.AddComponent<InputSystemUIInputModule>();

        // Warm welcome lighting for GolfStore (anchored directly to front doors & garage!)
        if (userStoreObj != null)
        {
            Bounds sb = ComputeHierarchyBounds(userStoreObj);
            Transform frontDoorT = FindChildByNameContains(userStoreObj.transform, "door_front_left");
            Transform garageDoorT = FindChildByNameContains(userStoreObj.transform, "door_garage_back");

            Vector3 frontCenter = frontDoorT != null
                ? ComputeHierarchyBounds(frontDoorT.gameObject).center
                : new Vector3(sb.center.x, sb.min.y + 2.0f, sb.max.z);
            Vector3 garageCenter = garageDoorT != null
                ? ComputeHierarchyBounds(garageDoorT.gameObject).center
                : new Vector3(sb.min.x + 3.0f, sb.min.y + 2.0f, sb.center.z);

            var porchLightObj = new GameObject("ShopPorchWarmLight");
            porchLightObj.transform.position = new Vector3(frontCenter.x, sb.min.y + 3.8f, sb.max.z + 1.8f);
            var pl = porchLightObj.AddComponent<Light>();
            pl.type = LightType.Point;
            pl.color = new Color(1f, 0.88f, 0.62f);
            pl.intensity = 7.5f;
            pl.range = 18f;

            var garageLightObj = new GameObject("ShopGarageWarmLight");
            garageLightObj.transform.position = new Vector3(garageCenter.x, sb.min.y + 3.6f, sb.center.z + 0.8f);
            var gl = garageLightObj.AddComponent<Light>();
            gl.type = LightType.Point;
            gl.color = new Color(1f, 0.92f, 0.72f);
            gl.intensity = 6.5f;
            gl.range = 14f;
        }

        // ------------------------------------------------------------------
        // 5c. Spawn Single Drivable Golf Cart Parked Cleanly at the Golf Store Garage
        //     (Removed the extra fairway/river cart per user request!)
        // ------------------------------------------------------------------
        if (userStoreObj != null)
        {
            Bounds sbCart = ComputeHierarchyBounds(userStoreObj);
            Transform gDoorT = FindChildByNameContains(userStoreObj.transform, "door_garage_back");
            float garX = gDoorT != null ? ComputeHierarchyBounds(gDoorT.gameObject).center.x : sbCart.min.x + 3.0f;
            SpawnDrivableGolfCart(
                "GolfCart_StoreGarage",
                new Vector3(garX, sbCart.min.y, sbCart.max.z + 3.0f),
                Quaternion.identity,
                mainGroundCollider,
                waterSurfaceCollider
            );
        }

        // ------------------------------------------------------------------
        // 6. Save Scene, Register Build Settings & Frame Scene View
        // ------------------------------------------------------------------
        CaveEntranceSymmetryBuilder.Apply(mapInstance);
        EditorSceneManager.SaveScene(scene, SceneOutputPath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SceneOutputPath, true) };

        if (SceneView.lastActiveSceneView != null)
        {
            SceneView.lastActiveSceneView.LookAt(spawnPos, Quaternion.Euler(35f, 0f, 0f), 90f);
        }

        Debug.Log($"GolfStore_Unity + Animasyonlu GolfCharacter_Unity sahneye entegre edildi: {SceneOutputPath}");
    }

    private static Bounds ComputeHierarchyBounds(GameObject root)
    {
        var rends = root.GetComponentsInChildren<Renderer>();
        if (rends.Length == 0) return new Bounds(root.transform.position, Vector3.one);
        Bounds b = rends[0].bounds;
        for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
        return b;
    }

    private static bool IsSelfOrDescendantOf(Transform t, string lowerParentName)
    {
        Transform cur = t;
        while (cur != null)
        {
            if (cur.name.ToLowerInvariant() == lowerParentName) return true;
            cur = cur.parent;
        }
        return false;
    }

    private static GameObject SetupUserGolfStore(GameObject mapInstance, Collider mainGroundCollider)
    {
        // Check if GolfStore_Custom is ALREADY embedded directly inside GolfEnvironment_Custom.fbx (from GolfMap_Master.blend)!
        Transform embeddedStore = null;
        Bounds oldBounds = new Bounds(new Vector3(65f, 12f, -112f), new Vector3(20f, 12f, 20f));
        Transform oldShop = null;
        Transform oldShrubs = null;
        Transform shopkeeperNpc = null;
        foreach (Transform t in mapInstance.GetComponentsInChildren<Transform>(true))
        {
            string ln = t.name.ToLowerInvariant();
            if (ln == "golfstore_custom") embeddedStore = t;
            else if (ln == "shop_architecture") oldShop = t;
            else if (ln == "merged_shrubs") oldShrubs = t;
            else if (ln.Contains("shopkeeper_npc")) shopkeeperNpc = t;
        }

        if (oldShop != null)
        {
            oldBounds = ComputeHierarchyBounds(oldShop.gameObject);
            oldShop.gameObject.SetActive(false);
        }
        if (oldShrubs != null)
        {
            oldShrubs.gameObject.SetActive(false);
        }

        GameObject storeInst;
        bool isEmbeddedInMap = embeddedStore != null;

        if (isEmbeddedInMap)
        {
            storeInst = embeddedStore.gameObject;
            Debug.Log("[GolfStore] GolfMap_Master.blend içine gömülü GolfStore_Custom bulundu ve doğrudan kullanılıyor.");
        }
        else
        {
            var storePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(UserStoreFbxPath);
            if (storePrefab == null)
            {
                Debug.LogWarning($"GolfStore_Unity.fbx bulunamadı: {UserStoreFbxPath}");
                return null;
            }

            storeInst = (GameObject)PrefabUtility.InstantiatePrefab(storePrefab);
            storeInst.name = "GolfStore_Custom";
            storeInst.transform.position = Vector3.zero;
            storeInst.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            storeInst.transform.localScale = Vector3.one * 1.58f;

            Transform checkFront = FindChildByNameContains(storeInst.transform, "door_front_left");
            Transform checkBack  = FindChildByNameContains(storeInst.transform, "door_back_service");
            if (checkFront != null && checkBack != null)
            {
                float fz = ComputeHierarchyBounds(checkFront.gameObject).center.z;
                float bz = ComputeHierarchyBounds(checkBack.gameObject).center.z;
                if (fz < bz)
                {
                    storeInst.transform.Rotate(0f, 180f, 0f, Space.World);
                }
            }
        }

        // Wire dedicated URP Albedo + MetallicSmoothness + Emission + Glass materials
        Material storeMainMat = GetOrCreateUserStoreMainMat();
        Material storeGlassMat = GetOrCreateUserStoreGlassMat();

        const StaticEditorFlags staticFlags = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic;
        foreach (Transform t in storeInst.GetComponentsInChildren<Transform>(true))
        {
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, staticFlags);
            var r = t.GetComponent<Renderer>();
            if (r == null) continue;
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                string mn = mats[i] != null ? mats[i].name.ToLowerInvariant() : "";
                if (mn.Contains("glass") || t.name.ToLowerInvariant().Contains("glass"))
                {
                    mats[i] = storeGlassMat;
                    changed = true;
                }
                else if (storeMainMat != null)
                {
                    mats[i] = storeMainMat;
                    changed = true;
                }
            }
            if (changed) r.sharedMaterials = mats;
        }

        float groundY;
        if (isEmbeddedInMap)
        {
            // Already seated to exact millimeter coordinates inside GolfMap_Master.blend!
            groundY = ComputeHierarchyBounds(storeInst).min.y;
        }
        else
        {
            Bounds sb = ComputeHierarchyBounds(storeInst);
            float targetX = oldBounds.center.x;
            float targetZ = oldBounds.center.z - 0.5f;
            float dx = targetX - sb.center.x;
            float dz = targetZ - sb.center.z;

            groundY = oldBounds.min.y;
            Vector3[] probes =
            {
                new Vector3(targetX, 80f, targetZ + 5.5f),
                new Vector3(targetX, 80f, targetZ - 4.5f),
                new Vector3(targetX - 9.5f, 80f, targetZ + 4.0f),
                new Vector3(targetX + 9.5f, 80f, targetZ + 4.0f),
                new Vector3(targetX - 9.5f, 80f, targetZ - 4.0f),
                new Vector3(targetX + 9.5f, 80f, targetZ - 4.0f),
            };
            float minY = float.MaxValue;
            float frontY = float.MaxValue;
            int hitCount = 0;
            for (int pi = 0; pi < probes.Length; pi++)
            {
                if (mainGroundCollider != null && mainGroundCollider.Raycast(new Ray(probes[pi], Vector3.down), out RaycastHit h, 200f))
                {
                    if (h.point.y < minY) minY = h.point.y;
                    if (pi == 0) frontY = h.point.y;
                    hitCount++;
                }
            }
            if (hitCount > 0)
            {
                groundY = frontY < float.MaxValue ? Mathf.Min(frontY, minY + 0.30f) : minY;
            }

            float dy = (groundY - 0.12f) - sb.min.y;
            storeInst.transform.position = new Vector3(dx, dy, dz);
        }

        // Attach EXACT static MeshColliders to EVERY mesh of GolfStore_Custom!
        // Static MeshColliders have zero dynamic physics overhead AND block walking through planters, pillars,
        // doors, glass windows, garage shelves, crates, AC unit & walls while keeping front steps & open garage walkable!
        foreach (var mf in storeInst.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            var existingCol = mf.GetComponent<MeshCollider>();
            if (existingCol == null)
            {
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
            }
        }

        // Keep the old map Shopkeeper_NPC disabled: the visible shop attendant is spawned at the front doors later
        // (see SpawnShopAttendant, called after the player animator controller has been built).
        if (shopkeeperNpc != null)
        {
            shopkeeperNpc.gameObject.SetActive(false);
        }

        return storeInst;
    }

    /// <summary>
    /// Spawns the animated shop attendant NPC standing just outside the Golf Store front doors, facing the
    /// courtyard. Reuses GolfCharacter_Unity.fbx + GolfPlayerAnimator (idle) with a burgundy staff uniform.
    /// Must run AFTER ConfigureAndBuildPlayerCharacter, which recreates the animator controller asset.
    /// </summary>
    private static void SpawnShopAttendant(GameObject storeInst)
    {
        Bounds sb = ComputeHierarchyBounds(storeInst);
        Transform fDoorL = FindChildByNameContains(storeInst.transform, "door_front_left");
        Transform fDoorR = FindChildByNameContains(storeInst.transform, "door_front_right");

        float doorX = sb.center.x;
        float doorFrontZ = sb.max.z;
        float doorBottomY = sb.min.y;
        if (fDoorL != null && fDoorR != null)
        {
            Bounds bl = ComputeHierarchyBounds(fDoorL.gameObject);
            Bounds br = ComputeHierarchyBounds(fDoorR.gameObject);
            doorX = (bl.center.x + br.center.x) * 0.5f;
            doorFrontZ = Mathf.Max(bl.max.z, br.max.z);
            doorBottomY = Mathf.Min(bl.min.y, br.min.y);
        }

        // Stand ~1.1m in front of the doors; probe the porch floor from just above door bottom (below the porch roof).
        Vector3 standPos = new Vector3(doorX, doorBottomY, doorFrontZ + 1.1f);
        Physics.SyncTransforms();
        Vector3 probe = new Vector3(standPos.x, doorBottomY + 1.6f, standPos.z);
        if (Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 6f, ~(1 << 4), QueryTriggerInteraction.Ignore))
        {
            standPos.y = hit.point.y;
        }

        var root = new GameObject("ShopAttendant_NPC");
        root.transform.position = standPos;
        root.transform.rotation = Quaternion.identity; // Faces +Z: out of the store toward the courtyard

        var blocker = root.AddComponent<CapsuleCollider>();
        blocker.center = new Vector3(0f, 0.9f, 0f);
        blocker.height = 1.8f;
        blocker.radius = 0.32f;

        var charPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(UserCharFbxPath);
        if (charPrefab != null)
        {
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(charPrefab);
            visual.name = "AttendantVisual";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one * 1.05f;

            foreach (var col in visual.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(col);
            }

            var anim = visual.GetComponent<Animator>();
            if (anim == null) anim = visual.AddComponent<Animator>();
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(UserCharFbxPath);
            if (avatar != null) anim.avatar = avatar;
            anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(PlayerAnimatorPath);
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            ApplyAttendantUniform(visual);
        }
        else
        {
            Debug.LogWarning($"GolfCharacter_Unity.fbx bulunamadı ({UserCharFbxPath}); görevli kapsül olarak oluşturuldu.");
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "AttendantCapsule";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.65f, 0.9f, 0.65f);
            body.GetComponent<Renderer>().sharedMaterial = GetOrCreateSimpleMat("ShopAttendantCapsuleMat", new Color(0.55f, 0.12f, 0.16f));
        }

        var npc = root.AddComponent<ShopkeeperInteractable>();
        npc.npcName = "Mağaza Görevlisi";
        npc.interactDistance = 5.2f;
        npc.animateIdle = charPrefab == null; // simple bob only for the capsule fallback
        npc.facePlayer = true;
        npc.showNameTag = true;
        npc.doorSearchRoot = storeInst.transform; // looking at the doors OR the attendant opens the shop
        npc.greetingLine = "Hoş geldin! Mağaza içeriye kapalı, ne lazımsa buradan veriyorum.";
        npc.farewellLine = "Yine bekleriz, iyi oyunlar!";
    }

    /// <summary>
    /// Gives the attendant a staff uniform so it is clearly not the player: the white clothing slot
    /// (Char_White: shirt, cap, shoes) becomes burgundy and the green shorts (Char_Green) dark navy.
    /// Tints saved material copies, never the shared player materials.
    /// </summary>
    private static void ApplyAttendantUniform(GameObject visual)
    {
        EnsureFolder("Assets/Materials", "ShopAttendant");
        Color burgundy = new Color(0.58f, 0.12f, 0.17f, 1f);
        Color darkNavy = new Color(0.14f, 0.17f, 0.26f, 1f);

        foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
        {
            var mats = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string mn = mats[i].name;
                Color uniform;
                if (mn.Contains("Char_White")) uniform = burgundy;
                else if (mn.Contains("Char_Green") || mn.Contains("Char_Golf_Green")) uniform = darkNavy;
                else continue;

                string path = $"Assets/Materials/ShopAttendant/Attendant_{mn}.mat";
                var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (copy == null)
                {
                    copy = new Material(mats[i]) { name = $"Attendant_{mn}" };
                    AssetDatabase.CreateAsset(copy, path);
                }
                else
                {
                    copy.CopyPropertiesFromMaterial(mats[i]);
                }
                if (copy.HasProperty("_BaseColor")) copy.SetColor("_BaseColor", uniform);
                else copy.color = uniform;
                EditorUtility.SetDirty(copy);

                mats[i] = copy;
                changed = true;
            }
            if (changed) r.sharedMaterials = mats;
        }
        AssetDatabase.SaveAssets();
    }

    private static Transform FindChildByNameContains(Transform root, string lowerSubstr)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.ToLowerInvariant().Contains(lowerSubstr)) return t;
        }
        return null;
    }

    private static void AddStoreBoxCollider(Transform parent, string name, Vector3 worldCenter, Vector3 worldSize)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, true);
        go.transform.position = worldCenter;
        go.transform.rotation = Quaternion.identity;
        var bc = go.AddComponent<BoxCollider>();
        bc.size = worldSize;
    }

    private static Material GetOrCreateUserStoreMainMat()
    {
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "UserStore");
        const string matPath = "Assets/Materials/UserStore/Mat_GolfStore_Main.mat";

        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("Standard");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = "Mat_GolfStore_Main" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = s;
        }

        var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{UserStoreTexFolder}/GolfStore_Albedo.png");
        var metSmooth = AssetDatabase.LoadAssetAtPath<Texture2D>($"{UserStoreTexFolder}/GolfStore_MetallicSmoothness.png");
        var emission = AssetDatabase.LoadAssetAtPath<Texture2D>($"{UserStoreTexFolder}/GolfStore_Emission.png");

        if (albedo != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedo);
            else mat.mainTexture = albedo;
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);

        if (metSmooth != null && mat.HasProperty("_MetallicGlossMap"))
        {
            mat.SetTexture("_MetallicGlossMap", metSmooth);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.65f);
            // Restrained satin smoothness eliminates harsh specular aliasing / sparkling on Golf Store wood & roof slats at distance!
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.38f);
        }

        if (emission != null && mat.HasProperty("_EmissionMap"))
        {
            mat.SetTexture("_EmissionMap", emission);
            mat.SetColor("_EmissionColor", new Color(1.06f, 1.06f, 1.06f, 1f));
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static Material GetOrCreateUserStoreGlassMat()
    {
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "UserStore");
        const string matPath = "Assets/Materials/UserStore/Mat_GolfStore_Glass.mat";

        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("Standard");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = "Mat_GolfStore_Glass" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = s;
        }

        Color glassCol = new Color(0.32f, 0.48f, 0.62f, 0.36f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", glassCol);
        else mat.color = glassCol;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.94f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.10f);

        mat.SetFloat("_Surface", 1f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.renderQueue = 3000;
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static void ConfigureAndBuildPlayerCharacter(
        Transform playerParent, out GameObject visualRoot, out Animator charAnimator, out Renderer bodyRenderer)
    {
        charAnimator = null;
        bodyRenderer = null;

        // 1) Configure GolfCharacter_Unity.fbx importer (Generic Rig + Avatar, BlendShapes, sync ALL 19 Blender clips!)
        AssetDatabase.ImportAsset(UserCharFbxPath, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(UserCharFbxPath) as ModelImporter;
        if (importer != null)
        {
            bool dirty = false;
            if (importer.animationType != ModelImporterAnimationType.Generic)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                dirty = true;
            }
            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                dirty = true;
            }
            if (importer.optimizeGameObjects)
            {
                importer.optimizeGameObjects = false;
                dirty = true;
            }
            if (!importer.importAnimation)
            {
                importer.importAnimation = true;
                dirty = true;
            }
            if (!importer.importBlendShapes)
            {
                importer.importBlendShapes = true;
                dirty = true;
            }

            // Ayakların yerde kaymaması için hareket eğrileri neredeyse kayıpsız tutulur
            if (importer.animationCompression != ModelImporterAnimationCompression.Optimal || importer.animationRotationError > 0.11f)
            {
                importer.animationCompression = ModelImporterAnimationCompression.Optimal;
                importer.animationRotationError = 0.1f;
                importer.animationPositionError = 0.1f;
                importer.animationScaleError = 0.1f;
                dirty = true;
            }

            // Always sync from defaultClipAnimations so newly exported Blender takes are NEVER hidden by stale .meta!
            var defaultClips = importer.defaultClipAnimations;
            if (defaultClips != null && defaultClips.Length > 0)
            {
                var desiredList = new List<ModelImporterClipAnimation>();
                foreach (var dc in defaultClips)
                {
                    // Skip redundant shape-key-only takes if Blender exported both Rig| and Key| takes
                    if (dc.name.StartsWith("Key|", System.StringComparison.OrdinalIgnoreCase))
                        continue;

                    // Sıçrama ve iniş bir kez oynar, diğer hareketler döner
                    dc.loopTime = !dc.name.EndsWith("Jump") && !dc.name.EndsWith("Land");
                    desiredList.Add(dc);
                }

                if (desiredList.Count == 0)
                {
                    foreach (var dc in defaultClips)
                    {
                        dc.loopTime = true;
                        desiredList.Add(dc);
                    }
                }

                var existingClips = importer.clipAnimations;
                bool clipsMismatch = existingClips == null || existingClips.Length != desiredList.Count;
                if (!clipsMismatch)
                {
                    for (int i = 0; i < desiredList.Count; i++)
                    {
                        if (existingClips[i].name != desiredList[i].name ||
                            existingClips[i].takeName != desiredList[i].takeName ||
                            existingClips[i].loopTime != desiredList[i].loopTime ||
                            existingClips[i].firstFrame != desiredList[i].firstFrame ||
                            existingClips[i].lastFrame != desiredList[i].lastFrame)
                        {
                            clipsMismatch = true;
                            break;
                        }
                    }
                }

                if (clipsMismatch)
                {
                    importer.clipAnimations = desiredList.ToArray();
                    dirty = true;
                }
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        // 2) Instantiate GolfCharacter_Unity.fbx on Player
        var charPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(UserCharFbxPath);
        if (charPrefab != null)
        {
            visualRoot = (GameObject)PrefabUtility.InstantiatePrefab(charPrefab);
            visualRoot.name = "PlayerVisual";
            visualRoot.transform.SetParent(playerParent, false);
            // Tiny -0.02m seat offset so sneakers plant solidly into grass even on curved slopes (zero hovering!)
            visualRoot.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            visualRoot.transform.localRotation = Quaternion.identity;
            visualRoot.transform.localScale = Vector3.one * 1.05f;

            // Remove any stray colliders on character visual so CharacterController handles physics cleanly
            foreach (var col in visualRoot.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(col);
            }

            // Prefer GolfPlayer_BodyMesh for outfit tinting (HeadMesh is kept separate for True-FPS ShadowsOnly!)
            // Also enable updateWhenOffscreen on every SkinnedMeshRenderer so HeadMesh can NEVER be frustum-culled in TPS!
            foreach (var smr in visualRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = ShadowCastingMode.On;
                if (bodyRenderer == null && smr.name.IndexOf("Body", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    bodyRenderer = smr;
                }
            }
            if (bodyRenderer == null) bodyRenderer = visualRoot.GetComponentInChildren<SkinnedMeshRenderer>();
            if (bodyRenderer == null) bodyRenderer = visualRoot.GetComponentInChildren<Renderer>();

            // 3) Build/Update GolfPlayerAnimator.controller wired to ALL 19 imported Blender clips
            var controller = BuildPlayerAnimatorController();
            var genericAvatar = AssetDatabase.LoadAssetAtPath<Avatar>(UserCharFbxPath);
            charAnimator = visualRoot.GetComponent<Animator>();
            if (charAnimator == null) charAnimator = visualRoot.AddComponent<Animator>();
            if (genericAvatar != null) charAnimator.avatar = genericAvatar;
            charAnimator.runtimeAnimatorController = controller;
            charAnimator.applyRootMotion = false;
            charAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            return;
        }

        // Fallback placeholder capsule only if GolfCharacter_Unity.fbx is missing
        Debug.LogWarning($"GolfCharacter_Unity.fbx bulunamadı: {UserCharFbxPath}, varsayılan kapsül kullanılıyor.");
        visualRoot = new GameObject("CapsuleVisual");
        visualRoot.transform.SetParent(playerParent, false);
        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        Object.DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(visualRoot.transform, false);
        body.transform.localPosition = new Vector3(0f, 0.90f, 0f);
        body.transform.localScale = new Vector3(0.75f, 0.90f, 0.75f);
        bodyRenderer = body.GetComponent<Renderer>();
        bodyRenderer.sharedMaterial = GetOrCreateSimpleMat("PlayerCapsuleMat", new Color(0.20f, 0.48f, 0.85f));
    }

    private static AnimatorController BuildPlayerAnimatorController()
    {
        EnsureFolder("Assets", "Animations");

        // Collect all imported AnimationClip sub-assets by exact suffix after '|' (e.g. "GolfPlayer_Rig|Walk_Back" -> "Walk_Back")
        var clipMap = new Dictionary<string, AnimationClip>(System.StringComparer.OrdinalIgnoreCase);
        Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(UserCharFbxPath);
        foreach (Object obj in subAssets)
        {
            if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
            {
                if (clip.name.StartsWith("Key|", System.StringComparison.OrdinalIgnoreCase))
                    continue;

                string shortName = clip.name;
                int pipeIdx = shortName.LastIndexOf('|');
                if (pipeIdx >= 0 && pipeIdx < shortName.Length - 1)
                {
                    shortName = shortName.Substring(pipeIdx + 1);
                }
                bool isRigClip = clip.name.IndexOf("rig", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (!clipMap.ContainsKey(shortName) || isRigClip)
                {
                    clipMap[shortName] = clip;
                }
            }
        }

        AnimationClip GetClip(string key, AnimationClip fallback = null)
        {
            return clipMap.TryGetValue(key, out var c) && c != null ? c : fallback;
        }

        AnimationClip idleClip      = GetClip("Idle");
        AnimationClip walkClip      = GetClip("Walk", idleClip);
        AnimationClip walkFwdLeft   = GetClip("Walk_FwdLeft", walkClip);
        AnimationClip walkFwdRight  = GetClip("Walk_FwdRight", walkClip);
        AnimationClip walkLeft      = GetClip("Walk_Left", walkClip);
        AnimationClip walkRight     = GetClip("Walk_Right", walkClip);
        AnimationClip walkBackLeft  = GetClip("Walk_BackLeft", walkClip);
        AnimationClip walkBackRight = GetClip("Walk_BackRight", walkClip);
        AnimationClip walkBack      = GetClip("Walk_Back", walkClip);

        // Sakin yürüyüş halkası (1.7 m/sn): kalkış, duruş ve yorgunken kullanılır
        var strollClips = new[] { "Stroll", "Stroll_FwdLeft", "Stroll_FwdRight", "Stroll_Left", "Stroll_Right", "Stroll_BackLeft", "Stroll_BackRight", "Stroll_Back" };

        AnimationClip runClip       = GetClip("Run", walkClip);
        AnimationClip runFwdLeft    = GetClip("Run_FwdLeft", runClip);
        AnimationClip runFwdRight   = GetClip("Run_FwdRight", runClip);
        AnimationClip runLeft       = GetClip("Run_Left", runClip);
        AnimationClip runRight      = GetClip("Run_Right", runClip);
        AnimationClip runBackLeft   = GetClip("Run_BackLeft", runClip);
        AnimationClip runBackRight  = GetClip("Run_BackRight", runClip);
        AnimationClip runBack       = GetClip("Run_Back", runClip);

        AnimationClip jumpClip      = GetClip("Jump", runClip);
        AnimationClip landClip      = GetClip("Land");

        AnimationClip swimIdle      = GetClip("Swim_Idle", idleClip);
        AnimationClip swimFwdSlow   = GetClip("Swim_Fwd_Slow", swimIdle);
        AnimationClip swimFwdFast   = GetClip("Swim_Fwd_Fast", swimFwdSlow);
        AnimationClip swimBackSlow  = GetClip("Swim_Back_Slow", swimIdle);
        AnimationClip swimBackFast  = GetClip("Swim_Back_Fast", swimBackSlow);
        AnimationClip swimLeftSlow  = GetClip("Swim_Left_Slow", swimIdle);
        AnimationClip swimLeftFast  = GetClip("Swim_Left_Fast", swimLeftSlow);
        AnimationClip swimRightSlow = GetClip("Swim_Right_Slow", swimIdle);
        AnimationClip swimRightFast = GetClip("Swim_Right_Fast", swimRightSlow);

        // Recreate clean AnimatorController so BlendTree sub-assets and transitions are spotless
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(PlayerAnimatorPath) != null)
        {
            AssetDatabase.DeleteAsset(PlayerAnimatorPath);
        }

        var controller = AnimatorController.CreateAnimatorControllerAtPath(PlayerAnimatorPath);
        controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
        controller.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter(new AnimatorControllerParameter
        {
            name = "IsGrounded",
            type = AnimatorControllerParameterType.Bool,
            defaultBool = true
        });
        controller.AddParameter(new AnimatorControllerParameter
        {
            name = "IsSwimming",
            type = AnimatorControllerParameterType.Bool,
            defaultBool = false
        });
        controller.AddParameter("Jumped", AnimatorControllerParameterType.Bool);
        controller.AddParameter(new AnimatorControllerParameter { name = "LocoRate", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

        var sm = controller.layers[0].stateMachine;

        // 1) Ground 8-Way 2D Freeform Directional BlendTree (17 clips: Idle + 8 Walk + 8 Run!)
        //    Normalized circular rings (diag = 0.7071 / 1.4142) give butter-smooth 360-deg directional locomotion!
        var locoState = controller.CreateBlendTreeInController("Locomotion", out BlendTree groundTree, 0);
        groundTree.name = "GroundLocomotionTree";
        groundTree.blendType = BlendTreeType.FreeformDirectional2D;
        groundTree.blendParameter = "MoveX";
        groundTree.blendParameterY = "MoveZ";
        groundTree.useAutomaticThresholds = false;

        const float d1 = 0.7071f;
        const float d2 = 1.4142f;
        groundTree.AddChild(idleClip,      new Vector2( 0f,  0f));
        var strollDirs = new[] { new Vector2(0f, 1f), new Vector2(-d1, d1), new Vector2(d1, d1), new Vector2(-1f, 0f), new Vector2(1f, 0f), new Vector2(-d1, -d1), new Vector2(d1, -d1), new Vector2(0f, -1f) };
        for (int i = 0; i < strollClips.Length; i++)
        {
            AnimationClip stroll = GetClip(strollClips[i]);
            if (stroll != null) groundTree.AddChild(stroll, strollDirs[i] * 0.5f);
        }
        groundTree.AddChild(walkClip,      new Vector2( 0f,  1f));
        groundTree.AddChild(walkFwdLeft,   new Vector2(-d1,  d1));
        groundTree.AddChild(walkFwdRight,  new Vector2( d1,  d1));
        groundTree.AddChild(walkLeft,      new Vector2(-1f,  0f));
        groundTree.AddChild(walkRight,     new Vector2( 1f,  0f));
        groundTree.AddChild(walkBackLeft,  new Vector2(-d1, -d1));
        groundTree.AddChild(walkBackRight, new Vector2( d1, -d1));
        groundTree.AddChild(walkBack,      new Vector2( 0f, -1f));
        groundTree.AddChild(runClip,       new Vector2( 0f,  2f));
        groundTree.AddChild(runFwdLeft,    new Vector2(-d2,  d2));
        groundTree.AddChild(runFwdRight,   new Vector2( d2,  d2));
        groundTree.AddChild(runLeft,       new Vector2(-2f,  0f));
        groundTree.AddChild(runRight,      new Vector2( 2f,  0f));
        groundTree.AddChild(runBackLeft,   new Vector2(-d2, -d2));
        groundTree.AddChild(runBackRight,  new Vector2( d2, -d2));
        groundTree.AddChild(runBack,       new Vector2( 0f, -2f));
        sm.defaultState = locoState;
        // Adım temposu gerçek hıza uyar: hız yükseltmesi alınsa da ayaklar yerde kaymaz
        locoState.speedParameterActive = true;
        locoState.speedParameter = "LocoRate";

        // 2) Swim 2D Freeform Directional BlendTree:
        //    (0,0)=Swim_Idle | Ring 1=Slow Swim (Fwd/Back/Left/Right) | Ring 2=Fast Sprint Swim (Fwd/Back/Left/Right)
        var swimState = controller.CreateBlendTreeInController("SwimLocomotion", out BlendTree swimTree, 0);
        swimTree.name = "SwimLocomotionTree";
        swimTree.blendType = BlendTreeType.FreeformDirectional2D;
        swimTree.blendParameter = "MoveX";
        swimTree.blendParameterY = "MoveZ";
        swimTree.useAutomaticThresholds = false;

        swimTree.AddChild(swimIdle,      new Vector2( 0f,  0f));
        swimTree.AddChild(swimFwdSlow,   new Vector2( 0f,  1f));
        swimTree.AddChild(swimBackSlow,  new Vector2( 0f, -1f));
        swimTree.AddChild(swimLeftSlow,  new Vector2(-1f,  0f));
        swimTree.AddChild(swimRightSlow, new Vector2( 1f,  0f));
        swimTree.AddChild(swimFwdFast,   new Vector2( 0f,  2f));
        swimTree.AddChild(swimBackFast,  new Vector2( 0f, -2f));
        swimTree.AddChild(swimLeftFast,  new Vector2(-2f,  0f));
        swimTree.AddChild(swimRightFast, new Vector2( 2f,  0f));

        // 3) Jump / Airborne State
        var jumpState = sm.AddState("Jump", new Vector3(410f, 220f, 0f));
        jumpState.motion = jumpClip;

        // Transitions: Locomotion <-> Jump
        var tLJ = locoState.AddTransition(jumpState);
        tLJ.hasExitTime = false;
        tLJ.duration = 0.08f;
        tLJ.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
        tLJ.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");
        tLJ.AddCondition(AnimatorConditionMode.If, 0f, "Jumped");

        // Zıplamadan düşüyorsa (tepeden, köprüden) çömelme atlanır, doğrudan havadaki poza geçilir
        var tFall = locoState.AddTransition(jumpState);
        tFall.hasExitTime = false;
        tFall.duration = 0.20f;
        tFall.offset = 0.36f;
        tFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
        tFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");
        tFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "Jumped");

        var tJL = jumpState.AddTransition(locoState);
        tJL.hasExitTime = false;
        tJL.duration = 0.12f;
        tJL.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
        tJL.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");

        if (landClip != null)
        {
            // Durarak inince dizler yükü alır ve doğrulur; koşarak inince adım kesilmeden devam eder
            tJL.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");
            var landState = sm.AddState("Land", new Vector3(410f, 300f, 0f));
            landState.motion = landClip;

            var tJLand = jumpState.AddTransition(landState);
            tJLand.hasExitTime = false;
            tJLand.duration = 0.05f;
            tJLand.interruptionSource = TransitionInterruptionSource.Destination;
            tJLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tJLand.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");
            tJLand.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

            var tDone = landState.AddTransition(locoState);
            tDone.hasExitTime = true;
            tDone.exitTime = 0.80f;
            tDone.duration = 0.12f;
            tDone.interruptionSource = TransitionInterruptionSource.Destination; // hemen tekrar zıplanabilsin

            var tMove = landState.AddTransition(locoState);
            tMove.hasExitTime = false;
            tMove.duration = 0.14f;
            tMove.interruptionSource = TransitionInterruptionSource.Destination;
            tMove.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed");

            var tAgain = landState.AddTransition(jumpState);
            tAgain.hasExitTime = false;
            tAgain.duration = 0.06f;
            tAgain.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
        }

        // Transitions: Locomotion <-> SwimLocomotion
        var tLS = locoState.AddTransition(swimState);
        tLS.hasExitTime = false;
        tLS.duration = 0.22f;
        tLS.AddCondition(AnimatorConditionMode.If, 0f, "IsSwimming");

        var tSL = swimState.AddTransition(locoState);
        tSL.hasExitTime = false;
        tSL.duration = 0.18f;
        tSL.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");
        tSL.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

        // Transitions: Jump <-> SwimLocomotion (entering water from jump OR bank-exit jump out of water!)
        var tJS = jumpState.AddTransition(swimState);
        tJS.hasExitTime = false;
        tJS.duration = 0.18f;
        tJS.AddCondition(AnimatorConditionMode.If, 0f, "IsSwimming");

        var tSJ = swimState.AddTransition(jumpState);
        tSJ.hasExitTime = false;
        tSJ.duration = 0.10f;
        tSJ.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsSwimming");
        tSJ.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log($"GolfPlayerAnimator 2D BlendTree oluşturuldu! Toplam {clipMap.Count} klip (Idle={idleClip?.name}, Walk={walkClip?.name}, Walk_Back={walkBack?.name}, Run={runClip?.name}, Run_Back={runBack?.name}, Swim_Fwd_Fast={swimFwdFast?.name}, Swim_Back_Fast={swimBackFast?.name}).");
        return controller;
    }

    private static void SpawnDrivableGolfCart(
        string cartName, Vector3 approxPos, Quaternion yawRot, Collider mainGroundCollider, Collider waterSurfaceCollider)
    {
        var cartPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GolfCartFbxPath);
        if (cartPrefab == null)
        {
            Debug.LogWarning($"GolfCart.fbx bulunamadı: {GolfCartFbxPath}");
            return;
        }

        Vector3 groundPos = approxPos;
        if (Physics.Raycast(new Vector3(approxPos.x, 80f, approxPos.z), Vector3.down, out RaycastHit anyHit, 200f, ~(1 << 4), QueryTriggerInteraction.Ignore))
        {
            groundPos = anyHit.point + Vector3.up * 0.04f;
        }
        else if (mainGroundCollider != null && mainGroundCollider.Raycast(new Ray(new Vector3(approxPos.x, 80f, approxPos.z), Vector3.down), out RaycastHit hit, 200f))
        {
            groundPos = hit.point + Vector3.up * 0.04f;
        }

        var cartRoot = new GameObject(cartName);
        cartRoot.transform.position = groundPos;
        cartRoot.transform.rotation = yawRot;

        var visual = (GameObject)PrefabUtility.InstantiatePrefab(cartPrefab);
        visual.name = "GolfCart_Model";
        visual.transform.SetParent(cartRoot.transform, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        visual.transform.localScale = Vector3.one;

        // Wire crisp URP materials (Tire.jpg double-sided, Pedal.JPG, glossy white body, tan leather, metallic rims)
        ApplyGolfCartMaterials(visual);

        // Use Unity CharacterController for ultra-reliable WASD hill/bridge driving & wall sliding!
        // Center = height/2 + skinWidth => bottom sits at EXACTLY Y = 0.000 so all 4 tires sit flush on the grass!
        var cartCC = cartRoot.AddComponent<CharacterController>();
        cartCC.height = 2.00f;
        cartCC.radius = 0.80f;
        cartCC.skinWidth = 0.02f;
        cartCC.center = new Vector3(0f, cartCC.height * 0.5f + cartCC.skinWidth, 0f);
        cartCC.slopeLimit = 58f;
        cartCC.stepOffset = 0.14f;

        // Full-length solid BoxCollider when parked so on-foot Player can NEVER walk inside the hood, seats, or rear of the cart!
        // Automatically disabled while driving (inside GolfCartController.EnterCart) and re-enabled on ExitCart.
        var blockerObj = new GameObject("Cart_SolidBlocker");
        blockerObj.transform.SetParent(cartRoot.transform, false);
        blockerObj.transform.localPosition = Vector3.zero;
        blockerObj.transform.localRotation = Quaternion.identity;
        var blockerCol = blockerObj.AddComponent<BoxCollider>();
        blockerCol.center = new Vector3(0f, 1.00f, 0f);
        blockerCol.size = new Vector3(1.56f, 1.95f, 3.64f);

        var ctrl = cartRoot.AddComponent<GolfCartController>();
        ctrl.visualModel = visual.transform;
        ctrl.solidBlockerCollider = blockerCol;
        ctrl.waterSurfaceCollider = waterSurfaceCollider;

        // Assign Golf Cart root & solid blocker to dedicated "Vehicle" layer so wheel raycasts never self-hit!
        int vehicleLayer = EnsureBoundaryLayer("Vehicle", 9);
        int groundLayer  = EnsureBoundaryLayer("Ground", 10);
        int boundaryLyr  = EnsureBoundaryLayer("Boundary", 8);
        if (vehicleLayer >= 0)
        {
            cartRoot.layer = vehicleLayer;
            blockerObj.layer = vehicleLayer;
            Physics.IgnoreLayerCollision(vehicleLayer, 4, true); // Sinks through Water layer cleanly
            if (groundLayer >= 0) Physics.IgnoreLayerCollision(vehicleLayer, groundLayer, false);
            if (boundaryLyr >= 0) Physics.IgnoreLayerCollision(vehicleLayer, boundaryLyr, false);
            Physics.IgnoreLayerCollision(vehicleLayer, 0, false);
        }

        // Lightweight 4-wheel raycast grounder (realistic 15cm coil-spring droop so small hops lift tires cleanly!)
        var wheelGrounder = cartRoot.AddComponent<SimpleWheelGrounder>();
        wheelGrounder.groundLayer = groundLayer >= 0 ? (1 << groundLayer) : (1 << 0);
        wheelGrounder.autoCalculateWheelRadius = true;
        wheelGrounder.rayOriginHeightOffset = 0.55f;
        wheelGrounder.maxSuspensionDrop = 0.28f;
        wheelGrounder.maxSuspensionCompression = 0.18f;
        wheelGrounder.compressionSmoothSpeed = 20f;
        wheelGrounder.reboundSmoothSpeed = 16f;
        wheelGrounder.tireContactOffset = -0.01f;
        wheelGrounder.minGroundNormalY = 0.42f;
        wheelGrounder.sleepWhenStationary = true;
        wheelGrounder.enableBodyTilt = true;
        wheelGrounder.bodyTiltStrength = 0.50f;
        wheelGrounder.maxBodyTiltAngle = 4.0f;
        wheelGrounder.bodyHeaveStrength = 0.0f;
        wheelGrounder.bodyTiltSmoothSpeed = 10f;
        wheelGrounder.EnsureSetup();

        // Native ShoreLine GPU splash & sinking foam rings when driving the Golf Cart into the river!
        var cartWaterFx = cartRoot.AddComponent<WaterBodyRipples>();
        cartWaterFx.waterSurfaceCollider = waterSurfaceCollider;
        cartWaterFx.stampMaterial = GetOrCreateWaterInteractionStampMat();
        cartWaterFx.bodyRadius = 1.32f;
        cartWaterFx.bodyHeight = 1.85f;
        cartWaterFx.collarFoamStrength = 0.58f;
        cartWaterFx.collarWaveAmp = 0.068f;
        cartWaterFx.wakeFoamStrength = 0.72f;
        cartWaterFx.wakeWaveAmp = 0.105f;
        cartWaterFx.wakeSpacingMeters = 0.58f;
        cartWaterFx.wakeLifetime = 3.0f;
        cartWaterFx.idleRippleInterval = 0f;
        cartWaterFx.spawnSplashDroplets = true;
    }

    private static void ApplyGolfCartMaterials(GameObject cartModel)
    {
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "GolfCart");

        var tireTex  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{GolfCartTexFolder}/Tire.jpg");
        var pedalTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{GolfCartTexFolder}/Pedal.JPG");

        Material matWhite   = GetOrCreateCartMat("Cart_WhiteBody",  new Color(0.95f, 0.96f, 0.94f), 0.52f, 0.04f, null);
        Material matLeather = GetOrCreateCartMat("Cart_Leather",    new Color(0.75f, 0.63f, 0.46f), 0.28f, 0.00f, null);
        Material matBlack   = GetOrCreateCartMat("Cart_BlackFrame", new Color(0.09f, 0.09f, 0.10f), 0.36f, 0.12f, null);
        Material matMetal   = GetOrCreateCartMat("Cart_WheelMetal", new Color(0.82f, 0.84f, 0.88f), 0.68f, 0.72f, null);
        Material matTire    = GetOrCreateCartMat("Cart_Tire",       tireTex != null ? new Color(0.78f, 0.78f, 0.80f) : new Color(0.15f, 0.15f, 0.17f), 0.16f, 0.00f, tireTex, doubleSided: true);
        Material matPedal   = GetOrCreateCartMat("Cart_Pedal",      pedalTex != null ? Color.white : new Color(0.25f, 0.25f, 0.25f), 0.30f, 0.22f, pedalTex);

        foreach (var rend in cartModel.GetComponentsInChildren<Renderer>(true))
        {
            var mats = rend.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string ln = mats[i].name.ToLowerInvariant();
                if (ln.Contains("white"))       { mats[i] = matWhite; changed = true; }
                else if (ln.Contains("leather")){ mats[i] = matLeather; changed = true; }
                else if (ln.Contains("metal"))  { mats[i] = matMetal; changed = true; }
                else if (ln.Contains("tire"))   { mats[i] = matTire; changed = true; }
                else if (ln.Contains("pedal"))  { mats[i] = matPedal; changed = true; }
                else if (ln.Contains("black"))  { mats[i] = matBlack; changed = true; }
            }
            if (changed) rend.sharedMaterials = mats;
        }
    }

    private static Material GetOrCreateCartMat(string matName, Color col, float smoothness, float metallic, Texture2D tex, bool doubleSided = false)
    {
        string path = $"Assets/Materials/GolfCart/{matName}.mat";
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

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        else mat.color = col;
        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            else mat.mainTexture = tex;
        }
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        if (doubleSided && mat.HasProperty("_Cull"))
        {
            mat.SetFloat("_Cull", 0f); // Render both sides so tires never appear hollow
        }
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static void CreateWaterfallFX(Transform mapRoot)
    {
        Transform wfTop = null, wfBot = null;
        foreach (Transform t in mapRoot.GetComponentsInChildren<Transform>())
        {
            if (t.name == "Marker_WaterfallTop") wfTop = t;
            else if (t.name == "Marker_WaterfallBottom") wfBot = t;
        }
        if (wfTop != null) SpawnMist("WaterfallCascadeFX", wfTop.position, false);
        if (wfBot != null) SpawnMist("WaterfallSplashFX", wfBot.position, true);
    }

    private static void SpawnMist(string name, Vector3 pos, bool isSplash)
    {
        var psObj = new GameObject(name);
        psObj.transform.position = pos;
        var ps = psObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.startColor = new Color(0.88f, 0.97f, 1.0f, isSplash ? 0.50f : 0.65f);
        main.startLifetime = isSplash ? 1.8f : 2.0f;
        main.startSpeed = isSplash ? 3.5f : 1.8f;
        main.startSize = isSplash ? 2.6f : 1.4f;
        main.gravityModifier = isSplash ? 0.3f : 1.0f;
        var em = ps.emission;
        em.rateOverTime = isSplash ? 28f : 22f;
        var sh = ps.shape;
        sh.shapeType = isSplash ? ParticleSystemShapeType.Circle : ParticleSystemShapeType.Box;
        sh.radius = isSplash ? 6.5f : 3.5f;
        if (!isSplash) sh.scale = new Vector3(10f, 0.5f, 1.5f);

        var rend = ps.GetComponent<ParticleSystemRenderer>();
        EnsureFolder("Assets", "Materials");
        string path = "Assets/Materials/WaterfallParticleMat.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (s == null) s = Shader.Find("Particles/Standard Unlit");
            mat = new Material(s) { name = "WaterfallParticleMat", color = new Color(0.90f, 0.97f, 1f, 0.55f) };
            AssetDatabase.CreateAsset(mat, path);
        }
        rend.sharedMaterial = mat;
    }

    [MenuItem("Golf Prototype/Rebuild Boundary Walls & Reset Zones")]
    public static void RebuildBoundarySystemInActiveScene()
    {
        var mapObj = GameObject.Find("GolfEnvironment_CustomMap");
        if (mapObj == null)
        {
            Debug.LogWarning("GolfEnvironment_CustomMap aktif sahnede bulunamadı. Önce sahneyi oluşturun.");
            return;
        }

        // Remove any previous boundary containers cleanly before rebuilding
        foreach (string oldName in new[] { "BoundaryWalls", "Invisible_Perimeter_Boundary", "BoundaryResetZones", "BoundarySafeResetPoint" })
        {
            var oldObj = GameObject.Find(oldName);
            if (oldObj != null) Object.DestroyImmediate(oldObj);
        }

        var playerObj = GameObject.Find("Player");
        Vector3 safePos = playerObj != null ? playerObj.transform.position : new Vector3(65f, 12f, -102f);
        Quaternion safeRot = playerObj != null ? playerObj.transform.rotation : Quaternion.identity;

        BuildInvisibleBoundaryWall(mapObj, new List<(int, Vector3)>(), safePos, safeRot);
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[BoundaryWalls] Mevcut sahnede görünmez sınır duvarları ve güvenli reset bölgeleri yeniden oluşturuldu.");
    }

    private static int EnsureBoundaryLayer(string layerName = "Boundary", int preferredSlot = 8)
    {
        int existing = LayerMask.NameToLayer(layerName);
        if (existing >= 0) return existing;

        var tagManagerAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (tagManagerAssets != null && tagManagerAssets.Length > 0)
        {
            var so = new SerializedObject(tagManagerAssets[0]);
            var layersProp = so.FindProperty("layers");
            if (layersProp != null && layersProp.isArray)
            {
                int targetSlot = -1;
                if (preferredSlot >= 8 && preferredSlot < layersProp.arraySize &&
                    string.IsNullOrEmpty(layersProp.GetArrayElementAtIndex(preferredSlot).stringValue))
                {
                    targetSlot = preferredSlot;
                }
                else
                {
                    for (int i = 8; i < layersProp.arraySize; i++)
                    {
                        if (string.IsNullOrEmpty(layersProp.GetArrayElementAtIndex(i).stringValue))
                        {
                            targetSlot = i;
                            break;
                        }
                    }
                }

                if (targetSlot >= 0)
                {
                    layersProp.GetArrayElementAtIndex(targetSlot).stringValue = layerName;
                    so.ApplyModifiedProperties();
                    AssetDatabase.SaveAssets();
                    return targetSlot;
                }
            }
        }

        return LayerMask.NameToLayer(layerName);
    }

    private static PhysicsMaterial GetOrCreateZeroFrictionBoundaryMaterial()
    {
        EnsureFolder("Assets", "Physics");
        const string matPath = "Assets/Physics/BoundaryZeroFriction.physicsMaterial";

        // Recreate cleanly if an existing asset still carries Unity's default 0.6 friction
        var existing = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(matPath);
        if (existing != null && (existing.dynamicFriction > 0.001f || existing.staticFriction > 0.001f || existing.frictionCombine != PhysicsMaterialCombine.Minimum))
        {
            AssetDatabase.DeleteAsset(matPath);
            existing = null;
        }

        var mat = existing;
        if (mat == null)
        {
            // Configure 0-friction properties BEFORE CreateAsset so Unity serializes exact 0 values to disk!
            mat = new PhysicsMaterial("BoundaryZeroFriction")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounceCombine = PhysicsMaterialCombine.Minimum
            };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.dynamicFriction = 0f;
            mat.staticFriction = 0f;
            mat.bounciness = 0f;
            mat.frictionCombine = PhysicsMaterialCombine.Minimum;
            mat.bounceCombine = PhysicsMaterialCombine.Minimum;
        }

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static List<Vector3> ExtractFenceContourPoints(GameObject mapInstance, int sampleCount = 96)
    {
        var result = new List<Vector3>();
        if (mapInstance == null) return result;

        var fenceWorldVerts = new List<Vector3>();
        foreach (var mf in mapInstance.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            string ln = mf.gameObject.name.ToLowerInvariant();
            if (!ln.Contains("perimeter_fence")) continue;

            var verts = mf.sharedMesh.vertices;
            Matrix4x4 l2w = mf.transform.localToWorldMatrix;
            for (int i = 0; i < verts.Length; i++)
            {
                fenceWorldVerts.Add(l2w.MultiplyPoint3x4(verts[i]));
            }
        }

        if (fenceWorldVerts.Count < 16) return result;

        float cx = 0f, cz = 0f;
        for (int i = 0; i < fenceWorldVerts.Count; i++)
        {
            cx += fenceWorldVerts[i].x;
            cz += fenceWorldVerts[i].z;
        }
        cx /= fenceWorldVerts.Count;
        cz /= fenceWorldVerts.Count;

        var bucketSumX = new float[sampleCount];
        var bucketSumZ = new float[sampleCount];
        var bucketMinY = new float[sampleCount];
        var bucketCount = new int[sampleCount];
        for (int i = 0; i < sampleCount; i++) bucketMinY[i] = float.MaxValue;

        for (int i = 0; i < fenceWorldVerts.Count; i++)
        {
            Vector3 p = fenceWorldVerts[i];
            float ang = Mathf.Atan2(p.z - cz, p.x - cx); // [-PI, PI]
            int idx = Mathf.FloorToInt(((ang + Mathf.PI) / (Mathf.PI * 2f)) * sampleCount) % sampleCount;
            if (idx < 0) idx += sampleCount;

            bucketSumX[idx] += p.x;
            bucketSumZ[idx] += p.z;
            if (p.y < bucketMinY[idx]) bucketMinY[idx] = p.y;
            bucketCount[idx]++;
        }

        for (int i = 0; i < sampleCount; i++)
        {
            if (bucketCount[i] == 0) continue;
            result.Add(new Vector3(bucketSumX[i] / bucketCount[i], bucketMinY[i], bucketSumZ[i] / bucketCount[i]));
        }

        return result;
    }

    private static void BuildInvisibleBoundaryWall(
        GameObject mapInstance,
        List<(int index, Vector3 pos)> markerBoundaryPoints,
        Vector3 safeResetPos,
        Quaternion safeResetRot)
    {
        int boundaryLayer = EnsureBoundaryLayer("Boundary", 8);
        if (boundaryLayer < 0) boundaryLayer = 0;

        // Guarantee Default (Player / GolfCart / Physics objects) always collides with Boundary layer
        Physics.IgnoreLayerCollision(0, boundaryLayer, false);

        PhysicsMaterial zeroFrictionMat = GetOrCreateZeroFrictionBoundaryMaterial();

        // 1) Collect exact 360-degree fence contour from Perimeter_Fence_00..07 (fallback to Marker_Boundary_* if present)
        List<Vector3> loopPts = ExtractFenceContourPoints(mapInstance, 96);
        if (loopPts.Count < 8 && markerBoundaryPoints != null && markerBoundaryPoints.Count >= 8)
        {
            markerBoundaryPoints.Sort((a, b) => a.index.CompareTo(b.index));
            loopPts = new List<Vector3>(markerBoundaryPoints.Count);
            for (int i = 0; i < markerBoundaryPoints.Count; i++)
            {
                loopPts.Add(markerBoundaryPoints[i].pos);
            }
        }

        // Compute loop centroid for inward/outward orientation
        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < loopPts.Count; i++) centroid += loopPts[i];
        if (loopPts.Count > 0) centroid /= loopPts.Count;

        // 2) Create Invisible BoundaryWalls parent (ZERO MeshRenderers, Layer: Boundary, Zero-Friction BoxColliders)
        var boundaryRoot = new GameObject("BoundaryWalls");
        boundaryRoot.layer = boundaryLayer;
        GameObjectUtility.SetStaticEditorFlags(boundaryRoot, StaticEditorFlags.BatchingStatic);

        const float wallThickness = 1.60f; // Thick 1.6m anti-tunneling solid wall
        const float wallHeight    = 60.0f; // 60m sky-high solid wall (-10m underground to +50m above fence!)
        const float endOverlap    = 2.00f; // 1.0m overlap on each end seals every curved joint airtight

        int wallIdx = 0;
        if (loopPts.Count >= 8)
        {
            for (int i = 0; i < loopPts.Count; i++)
            {
                Vector3 p0 = loopPts[i];
                Vector3 p1 = loopPts[(i + 1) % loopPts.Count];

                Vector3 delta = p1 - p0;
                Vector3 flatDelta = new Vector3(delta.x, 0f, delta.z);
                float segLen = flatDelta.magnitude;
                if (segLen < 0.2f || segLen > 45f) continue;

                Vector3 mid = (p0 + p1) * 0.5f;
                Vector3 toCenter = new Vector3(centroid.x - mid.x, 0f, centroid.z - mid.z).normalized;
                // Place firmly on the inner side of the fence (0.55m inward, inner face at ~1.35m from fence center)
                // so player & cart stop smoothly RIGHT at the fence and can NEVER climb onto or behind it!
                // EXCEPTION: Above the underwater cave throat tunnel (X > 102, Z in [-32.5..-17.0]), lift the wall's
                // bottom edge cleanly to Y = 5.95m (surface grass level) so players can swim freely beneath the fence
                // through the cave tunnel while surface walkers/carts are still 100% blocked at the fence!
                bool overCaveTunnel = (mid.x > 102.0f && mid.z > -32.5f && mid.z < -17.0f);
                float segWallHeight = overCaveTunnel ? 50.0f : wallHeight;
                float segCenterY    = overCaveTunnel ? (5.95f + segWallHeight * 0.5f) : (mid.y + (wallHeight * 0.5f - 10.0f));
                Vector3 wallPos = new Vector3(mid.x, segCenterY, mid.z) + toCenter * 0.55f;

                var segObj = new GameObject($"BoundaryWall_{wallIdx:000}");
                segObj.layer = boundaryLayer;
                GameObjectUtility.SetStaticEditorFlags(segObj, StaticEditorFlags.BatchingStatic);
                segObj.transform.SetParent(boundaryRoot.transform, true);
                segObj.transform.position = wallPos;
                segObj.transform.rotation = Quaternion.LookRotation(flatDelta.normalized, Vector3.up);

                var box = segObj.AddComponent<BoxCollider>();
                box.size = new Vector3(wallThickness, segWallHeight, segLen + endOverlap);
                box.sharedMaterial = zeroFrictionMat;
                wallIdx++;
            }
        }
        else
        {
            // Fallback rectangle only if a map has no Perimeter_Fence_* meshes
            AddRectWall(boundaryRoot.transform, "BoundaryWall_North", new Vector3(0f, 15f, 142f), new Vector3(240f, 32f, wallThickness), boundaryLayer, zeroFrictionMat);
            AddRectWall(boundaryRoot.transform, "BoundaryWall_South", new Vector3(0f, 15f, -142f), new Vector3(240f, 32f, wallThickness), boundaryLayer, zeroFrictionMat);
            AddRectWall(boundaryRoot.transform, "BoundaryWall_East",  new Vector3(110f, 15f, 0f), new Vector3(wallThickness, 32f, 295f), boundaryLayer, zeroFrictionMat);
            AddRectWall(boundaryRoot.transform, "BoundaryWall_West",  new Vector3(-110f, 15f, 0f), new Vector3(wallThickness, 32f, 295f), boundaryLayer, zeroFrictionMat);
            wallIdx = 4;
        }

        // 3) Create Safe Reset Point inside Golf Store courtyard + Out-of-Bounds Trigger & Polygon Fail-Safe System
        var safePointObj = new GameObject("BoundarySafeResetPoint");
        safePointObj.transform.position = safeResetPos;
        safePointObj.transform.rotation = safeResetRot;

        var resetRoot = new GameObject("BoundaryResetZones");
        resetRoot.layer = 2; // Ignore Raycast (so camera & ground raycasts ignore triggers cleanly)

        var masterReset = resetRoot.AddComponent<BoundaryResetZone>();
        masterReset.safeResetPoint = safePointObj.transform;
        masterReset.enableContourFailSafe = true;
        masterReset.innerSlideMargin = 0.85f;
        masterReset.minSafeY = -10.0f;
        masterReset.resetCooldown = 0.65f;

        if (loopPts.Count >= 8)
        {
            var polyXZ = new Vector2[loopPts.Count];
            for (int i = 0; i < loopPts.Count; i++)
            {
                polyXZ[i] = new Vector2(loopPts[i].x, loopPts[i].z);
            }
            masterReset.boundaryPolygonXZ = polyXZ;
        }

        // Fall-through-terrain catch floor strictly below the entire playable world (never triggers at fences!)
        var floorObj = new GameObject("ResetTrigger_FallCatchFloor");
        floorObj.layer = 2; // Ignore Raycast
        floorObj.transform.SetParent(resetRoot.transform, true);
        floorObj.transform.position = new Vector3(0f, -16f, 0f);
        var fb = floorObj.AddComponent<BoxCollider>();
        fb.isTrigger = true;
        fb.size = new Vector3(440f, 12f, 520f);
        var floorRz = floorObj.AddComponent<BoundaryResetZone>();
        floorRz.safeResetPoint = safePointObj.transform;
        floorRz.enableContourFailSafe = false;

        Debug.Log($"[BoundaryWalls] {wallIdx} adet görünmez sınır duvarı (Kalınlık={wallThickness}m, Yükseklik={wallHeight}m, Layer=Boundary({boundaryLayer}), ZeroFriction) ve çit içi kayma koruması kuruldu.");
    }

    private static void AddRectWall(Transform parent, string name, Vector3 pos, Vector3 size, int layer, PhysicsMaterial mat)
    {
        var w = new GameObject(name);
        w.layer = layer;
        w.transform.SetParent(parent);
        w.transform.position = pos;
        var b = w.AddComponent<BoxCollider>();
        b.size = size;
        b.sharedMaterial = mat;
    }

    private static Dictionary<string, Material> BuildCustomMapMaterials()
    {
        var map = new Dictionary<string, Material>();
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "CustomMap");

        if (System.IO.File.Exists(ManifestAssetPath))
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            string[] lines = System.IO.File.ReadAllLines(ManifestAssetPath);
            foreach (string raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw) || !raw.Contains("=")) continue;
                var parts = raw.Split('=');
                string matName = parts[0].Trim();
                string texFile = parts[1].Trim();
                string texPath = $"{TexturesFolder}/{texFile}";

                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                if (tex == null) continue;

                string safeMatFile = matName.Replace('.', '_');
                string matPath = $"Assets/Materials/CustomMap/{safeMatFile}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(urpLit) { name = matName };
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                else mat.mainTexture = tex;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);
                mat.enableInstancing = true;

                EditorUtility.SetDirty(mat);
                map[matName] = mat;
            }
        }

        AssetDatabase.SaveAssets();
        return map;
    }

    private static Material GetOrCreateWaterInteractionStampMat()
    {
        EnsureFolder("Assets", "Materials");
        const string matPath = "Assets/Materials/WaterInteractionStamp.mat";
        Shader s = Shader.Find("Custom/WaterInteractionStamp");
        if (s == null) return null;

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = "WaterInteractionStamp" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = s;
        }
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static bool IsPathDirtMaterialName(string matName)
    {
        if (string.IsNullOrEmpty(matName)) return false;
        string lower = matName.ToLowerInvariant();
        if (lower.Contains("pebble")) return false;
        return lower.Contains("env_path_gravel") || lower.Contains("env_path_track") || lower.Contains("env_path_edge");
    }

    private static void LoadGround033PathTextures(
        out Texture2D colorTex, out Texture2D normalTex, out Texture2D aoTex, out Texture2D roughTex)
    {
        string pColor = $"{Ground033Folder}/Ground033_1K-JPG_Color.jpg";
        string pNorm  = $"{Ground033Folder}/Ground033_1K-JPG_NormalGL.jpg";
        string pAo    = $"{Ground033Folder}/Ground033_1K-JPG_AmbientOcclusion.jpg";
        string pRough = $"{Ground033Folder}/Ground033_1K-JPG_Roughness.jpg";

        colorTex  = ConfigureAndLoadPbrTexture(pColor, false, true);
        normalTex = ConfigureAndLoadPbrTexture(pNorm,  true,  false);
        aoTex     = ConfigureAndLoadPbrTexture(pAo,    false, false);
        roughTex  = ConfigureAndLoadPbrTexture(pRough, false, false);
    }

    private static Texture2D ConfigureAndLoadPbrTexture(string path, bool isNormalMap, bool isSRGB)
    {
        if (AssetImporter.GetAtPath(path) == null)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        }

        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti != null)
        {
            bool dirty = false;
            var targetType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
            if (!isNormalMap && ti.sRGBTexture != isSRGB) { ti.sRGBTexture = isSRGB; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
            if (ti.mipmapFilter != TextureImporterMipFilter.KaiserFilter) { ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter; dirty = true; }
            if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; dirty = true; }
            if (ti.anisoLevel != 16) { ti.anisoLevel = 16; dirty = true; }
            if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static Material GetOrCreateStylizedPathDirtMat(Material sourceMat)
    {
        if (sourceMat == null) return null;
        Shader pathShader = Shader.Find("Custom/URP_StylizedPathDirt");
        if (pathShader == null) return null;

        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "CustomMap");

        string cleanName = sourceMat.name.Replace(" (Instance)", "").Trim();
        if (cleanName.StartsWith("Path_")) cleanName = cleanName.Substring(5);
        string safeFile = cleanName.Replace('.', '_').Replace(' ', '_');
        string matPath = $"Assets/Materials/CustomMap/Path_{safeFile}.mat";

        // Bright, clean, warm sunlit Ground033 sandy path material (matching Turf edge blend tint 1-to-1 -> ZERO seam!)
        Color tintCol = new Color(1.14f, 1.11f, 1.04f, 1f);
        float bumpScale = 0.45f;

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(pathShader) { name = $"Path_{cleanName}" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != pathShader)
        {
            mat.shader = pathShader;
        }

        LoadGround033PathTextures(out Texture2D colorTex, out Texture2D normalTex, out Texture2D aoTex, out Texture2D roughTex);

        mat.SetColor("_BaseColor", tintCol);
        if (colorTex != null)  mat.SetTexture("_BaseMap", colorTex);
        if (normalTex != null) mat.SetTexture("_BumpMap", normalTex);
        if (aoTex != null)     mat.SetTexture("_OcclusionMap", aoTex);
        if (roughTex != null)  mat.SetTexture("_RoughnessMap", roughTex);

        mat.SetFloat("_BumpScale", bumpScale);
        mat.SetFloat("_OcclusionStrength", 0.26f);
        mat.SetFloat("_SmoothnessScale", 0.22f);
        mat.SetFloat("_TileScale", 0.36f);
        mat.SetFloat("_MacroScale", 0.045f);
        mat.SetFloat("_MacroStrength", 0.12f);
        mat.enableInstancing = true;

        Texture2D noiseTex = GetOrCreateTurfDetailNoiseTex();
        if (noiseTex != null) mat.SetTexture("_DetailNoiseTex", noiseTex);

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static bool IsBunkerSandMaterialName(string matName)
    {
        if (string.IsNullOrEmpty(matName)) return false;
        string lower = matName.ToLowerInvariant();
        return lower.Contains("bunker_sand");
    }

    private static Material GetOrCreateStylizedBunkerSandMat(Material sourceMat)
    {
        if (sourceMat == null) return null;
        Shader sandShader = Shader.Find("Custom/URP_StylizedBunkerSand");
        if (sandShader == null)
        {
            Debug.LogError("[GolfPrototypeBuilder] Custom/URP_StylizedBunkerSand shader bulunamadı veya derlenemedi!");
            return null;
        }

        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "CustomMap");

        string cleanName = sourceMat.name.Replace(" (Instance)", "").Trim();
        if (cleanName.StartsWith("Sand_")) cleanName = cleanName.Substring(5);
        string safeFile = cleanName.Replace('.', '_').Replace(' ', '_');
        string matPath = $"Assets/Materials/CustomMap/Sand_{safeFile}.mat";

        // Vibrant warm sunlit golden-yellow bunker sand (never muddy brown or dark grey in concave bowls!)
        Color baseCol = new Color(0.96f, 0.85f, 0.56f, 1f);

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(sandShader) { name = $"Sand_{cleanName}" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != sandShader)
        {
            mat.shader = sandShader;
        }

        mat.SetColor("_BaseColor", baseCol);
        mat.SetColor("_WarmPatchTint", new Color(1.06f, 1.04f, 0.96f, 1f));
        mat.SetColor("_CoolPatchTint", new Color(0.92f, 0.88f, 0.78f, 1f));
        mat.SetFloat("_MacroScale", 0.048f);
        mat.SetFloat("_MacroStrength", 0.14f);
        mat.SetFloat("_ClumpStrength", 0.10f);
        mat.SetFloat("_RakeScale", 2.6f);
        mat.SetFloat("_RakeStrength", 0.045f);
        mat.SetFloat("_GrainScale", 0.68f);
        mat.SetFloat("_GrainStrength", 0.14f);
        mat.SetFloat("_GrainNormalStrength", 0.16f);
        mat.SetFloat("_Smoothness", 0.11f);
        mat.enableInstancing = true;

        Texture2D noiseTex = GetOrCreateTurfDetailNoiseTex();
        if (noiseTex != null && mat.HasProperty("_DetailNoiseTex"))
            mat.SetTexture("_DetailNoiseTex", noiseTex);

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static bool IsGolfTurfMaterialName(string matName)
    {
        if (string.IsNullOrEmpty(matName)) return false;
        string lower = matName.ToLowerInvariant();
        if (lower.Contains("bunker") || lower.Contains("sand") || lower.Contains("gravel") ||
            lower.Contains("path") || lower.Contains("earth") || lower.Contains("cup") ||
            lower.Contains("rock") || lower.Contains("tree") || lower.Contains("backdrop"))
            return false;

        return lower.StartsWith("rough_") || lower.StartsWith("fairway_") ||
               lower.StartsWith("green_") || lower == "collar" ||
               lower.Contains("mossgrass");
    }

    private static Material GetOrCreateStylizedGolfTurfMat(Material sourceMat)
    {
        if (sourceMat == null) return null;
        Shader turfShader = Shader.Find("Custom/URP_StylizedGolfTurf");
        if (turfShader == null)
        {
            Debug.LogError("[GolfPrototypeBuilder] Custom/URP_StylizedGolfTurf shader bulunamadı veya derlenemedi!");
            return null;
        }

        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "CustomMap");

        string cleanName = sourceMat.name.Replace(" (Instance)", "").Trim();
        if (cleanName.StartsWith("Turf_")) cleanName = cleanName.Substring(5);
        string safeFile = cleanName.Replace('.', '_').Replace(' ', '_');
        string matPath = $"Assets/Materials/CustomMap/Turf_{safeFile}.mat";

        Color baseCol = new Color(0.45f, 0.62f, 0.23f, 1f);
        if (sourceMat.HasProperty("_BaseColor")) baseCol = sourceMat.GetColor("_BaseColor");
        else if (sourceMat.HasProperty("_Color")) baseCol = sourceMat.GetColor("_Color");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(turfShader) { name = $"Turf_{cleanName}" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != turfShader)
        {
            mat.shader = turfShader;
        }

        string lower = cleanName.ToLowerInvariant();
        mat.SetColor("_BaseColor", baseCol);
        mat.enableInstancing = true;

        Texture2D turfNoiseTex = GetOrCreateTurfDetailNoiseTex();
        if (turfNoiseTex != null && mat.HasProperty("_DetailNoiseTex"))
            mat.SetTexture("_DetailNoiseTex", turfNoiseTex);

        // Wire exact Ground033 PBR maps + matching bright light-sand scale/tint into turf shader for seamless organic road-edge blending!
        LoadGround033PathTextures(out Texture2D pCol, out Texture2D pNorm, out Texture2D pAo, out Texture2D pRough);
        if (mat.HasProperty("_PathTint"))              mat.SetColor("_PathTint", new Color(1.14f, 1.11f, 1.04f, 1f));
        if (pCol != null && mat.HasProperty("_PathBaseMap"))       mat.SetTexture("_PathBaseMap", pCol);
        if (pNorm != null && mat.HasProperty("_PathBumpMap"))      mat.SetTexture("_PathBumpMap", pNorm);
        if (pAo != null && mat.HasProperty("_PathOcclusionMap"))   mat.SetTexture("_PathOcclusionMap", pAo);
        if (pRough != null && mat.HasProperty("_PathRoughnessMap")) mat.SetTexture("_PathRoughnessMap", pRough);
        if (mat.HasProperty("_PathBumpScale"))         mat.SetFloat("_PathBumpScale", 0.45f);
        if (mat.HasProperty("_PathOcclusionStrength")) mat.SetFloat("_PathOcclusionStrength", 0.26f);
        if (mat.HasProperty("_PathSmoothnessScale"))   mat.SetFloat("_PathSmoothnessScale", 0.22f);
        if (mat.HasProperty("_PathTileScale"))         mat.SetFloat("_PathTileScale", 0.36f);
        if (mat.HasProperty("_PathMacroScale"))        mat.SetFloat("_PathMacroScale", 0.045f);
        if (mat.HasProperty("_PathMacroStrength"))     mat.SetFloat("_PathMacroStrength", 0.12f);

        if (lower.StartsWith("green_"))
        {
            // Putting green: ultra-fine velvety micro-weave
            mat.SetFloat("_MacroScale", 0.026f);
            mat.SetFloat("_MacroStrength", 0.04f);
            mat.SetFloat("_ClumpStrength", 0.03f);
            mat.SetFloat("_GrainScale", 0.58f);
            mat.SetFloat("_GrainStrength", 0.06f);
            mat.SetFloat("_GrainNormalStrength", 0.05f);
            mat.SetFloat("_Smoothness", 0.12f);
        }
        else if (lower.StartsWith("fairway_") || lower == "collar")
        {
            // Fairway & collar: crisp manicured golf turf
            mat.SetFloat("_MacroScale", 0.022f);
            mat.SetFloat("_MacroStrength", 0.08f);
            mat.SetFloat("_ClumpStrength", 0.06f);
            mat.SetFloat("_GrainScale", 0.48f);
            mat.SetFloat("_GrainStrength", 0.10f);
            mat.SetFloat("_GrainNormalStrength", 0.10f);
            mat.SetFloat("_Smoothness", 0.10f);
        }
        else
        {
            // Rough & meadow slopes: rich painterly stylized grass texture
            mat.SetFloat("_MacroScale", 0.020f);
            mat.SetFloat("_MacroStrength", 0.14f);
            mat.SetFloat("_ClumpStrength", 0.11f);
            mat.SetFloat("_GrainScale", 0.40f);
            mat.SetFloat("_GrainStrength", 0.15f);
            mat.SetFloat("_GrainNormalStrength", 0.14f);
            mat.SetFloat("_Smoothness", 0.08f);
        }

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Texture2D GetOrCreateTurfDetailNoiseTex()
    {
        EnsureFolder("Assets/Models", "Textures");
        const string texPath = "Assets/Models/Textures/StylizedTurfNoise.png";

        Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (existing != null)
            return existing;

        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
        var pixels = new Color32[size * size];

        float PeriodicNoise(float u, float v, int period, int seed)
        {
            float fx = u * period;
            float fy = v * period;
            int x0 = Mathf.FloorToInt(fx) % period;
            int y0 = Mathf.FloorToInt(fy) % period;
            if (x0 < 0) x0 += period;
            if (y0 < 0) y0 += period;
            int x1 = (x0 + 1) % period;
            int y1 = (y0 + 1) % period;
            float tx = fx - Mathf.Floor(fx);
            float ty = fy - Mathf.Floor(fy);
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);

            float Hash(int ix, int iy)
            {
                int n = ix * 374761393 + iy * 668265263 + seed * 1442695041;
                n = (n ^ (n >> 13)) * 1274126177;
                return ((n ^ (n >> 16)) & 0x7fffffff) / 2147483647f;
            }

            float a = Hash(x0, y0);
            float b = Hash(x1, y0);
            float c = Hash(x0, y1);
            float d = Hash(x1, y1);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        for (int y = 0; y < size; y++)
        {
            float v = y / (float)size;
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size;
                float rVal = PeriodicNoise(u, v, 4, 11) * 0.65f + PeriodicNoise(u, v, 8, 29) * 0.35f;
                float gVal = PeriodicNoise(u, v, 12, 47) * 0.60f + PeriodicNoise(u, v, 24, 71) * 0.40f;
                float bVal = PeriodicNoise(u, v, 32, 101) * 0.45f + PeriodicNoise(u, v, 64, 137) * 0.55f;
                float aVal = PeriodicNoise(u + 0.17f, v + 0.31f, 48, 179);

                pixels[y * size + x] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(rVal * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(gVal * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(bVal * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(aVal * 255f), 0, 255));
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(true, false);
        string fullTexPath = System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, texPath);
        System.IO.File.WriteAllBytes(fullTexPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (importer != null)
        {
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 16;
            importer.mipmapEnabled = true;
            importer.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
    }

    private static void EnsureShoreLineRendererFeaturesInstalled()
    {
        try
        {
            foreach (var rendererData in ShoreLineSetup.ActiveRenderers())
            {
                if (!ShoreLineSetup.IsInstalled(rendererData))
                {
                    ShoreLineSetup.Install(rendererData);
                    Debug.Log($"[ShoreLine] ShoreLineFeature URP Renderer'a otomatik eklendi: {rendererData.name}");
                }
                // Tune Surface Effects buffer to crisp 512px over 44m (~8.6cm texels) for ultra-sharp swim rings & wake!
                var feat = rendererData.rendererFeatures.Find(f => f is ShoreLineFeature) as ShoreLineFeature;
                if (feat != null && (feat.settings.bufferResolution < 512 || feat.settings.bufferWorldSize > 48f))
                {
                    feat.settings.bufferResolution = 512;
                    feat.settings.bufferWorldSize = 44f;
                    EditorUtility.SetDirty(feat);
                    EditorUtility.SetDirty(rendererData);
                    AssetDatabase.SaveAssetIfDirty(rendererData);
                }
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[ShoreLine] Renderer feature kurulumunda uyarı: " + ex.Message);
        }
    }

    private static Material GetOrCreateTunedShoreLineWaterMaterial()
    {
        Material sourceMat = AssetDatabase.LoadAssetAtPath<Material>(ShoreLinePresetMatPath);
        if (sourceMat == null)
        {
            sourceMat = FindMaterialByKeyword("ShoreLine", "Water_Tropical")
                     ?? FindMaterialByKeyword("ShoreLine", "Water_Lake");
        }
        if (sourceMat == null) return null;

        EnsureFolder("Assets", "Materials");
        const string tunedPath = "Assets/Materials/GolfShoreLineWater.mat";
        Material tuned = AssetDatabase.LoadAssetAtPath<Material>(tunedPath);
        if (tuned == null)
        {
            tuned = new Material(sourceMat) { name = "GolfShoreLineWater" };
            AssetDatabase.CreateAsset(tuned, tunedPath);
        }
        else
        {
            tuned.CopyPropertiesFromMaterial(sourceMat);
            tuned.shader = sourceMat.shader;
        }

        // 1) Color & Depth Gradient (bright alpine turquoise shallows -> rich sapphire river/pond depth)
        tuned.SetColor("_ShallowColor", new Color(0.24f, 0.86f, 0.84f, 0.58f));
        tuned.SetColor("_DeepColor",    new Color(0.03f, 0.34f, 0.58f, 0.94f));
        tuned.SetColor("_HorizonColor", new Color(0.66f, 0.90f, 0.98f, 0.45f));
        tuned.SetFloat("_DepthDistance", 3.2f);
        tuned.SetFloat("_HorizonPower", 4.0f);
        tuned.SetFloat("_EdgeFade", 0.14f);

        // 2) Flowing River Normals & Lighting (clear smooth downstream flow)
        tuned.SetFloat("_NormalStrength", 0.48f);
        tuned.SetFloat("_NormalTiling", 0.22f);
        tuned.SetFloat("_NormalSpeed", 0.08f);
        tuned.SetFloat("_Smoothness", 0.88f);

        // 3) Gentle Directional River Gerstner Waves flowing downhill from Oval Pond -> Cave (+0.85, +0.52)
        //    Shallow Water Damping calms waves cleanly along rocky banks & pond stones!
        tuned.SetFloat("_WavesEnabled", 1f);
        tuned.SetVector("_WaveA", new Vector4(0.85f, 0.52f, 0.036f, 5.5f));
        tuned.SetVector("_WaveB", new Vector4(0.62f, 0.78f, 0.024f, 3.2f));
        tuned.SetVector("_WaveC", new Vector4(0.95f, 0.25f, 0.018f, 1.8f));
        tuned.SetFloat("_WaveCount", 3f);
        tuned.SetFloat("_WaveSpeed", 1.05f);
        tuned.SetFloat("_WaveFadeStart", 140f);
        tuned.SetFloat("_WaveFadeEnd", 360f);
        tuned.SetFloat("_WaveDampingEnabled", 1f);
        tuned.SetFloat("_WaveDampingDepth", 1.2f);

        // 4) Natural Subtle River Contact Foam + Bright Crisp Character Swim/Wake Foam:
        //    - ShoreWaves OFF & SurfaceFoam OFF (no marching ocean zebra rings or random calm-water blobs!)
        //    - Keep _FoamColor.a = 0.78 so Player & Cart ShoreLine Surface Effects foam rings sparkle brightly,
        //      while tight _IntersectionFoamWidth = 0.18m keeps shoreline rock foam delicate & natural!
        tuned.SetColor("_FoamColor", new Color(0.90f, 0.96f, 0.99f, 0.78f));
        tuned.SetFloat("_FoamTiling", 0.72f);
        tuned.SetFloat("_FoamSpeed", 0.06f);
        tuned.SetFloat("_IntersectionFoamEnabled", 1f);
        tuned.SetFloat("_IntersectionFoamWidth", 0.18f);
        tuned.SetFloat("_IntersectionFoamSoftness", 0.32f);
        tuned.SetFloat("_SurfaceFoamEnabled", 0f);
        tuned.SetFloat("_SurfaceFoamAmount", 0f);
        tuned.SetFloat("_SurfaceFoamCrest", 0f);
        tuned.SetFloat("_ShoreWavesEnabled", 0f);
        tuned.SetFloat("_ShoreWaveCount", 1f);
        tuned.SetFloat("_ShoreWaveSpeed", 0.20f);
        tuned.SetFloat("_ShoreWaveWidth", 0.15f);
        tuned.SetFloat("_ShoreWaveRange", 0.50f);

        // 5) Underwater Refraction & Sunlit Riverbed Caustics
        tuned.SetFloat("_RefractionEnabled", 1f);
        tuned.SetFloat("_RefractionStrength", 0.035f);
        tuned.SetFloat("_CausticsEnabled", 1f);
        tuned.SetFloat("_CausticsStrength", 0.65f);
        tuned.SetFloat("_CausticsTiling", 0.55f);
        tuned.SetFloat("_CausticsSpeed", 0.06f);
        tuned.SetFloat("_CausticsDepth", 3.5f);

        // 6) Sky Reflections & Real-Time Bridge/Tree/Boulder Shadows on Water
        tuned.SetFloat("_ReflectionsEnabled", 1f);
        tuned.SetFloat("_ReflectionStrength", 0.48f);
        tuned.SetFloat("_ReceiveShadowsEnabled", 1f);
        tuned.SetFloat("_QualityTier", 2f);

        // Sync active shader feature keywords & explicitly disable Ocean Shore Waves + Open-Water Surface Foam!
        string[] enableKeywords =
        {
            "_HAW_WAVES", "_HAW_WAVE_DAMPING", "_HAW_INTERSECTION_FOAM",
            "_HAW_REFRACTION", "_HAW_CAUSTICS", "_HAW_REFLECTIONS", "_HAW_RECEIVE_SHADOWS"
        };
        foreach (string kw in enableKeywords)
        {
            tuned.EnableKeyword(kw);
        }
        tuned.DisableKeyword("_HAW_SHORE_WAVES");
        tuned.DisableKeyword("_HAW_SURFACE_FOAM");

        EditorUtility.SetDirty(tuned);
        AssetDatabase.SaveAssets();
        Debug.Log($"[ShoreLine] Yeni nehir suyu materyali hazırlandı: {tunedPath}");
        return tuned;
    }

    private static Material GetOrCreateTunedSimpleWaterMaterial()
    {
        Material sourceMat = AssetDatabase.LoadAssetAtPath<Material>(SimpleWaterMatPath);
        if (sourceMat == null)
        {
            sourceMat = FindMaterialByKeyword("Simple Water", "Water");
        }
        if (sourceMat == null) return null;

        EnsureFolder("Assets", "Materials");
        const string tunedPath = "Assets/Materials/GolfSimpleWater.mat";
        Material tuned = AssetDatabase.LoadAssetAtPath<Material>(tunedPath);
        if (tuned == null)
        {
            tuned = new Material(sourceMat) { name = "GolfSimpleWater" };
            AssetDatabase.CreateAsset(tuned, tunedPath);
        }
        else
        {
            tuned.shader = sourceMat.shader;
        }

        // Tune Simple Water Shader for large 250m river scale (World-Space ripples, clean shoreline foam, no giant white blobs)
        if (tuned.HasProperty("_BasedOnWorldScale")) tuned.SetFloat("_BasedOnWorldScale", 1f);
        if (tuned.HasProperty("_Scale")) tuned.SetFloat("_Scale", 1.8f);
        if (tuned.HasProperty("_FoamAmount")) tuned.SetFloat("_FoamAmount", 0.08f);
        if (tuned.HasProperty("_WaterFoamAmount")) tuned.SetFloat("_WaterFoamAmount", 0.05f);
        if (tuned.HasProperty("_ShoreFoamAmount")) tuned.SetFloat("_ShoreFoamAmount", 0.18f);
        if (tuned.HasProperty("_Treshhold")) tuned.SetFloat("_Treshhold", 0.72f);
        if (tuned.HasProperty("_ShoreFoamTreshhold")) tuned.SetFloat("_ShoreFoamTreshhold", 0.65f);
        if (tuned.HasProperty("_WaveIntensity")) tuned.SetFloat("_WaveIntensity", 0.015f);
        if (tuned.HasProperty("_WavesSpeed")) tuned.SetFloat("_WavesSpeed", 14f);
        if (tuned.HasProperty("_Transparency")) tuned.SetFloat("_Transparency", 2.2f);
        if (tuned.HasProperty("_Emission")) tuned.SetFloat("_Emission", 0.04f);

        EditorUtility.SetDirty(tuned);
        AssetDatabase.SaveAssets();
        return tuned;
    }

    private static Material FindMaterialByKeyword(string pathKeyword, string nameKeyword)
    {
        string[] guids = AssetDatabase.FindAssets("t:Material");
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains(pathKeyword, System.StringComparison.OrdinalIgnoreCase) &&
                path.Contains(nameKeyword, System.StringComparison.OrdinalIgnoreCase))
            {
                return AssetDatabase.LoadAssetAtPath<Material>(path);
            }
        }
        return null;
    }

    private static void SetupAtmosphereLighting()
    {
        EnsureFolder("Assets", "Materials");

        string skyPath = "Assets/Materials/GolfProceduralSky.mat";
        var skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (skyMat == null)
        {
            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                skyMat = new Material(skyShader) { name = "GolfProceduralSky" };
                skyMat.SetFloat("_SunSize", 0.045f);
                skyMat.SetFloat("_SunSizeConvergence", 6f);
                skyMat.SetFloat("_AtmosphereThickness", 1.15f);
                skyMat.SetColor("_SkyTint", new Color(0.38f, 0.64f, 0.92f));
                skyMat.SetColor("_GroundColor", new Color(0.28f, 0.36f, 0.26f));
                skyMat.SetFloat("_Exposure", 1.25f);
                AssetDatabase.CreateAsset(skyMat, skyPath);
            }
        }
        if (skyMat != null) RenderSettings.skybox = skyMat;

        var sunObj = new GameObject("Sun_DirectionalLight");
        var sun = sunObj.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.85f;
        sun.color = new Color(1.0f, 0.93f, 0.80f);
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.78f;
        sunObj.transform.rotation = Quaternion.Euler(36f, -38f, 0f);
        RenderSettings.sun = sun;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.54f, 0.74f, 0.94f);
        RenderSettings.ambientEquatorColor = new Color(0.56f, 0.66f, 0.58f);
        RenderSettings.ambientGroundColor = new Color(0.24f, 0.30f, 0.22f);

        // Smooth hardware per-pixel alpine distance fog: crystal-clear across the ENTIRE playable course & Golf Store (0..150m),
        // seamlessly fading outer pine forest & mountain massifs into an endless horizon with ZERO haze on playable landmarks!
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.76f, 0.88f, 0.94f);
        RenderSettings.fogStartDistance = 150f;
        RenderSettings.fogEndDistance = 500f;
    }

    private static void BuildOuterPerimeterMist()
    {
        EnsureFolder("Assets", "Materials");
        const string matPath = "Assets/Materials/OuterPerimeterMist.mat";
        Shader mistShader = Shader.Find("Custom/PerimeterMist");
        if (mistShader == null)
        {
            Debug.LogWarning("Custom/PerimeterMist shader henüz derlenmedi, tekrar derlemede aktif olacaktır.");
            return;
        }

        var mistMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mistMat == null)
        {
            mistMat = new Material(mistShader) { name = "OuterPerimeterMist" };
            AssetDatabase.CreateAsset(mistMat, matPath);
        }
        else
        {
            mistMat.shader = mistShader;
        }

        mistMat.SetColor("_MistColor", new Color(0.78f, 0.89f, 0.96f, 1.0f));
        mistMat.SetFloat("_Opacity", 0.36f);
        mistMat.SetFloat("_ClearHalfX", 114f);
        mistMat.SetFloat("_ClearHalfZ", 146f);
        mistMat.SetFloat("_FadeWidth", 0.65f);
        mistMat.SetFloat("_NoiseScale", 0.013f);
        mistMat.SetFloat("_WindSpeed", 0.016f);
        EditorUtility.SetDirty(mistMat);
        AssetDatabase.SaveAssets();

        var mistRoot = new GameObject("Outer_Perimeter_Mist");

        // 1) Two soft horizontal drifting mist sheets weaving through the outer fake pine trees
        //    (Alpha = 0.0 inside playable fence, soft wispy alpine mist strictly outside the fence!)
        float[] layerHeights = { 10.5f, 18.5f };
        for (int li = 0; li < layerHeights.Length; li++)
        {
            var sheet = new GameObject($"OuterMistSheet_{li}");
            sheet.transform.SetParent(mistRoot.transform, false);
            var mf = sheet.AddComponent<MeshFilter>();
            var mr = sheet.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mistMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mf.sharedMesh = CreateHorizontalMistRingMesh(layerHeights[li], 420f, 460f);
        }

        // 2) Two tall feathery vertical mist curtains encircling the outer forest for endless valley depth!
        float[] ringScales = { 1.38f, 1.88f };
        for (int ri = 0; ri < ringScales.Length; ri++)
        {
            var curtain = new GameObject($"OuterMistCurtain_{ri}");
            curtain.transform.SetParent(mistRoot.transform, false);
            var mf = curtain.AddComponent<MeshFilter>();
            var mr = curtain.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mistMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mf.sharedMesh = CreateVerticalMistCurtainMesh(116f * ringScales[ri], 148f * ringScales[ri], -4f, 52f, 48);
        }
    }

    private static Mesh CreateHorizontalMistRingMesh(float yHeight, float halfX, float halfZ)
    {
        var mesh = new Mesh { name = $"MistSheet_{yHeight:F0}" };
        var verts = new Vector3[]
        {
            new Vector3(-halfX, yHeight, -halfZ),
            new Vector3( halfX, yHeight, -halfZ),
            new Vector3( halfX, yHeight,  halfZ),
            new Vector3(-halfX, yHeight,  halfZ),
        };
        // UV.y = 0.45 sits right in the peak of the shader's vertical feather curve so radial mask controls fade cleanly!
        var uvs = new Vector2[]
        {
            new Vector2(0f, 0.45f),
            new Vector2(1f, 0.45f),
            new Vector2(1f, 0.45f),
            new Vector2(0f, 0.45f),
        };
        var tris = new int[] { 0, 2, 1, 0, 3, 2 };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateVerticalMistCurtainMesh(float rx, float rz, float yBot, float yTop, int segs)
    {
        var mesh = new Mesh { name = $"MistCurtain_{rx:F0}" };
        var verts = new Vector3[(segs + 1) * 2];
        var uvs = new Vector2[(segs + 1) * 2];
        var tris = new int[segs * 6];

        for (int i = 0; i <= segs; i++)
        {
            float t = (float)i / segs;
            float ang = t * Mathf.PI * 2f;
            float ca = Mathf.Cos(ang);
            float sa = Mathf.Sin(ang);
            // Superellipse ring matching the rounded-rectangle fence contour
            float denom = Mathf.Pow(Mathf.Pow(Mathf.Abs(ca), 5f) + Mathf.Pow(Mathf.Abs(sa), 5f), 0.2f);
            float x = (ca / Mathf.Max(0.001f, denom)) * rx;
            float z = (sa / Mathf.Max(0.001f, denom)) * rz;

            verts[i * 2]     = new Vector3(x, yBot, z);
            verts[i * 2 + 1] = new Vector3(x, yTop, z);
            uvs[i * 2]       = new Vector2(t * 4f, 0f);
            uvs[i * 2 + 1]   = new Vector2(t * 4f, 1f);

            if (i < segs)
            {
                int b = i * 6;
                int v0 = i * 2;
                tris[b]     = v0;
                tris[b + 1] = v0 + 1;
                tris[b + 2] = v0 + 3;
                tris[b + 3] = v0;
                tris[b + 4] = v0 + 3;
                tris[b + 5] = v0 + 2;
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void SetupPostProcessingVolume()
    {
        EnsureFolder("Assets", "Settings");
        string profilePath = "Assets/Settings/GolfAtmosphereProfile.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
        bool needsRebuild = profile == null || profile.components == null || profile.components.Count == 0;
        if (!needsRebuild)
        {
            foreach (var c in profile.components)
            {
                if (c == null) { needsRebuild = true; break; }
            }
        }

        if (needsRebuild)
        {
            if (profile != null)
            {
                AssetDatabase.DeleteAsset(profilePath);
            }
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);

            var tonemap = profile.Add<Tonemapping>(true);
            tonemap.mode.overrideState = true;
            tonemap.mode.value = TonemappingMode.ACES;
            AssetDatabase.AddObjectToAsset(tonemap, profile);

            // Crisp, restrained bloom (threshold 1.18, low scatter) so Golf Store signage & roofs stay RAZOR-SHARP without bloom haze!
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.18f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.14f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.45f;
            AssetDatabase.AddObjectToAsset(bloom, profile);

            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value = 0.08f;
            colorAdj.contrast.overrideState = true;
            colorAdj.contrast.value = 8f;
            colorAdj.saturation.overrideState = true;
            colorAdj.saturation.value = 10f;
            AssetDatabase.AddObjectToAsset(colorAdj, profile);

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.10f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.35f;
            AssetDatabase.AddObjectToAsset(vignette, profile);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
        }

        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

        var volObj = new GameObject("GlobalAtmosphereVolume");
        var vol = volObj.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = profile;
    }

    private static Material GetOrCreateShopGlassMat()
    {
        EnsureFolder("Assets", "Materials");
        const string path = "Assets/Materials/ShopStorefrontGlass.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("Standard");
        if (mat == null)
        {
            mat = new Material(s) { name = "ShopStorefrontGlass" };
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = s;
        }

        Color glassCol = new Color(0.26f, 0.42f, 0.56f, 0.36f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", glassCol);
        else mat.color = glassCol;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.92f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.12f);

        mat.SetFloat("_Surface", 1f); // Transparent URP
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.renderQueue = 3000;
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static Material GetOrCreateOuterSpruceCardMat(string matName, string pngFile)
    {
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "CustomMap");
        string texPath = $"{TexturesFolder}/{pngFile}";

        // Ensure sprite texture imports with alpha transparency and Clamp wrap (zero edge bleed!)
        var ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
        if (ti != null && (!ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp))
        {
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
        }

        string matPath = $"Assets/Materials/CustomMap/{matName}.mat";
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("Standard");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = matName };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = s;
        }

        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            else mat.mainTexture = tex;
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f); // Double-sided 2D crossed spruce cards!
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
        if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.42f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.renderQueue = (int)RenderQueue.AlphaTest;
        mat.enableInstancing = true;

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static Material GetOrCreateCaveEntranceVertexColorMat(string matName, float smoothness)
    {
        EnsureFolder("Assets", "Materials");
        string matPath = $"Assets/Materials/{matName}.mat";
        Shader s = Shader.Find("Custom/URP_VertexColorLit");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = matName };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != s)
        {
            mat.shader = s;
        }
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", null);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material GetOrCreateCaveStylizedRockMat()
    {
        EnsureFolder("Assets", "Materials");
        const string matPath = "Assets/Materials/CaveRocksStylized.mat";
        Shader s = Shader.Find("Custom/URP_VertexColorLit");
        if (s == null) return GetOrCreateSimpleMat("CaveRocksStylizedFallback", new Color(0.55f, 0.56f, 0.54f));

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = "CaveRocksStylized" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != s)
        {
            mat.shader = s;
        }

        Texture2D rockTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesFolder}/Rocks_Stylized_Color.png");
        if (rockTex != null) mat.SetTexture("_BaseMap", rockTex);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Smoothness", 0.14f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material GetOrCreateCaveRockVertexColorMat()
    {
        EnsureFolder("Assets", "Materials");
        const string matPath = "Assets/Materials/CaveRockVertexColor.mat";
        Shader s = Shader.Find("Custom/URP_VertexColorLit");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Lit");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = "CaveRockVertexColor" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = s;
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.08f);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static Material GetOrCreateUnderwaterSurfaceMat()
    {
        EnsureFolder("Assets", "Materials");
        const string matPath = "Assets/Materials/UnderwaterSurfaceCeiling.mat";
        Shader s = Shader.Find("Custom/UnderwaterSurface");
        if (s == null) return null;

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = "UnderwaterSurfaceCeiling" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = s;
        }

        var waterNormal = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/HardArtcore/ShoreLine/Textures/HAW_Normal.png");
        var waterCaust  = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/HardArtcore/ShoreLine/Textures/HAW_Caustics.png");
        if (waterNormal != null && mat.HasProperty("_NormalMap"))   mat.SetTexture("_NormalMap", waterNormal);
        if (waterCaust  != null && mat.HasProperty("_CausticsMap")) mat.SetTexture("_CausticsMap", waterCaust);

        if (mat.HasProperty("_DeepColor"))          mat.SetColor("_DeepColor", new Color(0.03f, 0.26f, 0.36f, 1f));
        if (mat.HasProperty("_SnellColor"))         mat.SetColor("_SnellColor", new Color(0.55f, 0.88f, 0.96f, 1f));
        if (mat.HasProperty("_NormalTiling"))       mat.SetFloat("_NormalTiling", 0.22f);
        if (mat.HasProperty("_NormalStrength"))     mat.SetFloat("_NormalStrength", 0.55f);
        if (mat.HasProperty("_FlowSpeed"))          mat.SetFloat("_FlowSpeed", 0.08f);
        if (mat.HasProperty("_RefractionStrength")) mat.SetFloat("_RefractionStrength", 0.045f);
        if (mat.HasProperty("_SunGlintStrength"))   mat.SetFloat("_SunGlintStrength", 1.35f);
        if (mat.HasProperty("_MinAlpha"))           mat.SetFloat("_MinAlpha", 0.22f);
        if (mat.HasProperty("_MaxAlpha"))           mat.SetFloat("_MaxAlpha", 0.86f);

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static Material GetOrCreateCaveWaterShadeMat()
    {
        EnsureFolder("Assets", "Materials");
        const string matPath = "Assets/Materials/CaveWaterShade.mat";
        Shader s = Shader.Find("Custom/CaveWaterShade");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = "CaveWaterShade" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = s;
        }
        if (mat.HasProperty("_Strength")) mat.SetFloat("_Strength", 1.15f);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static Material GetOrCreateCaveGradientMat()
    {
        EnsureFolder("Assets", "Materials");
        const string matPath = "Assets/Materials/CaveSmoothGradient.mat";

        // Use our fog-immune analytical URP CaveDepthGradient shader so:
        // - Back of cave (UV.y >= 0.72) is 100% pure pitch-black (0,0,0), never washed out to grey by sky fog!
        // - Smoothly brightens continuously toward the sunlit cave exit (UV.y = 0.0)!
        Shader s = Shader.Find("Custom/CaveDepthGradient");
        if (s == null) s = Shader.Find("Universal Render Pipeline/Unlit");

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(s) { name = "CaveSmoothGradient" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else
        {
            mat.shader = s;
        }

        if (mat.HasProperty("_ExitColor")) mat.SetColor("_ExitColor", new Color(0.46f, 0.48f, 0.51f, 1f));
        if (mat.HasProperty("_DeepColor")) mat.SetColor("_DeepColor", Color.black);
        if (mat.HasProperty("_BlackStart")) mat.SetFloat("_BlackStart", 0.72f);
        if (mat.HasProperty("_FalloffPower")) mat.SetFloat("_FalloffPower", 2.0f);

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static Material GetOrCreateUnlitBlackMat()
    {
        EnsureFolder("Assets", "Materials");
        const string path = "Assets/Materials/CavePitchBlack.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit");
            if (s == null) s = Shader.Find("Unlit/Color");
            mat = new Material(s) { name = "CavePitchBlack" };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.black);
            else mat.color = Color.black;
            AssetDatabase.CreateAsset(mat, path);
        }
        return mat;
    }

    private static Material GetOrCreateSimpleMat(string matName, Color col)
    {
        EnsureFolder("Assets", "Materials");
        string path = $"Assets/Materials/{matName}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            mat = new Material(s) { name = matName };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            else mat.color = col;
            AssetDatabase.CreateAsset(mat, path);
        }
        return mat;
    }

    private static void ConfigureHudIconSprites()
    {
        if (!AssetDatabase.IsValidFolder(HudIconsFolder))
        {
            AssetDatabase.Refresh();
            if (!AssetDatabase.IsValidFolder(HudIconsFolder)) return;
        }

        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { HudIconsFolder });
        foreach (string guid in guids)
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) continue;
            if (ApplyCrispHudIconImportSettings(ti)) ti.SaveAndReimport();
        }
    }

    public static bool ApplyCrispHudIconImportSettings(TextureImporter ti)
    {
        if (ti == null) return false;
        bool dirty = false;
        if (ti.textureType != TextureImporterType.Sprite) { ti.textureType = TextureImporterType.Sprite; dirty = true; }
        if (ti.spriteImportMode != SpriteImportMode.Single) { ti.spriteImportMode = SpriteImportMode.Single; dirty = true; }
        if (!ti.alphaIsTransparency) { ti.alphaIsTransparency = true; dirty = true; }
        if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
        if (ti.mipmapFilter != TextureImporterMipFilter.KaiserFilter) { ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter; dirty = true; }
        if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; dirty = true; }
        if (Mathf.Abs(ti.mipMapBias - (-0.35f)) > 0.01f) { ti.mipMapBias = -0.35f; dirty = true; }
        if (ti.anisoLevel != 4) { ti.anisoLevel = 4; dirty = true; }
        if (!ti.ignoreMipmapLimit) { ti.ignoreMipmapLimit = true; dirty = true; }
        if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; dirty = true; }
        if (ti.textureCompression != TextureImporterCompression.Uncompressed) { ti.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
        return dirty;
    }

    private static void LoadOrBuildGolfBallAssets(out Mesh ballMesh, out Material ballMat)
    {
        ballMesh = null;
        ballMat = null;

        // Ensure newly copied FBX & NormalGolf.png are registered in AssetDatabase
        if (AssetImporter.GetAtPath(GolfBallNormalPath) == null)
        {
            AssetDatabase.ImportAsset(GolfBallNormalPath, ImportAssetOptions.ForceSynchronousImport);
        }
        if (AssetImporter.GetAtPath(GolfBallFbxPath) == null)
        {
            AssetDatabase.ImportAsset(GolfBallFbxPath, ImportAssetOptions.ForceSynchronousImport);
        }

        // 1) Configure NormalGolf.png strictly as a crisp Trilinear 16x-Aniso NormalMap!
        var ti = AssetImporter.GetAtPath(GolfBallNormalPath) as TextureImporter;
        if (ti != null)
        {
            bool dirty = false;
            if (ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
            if (ti.mipmapFilter != TextureImporterMipFilter.KaiserFilter) { ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter; dirty = true; }
            if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; dirty = true; }
            if (ti.anisoLevel != 16) { ti.anisoLevel = 16; dirty = true; }
            if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }
        var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GolfBallNormalPath);

        // 2) Configure GolfBallLowPoly.fbx with MikkTSpace tangents for crisp URP dimple lighting!
        var mi = AssetImporter.GetAtPath(GolfBallFbxPath) as ModelImporter;
        if (mi != null)
        {
            bool dirty = false;
            if (mi.importNormals != ModelImporterNormals.Import) { mi.importNormals = ModelImporterNormals.Import; dirty = true; }
            if (mi.importTangents != ModelImporterTangents.CalculateMikk) { mi.importTangents = ModelImporterTangents.CalculateMikk; dirty = true; }
            if (mi.importAnimation) { mi.importAnimation = false; dirty = true; }
            if (dirty) mi.SaveAndReimport();
        }

        var ballPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GolfBallFbxPath);
        if (ballPrefab != null)
        {
            var mf = ballPrefab.GetComponentInChildren<MeshFilter>();
            if (mf != null) ballMesh = mf.sharedMesh;
        }
        if (ballMesh == null)
        {
            ballMesh = AssetDatabase.LoadAssetAtPath<Mesh>(GolfBallFbxPath);
        }

        // 3) Create / update persistent GPU-instanced URP Lit material with crisp white finish + dimple NormalMap
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "GolfBall");
        const string matPath = "Assets/Materials/GolfBall/Mat_GolfBall_LowPoly.mat";
        ballMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");

        if (ballMat == null)
        {
            ballMat = new Material(urpLit) { name = "Mat_GolfBall_LowPoly" };
            AssetDatabase.CreateAsset(ballMat, matPath);
        }
        else if (urpLit != null && ballMat.shader != urpLit)
        {
            ballMat.shader = urpLit;
        }

        ballMat.enableInstancing = true;
        if (ballMat.HasProperty("_BaseColor")) ballMat.SetColor("_BaseColor", new Color(0.97f, 0.98f, 1.0f, 1.0f));
        else ballMat.color = new Color(0.97f, 0.98f, 1.0f, 1.0f);
        if (ballMat.HasProperty("_Smoothness")) ballMat.SetFloat("_Smoothness", 0.70f);
        if (ballMat.HasProperty("_Metallic")) ballMat.SetFloat("_Metallic", 0.02f);

        if (normalTex != null)
        {
            if (ballMat.HasProperty("_BumpMap")) ballMat.SetTexture("_BumpMap", normalTex);
            if (ballMat.HasProperty("_BumpScale")) ballMat.SetFloat("_BumpScale", 1.05f);
            ballMat.EnableKeyword("_NORMALMAP");
        }

        EditorUtility.SetDirty(ballMat);
        AssetDatabase.SaveAssets();
    }

    private static GameObject LoadToolFbxAsset(string assetPath)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as ModelImporter;
        if (importer != null)
        {
            bool dirty = false;
            if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                dirty = true;
            }
            if (importer.importNormals != ModelImporterNormals.Import)
            {
                importer.importNormals = ModelImporterNormals.Import;
                dirty = true;
            }
            if (dirty) importer.SaveAndReimport();
        }
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
        if (asset == null)
        {
            Debug.LogWarning($"[GolfPrototypeBuilder] Tool FBX yüklenemedi: {assetPath}");
        }
        return asset;
    }

    private static void EnsureFolder(string parent, string child)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{child}"))
        {
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
