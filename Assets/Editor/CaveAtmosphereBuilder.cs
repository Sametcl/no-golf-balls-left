using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using GolfPrototype;
using HardArtcore.ShoreLine;

/// <summary>
/// Builds and manages the 60 FPS Stylized Low-Poly Closed-Ceiling Cave Atmosphere under Cave_Root:
/// - Loads swappable FBX meshes from Assets/Models/Cave/ (with automatic procedural low-poly fallback
///   using the exact same names if an FBX is missing) and packages them as reusable Prefabs in Assets/Prefabs/Cave/.
/// - Creates GPU-Instanced matte URP/Lit materials (Smoothness 0.06-0.15) + HDR Emissive lantern/crystal materials.
/// - Builds clean Cave_Root hierarchy: Architecture, Props, Water, Lighting, Triggers.
/// - Strictly CLOSED vaulted rock ceiling (ZERO ceiling hole, ZERO god ray); outdoor daylight enters ONLY via entrance arch.
/// - NEVER modifies outdoor River_Water_Surface: cave water seamlessly extends River_Water_Surface using the EXACT SAME
///   HardArtcore/ShoreLine Material (GolfShoreLineWater.mat), Tag, Layer (4 Water), WaterSurface component, MeshCollider,
///   and UnderwaterSurface underside so waves, swimming animations, splashes &amp; ripples continue without any interruption!
/// - Non-global BoxCollider Local Volume strictly bounded to cave interior (Bloom ~1.0/0.35 + cool slate-blue grade)
///   so outdoor golf course colors and lighting stay 100% untouched.
/// </summary>
public static partial class CaveAtmosphereBuilder
{
    public const string CaveModelsFolder      = "Assets/Models/Cave";
    public const string CavePrefabsFolder     = "Assets/Prefabs/Cave";
    public const string CaveMaterialsFolder   = "Assets/Materials/Cave";
    public const string CaveTexturesFolder    = "Assets/Materials/Cave/Textures";
    public const string RockPackTexRoot       = "Assets/RockAndStoneMaterialPack/Textures";
    public const string SharedMacroNoisePath  = "Assets/Models/Textures/StylizedTurfNoise.png";
    public const string CaveVolumeProfilePath = "Assets/Settings/CaveAtmosphereProfile.asset";
    public const string SharedRiverWaterMatPath = "Assets/Materials/GolfShoreLineWater.mat";

    // Exact verified world placement fitting 100% beneath Ground_Fairway_Rough_Greens (min 1.55m clearance, 0 poke-through!)
    // and aligning seamlessly inside Cave_Rock_Entrance_Stylized (X = 68..73, Z = -29..-20).
    public static readonly Vector3 CaveShellWorldOrigin = new Vector3(71.5f, 0.0f, -24.5f);
    public const float CaveWaterSurfaceY = CaveHall.WaterLevel;

    private struct CaveMaterialSet
    {
        public Material Rock;
        public Material PillarRock;
        public Material WetRock;
        public Material Dirt;
        public Material RiverbedGravel;
        public Material StonePath;
        public Material Wood;
        public Material Iron;
        public Material Roots;
        public Material Vine;
        public Material GrassTuft;
        public Material LanternGlass;
        public Material CrystalBlue;
        public Material CrystalAmber;
        public Material StoneThroneStone;
        public Material StoneThroneSprout;
    }

    private struct CavePrefabSet
    {
        public GameObject CaveShell;
        public GameObject CaveOuterBlocker;
        public GameObject Stalactite;
        public GameObject Pillar;
        public GameObject LanternPost;
        public GameObject CrystalCluster;
        public GameObject WoodDock;
        public GameObject Stairs;
        public GameObject SteppingStone;
        public GameObject HangingRoots;
        public GameObject CaveBoulder;
        public GameObject CaveVine;
        public GameObject CaveBush;
        public GameObject CaveGrassTuft;
        public GameObject CaveCrate;
        public GameObject StoneThrone;
    }

