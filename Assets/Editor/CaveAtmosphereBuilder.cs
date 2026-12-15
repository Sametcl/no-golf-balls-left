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
public static class CaveAtmosphereBuilder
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
    public const float CaveWaterSurfaceY = 3.24f;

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

        // 1) Create / update CaveTriplanar_URP & stylized prop materials + ensure URP SSAO is active
        EnsureRendererSSAO();
        CaveMaterialSet mats = BuildOrLoadCaveMaterials(mapInstance);

        // 1b) Apply the EXACT SAME unified stylized river-stone triplanar material across the outdoor
        //     golf course riverbed & wet riverbanks (leaves River_Water_Surface 100% untouched!)
        if (mapInstance != null)
        {
            ApplyUnifiedRiverbedMaterialToMap(mapInstance, mats.RiverbedGravel);
        }

        // 2) Ensure reusable Prefabs in Assets/Prefabs/Cave/ (loads Assets/Models/Cave/*.fbx or clean placeholder fallback)
        CavePrefabSet prefabs = BuildOrUpdateCavePrefabs(mats);

        // 3) Create clean hierarchy under Cave_Root
        var caveRoot = new GameObject("Cave_Root");
        var archRoot = CreateChildFolder(caveRoot.transform, "Architecture");
        var propsRoot = CreateChildFolder(caveRoot.transform, "Props");
        var waterRoot = CreateChildFolder(caveRoot.transform, "Water");
        var lightRoot = CreateChildFolder(caveRoot.transform, "Lighting");
        var trigRoot = CreateChildFolder(caveRoot.transform, "Triggers");

        // 4) Architecture: Instantiate Cave_Shell (100% CLOSED rock ceiling, ZERO hole!) + riverbed mouth seal apron
        MeshCollider shellCol = BuildArchitecture(archRoot, prefabs, mats);
        Physics.SyncTransforms();

        // 5) Water: Edge-stitched cave water extension sharing the EXACT SAME ShoreLine Material, Tag, Layer (4 Water),
        //    WaterSurface component, MeshCollider & UnderwaterSurface underside as outdoor River_Water_Surface!
        BuildCaveWater(waterRoot, mapInstance);

        // 6) Props + Lighting: Reference-faithful low-poly layout snapped flush to Cave_Shell floor/ceiling via Raycast!
        BuildCavePropsAndLighting(propsRoot, lightRoot, prefabs, mats, shellCol);

        // 6b) Subtle low-cost 3D drifting cave mist wisps hovering softly over lagoon, pillars & entrance tunnel!
        BuildCaveAmbientMist(lightRoot);

        // 6c) Layered soft depth-shadow mist veils inside tunnel throat so looking in from sunny golf course
        //     shows mysterious shadowy depths instead of exposing the distant lit hall (auto-dissolves on entry!)
        BuildCaveEntranceVeils(lightRoot);

        // 7) Surgical Local Volume Triggers strictly inside cave bounds (ZERO effect on outdoor golf course or grass above tunnel!)
        BuildCaveLocalVolume(trigRoot);

        // 8) Ensure runtime local cave mist/ambient-dimming controller is attached to Main Camera
        EnsureCaveAtmosphereFogZoneOnMainCamera();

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
    private static MeshCollider BuildArchitecture(Transform archRoot, CavePrefabSet prefabs, CaveMaterialSet mats)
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

        // 2) Continuous underwater safety floor 0.18m beneath ENTIRE shifted cathedral lakebed (top Y = +0.02m vs bed +0.20m!)
        AddSafetyBox(safetyFloorRoot.transform, "SafetyFloor_CathedralLakebed",
            center: new Vector3(143.5f, -0.48f, -12.0f),
            size:   new Vector3(44.0f,   1.00f,  64.0f),
            yawDeg: 0f, layer: 10);

        // 3) Elevated dry-path safety backup slabs (~0.22m strictly inside dry dirt footprint — never interferes with diving!)
        Vector2 promXZ = HallToUnityXZ(-0.5f, -1.2f);
        AddSafetyBox(safetyFloorRoot.transform, "SafetyFloor_Promontory",
            center: new Vector3(promXZ.x, 3.65f, promXZ.y),
            size:   new Vector3(8.0f, 0.80f, 6.0f),
            yawDeg: -18f, layer: 10);

        Vector2 leftXZ = HallToUnityXZ(-10.4f, 10.5f);
        AddSafetyBox(safetyFloorRoot.transform, "SafetyFloor_LeftTrail",
            center: new Vector3(leftXZ.x, 3.30f, leftXZ.y),
            size:   new Vector3(5.6f, 0.70f, 19.0f),
            yawDeg: -18f, layer: 10);

        Vector2 rightXZ = HallToUnityXZ(+22.5f, 18.0f);
        AddSafetyBox(safetyFloorRoot.transform, "SafetyFloor_RightTrail",
            center: new Vector3(rightXZ.x, 3.30f, rightXZ.y),
            size:   new Vector3(14.0f, 0.70f, 15.0f),
            yawDeg: -18f, layer: 10);

        // ---------------------------------------------------------------------
        // INVISIBLE OUTER CONTAINMENT WALL COLLIDERS (Cave_SafetyWalls)
        // Wraps outside the tunnel flanks & shifted cathedral perimeter so diving/swimming can NEVER clip out of bounds!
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

        // Shifted Cathedral 4-sided outer backup containment walls (strictly OUTSIDE Cave_Shell perimeter!)
        AddSafetyBox(safetyWallsRoot.transform, "SafetyWall_CathedralEast",
            center: new Vector3(165.0f, 7.0f, -12.5f),
            size:   new Vector3(2.0f, 24.0f, 68.0f),
            yawDeg: 0f, layer: 0);
        AddSafetyBox(safetyWallsRoot.transform, "SafetyWall_CathedralSouth",
            center: new Vector3(144.5f, 7.0f, -44.2f),
            size:   new Vector3(46.0f, 24.0f, 2.0f),
            yawDeg: 0f, layer: 0);
        AddSafetyBox(safetyWallsRoot.transform, "SafetyWall_CathedralNorth",
            center: new Vector3(144.5f, 7.0f, +19.2f),
            size:   new Vector3(46.0f, 24.0f, 2.0f),
            yawDeg: 0f, layer: 0);
        AddSafetyBox(safetyWallsRoot.transform, "SafetyWall_CathedralWestNorth",
            center: new Vector3(121.0f, 7.0f, +1.5f),
            size:   new Vector3(2.0f, 24.0f, 38.0f),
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
    // SHIFTED 1:1 CATHEDRAL FRAME (OUTSIDE THE WOODEN FENCE — Matches build_cave_models.py!)
    //   Main Cathedral Hall shifted rigidly +54.0m EAST (+X) outside X=110.5 fence!
    //   Origin (R=0, F=0) = Character foreground overlook promontory @ Unity (156.0, -26.8)
    //   +F = Forward across turquoise lake toward Throat Tunnel Arch & Back-Right Crystal Cove
    //   +R = Screen-Right (when standing at promontory looking out across the cathedral hall!)
    //   Every single interior prop, lake, lantern, pillar, dock, crate & light stays 100% intact!
    // =========================================================================
    private const float HallShiftX = 54.0f;
    private static readonly Vector2 HallOriginXZ = new Vector2(102.0f + HallShiftX, -26.8f); // (156.0, -26.8)
    private const float HallAngleRad = 18.0f * Mathf.Deg2Rad;
    private static readonly Vector2 HallFDir = new Vector2(-Mathf.Cos(HallAngleRad),  Mathf.Sin(HallAngleRad)); // (-0.9511, +0.3090)
    private static readonly Vector2 HallRDir = new Vector2( Mathf.Sin(HallAngleRad),  Mathf.Cos(HallAngleRad)); // (+0.3090, +0.9511)

    private static Vector2 HallToUnityXZ(float r, float f)
    {
        return HallOriginXZ + HallFDir * f + HallRDir * r;
    }

    // Exact Unity Y-yaw so a prop whose forward feature extends along local -X points toward dirXZ!
    private static float YawForLocalNegX(Vector2 dirXZ)
    {
        return Mathf.Atan2(dirXZ.y, -dirXZ.x) * Mathf.Rad2Deg;
    }

    // Exact water elevation across shifted cathedral hall (matches 0.000m-welded Cave_Water_Extension @ Y=3.085m!)
    private static float WaterYAtHall(float f)
    {
        return 3.09f;
    }

    // =========================================================================
    // 5. 1:1 REFERENCE PROPS + LIGHTING (Matches media_1797322745150_3042980b.jpg!)
    // =========================================================================
    private static void BuildCavePropsAndLighting(
        Transform propsRoot,
        Transform lightRoot,
        CavePrefabSet prefabs,
        CaveMaterialSet mats,
        MeshCollider shellCol)
    {
        bool TryFloor(float wx, float wz, out Vector3 hitPos)
        {
            if (shellCol != null && shellCol.Raycast(new Ray(new Vector3(wx, 10.5f, wz), Vector3.down), out RaycastHit hit, 15f))
            {
                hitPos = hit.point;
                return true;
            }
            hitPos = new Vector3(wx, 3.9f, wz);
            return false;
        }

        bool TryCeiling(float wx, float wz, out Vector3 hitPos)
        {
            if (shellCol != null && shellCol.Raycast(new Ray(new Vector3(wx, 5.2f, wz), Vector3.up), out RaycastHit hit, 18f))
            {
                hitPos = hit.point;
                return true;
            }
            hitPos = new Vector3(wx, 14.5f, wz);
            return false;
        }

        var propFlags = StaticEditorFlags.OccludeeStatic;

        // ---------------------------------------------------------------------
        // A) 5 WARM WOODEN LANTERN POSTS AT USER'S EXACT 5 RED-MARKED PERIMETER LOCATIONS!
        //    - NO other lantern posts anywhere else in the cave!
        //    - ALL Point Lights are shadowless (LightShadows.None) -> ZERO Shadow Atlas warning!
        //    - ONLY 2 foreground corner lanterns cast a downward 256px Spot shadow (2 maps total -> 60+ FPS!).
        // ---------------------------------------------------------------------
        var lanternSpecs = new (float r, float f, Vector2 aimLocalRF, bool heroSpotShadow)[]
        {
            ( -9.8f,  0.4f, new Vector2(+1.00f, +0.35f), true),   // Mark #1: Bottom-Left foreground walkway bend
            (-11.2f, 12.6f, new Vector2(+1.00f,  0.00f), false),  // Mark #2: Mid-Left outer bank right beside wooden stairs
            ( +5.2f, 27.6f, new Vector2(-0.25f, -1.00f), false),  // Mark #3: Far-Center shoreline right behind blue lake crystal
            (+21.5f, 29.6f, new Vector2(-0.20f, -1.00f), false),  // Mark #4: Far Back-Right shoreline between blue bay crystal & Stone Throne
            (+22.2f, 11.2f, new Vector2(-0.95f, +0.30f), true),   // Mark #5: Lower-Right foreground dry shore corner
        };

        for (int i = 0; i < lanternSpecs.Length; i++)
        {
            var spec = lanternSpecs[i];
            Vector2 p = HallToUnityXZ(spec.r, spec.f);
            if (!TryFloor(p.x, p.y, out Vector3 fp)) continue;
            if (fp.y < 3.45f) fp.y = 3.88f;

            Vector2 worldAim = (HallRDir * spec.aimLocalRF.x + HallFDir * spec.aimLocalRF.y).normalized;
            float yaw = YawForLocalNegX(worldAim);

            var inst = InstantiateProp(prefabs.LanternPost, $"Prop_LanternPost_{i + 1:00}", propsRoot,
                fp + new Vector3(0f, -0.05f, 0f), Quaternion.Euler(0f, yaw, 0f), Vector3.one, propFlags);

            Vector3 bulbWorldPos = inst.transform.TransformPoint(new Vector3(-0.72f, 2.55f, 0f));
            // Cozy warm amber #FFA84D lantern pools carving dramatic moody light through cool slate-blue cavern mist!
            CreatePointLight(lightRoot, $"Light_Lantern_{i + 1:00}", bulbWorldPos,
                color: new Color(1.00f, 0.68f, 0.32f),
                intensity: 16.5f,
                range: 18.0f);

            if (spec.heroSpotShadow)
            {
                CreateHeroSpotShadowLight(lightRoot, $"Light_LanternShadowSpot_{i + 1:00}",
                    bulbWorldPos + new Vector3(0f, 0.05f, 0f),
                    color: new Color(1.00f, 0.70f, 0.34f),
                    intensity: 4.8f,
                    range: 10.2f,
                    spotAngle: 110f);
            }

            // Lush small low-poly bushes & arched grass/fern tufts nestled organically around EVERY lantern tower base!
            // Grounded via TryFloor & strictly skipping water so foliage hugs dry dirt around the stone/wood tower foot!
            float baseSeedAng = (i * 53.0f + yaw) * Mathf.Deg2Rad;
            var bushOffsets = new (float angOff, float dist, float sx, float sy)[]
            {
                (0.55f, 0.44f, 0.88f, 0.80f),
                (2.65f, 0.48f, 0.74f, 0.68f),
                (4.55f, 0.42f, 0.66f, 0.62f),
            };
            for (int bi = 0; bi < bushOffsets.Length; bi++)
            {
                var bo = bushOffsets[bi];
                float a = baseSeedAng + bo.angOff;
                float bx = fp.x + Mathf.Cos(a) * bo.dist;
                float bz = fp.z + Mathf.Sin(a) * bo.dist;
                if (!TryFloor(bx, bz, out Vector3 bfp) || bfp.y < 3.42f) continue;
                InstantiateProp(prefabs.CaveBush, $"Prop_LanternBush_{i + 1:00}_{bi + 1}", propsRoot,
                    bfp + new Vector3(0f, -0.02f, 0f),
                    Quaternion.Euler(0f, (a * Mathf.Rad2Deg) + bi * 70f, 0f),
                    new Vector3(bo.sx, bo.sy, bo.sx),
                    propFlags);
            }

            var tuftOffsets = new (float angOff, float dist, float sc)[]
            {
                (1.55f, 0.46f, 1.05f),
                (3.55f, 0.50f, 0.92f),
                (5.45f, 0.44f, 0.98f),
            };
            for (int ti = 0; ti < tuftOffsets.Length; ti++)
            {
                var to = tuftOffsets[ti];
                float a = baseSeedAng + to.angOff;
                float tx = fp.x + Mathf.Cos(a) * to.dist;
                float tz = fp.z + Mathf.Sin(a) * to.dist;
                if (!TryFloor(tx, tz, out Vector3 tfp) || tfp.y < 3.42f) continue;
                InstantiateProp(prefabs.CaveGrassTuft, $"Prop_LanternGrass_{i + 1:00}_{ti + 1}", propsRoot,
                    tfp + new Vector3(0f, -0.01f, 0f),
                    Quaternion.Euler(0f, (a * Mathf.Rad2Deg) + ti * 110f, 0f),
                    Vector3.one * to.sc,
                    propFlags);
            }
        }

        // ---------------------------------------------------------------------
        // B) 6 SLENDER FLOOR-TO-CEILING CAVERN PILLARS (3 Main Hall + 3 NEW Framing Expanded Back-Right Hall!)
        // ---------------------------------------------------------------------
        var pillarSpecs = new (float r, float f, float scaleXZ, float yaw)[]
        {
            ( -2.6f, 18.2f, 0.60f,  25f),  // Center-Left tall lake column (with blue crystal at base!)
            ( +3.0f, 25.4f, 0.54f, 155f),  // Far-Center-Right framing column in deep bay
            ( +6.2f, 14.8f, 0.64f, 265f),  // Mid-Right tall framing column (with golden crystal & stalagmites!)
            (+13.2f, 17.5f, 0.60f,  85f),  // NEW Back-Right gallery column #1 (slender, open sightlines!)
            (+18.8f, 22.8f, 0.58f, 205f),  // NEW Back-Right gallery column #2
            (+24.2f, 20.0f, 0.56f, 330f),  // NEW Crystal Cove entrance framing column #3!
        };

        for (int i = 0; i < pillarSpecs.Length; i++)
        {
            var p = pillarSpecs[i];
            Vector2 xz = HallToUnityXZ(p.r, p.f);
            TryFloor(xz.x, xz.y, out Vector3 floorPt);
            TryCeiling(xz.x, xz.y, out Vector3 ceilPt);
            float spanH = Mathf.Max(6.5f, (ceilPt.y - floorPt.y) + 1.05f);
            float scaleY = spanH / 10.6f;
            InstantiateProp(prefabs.Pillar, $"Prop_Pillar_{i + 1:00}", propsRoot,
                new Vector3(xz.x, floorPt.y - 0.45f, xz.y),
                Quaternion.Euler(0f, p.yaw, 0f),
                new Vector3(p.scaleXZ, scaleY, p.scaleXZ),
                propFlags);
        }

        // ---------------------------------------------------------------------
        // C) TALL AIRY CEILING STALACTITES (Main Hall + Expanded Back-Right Hall + Crystal Cove!)
        //    + DARK WET WATERLINE STALAGMITES BESIDE DOCKS & PILLARS!
        // ---------------------------------------------------------------------
        var stalactiteCoords = new (float r, float f, float sx, float sy, float yaw)[]
        {
            // Signature Foreground Top-Framing Stalactites (scaled cleanly for the +45-50% taller vaulted dome!)
            (-5.8f,  6.2f, 1.15f, 1.38f,  20f),
            (-4.0f,  5.5f, 1.32f, 1.58f, 110f),
            (-0.6f,  7.2f, 0.78f, 0.85f, 210f),
            (+6.2f,  5.6f, 1.35f, 1.62f,  45f),
            (+8.4f,  6.2f, 1.18f, 1.40f, 295f),
            // Mid-Hall Hanging Clusters
            (-7.8f, 12.0f, 1.12f, 1.28f,  65f),
            (-2.8f, 13.5f, 1.18f, 1.35f, 160f),
            (-1.6f, 14.4f, 0.96f, 1.08f, 275f),
            (+0.6f, 13.0f, 1.08f, 1.22f,  15f),
            (+2.0f, 14.0f, 0.94f, 1.05f, 140f),
            (+4.6f, 12.5f, 1.20f, 1.36f, 225f),
            (+6.0f, 13.8f, 1.02f, 1.18f, 320f),
            // NEW Expanded Back-Right Hall Vault Stalactites (ample airy height above lanterns!)
            (+11.0f, 14.0f, 1.18f, 1.38f,  95f),
            (+15.5f, 16.5f, 1.22f, 1.42f, 185f),
            (+18.5f, 19.5f, 1.10f, 1.28f, 270f),
            (+21.8f, 21.2f, 1.14f, 1.32f,  40f),
            (+11.5f, 23.0f, 1.02f, 1.18f, 150f),
            (+16.2f, 25.5f, 1.08f, 1.24f, 310f),
            // Deep Center Bay & NEW Far-Right Curved Crystal Cove Stalactites!
            (-6.5f, 21.5f, 0.94f, 1.02f,  85f),
            (-1.8f, 20.0f, 1.02f, 1.12f, 195f),
            (+2.4f, 26.8f, 0.92f, 1.02f, 175f),
            (+26.5f, 24.5f, 1.08f, 1.28f,  55f),
            (+28.8f, 26.8f, 1.00f, 1.22f, 145f),
            (+31.0f, 28.4f, 0.96f, 1.18f, 245f),
            (+27.8f, 29.2f, 0.90f, 1.10f, 325f),
        };

        for (int i = 0; i < stalactiteCoords.Length; i++)
        {
            var s = stalactiteCoords[i];
            Vector2 xz = HallToUnityXZ(s.r, s.f);
            if (!TryCeiling(xz.x, xz.y, out Vector3 cp)) continue;
            InstantiateProp(prefabs.Stalactite, $"Prop_Stalactite_{i + 1:00}", propsRoot,
                cp + new Vector3(0f, 0.25f, 0f),
                Quaternion.Euler(0f, s.yaw, 0f),
                new Vector3(s.sx, s.sy, s.sx),
                propFlags);
        }

        // Shoreline-hugging dark wet stalagmites tucked snugly against docks, banks & pillar bases (NEVER floating mid-water!)
        var stalagmiteCoords = new (float r, float f, float scale, float yaw)[]
        {
            (-6.8f, 12.6f, 0.88f,  25f),   // Nestled against Left Bank behind Left Dock!
            (-6.2f, 13.3f, 0.65f, 145f),   // Companion spike tucked along Left Bank
            (-2.8f, 17.8f, 0.74f, 230f),   // Anchored right against Center-Left Pillar base
            (+8.4f, 12.4f, 0.72f,  85f),   // Nestled against Right Shoreline beside Right Dock!
            (+9.1f, 12.0f, 0.92f, 195f),   // Companion spike tucked against Right Bank!
            (+6.4f, 13.8f, 0.76f, 310f),   // Anchored right against Mid-Right Pillar base
            (+13.2f, 17.8f, 0.78f, 120f),  // Anchored against Back-Right Pillar #1 base
            (+18.6f, 23.0f, 0.74f, 260f),  // Anchored against Back-Right Pillar #2 base
            (+2.2f, 24.8f, 0.68f,  55f),   // Nestled along Far Back Shoreline
        };

        for (int i = 0; i < stalagmiteCoords.Length; i++)
        {
            var sg = stalagmiteCoords[i];
            Vector2 xz = HallToUnityXZ(sg.r, sg.f);
            TryFloor(xz.x, xz.y, out Vector3 fp);
            // ALWAYS root stalagmite base solidly INTO the actual floor/lakebed (NEVER float at Y=2.38 over deep water!)
            float baseY = fp.y - 0.22f;
            float waterYHere = WaterYAtHall(sg.f);
            float scaleY = sg.scale * 1.15f;
            float scaleXZ = sg.scale;
            if (fp.y < waterYHere - 0.35f)
            {
                // Standing in the lake: grow tall rooted limestone spire from Y=+0.20m lakebed up through the water surface!
                float targetTopY = waterYHere + 1.05f + 0.45f * sg.scale;
                scaleY = Mathf.Max(scaleY, (targetTopY - baseY) / 2.15f);
                scaleXZ = sg.scale * 1.18f;
            }
            var stObj = InstantiateProp(prefabs.Stalactite, $"Prop_Stalagmite_{i + 1:00}", propsRoot,
                new Vector3(xz.x, baseY, xz.y),
                Quaternion.Euler(180f, sg.yaw, 0f),
                new Vector3(scaleXZ, scaleY, scaleXZ),
                propFlags);
            var stMr = stObj.GetComponent<MeshRenderer>();
            if (stMr != null) stMr.sharedMaterial = mats.WetRock;
            // Exact contoured MeshCollider (366 tris) instead of fat cylinder so player can swim right up to tapered stalagmites!
            var stMf = stObj.GetComponent<MeshFilter>();
            if (stMf != null && stMf.sharedMesh != null)
            {
                var stMc = stObj.AddComponent<MeshCollider>();
                stMc.sharedMesh = stMf.sharedMesh;
                stMc.convex = false;
            }
        }

        // ---------------------------------------------------------------------
        // D) SIGNATURE GLOWING CRYSTALS (Main Hall + NEW Deep Far-Right Blue Crystal Cove!)
        //    Every crystal standing in water sits atop a rooted submerged rock outcrop rising from the lakebed!
        //    ALL Crystal lights are shadowless (LightShadows.None) for 0 shadow atlas load & 60+ FPS!
        // ---------------------------------------------------------------------
        var floorCrystals = new (float r, float f, float yOverride, float scale, float yaw, bool amber, bool addLight, float intensity, float range)[]
        {
            (-10.4f, 10.2f, 0.0f,  0.92f,  25f, false, true,  11.8f, 14.5f), // Foreground Left blue crystal!
            ( -1.8f, 18.0f, 3.22f, 1.18f, 115f, false, true,  14.5f, 17.0f), // Center-Left Pillar glowing water crystal!
            ( +7.2f, 15.0f, 0.0f,  1.06f,  40f, true,  true,  12.4f, 15.5f), // Mid-Right Pillar warm golden crystal!
            ( +5.4f, 24.8f, 3.22f, 0.92f, 210f, false, false,  0.0f,  0.0f), // Far center lake blue accent crystal
            (+14.4f, 24.6f, 3.22f, 1.05f, 295f, false, true,  13.8f, 16.5f), // Mid Back-Right bay water crystal!
            (+26.4f, 30.2f, 0.0f,  1.32f,  55f, false, true,  17.5f, 21.0f), // Crystal Cove flanking left of Recessed Rock Alcove!
            (+31.4f, 23.4f, 0.0f,  1.35f, 185f, false, true,  18.5f, 22.5f), // Crystal Cove flanking right of Recessed Rock Alcove!
            (+29.6f, 22.6f, 0.0f,  1.05f, 290f, false, false,  0.0f,  0.0f), // Crystal Cove side accent crystal (keeps walkway clear!)
        };

        for (int i = 0; i < floorCrystals.Length; i++)
        {
            var c = floorCrystals[i];
            Vector2 xz = HallToUnityXZ(c.r, c.f);
            TryFloor(xz.x, xz.y, out Vector3 fp);
            float waterYHere = WaterYAtHall(c.f);
            float cy = c.yOverride > 0f ? c.yOverride : Mathf.Max(fp.y - 0.06f, waterYHere - 0.06f);

            // If crystal sits above deep water, anchor a smooth wet-rock outcrop pedestal ALL THE WAY to the lakebed!
            if (cy - fp.y > 0.45f)
            {
                float pedBot = fp.y - 0.35f;
                float pedTop = cy + 0.14f;
                float pedSy  = Mathf.Max(1.0f, (pedTop - pedBot) / 1.14f);
                float pedPosY = pedBot + 0.40f * pedSy;
                InstantiateProp(prefabs.CaveBoulder, $"Prop_CrystalRockBase_{i + 1:00}", propsRoot,
                    new Vector3(xz.x, pedPosY, xz.y),
                    Quaternion.Euler(0f, c.yaw + 35f, 0f),
                    new Vector3(c.scale * 1.15f, pedSy, c.scale * 1.05f),
                    propFlags);
            }

            var obj = InstantiateProp(prefabs.CrystalCluster, $"Prop_CrystalCluster_{i + 1:00}", propsRoot,
                new Vector3(xz.x, cy, xz.y),
                Quaternion.Euler(0f, c.yaw, 0f),
                Vector3.one * c.scale,
                propFlags);

            if (c.amber)
            {
                var mr = obj.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = mats.CrystalAmber;
            }

            if (c.addLight)
            {
                Color col = c.amber ? new Color(1.00f, 0.78f, 0.34f) : new Color(0.14f, 0.86f, 1.00f);
                // Place light cleanly ABOVE the crystal apex (~0.9m clearance) to eliminate 1/d^2 white hotspot blowout on tips!
                float lightOffsetY = Mathf.Max(2.25f, c.scale * 1.85f + 0.65f);
                CreatePointLight(lightRoot, $"Light_Crystal_{i + 1:00}",
                    new Vector3(xz.x, cy + lightOffsetY, xz.y),
                    color: col,
                    intensity: c.intensity,
                    range: c.range);
            }
        }

        // Signature Ceiling Crystals (Upper-Left Blue + Upper Center-Right Warm + Deep Crystal Cove — ZERO CEILING HOLE!)
        var ceilingCrystals = new (float r, float f, float scale, float yaw, bool amber, float intensity, float range)[]
        {
            ( -7.6f, 10.2f, 1.08f,  35f, false, 14.5f, 17.5f), // Iconic Upper-Left glowing ice-blue ceiling crystal!
            ( +4.0f, 17.6f, 0.98f, 150f, true,  13.2f, 18.0f), // Iconic Upper Center-Right warm golden ceiling crystal!
            (+18.5f, 20.5f, 0.94f, 265f, false, 13.6f, 18.5f), // Back-Right gallery ceiling crystal!
            (+29.4f, 27.4f, 1.05f,  80f, false, 16.5f, 20.0f), // Far-Right crystal cove ceiling crystal directly crowning Stone Throne!
        };

        for (int i = 0; i < ceilingCrystals.Length; i++)
        {
            var cc = ceilingCrystals[i];
            Vector2 xz = HallToUnityXZ(cc.r, cc.f);
            if (!TryCeiling(xz.x, xz.y, out Vector3 cp)) continue;

            var obj = InstantiateProp(prefabs.CrystalCluster, $"Prop_CrystalCeiling_{i + 1:00}", propsRoot,
                cp + new Vector3(0f, 0.16f, 0f),
                Quaternion.Euler(172f, cc.yaw, 8f),
                Vector3.one * cc.scale,
                propFlags);

            if (cc.amber)
            {
                var mr = obj.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = mats.CrystalAmber;
            }

            Color lcol = cc.amber ? new Color(1.00f, 0.78f, 0.36f) : new Color(0.16f, 0.86f, 1.00f);
            float ceilLightDrop = Mathf.Max(2.45f, cc.scale * 1.85f + 0.65f);
            CreatePointLight(lightRoot, $"Light_CeilingCrystal_{i + 1:00}",
                cp + new Vector3(0f, -ceilLightDrop, 0f),
                color: lcol,
                intensity: cc.intensity,
                range: cc.range);
        }

        // ---------------------------------------------------------------------
        // COOL SLATE-BLUE VAULT FILL LIGHTS (Moody Atmospheric Cavern Contrast, No Shadows!)
        // + DEDICATED CYAN-TURQUOISE COVE FILL LIGHT!
        // Subtle dim cool fill keeps ceiling stalactites & vault rock silhouettes legible in misty gloom
        // without over-brightening the cave or washing out warm lantern pools!
        // ---------------------------------------------------------------------
        var slateBlueFill = new Color(0.24f, 0.42f, 0.58f); // Moody cool subterranean slate-blue fill
        var vaultFillSpecs = new (string name, float r, float f, float yFromCeil, Color col, float intensity, float range)[]
        {
            ("Light_VaultFill_BackOverlook",  0.0f,  2.5f, 2.6f, slateBlueFill,  9.8f, 27.0f), // Balanced moody depth on back vault
            ("Light_VaultFill_MainCenter",    0.5f, 13.5f, 2.8f, slateBlueFill, 11.8f, 30.0f), // Soft dome silhouette without washing out lantern pools
            ("Light_VaultFill_DeepBay",       4.5f, 23.5f, 2.6f, slateBlueFill, 10.6f, 28.0f), // Far center lake & rear columns
            ("Light_VaultFill_BackRight1",   15.5f, 16.5f, 2.8f, slateBlueFill, 12.2f, 30.0f), // Back-Right Hall vault contrast
            ("Light_VaultFill_BackRight2",   23.0f, 22.5f, 2.6f, slateBlueFill, 11.4f, 29.0f), // Deep Back-Right gallery
            ("Light_CoveFill_CyanTurquoise", 29.5f, 27.5f, 3.0f, new Color(0.16f, 0.72f, 0.90f), 20.0f, 25.0f), // Glowing blue crystal cove gallery!
        };

        for (int i = 0; i < vaultFillSpecs.Length; i++)
        {
            var vf = vaultFillSpecs[i];
            Vector2 xz = HallToUnityXZ(vf.r, vf.f);
            TryCeiling(xz.x, xz.y, out Vector3 cp);
            TryFloor(xz.x, xz.y, out Vector3 fp);
            // Guarantee light stays safely INSIDE the cavern between floor+2.8m and ceiling-2.2m!
            float ly = Mathf.Clamp(cp.y - vf.yFromCeil, Mathf.Max(fp.y + 2.8f, 6.2f), cp.y - 2.0f);
            CreatePointLight(lightRoot, vf.name, new Vector3(xz.x, ly, xz.y),
                color: vf.col, intensity: vf.intensity, range: vf.range);
        }

        // ---------------------------------------------------------------------
        // SUBTLE NATURAL ENTRANCE THROAT BOUNCE LIGHTS (X = 74.5..117, Z ~ -24.8)
        // Placed safely mid-height (Y = 4.10..4.40m — NEVER jammed against the curved rock ceiling!)
        // so there are ZERO artificial white fluorescent spotlight rings when viewing from the golf course!
        // ---------------------------------------------------------------------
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

        var hallUwLights = new (string name, float r, float f, float intensity, float range)[]
        {
            ("Light_UW_Lagoon_Front",   -1.5f, 11.5f, 11.5f, 14.5f),
            ("Light_UW_Lagoon_Left",    -5.0f, 20.5f, 10.8f, 14.0f),
            ("Light_UW_Lagoon_Right",   +8.5f, 16.0f, 11.5f, 14.5f),
            ("Light_UW_Lagoon_BackR",  +17.5f, 21.5f, 11.5f, 14.5f),
            ("Light_UW_Lagoon_Cove",   +26.5f, 26.0f, 10.8f, 13.5f),
        };
        for (int i = 0; i < hallUwLights.Length; i++)
        {
            var uw = hallUwLights[i];
            Vector2 xz = HallToUnityXZ(uw.r, uw.f);
            CreatePointLight(lightRoot, uw.name, new Vector3(xz.x, 1.25f, xz.y),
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
            if (!TryCeiling(ts.wx, ts.wz, out Vector3 tcp)) continue;
            InstantiateProp(prefabs.Stalactite, $"Prop_ThroatStalactite_{i + 1:00}", propsRoot,
                tcp + new Vector3(0f, 0.14f, 0f),
                Quaternion.Euler(0f, ts.yaw, 0f),
                new Vector3(ts.sx, ts.sy, ts.sx),
                propFlags);
        }

        // ---------------------------------------------------------------------
        // E) 3 RUSTIC WOODEN DOCKS AT EXACT 1:1 REFERENCE POSITIONS!
        //    Prop_WoodDock extends along local -X -> YawForLocalNegX(worldDir)!
        // ---------------------------------------------------------------------
        // 1) Left Foreground Dock (jutting cleanly right +R into central lake!)
        Vector2 d1 = HallToUnityXZ(-6.8f, 10.6f);
        InstantiateProp(prefabs.WoodDock, "Prop_WoodDock_Left", propsRoot,
            new Vector3(d1.x, WaterYAtHall(10.6f) + 0.34f, d1.y),
            Quaternion.Euler(0f, YawForLocalNegX(HallRDir), 0f),
            new Vector3(0.95f, 0.95f, 0.95f), propFlags);

        // 2) Right Foreground Dock (anchored on right bank R=+9.8, jutting cleanly LEFT -R over lake!)
        Vector2 d2 = HallToUnityXZ(+9.8f, 10.4f);
        InstantiateProp(prefabs.WoodDock, "Prop_WoodDock_Right", propsRoot,
            new Vector3(d2.x, WaterYAtHall(10.4f) + 0.34f, d2.y),
            Quaternion.Euler(0f, YawForLocalNegX(-HallRDir), 0f),
            new Vector3(0.95f, 0.95f, 0.95f), propFlags);

        // 3) Far Center Distant Dock (smaller pier on the far shore behind the lake!)
        Vector2 d3 = HallToUnityXZ(+1.2f, 23.8f);
        InstantiateProp(prefabs.WoodDock, "Prop_WoodDock_FarCenter", propsRoot,
            new Vector3(d3.x, WaterYAtHall(23.8f) + 0.32f, d3.y),
            Quaternion.Euler(0f, YawForLocalNegX(-HallFDir), 0f),
            new Vector3(0.74f, 0.85f, 0.82f), propFlags);

        // ---------------------------------------------------------------------
        // F) RUSTIC WOODEN STAIRS ON MID-LEFT PATH (Exact Match to Photo!)
        // ---------------------------------------------------------------------
        Vector2 stPos = HallToUnityXZ(-9.6f, 13.4f);
        TryFloor(stPos.x, stPos.y, out Vector3 stFp);
        InstantiateProp(prefabs.Stairs, "Prop_Stairs_LeftPath", propsRoot,
            new Vector3(stPos.x, Mathf.Max(3.78f, stFp.y - 0.04f), stPos.y),
            Quaternion.Euler(0f, YawForLocalNegX(HallFDir), 0f), Vector3.one, propFlags);

        // ---------------------------------------------------------------------
        // G) FLAT STEPPING STONES WINDING DOWN LEFT PATH & CONTINUING DEEP ALONG EXPANDED RIGHT PATH!
        // ---------------------------------------------------------------------
        var stoneSpots = new (float r, float f, float yaw, float scale)[]
        {
            // Foreground Left Path (prominent stone trail right in front of left lantern leading to stairs!)
            (-8.6f,  4.0f,  15f, 1.05f),
            (-9.0f,  5.8f,  72f, 1.02f),
            (-9.2f,  7.6f, 135f, 1.08f),
            (-9.4f,  9.4f,  25f, 1.04f),
            (-9.5f, 11.2f, 200f, 1.00f),
            (-9.8f, 16.5f, 155f, 0.95f),
            (-9.2f, 19.5f,  42f, 0.92f),
            // Foreground & Expanded Curving Back-Right Stone Trail (behind the new pillars -> into Crystal Cove!)
            (+10.8f,  9.8f,  30f, 1.02f),
            (+12.8f, 11.4f, 115f, 1.04f),
            (+14.8f, 13.0f, 215f, 1.02f),
            (+17.0f, 14.8f,  60f, 1.00f),
            (+19.4f, 16.4f, 170f, 1.00f),
            (+21.6f, 18.0f, 295f, 0.98f),
            (+23.8f, 20.0f,  45f, 0.96f),
            (+25.6f, 22.0f, 135f, 0.94f),
            (+27.0f, 24.2f, 220f, 0.92f),
        };
        for (int i = 0; i < stoneSpots.Length; i++)
        {
            var ss = stoneSpots[i];
            Vector2 xz = HallToUnityXZ(ss.r, ss.f);
            if (!TryFloor(xz.x, xz.y, out Vector3 fp)) continue;
            // Verify center AND 4 perimeter corners sit firmly on dry dirt walkway (ZERO stepping stones floating over water!)
            if (fp.y < 3.55f) continue;
            float minEdgeY = fp.y;
            float rChk = 0.62f * ss.scale;
            Vector2[] offsets = { new Vector2(rChk, 0f), new Vector2(-rChk, 0f), new Vector2(0f, rChk), new Vector2(0f, -rChk) };
            bool validDrySpot = true;
            for (int k = 0; k < offsets.Length; k++)
            {
                if (!TryFloor(xz.x + offsets[k].x, xz.y + offsets[k].y, out Vector3 efp) || efp.y < 3.42f)
                {
                    validDrySpot = false;
                    break;
                }
                if (efp.y < minEdgeY) minEdgeY = efp.y;
            }
            if (!validDrySpot) continue;
            // Seat flush with the lowest edge so stepping stone never hovers above sloping ground!
            float placeY = Mathf.Lerp(minEdgeY, fp.y, 0.35f) + 0.005f;
            InstantiateProp(prefabs.SteppingStone, $"Prop_SteppingStone_{i + 1:00}", propsRoot,
                new Vector3(xz.x, placeY, xz.y),
                Quaternion.Euler(0f, ss.yaw, 0f),
                Vector3.one * ss.scale,
                propFlags);
        }

        // ---------------------------------------------------------------------
        // H) GNARLED HANGING ROOTS, DRAPED GREEN VINES, CAVE GRASS TUFTS & WOODEN CRATES!
        // ---------------------------------------------------------------------
        var rootSpots = new (float r, float f, float yaw, float scale)[]
        {
            (-10.8f,  7.6f,  20f, 1.25f),  // Left foreground gnarled dark root above left lantern!
            (+12.6f, 12.6f, 195f, 1.22f),  // Right wall gnarled dark root behind right lantern!
            (-10.6f, 16.8f,  75f, 1.00f),
            (+21.5f, 18.5f, 250f, 1.15f),  // Back-right gallery hanging root!
            (+28.0f, 24.0f, 125f, 1.05f),  // Crystal cove arch hanging root!
        };
        for (int i = 0; i < rootSpots.Length; i++)
        {
            var rt = rootSpots[i];
            Vector2 xz = HallToUnityXZ(rt.r, rt.f);
            if (!TryCeiling(xz.x, xz.y, out Vector3 cp)) continue;
            InstantiateProp(prefabs.HangingRoots, $"Prop_HangingRoots_{i + 1:00}", propsRoot,
                cp + new Vector3(0f, 0.25f, 0f),
                Quaternion.Euler(0f, rt.yaw, 0f),
                Vector3.one * rt.scale,
                propFlags);
        }

        // Draped green cavern vines hanging across upper-left, upper-right & expanded gallery arches!
        var vineSpots = new (float r, float f, float yaw, float scale)[]
        {
            (-9.2f,  9.2f,  18f, 1.20f),   // Upper-left green hanging vine drape!
            (+9.4f, 13.0f, -15f, 1.25f),   // Upper-right green hanging vine drape!
            (+18.5f, 17.0f, 22f, 1.30f),   // NEW Back-Right gallery vine drape!
        };
        for (int i = 0; i < vineSpots.Length; i++)
        {
            var vn = vineSpots[i];
            Vector2 xz = HallToUnityXZ(vn.r, vn.f);
            if (!TryCeiling(xz.x, xz.y, out Vector3 cp)) continue;
            InstantiateProp(prefabs.CaveVine, $"Prop_CaveVine_{i + 1:00}", propsRoot,
                cp + new Vector3(0f, -0.45f, 0f),
                Quaternion.Euler(0f, YawForLocalNegX(HallRDir) + vn.yaw, 0f),
                Vector3.one * vn.scale,
                propFlags);
        }

        // Tiny olive-green cave grass tufts beside lantern bases & curved back-right trail
        var grassSpots = new (float r, float f, float yaw, float scale)[]
        {
            (-10.0f,  7.0f,  15f, 1.15f),
            (-10.2f, 13.2f,  85f, 1.00f),
            ( -6.2f,  4.8f, 160f, 0.90f),
            (+11.2f, 10.2f,  40f, 1.20f),
            (+16.8f, 14.0f, 225f, 1.05f),
            (+23.0f, 18.6f, 110f, 1.00f),
            (+26.6f, 23.8f, 300f, 0.95f),
        };
        for (int i = 0; i < grassSpots.Length; i++)
        {
            var gr = grassSpots[i];
            Vector2 xz = HallToUnityXZ(gr.r, gr.f);
            if (!TryFloor(xz.x, xz.y, out Vector3 fp)) continue;
            if (fp.y < 3.45f) continue;
            InstantiateProp(prefabs.CaveGrassTuft, $"Prop_CaveGrassTuft_{i + 1:00}", propsRoot,
                fp, Quaternion.Euler(0f, gr.yaw, 0f), Vector3.one * gr.scale, propFlags);
        }

        // Stylized wooden supply crates along the expanded curved back-right path (GPU Instanced!)
        if (prefabs.CaveCrate != null)
        {
            var crateSpots = new (float r, float f, float yaw, float scale)[]
            {
                (+18.4f, 14.2f,  25f, 0.95f),  // Stacked crate pair beside mid-right lantern
                (+19.3f, 14.8f,  62f, 0.72f),
                (+24.6f, 18.8f, 110f, 0.90f),  // Crate beside back-right lantern #1
                (+26.4f, 23.6f,  18f, 0.85f),  // Crate near crystal cove entrance lantern #2
                (+27.2f, 23.2f,  75f, 0.68f),
            };
            for (int i = 0; i < crateSpots.Length; i++)
            {
                var cr = crateSpots[i];
                Vector2 xz = HallToUnityXZ(cr.r, cr.f);
                if (!TryFloor(xz.x, xz.y, out Vector3 fp)) continue;
                if (fp.y < 3.45f) continue;
                InstantiateProp(prefabs.CaveCrate, $"Prop_CaveCrate_{i + 1:00}", propsRoot,
                    fp + new Vector3(0f, -0.02f, 0f),
                    Quaternion.Euler(0f, cr.yaw, 0f),
                    Vector3.one * cr.scale,
                    propFlags);
            }
        }

        // ---------------------------------------------------------------------
        // I) 100% SHORELINE-NESTLED & GROUNDED CAVE BOULDERS (ZERO MID-WATER FLOATING STONES!)
        //    All foreground/trailside boulders sit tightly hugged into the shoreline banks & dry paths
        //    with 4-corner floor grounding so NO stone overhangs or casts a floating shadow over the water!
        // ---------------------------------------------------------------------
        var boulderSpots = new (float r, float f, bool shoreEdge, float sx, float sy, float sz, float yaw)[]
        {
            // Right Shoreline Boulders (pulled tightly onto Right Bank right beside Right Dock — ZERO mid-water floating!)
            ( +9.4f,  7.8f, true,  1.28f, 0.96f, 1.18f,  25f),
            (+10.5f,  9.0f, true,  1.12f, 0.88f, 1.04f, 140f),
            // Left Shoreline & Promontory Boulders (pulled firmly onto solid dry left bank — ZERO water overhang!)
            (-10.8f,  5.4f, false, 1.08f, 0.82f, 1.00f,  15f),
            ( -9.4f,  8.6f, false, 0.92f, 0.74f, 0.86f, 120f),
            ( -8.6f,  3.8f, false, 1.02f, 0.74f, 0.92f, 235f),
            // Expanded Back-Right Curved Path Boulders (Crystal Cove center cleared for Royal Stone Throne!)
            (+12.8f,  9.8f, false, 1.00f, 0.78f, 0.92f,  75f),
            (+15.8f, 12.6f, false, 0.96f, 0.74f, 0.88f, 210f),
            (+21.4f, 16.6f, false, 1.08f, 0.82f, 0.96f, 290f),
            (+26.0f, 21.8f, false, 1.02f, 0.80f, 0.94f,  45f),
            // Partially-buried Shoreline Underwater Riverbed Rocks (tucked near bank edges so center lagoon stays open!)
            ( -5.8f,  9.4f, true,  1.25f, 0.75f, 1.12f,  50f),
            ( +7.4f, 14.0f, true,  1.28f, 0.78f, 1.15f, 185f),
            (+13.4f, 19.0f, true,  1.22f, 0.75f, 1.10f, 310f),
            (+20.6f, 22.4f, true,  1.18f, 0.74f, 1.06f,  95f),
        };
        for (int i = 0; i < boulderSpots.Length; i++)
        {
            var b = boulderSpots[i];
            Vector2 xz = HallToUnityXZ(b.r, b.f);
            if (!TryFloor(xz.x, xz.y, out Vector3 fp)) continue;

            // Check 4 perimeter points so dry boulders sit solidly seated into the lowest ground contact (0 hover/shadow gap!)
            float minGroundY = fp.y;
            float rChk = 0.72f * Mathf.Max(b.sx, b.sz);
            Vector2[] offs = { new Vector2(rChk, 0f), new Vector2(-rChk, 0f), new Vector2(0f, rChk), new Vector2(0f, -rChk) };
            for (int k = 0; k < offs.Length; k++)
            {
                if (TryFloor(xz.x + offs[k].x, xz.y + offs[k].y, out Vector3 efp) && efp.y < minGroundY)
                {
                    minGroundY = efp.y;
                }
            }

            // Prop_CaveBoulder local Y bounds: [-0.40 .. +0.74] (span = 1.14m)
            float finalSy = b.sy;
            float finalY;
            if (b.shoreEdge && fp.y < 2.85f && fp.y > 0.65f)
            {
                // Sloping shoreline bank boulder: stretch smoothly down to minGroundY - 0.30m so bottom is 100% buried!
                float topY = Mathf.Max(fp.y + 0.55f, 3.45f);
                float botY = minGroundY - 0.35f;
                finalSy = Mathf.Max(b.sy, (topY - botY) / 1.14f);
                finalY  = botY + 0.40f * finalSy;
            }
            else if (fp.y < 0.65f)
            {
                // Deep underwater riverbed rock: seat half-buried solidly INTO the Y=+0.20m gravel lakebed!
                finalY = fp.y + 0.06f * finalSy;
            }
            else
            {
                // Dry bank/trail boulder: anchor firmly down to the lowest perimeter ground height (ZERO floating edge!)
                float seatY = Mathf.Lerp(minGroundY, fp.y, 0.35f);
                finalY = seatY + 0.14f * finalSy;
            }

            InstantiateProp(prefabs.CaveBoulder, $"Prop_CaveBoulder_{i + 1:00}", propsRoot,
                new Vector3(xz.x, finalY, xz.y),
                Quaternion.Euler(0f, b.yaw, 0f),
                new Vector3(b.sx, finalSy, b.sz),
                propFlags);
        }

        // ---------------------------------------------------------------------
        // J) MOSSY CARVED GOLF STONE THRONE IN FAR-RIGHT CRYSTAL COVE SANCTUARY!
        //    Centered cleanly between the 3 flanking blue crystals & crowned by the overhead crystal,
        //    facing directly back toward the approaching player along the right cavern trail!
        // ---------------------------------------------------------------------
        if (prefabs.StoneThrone != null)
        {
            // Embedded flush INSIDE the back-right cavern rock alcove wall (Z_front sits at R~29.9, F~27.4)
            const float throneR = 31.6f;
            const float throneF = 28.2f;
            const float throneScale = 0.74f;
            Vector2 throneXZ = HallToUnityXZ(throneR, throneF);
            TryFloor(throneXZ.x, throneXZ.y, out Vector3 tfp);

            // Sample front crystal-cove terrace floor so revealed steps meet dry stone flush!
            Vector2 frontFootXZ = HallToUnityXZ(throneR - 1.7f, throneF - 0.8f);
            float minFootY = tfp.y;
            if (TryFloor(frontFootXZ.x, frontFootXZ.y, out Vector3 ffp) && ffp.y > 3.25f)
            {
                minFootY = Mathf.Min(minFootY, ffp.y);
            }
            float throneY = Mathf.Lerp(minFootY, tfp.y, 0.55f) - 0.03f;

            // Face perpendicular out of the back-right rock wall directly toward the crystal cove platform!
            Vector2 faceDirXZ = (HallRDir * -0.90f + HallFDir * -0.44f).normalized;
            Quaternion throneRot = Quaternion.LookRotation(new Vector3(faceDirXZ.x, 0f, faceDirXZ.y), Vector3.up);

            // Build Static Cavern Rock Alcove Surround + RotatingThronePivot (100% embedded in rock wall at 180 deg!)
            // + Crystal-Clear Double-Walled CubeGlassShowcase + Dense Fog + ReflectionProbe!
            CubeGlassShowcaseBuilder.BuildRotatingThroneWithCubeShowcase(
                thronePrefab:   prefabs.StoneThrone,
                caveRockMat:    mats.Rock,
                propsRoot:      propsRoot,
                throneWorldPos: new Vector3(throneXZ.x, throneY, throneXZ.y),
                frontFacingRot: throneRot,
                throneScale:    throneScale,
                propFlags:      propFlags);

            // Soft shadowless royal accent light positioned in front of the alcove opening so BOTH the mysterious
            // recessed rock wall (hidden) and the revealed mossy throne & crystal glass cube gleam cleanly!
            Vector3 throneGlowPos = new Vector3(
                throneXZ.x + faceDirXZ.x * 3.85f,
                throneY + 2.85f,
                throneXZ.y + faceDirXZ.y * 3.85f);
            CreatePointLight(lightRoot, "Light_StoneThrone_CrestFill", throneGlowPos,
                color: new Color(0.76f, 0.90f, 1.00f),
                intensity: 11.5f,
                range: 13.5f);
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
        const string mistTexPath = CaveTexturesFolder + "/Tex_CaveMistWisp.png";
        const string mistMatPath = CaveMaterialsFolder + "/Mat_CaveMistWisp.mat";

        // Generate soft organic radial Gaussian puff texture once (64x64 RGBA32)
        string fullMistTexPath = System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, mistTexPath);
        if (!System.IO.File.Exists(fullMistTexPath))
        {
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            for (int y = 0; y < sz; y++)
            {
                float ny = (y / (float)(sz - 1)) * 2f - 1f;
                for (int x = 0; x < sz; x++)
                {
                    float nx = (x / (float)(sz - 1)) * 2f - 1f;
                    float r2 = nx * nx + ny * ny;
                    // Smooth radial falloff + gentle cloud lobe modulation so wisps look feathery, never circular!
                    float ang = Mathf.Atan2(ny, nx);
                    float lobe = 0.88f + 0.12f * Mathf.Sin(ang * 3f + 0.8f) * Mathf.Cos(ang * 2f - 0.5f);
                    float d = Mathf.Sqrt(r2) / Mathf.Max(0.25f, lobe);
                    float edge = Mathf.Clamp01(1f - d);
                    float alpha = edge * edge * (3f - 2f * edge);
                    alpha = alpha * alpha * 0.72f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            System.IO.File.WriteAllBytes(fullMistTexPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(mistTexPath, ImportAssetOptions.ForceUpdate);
        }

        var ti = AssetImporter.GetAtPath(mistTexPath) as TextureImporter;
        if (ti != null)
        {
            bool dirty = false;
            if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; dirty = true; }
            if (!ti.alphaIsTransparency) { ti.alphaIsTransparency = true; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (ti.mipmapEnabled) { ti.mipmapEnabled = false; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }
        Texture2D mistTex = AssetDatabase.LoadAssetAtPath<Texture2D>(mistTexPath);

        Shader partShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (partShader == null) partShader = Shader.Find("Particles/Standard Unlit");
        if (partShader == null) return;

        Material mistMat = AssetDatabase.LoadAssetAtPath<Material>(mistMatPath);
        if (mistMat == null)
        {
            mistMat = new Material(partShader) { name = "Mat_CaveMistWisp" };
            AssetDatabase.CreateAsset(mistMat, mistMatPath);
        }
        else
        {
            mistMat.shader = partShader;
        }

        if (mistMat.HasProperty("_BaseMap")) mistMat.SetTexture("_BaseMap", mistTex);
        else mistMat.mainTexture = mistTex;
        if (mistMat.HasProperty("_BaseColor")) mistMat.SetColor("_BaseColor", Color.white);
        if (mistMat.HasProperty("_Surface")) mistMat.SetFloat("_Surface", 1f); // Transparent
        if (mistMat.HasProperty("_Blend")) mistMat.SetFloat("_Blend", 0f);     // Alpha blend
        if (mistMat.HasProperty("_SoftParticlesEnabled")) mistMat.SetFloat("_SoftParticlesEnabled", 1f);
        if (mistMat.HasProperty("_SoftParticlesNearFadeDistance")) mistMat.SetFloat("_SoftParticlesNearFadeDistance", 0.5f);
        if (mistMat.HasProperty("_SoftParticlesFarFadeDistance")) mistMat.SetFloat("_SoftParticlesFarFadeDistance", 2.5f);
        mistMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mistMat.EnableKeyword("_SOFTPARTICLES_ON");
        mistMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mistMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mistMat.SetInt("_ZWrite", 0);
        mistMat.renderQueue = 3012;
        EditorUtility.SetDirty(mistMat);

        // 1) Main Shifted Cathedral Hall Mist (drifts softly over turquoise lagoon, around pillars & toward crystal cove!)
        CreateCaveMistSystem(lightRoot, "Cave_AmbientMist_Hall", mistMat,
            worldPos: new Vector3(145.5f, 6.2f, -12.0f),
            boxSize: new Vector3(36.0f, 5.5f, 44.0f),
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
        Shader veilShader = Shader.Find("Custom/CaveEntranceVeil");
        if (veilShader == null)
        {
            Debug.LogWarning("[CaveAtmosphereBuilder] Custom/CaveEntranceVeil shader henüz derlenmedi, sonraki yenilemede aktif olacaktır.");
            return;
        }

        const string veilMatPath = CaveMaterialsFolder + "/Mat_CaveEntranceVeil.mat";
        Material veilMat = AssetDatabase.LoadAssetAtPath<Material>(veilMatPath);
        if (veilMat == null)
        {
            veilMat = new Material(veilShader) { name = "Mat_CaveEntranceVeil" };
            AssetDatabase.CreateAsset(veilMat, veilMatPath);
        }
        else if (veilMat.shader != veilShader)
        {
            veilMat.shader = veilShader;
        }

        Texture2D noiseTex = AssetDatabase.LoadAssetAtPath<Texture2D>(SharedMacroNoisePath);
        if (noiseTex != null && veilMat.HasProperty("_NoiseTex")) veilMat.SetTexture("_NoiseTex", noiseTex);
        if (veilMat.HasProperty("_VeilColor")) veilMat.SetColor("_VeilColor", new Color(0.030f, 0.060f, 0.086f, 1f));
        if (veilMat.HasProperty("_DeepColor")) veilMat.SetColor("_DeepColor", new Color(0.012f, 0.024f, 0.038f, 1f));
        // 14 whisper-thin overlapping slices (~0.24 max, ramped from 0.08 near mouth -> 0.24 deep throat!)
        // Combined exterior opacity ~97% with ZERO detectable individual layers as you swim through!
        if (veilMat.HasProperty("_MaxOpacity")) veilMat.SetFloat("_MaxOpacity", 0.24f);
        if (veilMat.HasProperty("_FadeNearDist")) veilMat.SetFloat("_FadeNearDist", 4.5f);
        if (veilMat.HasProperty("_FadeFarDist")) veilMat.SetFloat("_FadeFarDist", 25.0f);
        if (veilMat.HasProperty("_EdgeSoftness")) veilMat.SetFloat("_EdgeSoftness", 0.38f);
        if (veilMat.HasProperty("_DriftSpeed")) veilMat.SetFloat("_DriftSpeed", 0.028f);
        if (veilMat.HasProperty("_MouthStartX")) veilMat.SetFloat("_MouthStartX", 73.5f);
        if (veilMat.HasProperty("_MouthFullX")) veilMat.SetFloat("_MouthFullX", 92.0f);
        veilMat.enableInstancing = true;
        EditorUtility.SetDirty(veilMat);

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
        // Rebuild dedicated CaveAtmosphereProfile cleanly so values stay exact
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(CaveVolumeProfilePath) != null)
        {
            AssetDatabase.DeleteAsset(CaveVolumeProfilePath);
        }

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, CaveVolumeProfilePath);

        // Rich, anti-blowout Bloom halo around warm amber lanterns & luminous cyan/gold crystals!
        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 0.94f;
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 0.39f;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = 0.70f;
        bloom.clamp.overrideState = true;
        bloom.clamp.value = 2.6f;
        AssetDatabase.AddObjectToAsset(bloom, profile);

        // Balanced moody cavern exposure + subtle cool misty slate tint (harmonized with underwater!)
        var colorAdj = profile.Add<ColorAdjustments>(true);
        colorAdj.postExposure.overrideState = true;
        colorAdj.postExposure.value = -0.14f;
        colorAdj.contrast.overrideState = true;
        colorAdj.contrast.value = 9f;
        colorAdj.colorFilter.overrideState = true;
        colorAdj.colorFilter.value = new Color(0.90f, 0.96f, 1.00f, 1f);
        colorAdj.saturation.overrideState = true;
        colorAdj.saturation.value = 4f;
        AssetDatabase.AddObjectToAsset(colorAdj, profile);

        var smh = profile.Add<ShadowsMidtonesHighlights>(true);
        smh.shadows.overrideState = true;
        smh.shadows.value = new Vector4(0.92f, 1.00f, 1.12f, 0.0f); // atmospheric cool slate-blue shadows!
        smh.midtones.overrideState = true;
        smh.midtones.value = new Vector4(0.97f, 0.99f, 1.02f, 0.0f);
        AssetDatabase.AddObjectToAsset(smh, profile);

        var lgg = profile.Add<LiftGammaGain>(true);
        lgg.lift.overrideState = true;
        lgg.lift.value = new Vector4(0.008f, 0.017f, 0.028f, 0.0f); // gentle cool dark-floor lift -> readable misty mood!
        AssetDatabase.AddObjectToAsset(lgg, profile);

        var vig = profile.Add<Vignette>(true);
        vig.color.overrideState = true;
        vig.color.value = new Color(0.02f, 0.05f, 0.08f, 1f);
        vig.intensity.overrideState = true;
        vig.intensity.value = 0.20f;
        vig.smoothness.overrideState = true;
        vig.smoothness.value = 0.55f;
        AssetDatabase.AddObjectToAsset(vig, profile);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        // Shifted Cathedral Hall Local Volume (Edit Mode preview strictly OUTSIDE fence X >= 121.5;
        // in Play Mode CaveAtmosphereFogZone drives the silky 31.5m eye-adaptation transition at priority 10f!)
        var hallVolObj = new GameObject("Cave_Local_Volume_Hall");
        hallVolObj.transform.SetParent(trigRoot, false);
        hallVolObj.transform.position = new Vector3(146.0f, 9.0f, -11.0f);

        var hallBox = hallVolObj.AddComponent<BoxCollider>();
        hallBox.isTrigger = true;
        hallBox.size = new Vector3(49.0f, 19.0f, 64.0f);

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