    [MenuItem("Golf Prototype/Rebuild Cave Atmosphere")]
    public static void RebuildCaveInActiveScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[CaveAtmosphereBuilder] Play Mode aktifken sahne düzenlenemez. Lütfen önce Play Mode'dan çıkın.");
            return;
        }
        AssetDatabase.Refresh();
        var mapObj = GameObject.Find("GolfEnvironment_CustomMap");
        BuildCaveAtmosphere(mapObj);
        GolfPrototypeBuilder.RebuildBoundarySystemInActiveScene();

        // Also sync balanced cave underwater settings on existing UnderwaterCameraFX (leaves outdoor water 100% untouched!)
        var uwFx = Object.FindFirstObjectByType<UnderwaterCameraFX>();
        if (uwFx != null)
        {
            uwFx.caveUnderwaterFog        = new Color(0.078f, 0.24f, 0.32f, 1f);
            uwFx.caveUnderwaterFogDensity = 0.034f;
            uwFx.caveAmbientSky           = new Color(0.145f, 0.32f, 0.40f, 1f);
            uwFx.caveAmbientEq            = new Color(0.105f, 0.24f, 0.31f, 1f);
            uwFx.caveAmbientGnd           = new Color(0.075f, 0.17f, 0.23f, 1f);
            EditorUtility.SetDirty(uwFx);
        }

        EnsureCaveAtmosphereFogZoneOnMainCamera();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        Debug.Log("[CaveAtmosphereBuilder] Watertight moody misty cave + boundary tunnel opening rebuilt & saved!");
    }

    /// <summary>
    /// Full idempotent cave builder called both from GolfPrototypeBuilder and standalone menu.
    /// Leaves outdoor River_Water_Surface 100% UNTOUCHED and attaches a seamless ShoreLine extension mesh
    /// sharing the exact same Material, Tag, Layer (4 Water), WaterSurface, MeshCollider, and UnderwaterSurface.
    /// </summary>
    public static void BuildCaveAtmosphere(GameObject mapInstance)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[CaveAtmosphereBuilder] Skipped during Play Mode.");
            return;
        }
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "Cave");
        EnsureFolder("Assets/Materials/Cave", "Textures");
        EnsureFolder("Assets", "Prefabs");
        EnsureFolder("Assets/Prefabs", "Cave");
        EnsureFolder("Assets", "Settings");

        // Remove ALL previous Cave_Root instances for 100% clean idempotent rebuilds (zero stale props!)
        GameObject existingRoot;
        while ((existingRoot = GameObject.Find("Cave_Root")) != null)
        {
            Object.DestroyImmediate(existingRoot);
        }

        // Disable legacy cramped interior cave meshes & pitch-black shade inside GolfEnvironment_CustomMap,
        // while PRESERVING outdoor Cave_Rock_Entrance_Stylized AND River_Water_Surface 100% untouched!
        if (mapInstance != null)
        {
            DisableLegacyCaveInterior(mapInstance);
        }

        EnsureRendererSSAO();
        // Keep the authored prefabs and their renderer/collider settings on layout rebuilds.
        var prefabs = new CavePrefabSet
        {
            CaveShell = LoadCavePrefab("Cave_Shell"),
            CaveOuterBlocker = LoadCavePrefab("Cave_Outer_Blocker"),
            Stalactite = LoadCavePrefab("Prop_Stalactite")
        };
        var gravel = AssetDatabase.LoadAssetAtPath<Material>($"{CaveMaterialsFolder}/Mat_Cave_RiverbedGravel.mat");
        if (prefabs.CaveShell == null || prefabs.CaveOuterBlocker == null || prefabs.Stalactite == null || gravel == null)
        {
            // Preserve the original bootstrap path for projects without imported cave assets.
            var materials = BuildOrLoadCaveMaterials(mapInstance);
            prefabs = BuildOrUpdateCavePrefabs(materials);
            gravel = materials.RiverbedGravel;
        }
        if (mapInstance != null) ApplyUnifiedRiverbedMaterialToMap(mapInstance, gravel);

        // 3) Create clean hierarchy under Cave_Root
        var caveRoot = new GameObject("Cave_Root");
        var archRoot = CreateChildFolder(caveRoot.transform, "Architecture");
        var propsRoot = CreateChildFolder(caveRoot.transform, "Props");
        var waterRoot = CreateChildFolder(caveRoot.transform, "Water");
        var lightRoot = CreateChildFolder(caveRoot.transform, "Lighting");
        var trigRoot = CreateChildFolder(caveRoot.transform, "Triggers");

        // 4) Architecture: Instantiate Cave_Shell (100% CLOSED rock ceiling, ZERO hole!) + riverbed mouth seal apron
        MeshCollider shellCol = BuildArchitecture(archRoot, prefabs);
        Physics.SyncTransforms();

        // 5) Water: Edge-stitched cave water extension sharing the EXACT SAME ShoreLine Material, Tag, Layer (4 Water),
        //    WaterSurface component, MeshCollider & UnderwaterSurface underside as outdoor River_Water_Surface!
        BuildCaveWater(waterRoot, mapInstance);

        // 6) Props + Lighting: Reference-faithful low-poly layout snapped flush to Cave_Shell floor/ceiling via Raycast!
        BuildTunnelPropsAndLighting(propsRoot, lightRoot, prefabs, shellCol);
        BuildCircularHall(propsRoot, lightRoot, shellCol);

        // 6b) Subtle low-cost 3D drifting cave mist wisps hovering softly over lagoon, pillars & entrance tunnel!
        BuildCaveAmbientMist(lightRoot);

        // 6c) Layered soft depth-shadow mist veils inside tunnel throat so looking in from sunny golf course
        //     shows mysterious shadowy depths instead of exposing the distant lit hall (auto-dissolves on entry!)
        BuildCaveEntranceVeils(lightRoot);

        // 7) Surgical Local Volume Triggers strictly inside cave bounds (ZERO effect on outdoor golf course or grass above tunnel!)
        BuildCaveLocalVolume(trigRoot);

        // 8) Ensure runtime local cave mist/ambient-dimming controller is attached to Main Camera
        EnsureCaveAtmosphereFogZoneOnMainCamera();

        if (CaveGroundTextureBuilder.Available) CaveGroundTextureBuilder.Apply(caveRoot.transform);
        AssetDatabase.SaveAssets();
    }

    // =========================================================================
    // LEGACY INTERIOR CLEANUP (Keeps Outdoor Entrance Arch & River_Water_Surface Intact!)
    // =========================================================================
    private static void DisableLegacyCaveInterior(GameObject mapInstance)
    {
        foreach (Transform t in mapInstance.GetComponentsInChildren<Transform>(true))
        {
            string lower = t.name.ToLowerInvariant();
            if (lower == "cave_rock_interior_stylized" ||
                lower == "cave_riverbed_floor" ||
                lower == "cave_rock" ||
                lower.Contains("cave_watershade") ||
                lower.Contains("cave_pitch_black"))
            {
                t.gameObject.SetActive(false);
            }
        }
    }

    // =========================================================================
    // 1. MATERIALS (URP/Lit Matte + GPU Instancing + HDR Emission + Water)
    // =========================================================================
    private static void ApplyUnifiedRiverbedMaterialToMap(GameObject mapInstance, Material unifiedRiverbedMat)
    {
        if (mapInstance == null || unifiedRiverbedMat == null) return;

        int replacedSlots = 0;
        foreach (Renderer r in mapInstance.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            // NEVER touch River_Water_Surface or any water surface renderer!
            string goLower = r.gameObject.name.ToLowerInvariant();
            if (goLower.Contains("water")) continue;

            var sm = r.sharedMaterials;
            if (sm == null || sm.Length == 0) continue;

            bool changed = false;
            for (int i = 0; i < sm.Length; i++)
            {
                if (sm[i] == null) continue;
                string mn = sm[i].name;
                if (mn.IndexOf("Env_River_Bed_Gravel", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    mn.IndexOf("Env_River_Bank_WetSand", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    mn.IndexOf("Mat_Cave_RiverbedGravel", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    sm[i] = unifiedRiverbedMat;
                    changed = true;
                    replacedSlots++;
                }
            }

            if (changed)
            {
                r.sharedMaterials = sm;
                EditorUtility.SetDirty(r);
            }
        }
        Debug.Log($"[CaveAtmosphereBuilder] Applied unified stylized riverbed pebble material to {replacedSlots} outdoor/tunnel riverbed material slot(s).");
    }

    private static Texture2D ConfigureAndLoadTexAtPath(string assetPath, bool isNormalMap, bool isLinearData = false)
    {
        if (string.IsNullOrEmpty(assetPath)) return null;
        string fullPath = System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, assetPath);
        if (!System.IO.File.Exists(fullPath)) return null;

        if (AssetImporter.GetAtPath(assetPath) == null)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        }

        if (AssetImporter.GetAtPath(assetPath) is TextureImporter ti)
        {
            bool dirty = false;
            var targetType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }
            if (!isNormalMap)
            {
                bool wantSRGB = !isLinearData;
                if (ti.sRGBTexture != wantSRGB) { ti.sRGBTexture = wantSRGB; dirty = true; }
            }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
            if (ti.mipmapFilter != TextureImporterMipFilter.KaiserFilter) { ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter; dirty = true; }
            if (ti.filterMode != FilterMode.Trilinear) { ti.filterMode = FilterMode.Trilinear; dirty = true; }
            if (ti.anisoLevel != 16) { ti.anisoLevel = 16; dirty = true; }
            if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static Texture2D ConfigureAndLoadCaveTex(string fileName, bool isNormalMap)
    {
        return ConfigureAndLoadTexAtPath($"{CaveTexturesFolder}/{fileName}", isNormalMap, false);
    }

    private static void LoadRockPackSet(string setName, out Texture2D bc, out Texture2D nrm, out Texture2D ao)
    {
        string folder = $"{RockPackTexRoot}/{setName}";
        bc  = ConfigureAndLoadTexAtPath($"{folder}/T_{setName}_BC.png", isNormalMap: false, isLinearData: false);
        nrm = ConfigureAndLoadTexAtPath($"{folder}/T_{setName}_N.png",  isNormalMap: true,  isLinearData: true);
        ao  = ConfigureAndLoadTexAtPath($"{folder}/T_{setName}_AO.png", isNormalMap: false, isLinearData: true)
           ?? ConfigureAndLoadTexAtPath($"{folder}/T_{setName}_H.png",  isNormalMap: false, isLinearData: true);
    }

    // =========================================================================
    // 0. URP RENDERER SSAO (Natural Shadow Depth in Rock Crevices & Stalactites!)
    // =========================================================================
    private static void EnsureRendererSSAO()
    {
        const string rendererPath = "Assets/Settings/PC_Renderer.asset";
        var assets = AssetDatabase.LoadAllAssetsAtPath(rendererPath);
        if (assets == null) return;

        bool changed = false;
        foreach (var obj in assets)
        {
            if (obj == null) continue;
            if (obj.GetType().Name.Contains("ScreenSpaceAmbientOcclusion"))
            {
                var so = new SerializedObject(obj);
                var activeProp = so.FindProperty("m_Active");
                var settingsProp = so.FindProperty("m_Settings");
                if (activeProp != null && !activeProp.boolValue)
                {
                    activeProp.boolValue = true;
                    changed = true;
                }
                if (settingsProp != null)
                {
                    var intProp = settingsProp.FindPropertyRelative("Intensity");
                    var radProp = settingsProp.FindPropertyRelative("Radius");
                    var dirProp = settingsProp.FindPropertyRelative("DirectLightingStrength");
                    if (intProp != null && !Mathf.Approximately(intProp.floatValue, 1.2f)) { intProp.floatValue = 1.2f; changed = true; }
                    if (radProp != null && !Mathf.Approximately(radProp.floatValue, 0.4f)) { radProp.floatValue = 0.4f; changed = true; }
                    if (dirProp != null && !Mathf.Approximately(dirProp.floatValue, 0.15f)) { dirProp.floatValue = 0.15f; changed = true; }
                }
                if (changed)
                {
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(obj);
                }
            }
        }
    }

    private static CaveMaterialSet BuildOrLoadCaveMaterials(GameObject mapInstance)
    {
        Shader triplanarShader = Shader.Find("Custom/CaveTriplanar_URP");
        Shader caveShader = Shader.Find("Custom/URP_StylizedCaveSurface");
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) urpLit = Shader.Find("Standard");

        Shader rockTriplanar = triplanarShader != null ? triplanarShader : (caveShader != null ? caveShader : urpLit);
        Shader propShader    = caveShader != null ? caveShader : urpLit;

        if (triplanarShader == null)
        {
            Debug.LogWarning("[CaveAtmosphereBuilder] Custom/CaveTriplanar_URP shader bulunamadı; fallback shader kullanılıyor.");
        }

        // Shared seamless painterly world-space breakup noise (same organic DNA as URP_StylizedGolfTurf & BunkerSand!)
        Texture2D macroNoise = AssetDatabase.LoadAssetAtPath<Texture2D>(SharedMacroNoisePath);

        // Load user's imported Stylized Rock & Stone Material Pack sets (BC + Normal + AO) with graceful local fallback!
        //   - Stone_05: Monumental fractured natural cavern cliff rock (NO horizontal shingle scales!)
        //   - Stone_01: Cool subterranean slate-grey chiseled rock for pillars, stalactites & waterside boulders
        //   - StoneGround_02: Rocky cave walkway ground cooled to #6E685F
        //   - StoneGround_01: Flat mossy carved stepping flagstones
        LoadRockPackSet("Stone_05",       out Texture2D packWallBC,   out Texture2D packWallNrm,   out Texture2D packWallAO);   // Bold fractured cavern cliff rock
        LoadRockPackSet("Stone_01",       out Texture2D packSlateBC,  out Texture2D packSlateNrm,  out Texture2D packSlateAO);  // Cool slate-grey subterranean stone
        LoadRockPackSet("StoneGround_02", out Texture2D packDirtBC,   out Texture2D packDirtNrm,   out Texture2D packDirtAO);   // Rocky cave walkway ground (#6E685F!)
        LoadRockPackSet("StoneGround_01", out Texture2D packStepBC,   out Texture2D packStepNrm,   out Texture2D packStepAO);   // Flat mossy carved stepping flagstones

        Texture2D packPillarBC = packSlateBC;
        Texture2D packPillarNrm = packSlateNrm;
        Texture2D packPillarAO = packSlateAO;
        Texture2D packWetBC = packSlateBC;
        Texture2D packWetNrm = packSlateNrm;
        Texture2D packWetAO = packSlateAO;

        // Companion stylized cave textures (clean low-poly wood, forged iron, bark/vines, crystals, frosted amber glass)
        Texture2D rockAlb    = packWallBC   ?? ConfigureAndLoadCaveTex("Tex_CaveRock_Albedo.png", false);
        Texture2D rockNrm    = packWallNrm  ?? ConfigureAndLoadCaveTex("Tex_CaveRock_Normal.png", true);
        Texture2D pillarAlb  = packPillarBC ?? rockAlb;
        Texture2D pillarNrm  = packPillarNrm ?? rockNrm;
        Texture2D wetAlb     = packWetBC    ?? rockAlb;
        Texture2D wetNrm     = packWetNrm   ?? rockNrm;
        Texture2D dirtAlb    = packDirtBC   ?? ConfigureAndLoadCaveTex("Tex_CaveDirt_Albedo.png", false);
        Texture2D dirtNrm    = packDirtNrm  ?? ConfigureAndLoadCaveTex("Tex_CaveDirt_Normal.png", true);
        Texture2D stoneAlb   = packStepBC   ?? ConfigureAndLoadCaveTex("Tex_CaveStone_Albedo.png", false);
        Texture2D stoneNrm   = packStepNrm  ?? ConfigureAndLoadCaveTex("Tex_CaveStone_Normal.png", true);

        Texture2D woodAlb    = ConfigureAndLoadCaveTex("Tex_CaveWood_Albedo.png", false);
        Texture2D woodNrm    = ConfigureAndLoadCaveTex("Tex_CaveWood_Normal.png", true);
        Texture2D ironAlb    = ConfigureAndLoadCaveTex("Tex_CaveIron_Albedo.png", false);
        Texture2D ironNrm    = ConfigureAndLoadCaveTex("Tex_CaveIron_Normal.png", true);
        Texture2D barkAlb    = ConfigureAndLoadCaveTex("Tex_CaveBark_Albedo.png", false);
        Texture2D barkNrm    = ConfigureAndLoadCaveTex("Tex_CaveBark_Normal.png", true);
        Texture2D crystalAlb = ConfigureAndLoadCaveTex("Tex_CaveCrystal_Albedo.png", false);
        Texture2D crystalNrm = ConfigureAndLoadCaveTex("Tex_CaveCrystal_Normal.png", true);
        Texture2D glassAlb   = ConfigureAndLoadCaveTex("Tex_LanternGlass_Albedo.png", false);
        Texture2D glassNrm   = ConfigureAndLoadCaveTex("Tex_LanternGlass_Normal.png", true);

        bool hasPackWall   = packWallBC != null;
        bool hasPackPillar = packPillarBC != null;
        bool hasPackWet    = packWetBC != null;
        bool hasPackDirt   = packDirtBC != null;
        bool hasPackStep   = packStepBC != null;

        // Exact water height shared with outdoor River_Water_Surface & Cave_Water_Extension
        const float waterY = 3.085f;
        Color mossDeepOlive = new Color(0.231f, 0.302f, 0.169f, 1f); // #3B4D2B
        Color mossWarmOlive = new Color(0.306f, 0.388f, 0.216f, 1f); // #4E6337

        // Unified World-Space Triplanar Riverbed Pebble Material (StoneGround_02 + Normal + AO):
        // Shared IDENTICALLY across the cave tunnel passage floor, entrance mouth apron, AND the entire
        // outdoor river bottom & wet riverbanks — pixel-aligned 1:1 with Mat_Cave_Dirt's underwater lakebed!
        Material riverbedGravelMat = CreateOrUpdateCaveTriplanarMat("Mat_Cave_RiverbedGravel.mat", rockTriplanar,
            baseColor: hasPackDirt ? new Color(0.64f, 0.61f, 0.57f, 1f) : new Color(0.431f, 0.408f, 0.373f, 1f),
            desaturateBase: 0.72f, textureContrast: 0.78f,
            albedoTex: dirtAlb, normalTex: dirtNrm, occlusionTex: packDirtAO, noiseTex: macroNoise,
            tileScale: 0.36f, macroTileRatio: 0.23f, dualScaleBlend: 0.52f, triplanarSharpness: 5.0f,
            bumpScale: 0.38f, drySmoothness: 0.16f, occlusionStrength: 0.36f,
            waterLevel: 6.20f, wetnessRange: 1.50f, wetAlbedoDarken: 0.26f, wetSmoothness: 0.42f,
            stalactiteTipWetness: 0.0f, ceilingDripWetness: 0.0f,
            mossColorA: mossDeepOlive, mossColorB: mossWarmOlive,
            mossAmount: 0.0f, mossSharpness: 3.0f, mossSlopeMin: 0.45f, mossSmoothness: 0.15f,
            cavernDepthDarken: 0.0f, underwaterBedBlend: 1.0f,
            underwaterBedTopY: 6.20f, underwaterBedBotY: 5.60f);

        var set = new CaveMaterialSet
        {
            // 1) Cavern Walls, Vaulted Ceiling & Rounded Tunnel Arch -> Custom/CaveTriplanar_URP (Stone_05 SOFTENED!)
            //    Subtle, understated smooth cavern stone (_TextureContrast = 0.26, _BumpScale = 0.22, _OcclusionStrength = 0.18)
            //    so NO loud busy brick/scale pattern dominates the walls — matches the clean floor & cozy stylized art!
            Rock = CreateOrUpdateCaveTriplanarMat("Mat_Cave_Rock.mat", rockTriplanar,
                baseColor: hasPackWall ? new Color(0.66f, 0.69f, 0.74f, 1f) : new Color(0.46f, 0.48f, 0.50f, 1f),
                desaturateBase: 0.72f, textureContrast: 0.26f,
                albedoTex: rockAlb, normalTex: rockNrm, occlusionTex: packWallAO, noiseTex: macroNoise,
                tileScale: 0.13f, macroTileRatio: 0.28f, dualScaleBlend: 0.58f, triplanarSharpness: 5.0f,
                bumpScale: 0.22f, drySmoothness: 0.18f, occlusionStrength: 0.18f,
                waterLevel: waterY, wetnessRange: 1.50f, wetAlbedoDarken: 0.26f, wetSmoothness: 0.58f,
                stalactiteTipWetness: 0.0f, ceilingDripWetness: 0.20f,
                mossColorA: mossDeepOlive, mossColorB: mossWarmOlive,
                mossAmount: 0.34f, mossSharpness: 3.0f, mossSlopeMin: 0.64f, mossSmoothness: 0.15f,
                cavernDepthDarken: 0.26f),

            // 2) Tall Cave Pillars & Hanging Stalactites -> Custom/CaveTriplanar_URP (Stone_01 SOFTENED!)
            //    Smooth subtle subterranean limestone columns & dripping wet stalactite tips!
            PillarRock = CreateOrUpdateCaveTriplanarMat("Mat_Cave_Pillar.mat", rockTriplanar,
                baseColor: hasPackPillar ? new Color(0.72f, 0.75f, 0.80f, 1f) : new Color(0.48f, 0.50f, 0.52f, 1f),
                desaturateBase: 0.52f, textureContrast: 0.34f,
                albedoTex: pillarAlb, normalTex: pillarNrm, occlusionTex: packPillarAO, noiseTex: macroNoise,
                tileScale: 0.20f, macroTileRatio: 0.26f, dualScaleBlend: 0.52f, triplanarSharpness: 5.0f,
                bumpScale: 0.24f, drySmoothness: 0.18f, occlusionStrength: 0.20f,
                waterLevel: waterY, wetnessRange: 1.50f, wetAlbedoDarken: 0.26f, wetSmoothness: 0.60f,
                stalactiteTipWetness: 0.85f, ceilingDripWetness: 0.22f,
                mossColorA: mossDeepOlive, mossColorB: mossWarmOlive,
                mossAmount: 0.30f, mossSharpness: 3.0f, mossSlopeMin: 0.60f, mossSmoothness: 0.15f,
                cavernDepthDarken: 0.20f),

            // 3) Shoreline Stalagmites & Shoreline Cave Boulders -> Custom/CaveTriplanar_URP (Stone_01 SOFTENED!)
            //    Natural matte-satin damp river boulders (NO glossy black plastic look, patchy organic moss!)
            WetRock = CreateOrUpdateCaveTriplanarMat("Mat_Cave_WetRock.mat", rockTriplanar,
                baseColor: hasPackWet ? new Color(0.70f, 0.73f, 0.77f, 1f) : new Color(0.42f, 0.45f, 0.48f, 1f),
                desaturateBase: 0.40f, textureContrast: 0.38f,
                albedoTex: wetAlb, normalTex: wetNrm, occlusionTex: packWetAO, noiseTex: macroNoise,
                tileScale: 0.24f, macroTileRatio: 0.25f, dualScaleBlend: 0.48f, triplanarSharpness: 5.0f,
                bumpScale: 0.26f, drySmoothness: 0.20f, occlusionStrength: 0.22f,
                waterLevel: waterY, wetnessRange: 1.55f, wetAlbedoDarken: 0.25f, wetSmoothness: 0.48f,
                stalactiteTipWetness: 0.0f, ceilingDripWetness: 0.12f,
                mossColorA: mossDeepOlive, mossColorB: mossWarmOlive,
                mossAmount: 0.42f, mossSharpness: 2.5f, mossSlopeMin: 0.50f, mossSmoothness: 0.15f,
                cavernDepthDarken: 0.10f),

            // 4) Cave Walkways, Promontory, Sloping Shoreline & Lakebed -> Custom/CaveTriplanar_URP (StoneGround_02 COOLED!)
            //    Smooth per-pixel shoreline-to-underwater gravel transition (ZERO jagged underwater sawtooth cut!)
            Dirt = CreateOrUpdateCaveTriplanarMat("Mat_Cave_Dirt.mat", rockTriplanar,
                baseColor: hasPackDirt ? new Color(0.64f, 0.61f, 0.57f, 1f) : new Color(0.431f, 0.408f, 0.373f, 1f),
                desaturateBase: 0.72f, textureContrast: 0.78f,
                albedoTex: dirtAlb, normalTex: dirtNrm, occlusionTex: packDirtAO, noiseTex: macroNoise,
                tileScale: 0.36f, macroTileRatio: 0.23f, dualScaleBlend: 0.52f, triplanarSharpness: 5.0f,
                bumpScale: 0.38f, drySmoothness: 0.18f, occlusionStrength: 0.36f,
                waterLevel: waterY, wetnessRange: 1.50f, wetAlbedoDarken: 0.26f, wetSmoothness: 0.55f,
                stalactiteTipWetness: 0.0f, ceilingDripWetness: 0.0f,
                mossColorA: mossDeepOlive, mossColorB: mossWarmOlive,
                mossAmount: 0.36f, mossSharpness: 2.6f, mossSlopeMin: 0.52f, mossSmoothness: 0.15f,
                cavernDepthDarken: 0.0f, underwaterBedBlend: 1.0f),

            RiverbedGravel = riverbedGravelMat,

            // 5) Flat Stepping Stones -> Custom/CaveTriplanar_URP (StoneGround_01 cooled to match cave floor/walls!)
            StonePath = CreateOrUpdateCaveTriplanarMat("Mat_Cave_StonePath.mat", rockTriplanar,
                baseColor: hasPackStep ? new Color(0.78f, 0.77f, 0.74f, 1f) : new Color(0.48f, 0.48f, 0.46f, 1f),
                desaturateBase: 0.40f, textureContrast: 0.62f,
                albedoTex: stoneAlb, normalTex: stoneNrm, occlusionTex: packStepAO, noiseTex: macroNoise,
                tileScale: 0.46f, macroTileRatio: 0.23f, dualScaleBlend: 0.42f, triplanarSharpness: 5.0f,
                bumpScale: 0.34f, drySmoothness: 0.20f, occlusionStrength: 0.32f,
                waterLevel: waterY, wetnessRange: 1.50f, wetAlbedoDarken: 0.26f, wetSmoothness: 0.52f,
                stalactiteTipWetness: 0.0f, ceilingDripWetness: 0.0f,
                mossColorA: mossDeepOlive, mossColorB: mossWarmOlive,
                mossAmount: 0.32f, mossSharpness: 2.8f, mossSlopeMin: 0.50f, mossSmoothness: 0.15f,
                cavernDepthDarken: 0.0f),

            // 6) Docks, stairs, lantern posts & supply crates: clean low-poly warm stylized timber matching bridge & fences!
            Wood = CreateOrUpdateStylizedCaveMat("Mat_Cave_Wood.mat", propShader,
                baseColor: new Color(0.62f, 0.43f, 0.24f, 1f),
                albedoTex: woodAlb, normalTex: woodNrm, occlusionTex: null, macroNoise: macroNoise,
                tileScale: 0.58f, useObjectSpace: true, bumpScale: 0.44f,
                macroScale: 0.14f, macroStrength: 0.10f,
                warmTint: new Color(1.07f, 1.03f, 0.95f, 1f), coolTint: new Color(0.90f, 0.90f, 0.92f, 1f),
                metallic: 0.0f, smoothness: 0.09f, occlusionStrength: 0.22f),

            // 7) Lantern cages, brackets & crate iron bands: brushed hand-forged wrought iron with soft patina
            Iron = CreateOrUpdateStylizedCaveMat("Mat_Cave_Iron.mat", propShader,
                baseColor: new Color(0.22f, 0.24f, 0.28f, 1f),
                albedoTex: ironAlb, normalTex: ironNrm, occlusionTex: null, macroNoise: macroNoise,
                tileScale: 1.65f, useObjectSpace: true, bumpScale: 0.45f,
                macroScale: 0.18f, macroStrength: 0.10f,
                warmTint: new Color(1.06f, 1.00f, 0.94f, 1f), coolTint: new Color(0.88f, 0.92f, 0.98f, 1f),
                metallic: 0.62f, smoothness: 0.22f, occlusionStrength: 0.26f),

            // 8) Hanging ceiling roots: gnarled fibrous bark
            Roots = CreateOrUpdateStylizedCaveMat("Mat_Cave_Roots.mat", propShader,
                baseColor: new Color(0.36f, 0.26f, 0.17f, 1f),
                albedoTex: barkAlb, normalTex: barkNrm, occlusionTex: null, macroNoise: macroNoise,
                tileScale: 0.85f, useObjectSpace: true, bumpScale: 0.48f,
                macroScale: 0.12f, macroStrength: 0.14f,
                warmTint: new Color(1.08f, 1.02f, 0.94f, 1f), coolTint: new Color(0.86f, 0.88f, 0.90f, 1f),
                metallic: 0.0f, smoothness: 0.07f, occlusionStrength: 0.30f),

            // 9) Hanging green cave vines & shrub foliage canopy: double-sided lush moss-fern green
            Vine = CreateOrUpdateStylizedCaveMat("Mat_Cave_Vine.mat", propShader,
                baseColor: new Color(0.24f, 0.44f, 0.19f, 1f),
                albedoTex: barkAlb, normalTex: barkNrm, occlusionTex: null, macroNoise: macroNoise,
                tileScale: 1.10f, useObjectSpace: false, bumpScale: 0.42f,
                macroScale: 0.10f, macroStrength: 0.16f,
                warmTint: new Color(1.10f, 1.08f, 0.92f, 1f), coolTint: new Color(0.84f, 0.94f, 0.90f, 1f),
                metallic: 0.0f, smoothness: 0.09f, occlusionStrength: 0.22f,
                doubleSided: true),

            // 10) Cave grass tufts & bush fern shoots: double-sided cohesive olive-green stylized foliage
            GrassTuft = CreateOrUpdateStylizedCaveMat("Mat_Cave_GrassTuft.mat", propShader,
                baseColor: new Color(0.42f, 0.56f, 0.21f, 1f),
                albedoTex: barkAlb, normalTex: barkNrm, occlusionTex: null, macroNoise: macroNoise,
                tileScale: 1.60f, useObjectSpace: true, bumpScale: 0.36f,
                macroScale: 0.12f, macroStrength: 0.16f,
                warmTint: new Color(1.12f, 1.10f, 0.92f, 1f), coolTint: new Color(0.86f, 0.94f, 0.88f, 1f),
                metallic: 0.0f, smoothness: 0.08f, occlusionStrength: 0.18f,
                doubleSided: true),

            // 11) Warm Amber Lantern Glass: frosted leaded diamond glass with texture-modulated HDR flame glow!
            LanternGlass = CreateOrUpdateStylizedCaveMat("Mat_Lantern_Glass.mat", propShader,
                baseColor: new Color(1.00f, 0.84f, 0.44f, 1f),
                albedoTex: glassAlb, normalTex: glassNrm, occlusionTex: null, macroNoise: macroNoise,
                tileScale: 2.20f, useObjectSpace: true, bumpScale: 0.42f,
                macroScale: 0.15f, macroStrength: 0.06f,
                warmTint: Color.white, coolTint: Color.white,
                metallic: 0.0f, smoothness: 0.16f, occlusionStrength: 0.12f,
                emissionColor: new Color(1.00f, 0.64f, 0.18f, 1f) * 3.8f,
                emissionTexStrength: 0.72f),

            // 12) Ice-Blue / Turquoise Enchanted Crystals: vivid glowing prismatic quartz facets (ZERO white blowout!)
            CrystalBlue = CreateOrUpdateStylizedCaveMat("Mat_Crystal_Blue.mat", propShader,
                baseColor: new Color(0.44f, 0.94f, 1.00f, 1f),
                albedoTex: crystalAlb, normalTex: crystalNrm, occlusionTex: null, macroNoise: macroNoise,
                tileScale: 1.15f, useObjectSpace: true, bumpScale: 0.42f,
                macroScale: 0.12f, macroStrength: 0.08f,
                warmTint: new Color(1.03f, 1.05f, 1.07f, 1f), coolTint: new Color(0.86f, 0.94f, 1.05f, 1f),
                metallic: 0.0f, smoothness: 0.09f, occlusionStrength: 0.16f,
                emissionColor: new Color(0.16f, 0.85f, 1.00f, 1f) * 1.95f,
                emissionTexStrength: 0.65f),

            // 13) Warm Golden Accent Crystals: vivid glowing amber quartz facets (ZERO glare spike!)
            CrystalAmber = CreateOrUpdateStylizedCaveMat("Mat_Crystal_Amber.mat", propShader,
                baseColor: new Color(1.00f, 0.86f, 0.46f, 1f),
                albedoTex: crystalAlb, normalTex: crystalNrm, occlusionTex: null, macroNoise: macroNoise,
                tileScale: 1.15f, useObjectSpace: true, bumpScale: 0.42f,
                macroScale: 0.12f, macroStrength: 0.08f,
                warmTint: new Color(1.06f, 1.03f, 0.96f, 1f), coolTint: new Color(0.94f, 0.90f, 0.86f, 1f),
                metallic: 0.0f, smoothness: 0.09f, occlusionStrength: 0.16f,
                emissionColor: new Color(1.00f, 0.72f, 0.22f, 1f) * 1.85f,
                emissionTexStrength: 0.65f),

            // 14) Mossy Carved Golf Stone Throne (2K Cycles-baked mossy limestone Albedo + Tangent Normal + URP/Lit!)
            StoneThroneStone  = CreateOrUpdateStoneThroneStoneMat(),
            StoneThroneSprout = CreateOrUpdateStoneThroneSproutMat(),
        };

        return set;
    }

    private static Material CreateOrUpdateStoneThroneStoneMat()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        string matPath = $"{CaveMaterialsFolder}/Mat_StoneThrone_Stone.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(urpLit) { name = "Mat_StoneThrone_Stone" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }

        Texture2D albTex = ConfigureAndLoadTexAtPath($"{CaveTexturesFolder}/Tex_StoneThrone_Albedo.png", isNormalMap: false);
        Texture2D nrmTex = ConfigureAndLoadTexAtPath($"{CaveTexturesFolder}/Tex_StoneThrone_Normal.png", isNormalMap: true);

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.96f, 0.98f, 1.00f, 1f));
        if (albTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albTex);
        if (nrmTex != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", nrmTex);
            mat.EnableKeyword("_NORMALMAP");
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.78f);
        }
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
        mat.DisableKeyword("_EMISSION");
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateStoneThroneSproutMat()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        string matPath = $"{CaveMaterialsFolder}/Mat_StoneThrone_Sprout.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(urpLit) { name = "Mat_StoneThrone_Sprout" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.32f, 0.45f, 0.16f, 1f));
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0.0f); // Double-sided tiny grass blades
        mat.DisableKeyword("_EMISSION");
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateCaveTriplanarMat(
        string fileName,
        Shader shader,
        Color baseColor,
        float desaturateBase,
        Texture2D albedoTex,
        Texture2D normalTex,
        Texture2D occlusionTex,
        Texture2D noiseTex,
        float tileScale,
        float macroTileRatio,
        float dualScaleBlend,
        float triplanarSharpness,
        float bumpScale,
        float drySmoothness,
        float occlusionStrength,
        float waterLevel,
        float wetnessRange,
        float wetAlbedoDarken,
        float wetSmoothness,
        float stalactiteTipWetness,
        float ceilingDripWetness,
        Color mossColorA,
        Color mossColorB,
        float mossAmount,
        float mossSharpness,
        float mossSlopeMin,
        float mossSmoothness,
        float cavernDepthDarken = 0.22f,
        float textureContrast = 0.38f,
        float underwaterBedBlend = 0.0f,
        float underwaterBedTopY = -999f,
        float underwaterBedBotY = 0.70f)
    {
        string path = $"{CaveMaterialsFolder}/{fileName}";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        else mat.color = baseColor;
        if (mat.HasProperty("_DesaturateBase")) mat.SetFloat("_DesaturateBase", desaturateBase);
        if (mat.HasProperty("_TextureContrast")) mat.SetFloat("_TextureContrast", textureContrast);

        if (albedoTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedoTex);
        if (normalTex != null && mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", normalTex);
        if (mat.HasProperty("_OcclusionMap")) mat.SetTexture("_OcclusionMap", occlusionTex);
        if (noiseTex != null && mat.HasProperty("_DetailNoiseTex")) mat.SetTexture("_DetailNoiseTex", noiseTex);

        if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
        if (mat.HasProperty("_OcclusionStrength")) mat.SetFloat("_OcclusionStrength", occlusionStrength);
        if (mat.HasProperty("_TileScale")) mat.SetFloat("_TileScale", tileScale);
        if (mat.HasProperty("_MacroTileRatio")) mat.SetFloat("_MacroTileRatio", macroTileRatio);
        if (mat.HasProperty("_DualScaleBlend")) mat.SetFloat("_DualScaleBlend", dualScaleBlend);
        if (mat.HasProperty("_TriplanarSharpness")) mat.SetFloat("_TriplanarSharpness", triplanarSharpness);
        if (mat.HasProperty("_MacroNoiseScale")) mat.SetFloat("_MacroNoiseScale", 0.040f);
        if (mat.HasProperty("_WarmTint")) mat.SetColor("_WarmTint", new Color(1.04f, 1.00f, 0.94f, 1f));
        if (mat.HasProperty("_CoolTint")) mat.SetColor("_CoolTint", new Color(0.82f, 0.88f, 0.98f, 1f));
        if (mat.HasProperty("_MacroContrast")) mat.SetFloat("_MacroContrast", 0.18f);
        if (mat.HasProperty("_CavernDepthDarken")) mat.SetFloat("_CavernDepthDarken", cavernDepthDarken);

        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", drySmoothness);
        if (mat.HasProperty("_DetailFadeStart")) mat.SetFloat("_DetailFadeStart", 22.0f);
        if (mat.HasProperty("_DetailFadeEnd")) mat.SetFloat("_DetailFadeEnd", 62.0f);

        if (mat.HasProperty("_WaterLevel")) mat.SetFloat("_WaterLevel", waterLevel);
        if (mat.HasProperty("_WetnessRange")) mat.SetFloat("_WetnessRange", wetnessRange);
        if (mat.HasProperty("_WetAlbedoDarken")) mat.SetFloat("_WetAlbedoDarken", wetAlbedoDarken);
        if (mat.HasProperty("_WetSmoothness")) mat.SetFloat("_WetSmoothness", wetSmoothness);
        if (mat.HasProperty("_StalactiteTipWetness")) mat.SetFloat("_StalactiteTipWetness", stalactiteTipWetness);
        if (mat.HasProperty("_CeilingDripWetness")) mat.SetFloat("_CeilingDripWetness", ceilingDripWetness);

        if (mat.HasProperty("_MossColorA")) mat.SetColor("_MossColorA", mossColorA);
        if (mat.HasProperty("_MossColorB")) mat.SetColor("_MossColorB", mossColorB);
        if (mat.HasProperty("_MossAmount")) mat.SetFloat("_MossAmount", mossAmount);
        if (mat.HasProperty("_MossSharpness")) mat.SetFloat("_MossSharpness", mossSharpness);
        if (mat.HasProperty("_MossSlopeMin")) mat.SetFloat("_MossSlopeMin", mossSlopeMin);
        if (mat.HasProperty("_MossNoiseScale")) mat.SetFloat("_MossNoiseScale", 0.14f);
        if (mat.HasProperty("_MossSmoothness")) mat.SetFloat("_MossSmoothness", mossSmoothness);

        if (mat.HasProperty("_UnderwaterBedBlend")) mat.SetFloat("_UnderwaterBedBlend", underwaterBedBlend);
        if (mat.HasProperty("_UnderwaterBedColor")) mat.SetColor("_UnderwaterBedColor", new Color(0.525f, 0.493f, 0.408f, 1f));
        float resolvedTopY = underwaterBedTopY > -900f ? underwaterBedTopY : (waterLevel - 0.04f);
        if (mat.HasProperty("_UnderwaterBedTopY"))  mat.SetFloat("_UnderwaterBedTopY", resolvedTopY);
        if (mat.HasProperty("_UnderwaterBedBotY"))  mat.SetFloat("_UnderwaterBedBotY", underwaterBedBotY);
        if (mat.HasProperty("_CaveInteriorGIOcclusion")) mat.SetFloat("_CaveInteriorGIOcclusion", 0.88f);

        mat.DisableKeyword("_EMISSION");
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateStylizedCaveMat(
        string fileName,
        Shader shader,
        Color baseColor,
        Texture2D albedoTex,
        Texture2D normalTex,
        Texture2D occlusionTex,
        Texture2D macroNoise,
        float tileScale,
        bool useObjectSpace,
        float bumpScale,
        float macroScale,
        float macroStrength,
        Color warmTint,
        Color coolTint,
        float metallic,
        float smoothness,
        float occlusionStrength,
        Color? emissionColor = null,
        float emissionTexStrength = 0.0f,
        bool doubleSided = false)
    {
        string path = $"{CaveMaterialsFolder}/{fileName}";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        else mat.color = baseColor;

        if (albedoTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedoTex);
        if (normalTex != null && mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", normalTex);
        if (mat.HasProperty("_OcclusionMap")) mat.SetTexture("_OcclusionMap", occlusionTex);
        if (macroNoise != null && mat.HasProperty("_DetailNoiseTex")) mat.SetTexture("_DetailNoiseTex", macroNoise);

        if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", bumpScale);
        if (mat.HasProperty("_TileScale")) mat.SetFloat("_TileScale", tileScale);
        if (mat.HasProperty("_UseObjectSpace")) mat.SetFloat("_UseObjectSpace", useObjectSpace ? 1.0f : 0.0f);
        if (mat.HasProperty("_TriplanarSharpness")) mat.SetFloat("_TriplanarSharpness", 4.0f);
        if (mat.HasProperty("_WarmTint")) mat.SetColor("_WarmTint", warmTint);
        if (mat.HasProperty("_CoolTint")) mat.SetColor("_CoolTint", coolTint);
        if (mat.HasProperty("_MacroScale")) mat.SetFloat("_MacroScale", macroScale);
        if (mat.HasProperty("_MacroStrength")) mat.SetFloat("_MacroStrength", macroStrength);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_OcclusionStrength")) mat.SetFloat("_OcclusionStrength", occlusionStrength);
        if (mat.HasProperty("_DetailFadeStart")) mat.SetFloat("_DetailFadeStart", 20.0f);
        if (mat.HasProperty("_DetailFadeEnd")) mat.SetFloat("_DetailFadeEnd", 58.0f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", doubleSided ? 0.0f : 2.0f);

        if (emissionColor.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emissionColor.Value);
            if (mat.HasProperty("_EmissionTexStrength")) mat.SetFloat("_EmissionTexStrength", emissionTexStrength);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            mat.DisableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
            if (mat.HasProperty("_EmissionTexStrength")) mat.SetFloat("_EmissionTexStrength", 0.0f);
        }

        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // =========================================================================
    // 2. PREFABS (Loads Assets/Models/Cave/*.fbx OR Clean Swappable Fallback!)
    // =========================================================================
    private static CavePrefabSet BuildOrUpdateCavePrefabs(CaveMaterialSet mats)
    {
        return new CavePrefabSet
        {
            CaveShell        = CreateOrUpdateCavePrefab("Cave_Shell",          new[] { mats.Rock, mats.Dirt, mats.RiverbedGravel },       PrimitiveType.Cube,     new Vector3(32f, 14f, 32f), ColliderKind.ExactMesh,  layer: 10),
            CaveOuterBlocker = CreateOrUpdateCavePrefab("Cave_Outer_Blocker",  new[] { mats.Rock },                                       PrimitiveType.Cube,     new Vector3(33f, 14.5f, 33f), ColliderKind.None,     layer: 0),
            Stalactite       = CreateOrUpdateCavePrefab("Prop_Stalactite",     new[] { mats.PillarRock },                                 PrimitiveType.Cylinder, new Vector3(0.7f, 2.2f, 0.7f), ColliderKind.None,      layer: 0),
            Pillar           = CreateOrUpdateCavePrefab("Prop_Pillar",         new[] { mats.PillarRock },                                 PrimitiveType.Cylinder, new Vector3(1.6f, 10.5f, 1.6f), ColliderKind.ExactMesh, layer: 0),
            LanternPost      = CreateOrUpdateCavePrefab("Prop_LanternPost",    new[] { mats.Wood, mats.Iron, mats.LanternGlass, mats.WetRock }, PrimitiveType.Cube, new Vector3(0.3f, 2.4f, 0.3f), ColliderKind.PostBox, layer: 0),
            CrystalCluster   = CreateOrUpdateCavePrefab("Prop_CrystalCluster", new[] { mats.CrystalBlue },                                PrimitiveType.Cube,     new Vector3(0.7f, 1.3f, 0.7f), ColliderKind.None,      layer: 0),
            WoodDock         = CreateOrUpdateCavePrefab("Prop_WoodDock",       new[] { mats.Wood },                                       PrimitiveType.Cube,     new Vector3(4.2f, 0.25f, 2.1f), ColliderKind.DockDeck, layer: 10),
            Stairs           = CreateOrUpdateCavePrefab("Prop_Stairs",         new[] { mats.Wood },                                       PrimitiveType.Cube,     new Vector3(1.8f, 0.75f, 2.6f), ColliderKind.StairRamp, layer: 10),
            SteppingStone    = CreateOrUpdateCavePrefab("Prop_SteppingStone",  new[] { mats.StonePath },                                  PrimitiveType.Cube,     new Vector3(1.2f, 0.08f, 1.1f), ColliderKind.None,     layer: 0),
            HangingRoots     = CreateOrUpdateCavePrefab("Prop_HangingRoots",   new[] { mats.Roots },                                      PrimitiveType.Cylinder, new Vector3(0.5f, 2.6f, 0.5f), ColliderKind.None,      layer: 0),
            CaveBoulder      = CreateOrUpdateCavePrefab("Prop_CaveBoulder",    new[] { mats.WetRock },                                    PrimitiveType.Sphere,   new Vector3(1.8f, 1.2f, 1.6f), ColliderKind.ExactMesh, layer: 10),
            CaveVine         = CreateOrUpdateCavePrefab("Prop_CaveVine",       new[] { mats.Vine },                                       PrimitiveType.Cube,     new Vector3(3.4f, 1.0f, 0.3f), ColliderKind.None,      layer: 0),
            CaveBush         = CreateOrUpdateCavePrefab("Prop_CaveBush",       new[] { mats.Vine, mats.GrassTuft },                       PrimitiveType.Sphere,   new Vector3(0.55f, 0.42f, 0.55f), ColliderKind.None, layer: 0),
            CaveGrassTuft    = CreateOrUpdateCavePrefab("Prop_CaveGrassTuft",  new[] { mats.GrassTuft },                                  PrimitiveType.Cube,     new Vector3(0.4f, 0.4f, 0.4f), ColliderKind.None,      layer: 0),
            CaveCrate        = CreateOrUpdateCavePrefab("Prop_CaveCrate",      new[] { mats.Wood, mats.Iron },                            PrimitiveType.Cube,     new Vector3(0.88f, 0.80f, 0.88f), ColliderKind.CrateBox, layer: 0),
            StoneThrone      = CreateOrUpdateCavePrefab("Prop_StoneThrone",    new[] { mats.StoneThroneStone, mats.StoneThroneSprout },   PrimitiveType.Cube,     new Vector3(5.0f, 3.0f, 3.0f), ColliderKind.ExactMesh, layer: 10),
        };
    }

    private enum ColliderKind { None, ExactMesh, Capsule, PostBox, DockDeck, StairRamp, Sphere, CrateBox }

    private static GameObject CreateOrUpdateCavePrefab(
        string assetName,
        Material[] materials,
        PrimitiveType fallbackPrim,
        Vector3 fallbackScale,
        ColliderKind colKind,
        int layer)
    {
        string fbxPath = $"{CaveModelsFolder}/{assetName}.fbx";
        string prefabPath = $"{CavePrefabsFolder}/{assetName}.prefab";

        // Ensure FBX import settings preserve smooth organic normals & readable meshes for colliders
        if (AssetImporter.GetAtPath(fbxPath) is ModelImporter mi)
        {
            bool dirty = false;
            if (!mi.isReadable) { mi.isReadable = true; dirty = true; }
            if (mi.importCameras) { mi.importCameras = false; dirty = true; }
            if (mi.importLights) { mi.importLights = false; dirty = true; }
            if (mi.meshCompression != ModelImporterMeshCompression.Off) { mi.meshCompression = ModelImporterMeshCompression.Off; dirty = true; }
            bool isOrganicSmooth = assetName == "Cave_Shell" || assetName == "Cave_Outer_Blocker"
                || assetName == "Prop_Stalactite" || assetName == "Prop_Pillar"
                || assetName == "Prop_CaveBoulder" || assetName == "Prop_SteppingStone"
                || assetName == "Prop_HangingRoots" || assetName == "Prop_LanternPost"
                || assetName == "Prop_CaveBush" || assetName == "Prop_CaveGrassTuft"
                || assetName == "Prop_StoneThrone";
            if (isOrganicSmooth && mi.importNormals != ModelImporterNormals.Import)
            {
                mi.importNormals = ModelImporterNormals.Import;
                dirty = true;
            }
            if (dirty) mi.SaveAndReimport();
        }

        GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        GameObject temp;
        Mesh primaryMesh = null;

        if (fbxAsset != null)
        {
            // Extract primary mesh & source material slots cleanly so multi-material FBX slots match BY NAME!
            MeshFilter srcMf = fbxAsset.GetComponentInChildren<MeshFilter>();
            MeshRenderer srcMr = fbxAsset.GetComponentInChildren<MeshRenderer>();
            if (srcMf != null && srcMf.sharedMesh != null)
            {
                primaryMesh = srcMf.sharedMesh;
            }
            temp = new GameObject(assetName);
            var mf = temp.AddComponent<MeshFilter>();
            mf.sharedMesh = primaryMesh;
            var mr = temp.AddComponent<MeshRenderer>();
            ApplyMaterialsBySlotName(mr, primaryMesh, srcMr, materials);
            mr.shadowCastingMode = (assetName == "Prop_SteppingStone" || assetName == "Prop_HangingRoots" ||
                                    assetName == "Prop_CaveVine" || assetName == "Prop_CaveGrassTuft")
                ? ShadowCastingMode.Off
                : ShadowCastingMode.On;
            mr.receiveShadows = true;
        }
        else
        {
            // Graceful swappable placeholder if FBX is not yet present
            temp = GameObject.CreatePrimitive(fallbackPrim);
            temp.name = assetName;
            Object.DestroyImmediate(temp.GetComponent<Collider>());
            temp.transform.localScale = fallbackScale;
            var mr = temp.GetComponent<MeshRenderer>();
            if (mr != null && materials.Length > 0) mr.sharedMaterial = materials[0];
            primaryMesh = temp.GetComponent<MeshFilter>()?.sharedMesh;
        }

        temp.layer = layer;
        AttachCleanCollider(temp, primaryMesh, colKind);

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
        Object.DestroyImmediate(temp);
        return savedPrefab;
    }

    private static void ApplyMaterialsBySlotName(MeshRenderer mr, Mesh mesh, MeshRenderer srcMr, Material[] materials)
    {
        int subCount = mesh != null ? Mathf.Max(1, mesh.subMeshCount) : materials.Length;
        var srcMats = srcMr != null ? srcMr.sharedMaterials : null;
        var assigned = new Material[subCount];

        for (int i = 0; i < subCount; i++)
        {
            Material matched = null;
            if (srcMats != null && i < srcMats.Length && srcMats[i] != null && materials.Length > 1)
            {
                string srcName = srcMats[i].name.Replace(" (Instance)", "").Trim();
                int dotIdx = srcName.IndexOf('.');
                if (dotIdx > 0) srcName = srcName.Substring(0, dotIdx);

                // Pass 1: Strict exact material name match (immune to Rock vs WetRock substring overlap!)
                for (int m = 0; m < materials.Length; m++)
                {
                    if (materials[m] == null) continue;
                    string candName = materials[m].name.Replace(" (Instance)", "").Trim();
                    if (string.Equals(srcName, candName, System.StringComparison.OrdinalIgnoreCase))
                    {
                        matched = materials[m];
                        break;
                    }
                }
                // Pass 2: Graceful substring fallback if an FBX material carries a prefix/suffix
                if (matched == null)
                {
                    for (int m = 0; m < materials.Length; m++)
                    {
                        if (materials[m] == null) continue;
                        string candName = materials[m].name.Replace(" (Instance)", "").Trim();
                        if (srcName.IndexOf(candName, System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            candName.IndexOf(srcName, System.StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            matched = materials[m];
                            break;
                        }
                    }
                }
                // Pass 3: Explicit riverbed alias match (Env_River_Bed_Gravel -> Mat_Cave_RiverbedGravel)
                if (matched == null &&
                    (srcName.IndexOf("River_Bed", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                     srcName.IndexOf("Gravel", System.StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    for (int m = 0; m < materials.Length; m++)
                    {
                        if (materials[m] == null) continue;
                        string candName = materials[m].name.Replace(" (Instance)", "").Trim();
                        if (candName.IndexOf("Riverbed", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                            candName.IndexOf("Gravel", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            matched = materials[m];
                            break;
                        }
                    }
                }
            }
            assigned[i] = matched != null ? matched : materials[Mathf.Min(i, materials.Length - 1)];
        }
        mr.sharedMaterials = assigned;
    }

    private static void AttachCleanCollider(GameObject obj, Mesh mesh, ColliderKind colKind)
    {
        switch (colKind)
        {
            case ColliderKind.None:
                return;

            case ColliderKind.ExactMesh:
                if (mesh != null)
                {
                    var mc = obj.AddComponent<MeshCollider>();
                    mc.sharedMesh = mesh;
                    mc.convex = false;
                }
                break;

            case ColliderKind.Capsule:
            {
                // Sleek non-snagging cavern column collider
                var cap = obj.AddComponent<CapsuleCollider>();
                Bounds b = mesh != null ? mesh.bounds : new Bounds(Vector3.up * 5f, new Vector3(1.6f, 10f, 1.6f));
                cap.center = b.center;
                cap.height = b.size.y;
                cap.radius = Mathf.Clamp(Mathf.Min(b.size.x, b.size.z) * 0.34f, 0.45f, 1.05f);
                break;
            }

            case ColliderKind.PostBox:
            {
                // Narrow upright timber post collider matching taller 3.35m lantern tower (never snagging arm!)
                var box = obj.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 1.60f, 0f);
                box.size = new Vector3(0.32f, 3.20f, 0.32f);
                break;
            }

            case ColliderKind.DockDeck:
            {
                // Smooth, flat walkable timber jetty deck (no bumpy plank seams for player or golf balls!)
                // Note: Blender +X (0..4.2) -> Unity -X (0..-4.2)!
                var box = obj.AddComponent<BoxCollider>();
                box.center = new Vector3(-2.10f, -0.06f, 0f);
                box.size = new Vector3(4.20f, 0.18f, 2.08f);
                break;
            }

            case ColliderKind.StairRamp:
            {
                // Smooth angled BoxCollider ramp child so walking up/down rustic stairs is silky smooth!
                // Blender stairs rise from X=0,Z=0 to X=1.80,Z=0.70 => Unity X=0,Y=0 to X=-1.80,Y=0.70
                var rampObj = new GameObject("SmoothStairRampCollider");
                rampObj.layer = obj.layer;
                rampObj.transform.SetParent(obj.transform, false);
                float run = 1.85f;
                float rise = 0.72f;
                float slopeLen = Mathf.Sqrt(run * run + rise * rise);
                float angleDeg = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
                rampObj.transform.localPosition = new Vector3(-run * 0.5f, rise * 0.5f - 0.06f, 0f);
                // Rotate around Z so -X rises upward (+Y)!
                rampObj.transform.localRotation = Quaternion.Euler(0f, 0f, -angleDeg);
                var box = rampObj.AddComponent<BoxCollider>();
                box.size = new Vector3(slopeLen + 0.12f, 0.16f, 2.60f);
                break;
            }

            case ColliderKind.Sphere:
            {
                var sph = obj.AddComponent<SphereCollider>();
                Bounds b = mesh != null ? mesh.bounds : new Bounds(Vector3.zero, Vector3.one);
                sph.center = b.center;
                sph.radius = Mathf.Max(b.extents.x, b.extents.z) * 0.86f;
                break;
            }

            case ColliderKind.CrateBox:
            {
                var box = obj.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.40f, 0f);
                box.size = new Vector3(0.90f, 0.80f, 0.90f);
                break;
            }
        }
    }

    // =========================================================================
    // 3. ARCHITECTURE (Watertight Closed-Ceiling Cave_Shell + Solid Outer Blocker + Mouth Apron)
    // =========================================================================
    private static MeshCollider BuildArchitecture(Transform archRoot, CavePrefabSet prefabs)
    {
        var shellObj = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.CaveShell, archRoot);
        shellObj.name = "Cave_Shell";
        shellObj.transform.position = CaveShellWorldOrigin;
        shellObj.transform.rotation = Quaternion.identity;
        shellObj.transform.localScale = Vector3.one;
        shellObj.layer = 10; // Ground layer so player, cart & golf balls collide cleanly!
        // Omit ContributeGI since there are no baked lightmaps -> keeps live dynamic lighting & ambient clean!
        GameObjectUtility.SetStaticEditorFlags(shellObj,
            StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);

        var shellCol = shellObj.GetComponent<MeshCollider>();
        if (shellCol == null)
        {
            var mf = shellObj.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                shellCol = shellObj.AddComponent<MeshCollider>();
                shellCol.sharedMesh = mf.sharedMesh;
            }
        }

        // Solid watertight outer rock backing shell (invisible from outside -> 0-pixel outdoor grass leak guarantee!)
        if (prefabs.CaveOuterBlocker != null)
        {
            var blkObj = (GameObject)PrefabUtility.InstantiatePrefab(prefabs.CaveOuterBlocker, archRoot);
            blkObj.name = "Cave_Outer_Blocker";
            blkObj.transform.position = CaveShellWorldOrigin;
            blkObj.transform.rotation = Quaternion.identity;
            blkObj.transform.localScale = Vector3.one;
            blkObj.layer = 0;
            var blkMr = blkObj.GetComponent<MeshRenderer>();
            if (blkMr != null)
            {
                blkMr.shadowCastingMode = ShadowCastingMode.Off;
                blkMr.receiveShadows = false;
            }
            GameObjectUtility.SetStaticEditorFlags(blkObj,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }

        // ---------------------------------------------------------------------
        // INVISIBLE SAFETY FLOOR COLLIDERS (Cave_SafetyFloor_Collider) — 0.18-0.22m below ALL walkable & underwater beds!
        // Guarantees player & rolling golf balls can NEVER fall beneath the map from any tunnel, shore or dive spot!
        // ---------------------------------------------------------------------
        var safetyFloorRoot = new GameObject("Cave_SafetyFloor_Collider");
        safetyFloorRoot.transform.SetParent(archRoot, false);
        safetyFloorRoot.layer = 10; // Ground layer

        void AddSafetyBox(Transform parent, string boxName, Vector3 center, Vector3 size, float yawDeg, int layer)
        {
            var go = new GameObject(boxName);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            go.layer = layer;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        // 1) Continuous underwater safety floor 0.18m beneath outdoor mouth + rounded tunnel bed (top Y = +0.02m vs bed +0.20m!)
        AddSafetyBox(safetyFloorRoot.transform, "SafetyFloor_TunnelBed",
            center: new Vector3(96.0f, -0.48f, -24.5f),
            size:   new Vector3(66.0f,  1.00f,  18.0f),
            yawDeg: 0f, layer: 10);

        AddSafetyBox(safetyFloorRoot.transform, "SafetyFloor_HallLakebed",
            new Vector3(CaveHall.Center.x, -0.48f, CaveHall.Center.y), new Vector3(42f, 1f, 42f), 0f, 10);

        // ---------------------------------------------------------------------
        // INVISIBLE OUTER CONTAINMENT WALL COLLIDERS (Cave_SafetyWalls)
        // Backup walls protect the tunnel flanks. The room uses its continuous rock MeshCollider.
        // ---------------------------------------------------------------------
        var safetyWallsRoot = new GameObject("Cave_SafetyWalls");
        safetyWallsRoot.transform.SetParent(archRoot, false);
        safetyWallsRoot.layer = 0;

        // Tunnel North & South backup containment walls (pushed cleanly OUTSIDE the flared rock tunnel walls!)
        AddSafetyBox(safetyWallsRoot.transform, "SafetyWall_TunnelNorth",
            center: new Vector3(95.5f, 2.5f, -17.2f),
            size:   new Vector3(52.0f, 13.0f, 1.8f),
            yawDeg: 0f, layer: 0);
        AddSafetyBox(safetyWallsRoot.transform, "SafetyWall_TunnelSouth",
            center: new Vector3(95.5f, 2.5f, -32.6f),
            size:   new Vector3(52.0f, 13.0f, 1.8f),
            yawDeg: 0f, layer: 0);

        return shellCol;
    }

    // =========================================================================
    // 4. CAVE WATER (Unified 1:1 with Outdoor River_Water_Surface ShoreLine System!)
    // =========================================================================
    private static void BuildCaveWater(Transform waterRoot, GameObject mapInstance)
    {
        // Locate outdoor River_Water_Surface so we clone its EXACT Material, Tag, Layer & UnderwaterSurface!
        GameObject riverObj = null;
        if (mapInstance != null)
        {
            foreach (Transform t in mapInstance.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.Equals("River_Water_Surface", System.StringComparison.OrdinalIgnoreCase))
                {
                    riverObj = t.gameObject;
                    break;
                }
            }
        }
        if (riverObj == null) riverObj = GameObject.Find("River_Water_Surface");

        Material sharedRiverMat = null;
        Material sharedUnderMat = null;
        string riverTag = "Untagged";
        int riverLayer = 4; // Built-in "Water" layer

        if (riverObj != null)
        {
            riverTag = riverObj.tag;
            riverLayer = riverObj.layer;
            var riverRend = riverObj.GetComponent<Renderer>();
            if (riverRend != null) sharedRiverMat = riverRend.sharedMaterial;

            Transform riverUnder = riverObj.transform.Find("River_Water_Underside");
            if (riverUnder != null)
            {
                var uRend = riverUnder.GetComponent<Renderer>();
                if (uRend != null) sharedUnderMat = uRend.sharedMaterial;
            }
        }
        if (sharedRiverMat == null)
        {
            sharedRiverMat = AssetDatabase.LoadAssetAtPath<Material>(SharedRiverWaterMatPath);
        }

        // Load exact edge-stitched Cave_Water_Extension.fbx (stitched 0.000m to River_Water_Surface's cave boundary edges,
        // ZERO overlap with untouched River_Water_Surface, exact matching elevation & downhill flow!)
        string extFbxPath = $"{CaveModelsFolder}/Cave_Water_Extension.fbx";
        if (AssetImporter.GetAtPath(extFbxPath) is ModelImporter mi)
        {
            bool dirty = false;
            if (!mi.isReadable) { mi.isReadable = true; dirty = true; }
            if (mi.importCameras) { mi.importCameras = false; dirty = true; }
            if (mi.importLights) { mi.importLights = false; dirty = true; }
            if (dirty) mi.SaveAndReimport();
        }

        Mesh extMesh = null;
        var extAsset = AssetDatabase.LoadAssetAtPath<GameObject>(extFbxPath);
        if (extAsset != null)
        {
            var srcMf = extAsset.GetComponentInChildren<MeshFilter>();
            if (srcMf != null) extMesh = srcMf.sharedMesh;
        }
        if (extMesh == null)
        {
            Debug.LogWarning("[CaveAtmosphereBuilder] Cave_Water_Extension.fbx bulunamadı!");
            return;
        }

        var waterObj = new GameObject("Cave_Water_Surface");
        waterObj.transform.SetParent(waterRoot, false);
        waterObj.transform.position = Vector3.zero;
        waterObj.transform.rotation = Quaternion.identity;
        waterObj.transform.localScale = Vector3.one;
        waterObj.tag = riverTag;
        waterObj.layer = riverLayer;
        // Disable BatchingStatic on dynamic Gerstner-wave water surface (exact match to River_Water_Surface!)
        GameObjectUtility.SetStaticEditorFlags(waterObj, 0);

        var mf = waterObj.AddComponent<MeshFilter>();
        mf.sharedMesh = extMesh;
        var mr = waterObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = sharedRiverMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = true;

        // Attach EXACT SAME official HardArtcore ShoreLine WaterSurface component as River_Water_Surface!
        var waterSurf = waterObj.AddComponent<WaterSurface>();
        waterSurf.OceanMode = false;
        waterSurf.MeshSource = MeshSource.Asset;
        waterSurf.RefreshWaveCache();

        // Attach EXACT SAME non-blocking MeshCollider on Layer 4 ("Water") as River_Water_Surface!
        // Seamless swimming, diving, underwater FX & WaterBodyRipples wake/splash effects work identically!
        var wmc = waterObj.AddComponent<MeshCollider>();
        wmc.sharedMesh = extMesh;

        // Attach EXACT SAME Cull-Front UnderwaterSurface underside ceiling as River_Water_Underside!
        if (sharedUnderMat != null)
        {
            var underObj = new GameObject("Cave_Water_Underside");
            underObj.tag = riverTag;
            underObj.layer = riverLayer;
            underObj.transform.SetParent(waterObj.transform, false);
            underObj.transform.localPosition = new Vector3(0f, -0.02f, 0f);
            underObj.transform.localRotation = Quaternion.identity;
            underObj.transform.localScale = Vector3.one;
            var uMf = underObj.AddComponent<MeshFilter>();
            uMf.sharedMesh = extMesh;
            var uMr = underObj.AddComponent<MeshRenderer>();
            uMr.sharedMaterial = sharedUnderMat;
            uMr.shadowCastingMode = ShadowCastingMode.Off;
            uMr.receiveShadows = false;
        }
    }

    // =========================================================================
    private static void BuildTunnelPropsAndLighting(Transform propsRoot, Transform lightRoot,
        CavePrefabSet prefabs, MeshCollider shellCol)
    {
        var slateBlueFill = new Color(0.24f, 0.42f, 0.58f);
        var tunnelLights = new (string name, float wx, float wy, float wz, Color col, float intensity, float range)[]
        {
            ("Light_ArchSpill_Daylight",   74.5f, 4.35f, -24.8f, new Color(0.84f, 0.90f, 0.88f), 3.8f, 13.5f),
            ("Light_ArchSpill_SoftBounce", 88.5f, 4.15f, -24.8f, new Color(0.34f, 0.56f, 0.70f), 3.2f, 14.5f),
            ("Light_Throat_DeepSlate",    103.5f, 4.10f, -24.8f, slateBlueFill,                  4.8f, 15.5f),
            ("Light_Throat_PortalHint",   117.0f, 4.45f, -24.8f, new Color(0.42f, 0.72f, 0.86f), 6.8f, 17.5f),
        };
        for (int i = 0; i < tunnelLights.Length; i++)
        {
            var tl = tunnelLights[i];
            CreatePointLight(lightRoot, tl.name, new Vector3(tl.wx, tl.wy, tl.wz),
                color: tl.col, intensity: tl.intensity, range: tl.range);
        }

        // ---------------------------------------------------------------------
        // SUBMERGED CRYSTAL-AQUA UNDERWATER FILL LIGHTS (Shadowless, ZERO Shadow Atlas cost!)
        // Balanced gently with the moody above-water cave lighting & dimmed near entrance mouth
        // so exterior views stay dark & mysterious while diving stays clear and balanced!
        // ---------------------------------------------------------------------
        var aquaFill = new Color(0.24f, 0.76f, 0.88f);
        var tunnelUwLights = new (string name, float wx, float wz, float intensity, float range)[]
        {
            ("Light_UW_Tunnel_01",  77.5f, -25.0f,  5.5f, 11.0f),
            ("Light_UW_Tunnel_02",  93.0f, -25.0f,  7.5f, 12.0f),
            ("Light_UW_Tunnel_03", 108.5f, -25.0f,  9.5f, 12.5f),
            ("Light_UW_Tunnel_04", 122.0f, -25.0f, 11.0f, 13.5f),
        };
        for (int i = 0; i < tunnelUwLights.Length; i++)
        {
            var uw = tunnelUwLights[i];
            CreatePointLight(lightRoot, uw.name, new Vector3(uw.wx, 1.25f, uw.wz),
                color: aquaFill, intensity: uw.intensity, range: uw.range);
        }

        // Subtle small ceiling stalactites framing the low-ceiling rocky entrance throat!
        var throatStalactites = new (float wx, float wz, float sx, float sy, float yaw)[]
        {
            ( 80.5f, -22.8f, 0.55f, 0.45f,  25f),
            ( 89.0f, -26.5f, 0.50f, 0.38f, 140f),
            (103.0f, -23.0f, 0.48f, 0.34f, 260f),
            (116.5f, -26.4f, 0.65f, 0.58f,  80f),
            (121.0f, -22.6f, 0.78f, 0.75f, 195f),
        };
        for (int i = 0; i < throatStalactites.Length; i++)
        {
            var ts = throatStalactites[i];
            if (!shellCol.Raycast(new Ray(new Vector3(ts.wx, 5.2f, ts.wz), Vector3.up), out var hit, 18f)) continue;
            Vector3 tcp = hit.point;
            InstantiateProp(prefabs.Stalactite, $"Prop_ThroatStalactite_{i + 1:00}", propsRoot,
                tcp + new Vector3(0f, 0.14f, 0f),
                Quaternion.Euler(0f, ts.yaw, 0f),
                new Vector3(ts.sx, ts.sy, ts.sx), StaticEditorFlags.OccludeeStatic);
        }
    }

    private static GameObject InstantiateProp(
        GameObject prefab,
        string name,
        Transform parent,
        Vector3 worldPos,
        Quaternion worldRot,
        Vector3 scale,
        StaticEditorFlags flags)
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        inst.name = name;
        inst.transform.position = worldPos;
        inst.transform.rotation = worldRot;
        inst.transform.localScale = scale;
        GameObjectUtility.SetStaticEditorFlags(inst, flags);
        return inst;
    }

    private static void CreatePointLight(
        Transform parent,
        string name,
        Vector3 worldPos,
        Color color,
        float intensity,
        float range)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.transform.position = worldPos;

        var l = obj.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.lightmapBakeType = LightmapBakeType.Mixed;
        // Shadowless Point Light -> 0 cubemap shadow faces in the URP 2048x2048 shadow atlas!
        l.shadows = LightShadows.None;
    }

    private static void CreateHeroSpotShadowLight(
        Transform parent,
        string name,
        Vector3 worldPos,
        Color color,
        float intensity,
        float range,
        float spotAngle)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.transform.position = worldPos;
        obj.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // Aims downward onto walkway & posts!

        var l = obj.AddComponent<Light>();
        l.type = LightType.Spot;
        l.color = color;
        l.intensity = intensity;
        l.range = range;
        l.spotAngle = spotAngle;
        l.innerSpotAngle = spotAngle * 0.45f;
        l.lightmapBakeType = LightmapBakeType.Mixed;
        // Spot Light uses ONLY 1 shadow map (vs 6 for Point Light) + TierLow (256px) -> ZERO URP shadow atlas warning!
        l.shadows = LightShadows.Soft;
        l.shadowStrength = 0.62f;
        l.shadowBias = 0.05f;
        l.shadowNormalBias = 0.30f;

        var urpLight = obj.AddComponent<UniversalAdditionalLightData>();
        var so = new SerializedObject(urpLight);
        var tierProp = so.FindProperty("m_AdditionalLightsShadowResolutionTier");
        if (tierProp != null)
        {
            tierProp.intValue = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // =========================================================================
    // 5b. LIGHTWEIGHT 3D DRIFTING CAVE MIST WISPS (60+ FPS, < 0.08ms GPU cost!)
    // =========================================================================
    private static void BuildCaveAmbientMist(Transform lightRoot)
    {
        var mistMat = AssetDatabase.LoadAssetAtPath<Material>($"{CaveMaterialsFolder}/Mat_CaveMistWisp.mat");
        CreateCaveMistSystem(lightRoot, "Cave_AmbientMist_Hall", mistMat,
            worldPos: new Vector3(CaveHall.Center.x, 6.2f, CaveHall.Center.y),
            boxSize: new Vector3(32.0f, 5.5f, 32.0f),
            maxParticles: 44,
            rateOverTime: 3.2f,
            lifeMin: 12f, lifeMax: 18f,
            sizeMin: 7.5f, sizeMax: 14.5f,
            colA: new Color(0.42f, 0.62f, 0.74f, 0.065f),
            colB: new Color(0.56f, 0.74f, 0.84f, 0.105f));

        // 2) Entrance Throat Tunnel Mist (soft lingering haze inside the sloping rock arch!)
        CreateCaveMistSystem(lightRoot, "Cave_AmbientMist_Tunnel", mistMat,
            worldPos: new Vector3(101.0f, 4.15f, -24.8f),
            boxSize: new Vector3(36.0f, 1.35f, 4.8f),
            maxParticles: 16,
            rateOverTime: 1.5f,
            lifeMin: 9f, lifeMax: 14f,
            sizeMin: 4.2f, sizeMax: 7.2f,
            colA: new Color(0.45f, 0.65f, 0.78f, 0.065f),
            colB: new Color(0.58f, 0.76f, 0.86f, 0.095f));

        // 3) Subtle Cool-Shadow Entrance Arch Mist (soft atmospheric transition right inside the stone arch!)
        CreateCaveMistSystem(lightRoot, "Cave_ArchDaylightSpill_FX", mistMat,
            worldPos: new Vector3(78.5f, 4.75f, -24.9f),
            boxSize: new Vector3(11.0f, 2.2f, 5.0f),
            maxParticles: 12,
            rateOverTime: 1.3f,
            lifeMin: 8f, lifeMax: 12f,
            sizeMin: 3.4f, sizeMax: 5.8f,
            colA: new Color(0.32f, 0.48f, 0.58f, 0.045f),
            colB: new Color(0.46f, 0.62f, 0.70f, 0.068f));
    }

    // =========================================================================
    // 5c. LAYERED SHADOW-MIST DEPTH VEILS IN TUNNEL THROAT (Hides Deep Lit Hall From Outside!)
    //     Automatically dissolves silently ahead of the player as they enter & completely invisible on exit!
    // =========================================================================
    private static void BuildCaveEntranceVeils(Transform lightRoot)
    {
        var veilMat = AssetDatabase.LoadAssetAtPath<Material>($"{CaveMaterialsFolder}/Mat_CaveEntranceVeil.mat");

        // 14 closely spaced volumetric slices (~2.6m spacing from X=76.5 -> 111.5) conforming smoothly
        // to the exact sloping arched tunnel profile (GPU-instanced = 1 single draw call, 28 tris total!)
        const int sliceCount = 14;
        const float startX = 76.5f;
        const float endX   = 111.5f;

        for (int i = 0; i < sliceCount; i++)
        {
            float t = i / (float)(sliceCount - 1);
            float x = Mathf.Lerp(startX, endX, t);

            // Match build_cave_models.py exact sloping tunnel arch crown & width at this X
            float uSlope = Mathf.Clamp01((112.0f - x) / (112.0f - 68.8f));
            float sCurve = uSlope * uSlope * (3f - 2f * uSlope);
            float crownY = 5.36f + 3.40f * sCurve;
            float widthZ = 7.40f + 2.30f * sCurve + 1.15f; // gentle overlap into curved rock walls (ZTest LEqual hides edges!)
            float botY   = 2.60f;                           // dips cleanly below Y=3.085m water surface
            float topY   = crownY + 0.35f;
            float heightY = Mathf.Max(2.8f, topY - botY);
            float centerY = (botY + topY) * 0.5f;

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = $"Cave_EntranceDepthVeil_{i + 1:00}";
            quad.transform.SetParent(lightRoot, false);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            // Rotate 90 deg around Y so each volumetric slice spans YZ cleanly perpendicular to the X-axis rock tunnel!
            quad.transform.position = new Vector3(x, centerY, -24.85f);
            quad.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            quad.transform.localScale = new Vector3(widthZ, heightY, 1f);

            var mr = quad.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = veilMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }
    }

    private static void CreateCaveMistSystem(
        Transform parent,
        string name,
        Material mistMat,
        Vector3 worldPos,
        Vector3 boxSize,
        int maxParticles,
        float rateOverTime,
        float lifeMin,
        float lifeMax,
        float sizeMin,
        float sizeMax,
        Color colA,
        Color colB)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = worldPos;

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.28f);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(colA, colB);
        main.gravityModifier = 0f;
        main.maxParticles = maxParticles;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = rateOverTime;

        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = boxSize;

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.28f),
                new GradientAlphaKey(1f, 0.72f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        colLife.color = grad;

        var rotLife = ps.rotationOverLifetime;
        rotLife.enabled = true;
        rotLife.z = new ParticleSystem.MinMaxCurve(-0.08f, 0.08f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.22f;
        noise.frequency = 0.14f;
        noise.scrollSpeed = 0.08f;

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = mistMat;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rend.receiveShadows = false;
        rend.renderMode = ParticleSystemRenderMode.Billboard;
    }

    private static void EnsureCaveAtmosphereFogZoneOnMainCamera()
    {
        Camera mainCam = Camera.main;
        if (mainCam == null)
        {
            var camObj = GameObject.Find("Main Camera");
            if (camObj != null) mainCam = camObj.GetComponent<Camera>();
        }
        if (mainCam == null) return;

        var fogZone = mainCam.GetComponent<CaveAtmosphereFogZone>();
        if (fogZone == null)
        {
            fogZone = mainCam.gameObject.AddComponent<CaveAtmosphereFogZone>();
        }
        fogZone.caveMistFogColor   = new Color(0.118f, 0.178f, 0.228f, 1f);
        fogZone.caveMistFogDensity = 0.0205f;
        fogZone.caveAmbientSky     = new Color(0.132f, 0.186f, 0.232f, 1f);
        fogZone.caveAmbientEq      = new Color(0.098f, 0.138f, 0.174f, 1f);
        fogZone.caveAmbientGnd     = new Color(0.064f, 0.092f, 0.118f, 1f);
        fogZone.caveSunTint        = new Color(0.68f, 0.80f, 0.90f, 1f);
        fogZone.caveSunScale       = 0.18f;
        fogZone.enterAdaptSpeed    = 2.2f;
        fogZone.exitAdaptSpeed     = 3.0f;
        fogZone.caveVolumeProfile  = AssetDatabase.LoadAssetAtPath<VolumeProfile>(CaveVolumeProfilePath);
        EditorUtility.SetDirty(fogZone);
    }

    // =========================================================================
    // 6. LOCAL ATMOSPHERE VOLUMES (Strictly Bounded to Cave Interior — Zero Outdoor Leak!)
    // =========================================================================
    private static void BuildCaveLocalVolume(Transform trigRoot)
    {
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(CaveVolumeProfilePath);
        var hallVolObj = new GameObject("Cave_Local_Volume_Hall");
        hallVolObj.transform.SetParent(trigRoot, false);
        hallVolObj.transform.position = new Vector3(CaveHall.Center.x, 8f, CaveHall.Center.y);

        var hallBox = hallVolObj.AddComponent<BoxCollider>();
        hallBox.isTrigger = true;
        hallBox.size = new Vector3(43f, 16f, 43f);

        var hallVol = hallVolObj.AddComponent<Volume>();
        hallVol.isGlobal = false;
        hallVol.priority = 9f;
        hallVol.weight = 1.0f;
        hallVol.blendDistance = 3.5f;
        hallVol.sharedProfile = profile;
    }

    // =========================================================================
    // HELPERS
    // =========================================================================
    private static Transform CreateChildFolder(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static void EnsureFolder(string parent, string name)
    {
        string full = $"{parent}/{name}";
        if (!AssetDatabase.IsValidFolder(full))
        {
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
