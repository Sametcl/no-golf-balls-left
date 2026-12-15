using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using GolfPrototype;

/// <summary>
/// Builds the complete Rotating Stone Throne Secret-Wall Reveal + Realistic Double-Walled Micro-Beveled
/// Cube Glass Showcase system (Custom/RealisticCubeGlass_URP, ReflectionProbe, DomeFogParticles, GoldenBall,
/// ThroneWallReveal &amp; CubeShowcaseController) and saves reusable CubeGlassShowcase.prefab!
/// </summary>
public static class CubeGlassShowcaseBuilder
{
    public const string ShowcaseMeshesFolder = "Assets/Models/Cave/Showcase";
    public const string ShowcaseMatsFolder   = "Assets/Materials/Cave/Showcase";
    public const string CubePrefabPath       = "Assets/Prefabs/Cave/CubeGlassShowcase.prefab";

    private const string GolfBallFbxPath    = "Assets/Models/GolfBall/GolfBallLowPoly.fbx";
    private const string GolfBallNormalPath = "Assets/Models/GolfBall/Textures/NormalGolf.png";
    private const string StoneNormalPath    = "Assets/RockAndStoneMaterialPack/Textures/Stone_05/T_Stone_05_N.png";

    [MenuItem("Golf Prototype/Spawn Cube Glass Showcase At Origin")]
    public static void SpawnCubeShowcaseAtOrigin()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[CubeGlassShowcaseBuilder] Play Mode aktifken sahne düzenlenemez.");
            return;
        }
        GameObject prefab = BuildOrUpdateCubeShowcasePrefab();
        var existing = GameObject.Find("CubeGlassShowcase");
        if (existing != null) Object.DestroyImmediate(existing);

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        inst.name = "CubeGlassShowcase";
        inst.transform.position   = Vector3.zero;
        inst.transform.rotation   = Quaternion.identity;
        inst.transform.localScale = Vector3.one;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Selection.activeGameObject = inst;
    }

    /// <summary>
    /// Wraps the Stone Throne inside RotatingThronePivot (centered on the throne's vertical Y-axis),
    /// adds a seamless cave-rock secret back-wall facade, mounts CubeGlassShowcase + ReflectionProbe
    /// cleanly on the throne's seat (Oturak), and wires ThroneWallReveal <-> CubeShowcaseController!
    /// </summary>
    public static GameObject BuildRotatingThroneWithCubeShowcase(
        GameObject thronePrefab,
        Material caveRockMat,
        Transform propsRoot,
        Vector3 throneWorldPos,
        Quaternion frontFacingRot,
        float throneScale,
        StaticEditorFlags propFlags)
    {
        // 0) STATIC CAVERN ROCK ALCOVE SURROUND (Throne_WallAlcoveSurround)
        //    Seamlessly seals BOTH flanks into the existing cave walls, spans ALL THE WAY UP to the ceiling
        //    (+10m) and encloses the deep hidden back chamber (Z = -3.8m) so while rotated 180 deg, the entire
        //    throne, steps & glass cube are 100% embedded INSIDE solid cavern rock with ZERO gaps or peeking!
        Mesh alcoveMesh = SaveOrUpdateMeshAsset(
            $"{ShowcaseMeshesFolder}/Mesh_Throne_WallAlcoveSurround.asset",
            CreateCavernWallAlcoveSurroundMesh());
        var alcoveObj = new GameObject("Throne_WallAlcoveSurround");
        alcoveObj.transform.SetParent(propsRoot, false);
        alcoveObj.transform.position   = throneWorldPos;
        alcoveObj.transform.rotation   = frontFacingRot;
        alcoveObj.transform.localScale = Vector3.one;
        alcoveObj.layer = 10;
        var alMf = alcoveObj.AddComponent<MeshFilter>();
        alMf.sharedMesh = alcoveMesh;
        var alMr = alcoveObj.AddComponent<MeshRenderer>();
        if (caveRockMat != null) alMr.sharedMaterial = caveRockMat;
        alMr.shadowCastingMode = ShadowCastingMode.On;
        alMr.receiveShadows = true;
        var alMc = alcoveObj.AddComponent<MeshCollider>();
        alMc.sharedMesh = alcoveMesh;

        // 1) RotatingThronePivot centered cleanly on the Stone Throne's vertical Y-axis!
        //    Note: Pivot itself is dynamic (NOT BatchingStatic!) so 180° -> 0° rotation works smoothly at runtime!
        var pivotObj = new GameObject("RotatingThronePivot");
        pivotObj.transform.SetParent(propsRoot, false);
        pivotObj.transform.position   = throneWorldPos;
        pivotObj.transform.rotation   = frontFacingRot; // Target 0 deg revealed front orientation!
        pivotObj.transform.localScale = Vector3.one;

        // 2) Instantiate Stone Throne & circular dais symmetrically centered on pivot (local Z = -0.55m ->
        //    back arch at Z = -1.85m, front step lip at Z = +1.98m -> rotates cleanly inside alcove pocket!)
        var throneInst = (GameObject)PrefabUtility.InstantiatePrefab(thronePrefab, pivotObj.transform);
        throneInst.name = "Prop_StoneThrone_Shrine";
        throneInst.transform.localPosition = new Vector3(0f, 0f, -0.55f);
        throneInst.transform.localRotation = Quaternion.identity;
        throneInst.transform.localScale    = Vector3.one * throneScale;
        GameObjectUtility.SetStaticEditorFlags(throneInst, 0);

        // 3) Sculpted Cave-Rock Secret Back-Wall Slab mounted flush behind the throne arch (local Z = -1.85m):
        //    When RotatingThronePivot starts rotated 180 deg, this curved rock wall sits DEAD-FLUSH at
        //    local Z = +1.85m inside Throne_WallAlcoveSurround's opening -> 100% seamless natural cave wall!
        Mesh backWallMesh = SaveOrUpdateMeshAsset(
            $"{ShowcaseMeshesFolder}/Mesh_Throne_SecretBackWall.asset",
            CreateSecretCavernBackWallMesh());
        var backWallObj = new GameObject("Throne_SecretRockBackWall");
        backWallObj.transform.SetParent(pivotObj.transform, false);
        backWallObj.transform.localPosition = new Vector3(0f, 0f, -1.78f);
        backWallObj.transform.localRotation = Quaternion.identity;
        backWallObj.transform.localScale    = Vector3.one;
        backWallObj.layer = 10;
        var bwMf = backWallObj.AddComponent<MeshFilter>();
        bwMf.sharedMesh = backWallMesh;
        var bwMr = backWallObj.AddComponent<MeshRenderer>();
        if (caveRockMat != null) bwMr.sharedMaterial = caveRockMat;
        bwMr.shadowCastingMode = ShadowCastingMode.On;
        bwMr.receiveShadows = true;
        var bwMc = backWallObj.AddComponent<MeshCollider>();
        bwMc.sharedMesh = backWallMesh;

        // 4) Build & Mount CubeGlassShowcase cleanly on the Stone Throne's carved seat (Oturak)!
        GameObject cubePrefab = BuildOrUpdateCubeShowcasePrefab();
        GameObject showcaseInst = (GameObject)PrefabUtility.InstantiatePrefab(cubePrefab, pivotObj.transform);
        showcaseInst.name = "CubeGlassShowcase";
        Vector3 seatWorld = throneInst.transform.TransformPoint(new Vector3(0.0f, 1.364f, -0.325f));
        showcaseInst.transform.position   = seatWorld;
        showcaseInst.transform.rotation   = frontFacingRot;
        showcaseInst.transform.localScale = Vector3.one;

        var showcaseCtrl = showcaseInst.GetComponent<CubeShowcaseController>();
        var probe        = showcaseInst.GetComponentInChildren<ReflectionProbe>(true);

        // 5) Attach & Auto-Wire ThroneWallReveal on RotatingThronePivot!
        var reveal = pivotObj.AddComponent<ThroneWallReveal>();
        reveal.rotatingPivot           = pivotObj.transform;
        reveal.showcaseController      = showcaseCtrl;
        reveal.showcaseReflectionProbe = probe;
        reveal.startHiddenRotated180   = true;
        reveal.hiddenAngleOffset       = 180f;
        reveal.revealDuration          = 3.8f;

        return pivotObj;
    }

    public static GameObject BuildOrUpdateCubeShowcasePrefab()
    {
        EnsureFolder("Assets", "Models");
        EnsureFolder("Assets/Models", "Cave");
        EnsureFolder("Assets/Models/Cave", "Showcase");
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "Cave");
        EnsureFolder("Assets/Materials/Cave", "Showcase");
        EnsureFolder("Assets", "Prefabs");
        EnsureFolder("Assets/Prefabs", "Cave");

        // 1) Persistent procedural low-poly + realistic beveled glass meshes
        Mesh baseMesh = SaveOrUpdateMeshAsset($"{ShowcaseMeshesFolder}/Mesh_Showcase_SquareBase.asset", CreateSquareShowcaseBaseMesh());
        Mesh teeMesh  = SaveOrUpdateMeshAsset($"{ShowcaseMeshesFolder}/Mesh_Showcase_GolfTee.asset", CreateLowPolyGolfTeeMesh());
        Mesh cubeMesh = SaveOrUpdateMeshAsset($"{ShowcaseMeshesFolder}/Mesh_Showcase_CubeGlassDome.asset", CreateDoubleWalledBeveledCubeGlassMesh());
        Mesh ballMesh = LoadDimpledGolfBallMesh();

        // 2) URP Materials
        Material baseMat  = CreateOrUpdateSquareBaseMaterial();
        Material teeMat   = CreateOrUpdateGolfTeeMaterial();
        Material goldMat  = CreateOrUpdateGoldenBallMaterial();
        Material glassMat = CreateOrUpdateRealisticCubeGlassMaterial();
        Material fogMat   = CreateOrUpdateDomeFogMaterial();

        // 3) Assemble clean CubeGlassShowcase prefab root at (0, 0, 0)
        var root = new GameObject("CubeGlassShowcase");
        root.transform.position   = Vector3.zero;
        root.transform.rotation   = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        // 3a) ShowcaseBase (dark carved stone & subtle metallic square frame matching throne stone!)
        var baseObj = new GameObject("ShowcaseBase");
        baseObj.transform.SetParent(root.transform, false);
        baseObj.transform.localPosition = Vector3.zero;
        baseObj.layer = 10;
        var bMf = baseObj.AddComponent<MeshFilter>();
        bMf.sharedMesh = baseMesh;
        var bMr = baseObj.AddComponent<MeshRenderer>();
        bMr.sharedMaterial = baseMat;
        bMr.shadowCastingMode = ShadowCastingMode.On;
        bMr.receiveShadows = true;
        var bMc = baseObj.AddComponent<MeshCollider>();
        bMc.sharedMesh = baseMesh;

        // 3b) GolfTee (centered on square base, cupped brass/ivory low-poly tee!)
        var teeObj = new GameObject("GolfTee");
        teeObj.transform.SetParent(root.transform, false);
        teeObj.transform.localPosition = new Vector3(0f, 0.098f, 0f);
        var tMf = teeObj.AddComponent<MeshFilter>();
        tMf.sharedMesh = teeMesh;
        var tMr = teeObj.AddComponent<MeshRenderer>();
        tMr.sharedMaterial = teeMat;
        tMr.shadowCastingMode = ShadowCastingMode.On;
        tMr.receiveShadows = true;

        // 3c) GoldenBall (dimpled GolfBallLowPoly, Metallic=1.0, Smoothness=0.85, SphereCollider OFF initially!)
        var ballObj = new GameObject("GoldenBall");
        ballObj.transform.SetParent(root.transform, false);
        const float targetBallDiam = 0.175f;
        float srcDiam = (ballMesh != null && ballMesh.bounds.size.y > 0.0001f) ? ballMesh.bounds.size.y : 1.0f;
        float ballScale = targetBallDiam / srcDiam;
        float ballCenterY = 0.098f + 0.175f + (targetBallDiam * 0.46f);
        ballObj.transform.localPosition = new Vector3(0f, ballCenterY, 0f);
        ballObj.transform.localScale    = Vector3.one * ballScale;
        var ballMf = ballObj.AddComponent<MeshFilter>();
        ballMf.sharedMesh = ballMesh;
        var ballMr = ballObj.AddComponent<MeshRenderer>();
        ballMr.sharedMaterial = goldMat;
        ballMr.shadowCastingMode = ShadowCastingMode.On;
        ballMr.receiveShadows = true;
        var ballCol = ballObj.AddComponent<SphereCollider>();
        ballCol.center  = ballMesh != null ? ballMesh.bounds.center : Vector3.zero;
        ballCol.radius  = 0.145f / Mathf.Max(0.001f, ballScale);
        ballCol.enabled = false;

        // 3d) CubeGlassDome (hero 0.57m double-walled micro-beveled open-bottom realistic glass cube + BoxCollider!)
        var cubeObj = new GameObject("CubeGlassDome");
        cubeObj.transform.SetParent(root.transform, false);
        cubeObj.transform.localPosition = new Vector3(0f, 0.096f, 0f);
        var cMf = cubeObj.AddComponent<MeshFilter>();
        cMf.sharedMesh = cubeMesh;
        var cMr = cubeObj.AddComponent<MeshRenderer>();
        cMr.sharedMaterial = glassMat;
        cMr.shadowCastingMode = ShadowCastingMode.Off;
        cMr.receiveShadows = false;
        var cubeCol = cubeObj.AddComponent<BoxCollider>();
        cubeCol.center  = new Vector3(0f, 0.29f, 0f);
        cubeCol.size    = new Vector3(0.58f, 0.59f, 0.58f);
        cubeCol.enabled = true;

        // 3e) DomeFogParticles (dense soft swirling fog filling the cube interior and concealing GoldenBall!)
        ParticleSystem fogPs = CreateCubeFogParticles(root.transform, fogMat);

        // 3f) GoldenBallLight (warm golden Point Light — fades on smoothly when showcase opens!)
        var lightObj = new GameObject("GoldenBallLight");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, ballCenterY + 0.10f, 0f);
        var goldLight = lightObj.AddComponent<Light>();
        goldLight.type      = LightType.Point;
        goldLight.color     = new Color(1.00f, 0.80f, 0.26f);
        goldLight.intensity = 0f;
        goldLight.range     = 6.0f;
        goldLight.shadows   = LightShadows.None;
        goldLight.enabled   = false;

        // 3g) ShowcaseReflectionProbe (On-Demand Realtime ReflectionProbe right at cube center!)
        //     Captures blue crystals, cave mist & lanterns with nearClip=0.42m so glass never self-occludes!
        var probeObj = new GameObject("ShowcaseReflectionProbe");
        probeObj.transform.SetParent(root.transform, false);
        probeObj.transform.localPosition = new Vector3(0f, 0.36f, 0f);
        var probe = probeObj.AddComponent<ReflectionProbe>();
        probe.mode            = ReflectionProbeMode.Realtime;
        probe.refreshMode     = ReflectionProbeRefreshMode.ViaScripting;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        probe.resolution      = 256;
        probe.hdr             = true;
        probe.boxProjection   = true;
        probe.size            = new Vector3(14f, 10f, 14f);
        probe.nearClipPlane   = 0.48f;
        probe.farClipPlane    = 55f;
        probe.intensity       = 1.45f;
        probe.clearFlags      = ReflectionProbeClearFlags.SolidColor;
        probe.backgroundColor = new Color(0.04f, 0.11f, 0.17f, 1f);

        // 3h) Auto-Wire CubeShowcaseController on CubeGlassShowcase root!
        var ctrl = root.AddComponent<CubeShowcaseController>();
        ctrl.cubeGlassDome            = cubeObj.transform;
        ctrl.cubeGlassCollider        = cubeCol;
        ctrl.domeFogParticles         = fogPs;
        ctrl.goldenBall               = ballObj;
        ctrl.goldenBallCollider       = ballCol;
        ctrl.goldenBallLight          = goldLight;
        ctrl.showcaseReflectionProbe  = probe;
        ctrl.domeRiseHeight           = 1.30f;
        ctrl.domeRiseForwardClearance = 0.16f;
        ctrl.domeRiseDuration         = 1.80f;
        ctrl.fogDisperseDuration      = 1.80f;
        ctrl.ballUnlockDelay          = 1.20f;
        ctrl.targetGoldLightIntensity = 7.5f;
        ctrl.interactRange            = 4.8f;
        ctrl.goldenBallCoinBonus      = 500;

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, CubePrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        return savedPrefab;
    }

    // =========================================================================
    // ULTRA-DENSE SWIRLING CUBE INTERIOR FOG PARTICLE SYSTEM (100% Conceals Golden Ball!)
    // =========================================================================
    private static ParticleSystem CreateCubeFogParticles(Transform root, Material fogMat)
    {
        var fogObj = new GameObject("DomeFogParticles");
        fogObj.transform.SetParent(root, false);
        fogObj.transform.localPosition = new Vector3(0f, 0.37f, 0f);

        var ps = fogObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop            = true;
        main.prewarm         = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startLifetime   = new ParticleSystem.MinMaxCurve(2.6f, 3.8f);
        main.startSpeed      = new ParticleSystem.MinMaxCurve(0.01f, 0.028f);
        main.startSize       = new ParticleSystem.MinMaxCurve(0.35f, 0.49f);
        main.startRotation   = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        // Plush luminous cool-pearl mist densely filling the entire cube interior -> 0% GoldenBall bleed-through!
        main.startColor      = new ParticleSystem.MinMaxGradient(
            new Color(0.72f, 0.89f, 0.96f, 0.96f),
            new Color(0.90f, 0.97f, 1.00f, 1.00f));
        main.gravityModifier = 0f;
        main.maxParticles    = 165;

        var em = ps.emission;
        em.enabled      = true;
        em.rateOverTime = 66f;

        // Dense swirling box emitter packed cleanly inside inner glass cube walls (half = 0.27m)
        var sh = ps.shape;
        sh.enabled   = true;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale     = new Vector3(0.30f, 0.33f, 0.30f);

        var vel = ps.velocityOverLifetime;
        vel.enabled  = true;
        vel.space    = ParticleSystemSimulationSpace.Local;
        vel.orbitalY = new ParticleSystem.MinMaxCurve(0.70f);
        vel.radial   = new ParticleSystem.MinMaxCurve(-0.025f);

        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[]
            {
                new GradientAlphaKey(0.0f, 0.00f),
                new GradientAlphaKey(1.0f, 0.16f),
                new GradientAlphaKey(1.0f, 0.82f),
                new GradientAlphaKey(0.0f, 1.00f)
            });
        colLife.color = grad;

        var rotLife = ps.rotationOverLifetime;
        rotLife.enabled = true;
        rotLife.z       = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

        var noise = ps.noise;
        noise.enabled     = true;
        noise.strength    = 0.032f;
        noise.frequency   = 1.25f;
        noise.scrollSpeed = 0.35f;

        var rend = fogObj.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial    = fogMat;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rend.receiveShadows    = false;
        rend.renderMode        = ParticleSystemRenderMode.Billboard;
        rend.sortMode          = ParticleSystemSortMode.Distance;

        return ps;
    }

    // =========================================================================
    // TRUE DOUBLE-WALLED MICRO-BEVELED OPEN-BOTTOM CUBE GLASS MESH
    //   - Outer shell (halfW=0.25m, H=0.52m, micro-bevel=0.014m on all 8 edges + 4 top corners!)
    //   - Inner shell (halfW=0.238m, H=0.508m, shell thickness=0.012m, inward-facing normals!)
    //   - Solid beveled bottom rim lip connecting outer <-> inner wall (glowing edge thickness!)
    //   - Vertex Color R = 1.0 on all beveled edges & rim thickness -> ice-cyan/sea-green glass edge highlight!
    // =========================================================================
    private static Mesh CreateDoubleWalledBeveledCubeGlassMesh()
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var cols  = new List<Color>();
        var uvs   = new List<Vector2>();
        var tris  = new List<int>();

        void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, float edgeR, bool flip)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            norms.Add(flip ? -na : na); norms.Add(flip ? -nb : nb);
            norms.Add(flip ? -nc : nc); norms.Add(flip ? -nd : nd);
            Color vc = new Color(edgeR, edgeR, edgeR, 1f);
            cols.Add(vc); cols.Add(vc); cols.Add(vc); cols.Add(vc);
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(0, 1));
            uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0));
            if (!flip)
            {
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }
            else
            {
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            }
        }

        void AddTri(Vector3 a, Vector3 b, Vector3 c, Vector3 n, float edgeR, bool flip)
        {
            int i = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            Vector3 nf = flip ? -n : n;
            norms.Add(nf); norms.Add(nf); norms.Add(nf);
            Color vc = new Color(edgeR, edgeR, edgeR, 1f);
            cols.Add(vc); cols.Add(vc); cols.Add(vc);
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(0.5f, 1f)); uvs.Add(new Vector2(1f, 0f));
            if (!flip) { tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); }
            else       { tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); }
        }

        void BuildBeveledOpenBox(float w, float h, float b, bool inward)
        {
            float wb = w - b;
            float hb = h - b;
            float s2 = 0.70710678f;
            float s3 = 0.57735027f;

            // 1) 4 Flat Glass Side Panes (edgeR = 0.0 -> crystal clear pane centers!)
            // +Z Front
            AddQuad(new Vector3( wb, 0,  w), new Vector3( wb, hb,  w), new Vector3(-wb, hb,  w), new Vector3(-wb, 0,  w),
                    Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward, 0f, inward);
            // -Z Back
            AddQuad(new Vector3(-wb, 0, -w), new Vector3(-wb, hb, -w), new Vector3( wb, hb, -w), new Vector3( wb, 0, -w),
                    Vector3.back, Vector3.back, Vector3.back, Vector3.back, 0f, inward);
            // +X Right
            AddQuad(new Vector3( w, 0, -wb), new Vector3( w, hb, -wb), new Vector3( w, hb,  wb), new Vector3( w, 0,  wb),
                    Vector3.right, Vector3.right, Vector3.right, Vector3.right, 0f, inward);
            // -X Left
            AddQuad(new Vector3(-w, 0,  wb), new Vector3(-w, hb,  wb), new Vector3(-w, hb, -wb), new Vector3(-w, 0, -wb),
                    Vector3.left, Vector3.left, Vector3.left, Vector3.left, 0f, inward);

            // 2) Flat Top Glass Pane (edgeR = 0.0)
            AddQuad(new Vector3(-wb, h, -wb), new Vector3(-wb, h,  wb), new Vector3( wb, h,  wb), new Vector3( wb, h, -wb),
                    Vector3.up, Vector3.up, Vector3.up, Vector3.up, 0f, inward);

            // 3) 4 Crisp Micro-Beveled Vertical Corner Strips (edgeR = 1.0 -> optical glass thickness highlight!)
            // (+X, +Z)
            Vector3 nPP = new Vector3( s2, 0,  s2);
            AddQuad(new Vector3( w, 0,  wb), new Vector3( w, hb,  wb), new Vector3( wb, hb,  w), new Vector3( wb, 0,  w),
                    nPP, nPP, nPP, nPP, 1f, inward);
            // (-X, +Z)
            Vector3 nNP = new Vector3(-s2, 0,  s2);
            AddQuad(new Vector3(-wb, 0,  w), new Vector3(-wb, hb,  w), new Vector3(-w, hb,  wb), new Vector3(-w, 0,  wb),
                    nNP, nNP, nNP, nNP, 1f, inward);
            // (-X, -Z)
            Vector3 nNN = new Vector3(-s2, 0, -s2);
            AddQuad(new Vector3(-w, 0, -wb), new Vector3(-w, hb, -wb), new Vector3(-wb, hb, -w), new Vector3(-wb, 0, -w),
                    nNN, nNN, nNN, nNN, 1f, inward);
            // (+X, -Z)
            Vector3 nPN = new Vector3( s2, 0, -s2);
            AddQuad(new Vector3( wb, 0, -w), new Vector3( wb, hb, -w), new Vector3( w, hb, -wb), new Vector3( w, 0, -wb),
                    nPN, nPN, nPN, nPN, 1f, inward);

            // 4) 4 Crisp Micro-Beveled Top Edge Strips (edgeR = 1.0)
            Vector3 nTF = new Vector3(0,  s2,  s2);
            AddQuad(new Vector3( wb, hb,  w), new Vector3( wb, h,  wb), new Vector3(-wb, h,  wb), new Vector3(-wb, hb,  w),
                    nTF, nTF, nTF, nTF, 1f, inward);
            Vector3 nTB = new Vector3(0,  s2, -s2);
            AddQuad(new Vector3(-wb, hb, -w), new Vector3(-wb, h, -wb), new Vector3( wb, h, -wb), new Vector3( wb, hb, -w),
                    nTB, nTB, nTB, nTB, 1f, inward);
            Vector3 nTR = new Vector3( s2, s2, 0);
            AddQuad(new Vector3( w, hb, -wb), new Vector3( wb, h, -wb), new Vector3( wb, h,  wb), new Vector3( w, hb,  wb),
                    nTR, nTR, nTR, nTR, 1f, inward);
            Vector3 nTL = new Vector3(-s2, s2, 0);
            AddQuad(new Vector3(-w, hb,  wb), new Vector3(-wb, h,  wb), new Vector3(-wb, h, -wb), new Vector3(-w, hb, -wb),
                    nTL, nTL, nTL, nTL, 1f, inward);

            // 5) 4 Upper Corner Bevel Triangles (edgeR = 1.0)
            AddTri(new Vector3( w, hb,  wb), new Vector3( wb, h,  wb), new Vector3( wb, hb,  w), new Vector3( s3, s3,  s3), 1f, inward);
            AddTri(new Vector3(-wb, hb,  w), new Vector3(-wb, h,  wb), new Vector3(-w, hb,  wb), new Vector3(-s3, s3,  s3), 1f, inward);
            AddTri(new Vector3(-w, hb, -wb), new Vector3(-wb, h, -wb), new Vector3(-wb, hb, -w), new Vector3(-s3, s3, -s3), 1f, inward);
            AddTri(new Vector3( wb, hb, -w), new Vector3( wb, h, -wb), new Vector3( w, hb, -wb), new Vector3( s3, s3, -s3), 1f, inward);
        }

        const float outerW = 0.285f;
        const float outerH = 0.580f;
        const float outerB = 0.017f;
        const float wallT  = 0.015f;
        const float innerW = outerW - wallT;
        const float innerH = outerH - wallT;
        const float innerB = 0.010f;

        // Build inner shell FIRST (drawn first in transparent pass), then outer shell + bottom rim thickness lip!
        BuildBeveledOpenBox(innerW, innerH, innerB, inward: true);
        BuildBeveledOpenBox(outerW, outerH, outerB, inward: false);

        // Bottom solid glass rim thickness ring (Y = 0, facing -Y, edgeR = 1.0 -> gleaming edge when suspended aloft!)
        Vector2[] outRing =
        {
            new Vector2( outerW - outerB,  outerW),
            new Vector2(-outerW + outerB,  outerW),
            new Vector2(-outerW,           outerW - outerB),
            new Vector2(-outerW,          -outerW + outerB),
            new Vector2(-outerW + outerB, -outerW),
            new Vector2( outerW - outerB, -outerW),
            new Vector2( outerW,          -outerW + outerB),
            new Vector2( outerW,           outerW - outerB),
        };
        Vector2[] inRing =
        {
            new Vector2( innerW - innerB,  innerW),
            new Vector2(-innerW + innerB,  innerW),
            new Vector2(-innerW,           innerW - innerB),
            new Vector2(-innerW,          -innerW + innerB),
            new Vector2(-innerW + innerB, -innerW),
            new Vector2( innerW - innerB, -innerW),
            new Vector2( innerW,          -innerW + innerB),
            new Vector2( innerW,           innerW - innerB),
        };
        for (int k = 0; k < 8; k++)
        {
            int kn = (k + 1) % 8;
            Vector3 o0 = new Vector3(outRing[k].x,  0f, outRing[k].y);
            Vector3 o1 = new Vector3(outRing[kn].x, 0f, outRing[kn].y);
            Vector3 i0 = new Vector3(inRing[k].x,   0f, inRing[k].y);
            Vector3 i1 = new Vector3(inRing[kn].x,  0f, inRing[kn].y);
            AddQuad(o0, o1, i1, i0, Vector3.down, Vector3.down, Vector3.down, Vector3.down, 1f, flip: false);
        }

        var mesh = new Mesh { name = "Mesh_Showcase_CubeGlassDome" };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetColors(cols);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // =========================================================================
    // BEVELED SQUARE DARK STONE/METALLIC SHOWCASE BASE FRAME (0.58m x 0.58m x 0.105m)
    // =========================================================================
    private static Mesh CreateSquareShowcaseBaseMesh()
    {
        var verts = new List<Vector3>();
        var uvs   = new List<Vector2>();
        var tris  = new List<int>();

        // 8-point chamfered octagon-square cross section stepped cleanly from foot -> recessed cube groove (0.66m wide!)
        var layers = new (float w, float c, float y)[]
        {
            (0.000f, 0.000f, 0.000f),
            (0.330f, 0.030f, 0.000f), // bottom foot
            (0.330f, 0.030f, 0.026f), // plinth foot lip
            (0.312f, 0.026f, 0.042f), // chamfer step
            (0.312f, 0.026f, 0.088f), // main square molding
            (0.298f, 0.022f, 0.105f), // top outer bevel
            (0.286f, 0.018f, 0.105f), // outer cube seating rim
            (0.278f, 0.015f, 0.096f), // subtle inner cube groove
            (0.000f, 0.000f, 0.098f), // center deck for GolfTee
        };

        Vector2[] MakeOctSquare(float w, float c)
        {
            if (w <= 0.0001f)
            {
                var z = new Vector2[8];
                return z;
            }
            float wb = w - c;
            return new[]
            {
                new Vector2( wb,  w), new Vector2(-wb,  w),
                new Vector2(-w,  wb), new Vector2(-w, -wb),
                new Vector2(-wb, -w), new Vector2( wb, -w),
                new Vector2( w, -wb), new Vector2( w,  wb),
            };
        }

        for (int r = 0; r < layers.Length - 1; r++)
        {
            var ring0 = MakeOctSquare(layers[r].w, layers[r].c);
            var ring1 = MakeOctSquare(layers[r + 1].w, layers[r + 1].c);
            float y0 = layers[r].y;
            float y1 = layers[r + 1].y;
            float v0 = r / (float)(layers.Length - 1);
            float v1 = (r + 1) / (float)(layers.Length - 1);

            for (int s = 0; s < 8; s++)
            {
                int sn = (s + 1) % 8;
                Vector3 p00 = new Vector3(ring0[s].x,  y0, ring0[s].y);
                Vector3 p01 = new Vector3(ring0[sn].x, y0, ring0[sn].y);
                Vector3 p10 = new Vector3(ring1[s].x,  y1, ring1[s].y);
                Vector3 p11 = new Vector3(ring1[sn].x, y1, ring1[sn].y);

                int idx = verts.Count;
                verts.Add(p00); verts.Add(p01); verts.Add(p11); verts.Add(p10);
                uvs.Add(new Vector2(s / 8f, v0)); uvs.Add(new Vector2((s + 1) / 8f, v0));
                uvs.Add(new Vector2((s + 1) / 8f, v1)); uvs.Add(new Vector2(s / 8f, v1));

                // Ring winds CCW in XZ (+Z -> -X -> -Z -> +X) so (p00, p11, p01) points strictly OUTWARD!
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
            }
        }

        var mesh = new Mesh { name = "Mesh_Showcase_SquareBase" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    // =========================================================================
    // SMOOTH ORGANIC ARCHED CAVERN GROTTO SURROUND (ZERO 90-deg boxy corners!)
    //   - Single continuous welded polar-vaulted mesh (30 angular arch segments x 13 depth rings):
    //     * Rings 0..3 : Wide sculpted rock wall flaring smoothly into Cave_Shell walls & ceiling (+10m)!
    //     * Rings 3..7 : Plush 0.78m rounded organic rock archway lip (no sharp edges anywhere!)
    //     * Rings 7..10: Smooth arched cavern vault framing the Stone Throne (+1.0m headroom above arch!)
    //     * Rings 10..12: Curved rear cavern rock dome enclosing the hidden 180-deg chamber seamlessly!
    //   - Shared welded vertices + organic rock relief + World-Space Mat_Cave_Rock -> 100% natural grotto!
    // =========================================================================
    private static Mesh CreateCavernWallAlcoveSurroundMesh()
    {
        const int nSeg = 30;
        const float archHalfW = 4.18f;
        const float springY   = 1.45f;
        const float archRise  = 3.25f; // Arch crown at Y = 4.70m (~1.05m natural vaulted clearance over throne!)
        const float floorDipY = -0.80f;

        // Evaluate base arched opening point (x0, y0) & outward radial unit direction (nx, ny) around arch!
        // t in [0..1]: 0 = right foot buried under floor, 0.14 = right spring, 0.50 = top crown, 0.86 = left spring, 1 = left foot
        Vector2 EvalArchBase(float t, out Vector2 outDir)
        {
            const float footSpan = 0.14f;
            if (t < footSpan)
            {
                float u = t / footSpan;
                outDir = Vector2.right;
                return new Vector2(archHalfW, Mathf.Lerp(floorDipY, springY, u));
            }
            if (t > 1f - footSpan)
            {
                float u = (t - (1f - footSpan)) / footSpan;
                outDir = Vector2.left;
                return new Vector2(-archHalfW, Mathf.Lerp(springY, floorDipY, u));
            }
            float a = ((t - footSpan) / (1f - 2f * footSpan)) * Mathf.PI; // 0 (right) -> pi/2 (top) -> pi (left)
            float ca = Mathf.Cos(a);
            float sa = Mathf.Sin(a);
            // Smooth elliptical arch matching the circular Stone Throne silhouette
            Vector2 p = new Vector2(ca * archHalfW, springY + sa * archRise);
            outDir = new Vector2(ca / archHalfW, sa / archRise).normalized;
            return p;
        }

        // Cross-section rings from outer cave wall skirt -> rounded 0.78m rock roll lip -> inner vault -> rear dome apex
        // (expandOut = radial offset outside arch, scaleIn = inward scale for rear dome closure, z = depth along pivot Z)
        var ringSpecs = new (float expandOut, float scaleIn, float z, float cragAmp)[]
        {
            ( 5.80f, 1.00f,  0.40f, 0.36f), // 0: Deep outer skirt buried smoothly into Cave_Shell side walls & ceiling!
            ( 3.60f, 1.00f,  1.25f, 0.32f), // 1: Broad organic cave rock shoulder
            ( 1.90f, 1.00f,  1.78f, 0.26f), // 2: Gently curving outer cavern brow
            ( 0.85f, 1.00f,  1.98f, 0.18f), // 3: Start of smooth rounded rock archway lip!
            ( 0.34f, 1.00f,  1.88f, 0.12f), // 4: Rounded rock chamfer outer roll
            ( 0.08f, 1.00f,  1.62f, 0.09f), // 5: Rounded rock chamfer apex (flush with hidden rock door!)
            ( 0.00f, 1.00f,  1.20f, 0.08f), // 6: Smooth roll into grotto interior
            ( 0.04f, 1.00f,  0.40f, 0.10f), // 7: Vaulted alcove mid-front
            ( 0.10f, 1.00f, -0.80f, 0.12f), // 8: Vaulted alcove center (ample swing clearance for throne!)
            ( 0.08f, 1.00f, -2.05f, 0.14f), // 9: Vaulted alcove rear
            ( 0.00f, 0.86f, -3.05f, 0.14f), // 10: Rear dome shoulder curving inward
            ( 0.00f, 0.48f, -3.65f, 0.10f), // 11: Rear dome inner ring
            ( 0.00f, 0.00f, -3.90f, 0.00f), // 12: Closed rear dome apex
        };

        int nRings = ringSpecs.Length;
        var verts = new List<Vector3>(nRings * (nSeg + 1));
        var uvs   = new List<Vector2>(nRings * (nSeg + 1));
        var tris  = new List<int>((nRings - 1) * nSeg * 6);

        Vector2 domeCenter = new Vector2(0f, 1.80f);

        for (int k = 0; k < nRings; k++)
        {
            var rs = ringSpecs[k];
            float vk = k / (float)(nRings - 1);
            for (int i = 0; i <= nSeg; i++)
            {
                float ti = i / (float)nSeg;
                Vector2 basePt = EvalArchBase(ti, out Vector2 outDir);
                Vector2 pt = basePt + outDir * rs.expandOut;
                if (rs.scaleIn < 0.999f)
                {
                    pt = Vector2.Lerp(domeCenter, pt, rs.scaleIn);
                }

                // Keep outer skirt buried solidly below floor near left/right foot ends so ZERO bottom gap!
                float y = pt.y;
                if (i == 0 || i == nSeg)
                {
                    y = Mathf.Min(y, floorDipY);
                }

                // Multi-frequency smooth organic cavern rock relief (consistent with Cave_Shell!)
                float x = pt.x;
                float z = rs.z;
                if (rs.cragAmp > 0.001f)
                {
                    float n1 = Mathf.Sin(x * 0.72f + y * 0.65f + z * 0.55f);
                    float n2 = Mathf.Cos(x * 1.45f - y * 1.15f + z * 0.95f);
                    float n3 = Mathf.Sin(x * 0.38f - y * 0.82f - z * 0.70f);
                    float radialBump = (0.55f * n1 + 0.30f * n2 + 0.15f * n3) * rs.cragAmp;
                    // Push outward only on inner opening rings (k = 4..9) so rock never encroaches on throne swing!
                    if (k >= 4 && k <= 9) radialBump = Mathf.Abs(radialBump) * 0.75f;
                    x += outDir.x * radialBump;
                    y += outDir.y * radialBump;
                    z += (0.45f * n2 + 0.35f * n3) * rs.cragAmp * 0.85f;
                }

                verts.Add(new Vector3(x, y, z));
                uvs.Add(new Vector2(ti * 4f, vk * 3f));
            }
        }

        int stride = nSeg + 1;
        for (int k = 0; k < nRings - 1; k++)
        {
            for (int i = 0; i < nSeg; i++)
            {
                int a = k * stride + i;
                int b = (k + 1) * stride + i;
                int c = (k + 1) * stride + i + 1;
                int d = k * stride + i + 1;

                // Verified consistent outward/inward-cave winding across outer wall, rounded lip, inner vault & rear dome!
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(a); tris.Add(d); tris.Add(c);
            }
        }

        var mesh = new Mesh { name = "Mesh_Throne_WallAlcoveSurround" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // =========================================================================
    // SEAMLESS ARCHED CAVERN-ROCK SECRET BACK-WALL FACADE (Matches Curved Grotto Arch 100% at 180°!)
    // =========================================================================
    private static Mesh CreateSecretCavernBackWallMesh()
    {
        // Smooth organic arched rock door matching the exact elliptical cavern arch (+0.45m perimeter overlap
        // tucked cleanly behind the rounded rock archway lip -> ZERO gap & ZERO boxy edges when hidden at 180°!)
        const int nx = 14;
        const int ny = 10;
        const float halfW   = 4.55f;
        const float springY = 1.55f;
        const float riseY   = 3.55f; // Arches smoothly up to Y = 5.10m tucked cleanly behind the 4.70m rounded arch brow!
        const float yMin    = -0.65f;

        var verts = new List<Vector3>();
        var uvs   = new List<Vector2>();
        var tris  = new List<int>();

        int[,] frontGrid = new int[ny + 1, nx + 1];
        int[,] backGrid  = new int[ny + 1, nx + 1];

        for (int iy = 0; iy <= ny; iy++)
        {
            float vy = iy / (float)ny;
            float y = Mathf.Lerp(yMin, springY + riseY, vy);

            // Follow smooth elliptical arch width above springY so top corners curve cleanly inside the arched alcove!
            float widthFactor = 1f;
            if (y > springY)
            {
                float yr = Mathf.Clamp01((y - springY) / riseY);
                widthFactor = Mathf.Sqrt(Mathf.Max(0.02f, 1f - yr * yr));
            }

            for (int ix = 0; ix <= nx; ix++)
            {
                float vx = ix / (float)nx;
                float u = vx * 2f - 1f; // [-1..+1]
                float x = u * halfW * widthFactor;

                // Soft organic cavern boulder contour facing -Z (becomes flush natural rock wall at 180°!)
                float centerMask = (1f - u * u) * Mathf.Sin(vy * Mathf.PI);
                float crag = 0.24f * Mathf.Sin(x * 0.85f + y * 0.78f)
                           + 0.14f * Mathf.Cos(x * 1.65f - y * 1.35f)
                           + 0.32f * centerMask;
                // Slightly recessed near arch edges so it nests cleanly inside the rounded Z=+1.62m rock lip
                float zOuter = -(0.04f + crag * (0.45f + 0.55f * centerMask));
                float zInner = +0.26f;

                frontGrid[iy, ix] = verts.Count;
                verts.Add(new Vector3(x, y, zOuter));
                uvs.Add(new Vector2(vx, vy));

                backGrid[iy, ix] = verts.Count;
                verts.Add(new Vector3(x * 0.96f, y, zInner));
                uvs.Add(new Vector2(vx, vy));
            }
        }

        for (int iy = 0; iy < ny; iy++)
        {
            for (int ix = 0; ix < nx; ix++)
            {
                // Exposed -Z rock face (clockwise viewed from -Z -> outward normal -Z!)
                int a = frontGrid[iy, ix];
                int b = frontGrid[iy + 1, ix];
                int c = frontGrid[iy + 1, ix + 1];
                int d = frontGrid[iy, ix + 1];
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(a); tris.Add(c); tris.Add(d);

                // Inner +Z face (facing throne back)
                int ba = backGrid[iy, ix];
                int bb = backGrid[iy + 1, ix];
                int bc = backGrid[iy + 1, ix + 1];
                int bd = backGrid[iy, ix + 1];
                tris.Add(ba); tris.Add(bc); tris.Add(bb);
                tris.Add(ba); tris.Add(bd); tris.Add(bc);
            }
        }

        // Stitch perimeter rim cleanly (top, bottom, left, right) so solid rock slab has zero open gaps!
        for (int ix = 0; ix < nx; ix++)
        {
            // Top rim
            tris.Add(frontGrid[ny, ix]); tris.Add(backGrid[ny, ix]); tris.Add(backGrid[ny, ix + 1]);
            tris.Add(frontGrid[ny, ix]); tris.Add(backGrid[ny, ix + 1]); tris.Add(frontGrid[ny, ix + 1]);
            // Bottom rim
            tris.Add(frontGrid[0, ix]); tris.Add(frontGrid[0, ix + 1]); tris.Add(backGrid[0, ix + 1]);
            tris.Add(frontGrid[0, ix]); tris.Add(backGrid[0, ix + 1]); tris.Add(backGrid[0, ix]);
        }
        for (int iy = 0; iy < ny; iy++)
        {
            // Left rim (ix = 0)
            tris.Add(frontGrid[iy, 0]); tris.Add(backGrid[iy, 0]); tris.Add(backGrid[iy + 1, 0]);
            tris.Add(frontGrid[iy, 0]); tris.Add(backGrid[iy + 1, 0]); tris.Add(frontGrid[iy + 1, 0]);
            // Right rim (ix = nx)
            tris.Add(frontGrid[iy, nx]); tris.Add(frontGrid[iy + 1, nx]); tris.Add(backGrid[iy + 1, nx]);
            tris.Add(frontGrid[iy, nx]); tris.Add(backGrid[iy + 1, nx]); tris.Add(backGrid[iy, nx]);
        }

        var mesh = new Mesh { name = "Mesh_Throne_SecretBackWall" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh CreateLowPolyGolfTeeMesh()
    {
        var profile = new (float r, float y)[]
        {
            (0.000f, 0.000f),
            (0.022f, 0.000f),
            (0.018f, 0.018f),
            (0.014f, 0.085f),
            (0.012f, 0.132f),
            (0.024f, 0.154f),
            (0.047f, 0.180f),
            (0.043f, 0.184f),
            (0.030f, 0.174f),
            (0.000f, 0.168f),
        };

        const int segments = 12;
        int rings = profile.Length;
        var verts = new List<Vector3>();
        var uvs   = new List<Vector2>();
        var tris  = new List<int>();

        for (int r = 0; r < rings; r++)
        {
            float v = r / (float)(rings - 1);
            for (int s = 0; s <= segments; s++)
            {
                float u = s / (float)segments;
                float ang = u * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(ang) * profile[r].r, profile[r].y, Mathf.Sin(ang) * profile[r].r));
                uvs.Add(new Vector2(u, v));
            }
        }
        int stride = segments + 1;
        for (int r = 0; r < rings - 1; r++)
        {
            for (int s = 0; s < segments; s++)
            {
                int i00 = r * stride + s;
                int i01 = i00 + 1;
                int i10 = (r + 1) * stride + s;
                int i11 = i10 + 1;
                tris.Add(i00); tris.Add(i10); tris.Add(i11);
                tris.Add(i00); tris.Add(i11); tris.Add(i01);
            }
        }

        var mesh = new Mesh { name = "Mesh_Showcase_GolfTee" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh LoadDimpledGolfBallMesh()
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(GolfBallFbxPath);
        if (fbx != null)
        {
            var mf = fbx.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) return mf.sharedMesh;
        }
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Mesh m = Object.Instantiate(tmp.GetComponent<MeshFilter>().sharedMesh);
        Object.DestroyImmediate(tmp);
        return SaveOrUpdateMeshAsset($"{ShowcaseMeshesFolder}/Mesh_Showcase_FallbackBall.asset", m);
    }

    private static Mesh SaveOrUpdateMeshAsset(string assetPath, Mesh mesh)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (existing != null)
        {
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, assetPath);
        return mesh;
    }

    // =========================================================================
    // URP MATERIALS FOR REALISTIC CUBE GLASS SHOWCASE
    // =========================================================================
    private static Material CreateOrUpdateUrpLitMat(string assetPath, string name)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null)
        {
            mat = new Material(urpLit) { name = name };
            AssetDatabase.CreateAsset(mat, assetPath);
        }
        else if (mat.shader != urpLit)
        {
            mat.shader = urpLit;
        }
        mat.enableInstancing = true;
        return mat;
    }

    private static Material CreateOrUpdateSquareBaseMaterial()
    {
        Material mat = CreateOrUpdateUrpLitMat($"{ShowcaseMatsFolder}/Mat_Showcase_SquareBase.mat", "Mat_Showcase_SquareBase");
        // Dark sculpted slate-stone with subtle metallic frame sheen matching the mossy stone throne!
        mat.SetColor("_BaseColor", new Color(0.18f, 0.21f, 0.24f, 1f));
        mat.SetFloat("_Metallic", 0.32f);
        mat.SetFloat("_Smoothness", 0.34f);
        Texture2D stoneNrm = AssetDatabase.LoadAssetAtPath<Texture2D>(StoneNormalPath);
        if (stoneNrm != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", stoneNrm);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.32f);
        }
        mat.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateGolfTeeMaterial()
    {
        Material mat = CreateOrUpdateUrpLitMat($"{ShowcaseMatsFolder}/Mat_Showcase_GolfTee.mat", "Mat_Showcase_GolfTee");
        mat.SetColor("_BaseColor", new Color(0.86f, 0.72f, 0.38f, 1f));
        mat.SetFloat("_Metallic", 0.82f);
        mat.SetFloat("_Smoothness", 0.62f);
        mat.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateGoldenBallMaterial()
    {
        Material mat = CreateOrUpdateUrpLitMat($"{ShowcaseMatsFolder}/Mat_Showcase_GoldenBall.mat", "Mat_Showcase_GoldenBall");
        mat.SetColor("_BaseColor", new Color(1.00f, 0.81f, 0.22f, 1f));
        mat.SetFloat("_Metallic", 1.0f);
        mat.SetFloat("_Smoothness", 0.85f);
        Texture2D ballNrm = AssetDatabase.LoadAssetAtPath<Texture2D>(GolfBallNormalPath);
        if (ballNrm != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", ballNrm);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.55f);
        }
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", new Color(1.00f, 0.74f, 0.16f, 1f) * 0.26f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateRealisticCubeGlassMaterial()
    {
        const string matPath = ShowcaseMatsFolder + "/Mat_Showcase_RealisticCubeGlass.mat";
        Shader glassShader = Shader.Find("Custom/RealisticCubeGlass_URP")
                          ?? Shader.Find("Universal Render Pipeline/Lit")
                          ?? Shader.Find("Standard");

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(glassShader) { name = "Mat_Showcase_RealisticCubeGlass" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != glassShader)
        {
            mat.shader = glassShader;
        }

        if (mat.HasProperty("_GlassTint"))             mat.SetColor("_GlassTint", new Color(0.88f, 0.97f, 1.00f, 1f));
        if (mat.HasProperty("_EdgeTint"))              mat.SetColor("_EdgeTint", new Color(0.52f, 0.96f, 0.93f, 1f));
        if (mat.HasProperty("_BaseAlpha"))             mat.SetFloat("_BaseAlpha", 0.05f);
        if (mat.HasProperty("_EdgeThicknessBoost"))    mat.SetFloat("_EdgeThicknessBoost", 0.65f);
        if (mat.HasProperty("_FresnelPower"))          mat.SetFloat("_FresnelPower", 3.8f);
        if (mat.HasProperty("_FresnelStrength"))       mat.SetFloat("_FresnelStrength", 1.25f);
        if (mat.HasProperty("_EnvReflectionStrength")) mat.SetFloat("_EnvReflectionStrength", 1.65f);
        if (mat.HasProperty("_IOR"))                   mat.SetFloat("_IOR", 1.50f);
        if (mat.HasProperty("_RefractionStrength"))    mat.SetFloat("_RefractionStrength", 0.022f);
        if (mat.HasProperty("_RefractionBlend"))       mat.SetFloat("_RefractionBlend", 0.24f);
        if (mat.HasProperty("_Smoothness"))            mat.SetFloat("_Smoothness", 0.98f);
        if (mat.HasProperty("_SpecularIntensity"))     mat.SetFloat("_SpecularIntensity", 2.40f);

        mat.renderQueue = 3020; // Strictly AFTER DomeFogParticles (3014) so glints & reflections layer cleanly OVER mist!
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateDomeFogMaterial()
    {
        const string texPath = ShowcaseMatsFolder + "/Tex_ShowcaseDomeFog.png";
        const string matPath = ShowcaseMatsFolder + "/Mat_Showcase_DomeFog.mat";

        string fullTexPath = System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, texPath);
        if (!System.IO.File.Exists(fullTexPath))
        {
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            for (int y = 0; y < sz; y++)
            {
                float ny = (y / (float)(sz - 1)) * 2f - 1f;
                for (int x = 0; x < sz; x++)
                {
                    float nx = (x / (float)(sz - 1)) * 2f - 1f;
                    float ang = Mathf.Atan2(ny, nx);
                    float lobe = 0.90f + 0.10f * Mathf.Sin(ang * 3f + 0.6f) * Mathf.Cos(ang * 2f - 0.4f);
                    float d = Mathf.Sqrt(nx * nx + ny * ny) / Mathf.Max(0.25f, lobe);
                    float edge = Mathf.Clamp01(1f - d);
                    float alpha = Mathf.Pow(Mathf.SmoothStep(0f, 1f, edge), 1.35f) * 0.96f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            System.IO.File.WriteAllBytes(fullTexPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
        }

        if (AssetImporter.GetAtPath(texPath) is TextureImporter ti)
        {
            bool dirty = false;
            if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; dirty = true; }
            if (!ti.alphaIsTransparency) { ti.alphaIsTransparency = true; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (ti.mipmapEnabled) { ti.mipmapEnabled = false; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }
        Texture2D fogTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        Shader partShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            mat = new Material(partShader) { name = "Mat_Showcase_DomeFog" };
            AssetDatabase.CreateAsset(mat, matPath);
        }
        else if (mat.shader != partShader)
        {
            mat.shader = partShader;
        }

        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", fogTex);
        else mat.mainTexture = fogTex;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        // CRITICAL: Disable SoftParticles depth-fade inside the 0.58m cube so dense fog puffs right in front
        // of the GoldenBall stay 100% opaque and completely conceal the ball while closed!
        if (mat.HasProperty("_SoftParticlesEnabled")) mat.SetFloat("_SoftParticlesEnabled", 0f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_SOFTPARTICLES_ON");
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.renderQueue = 3014;
        EditorUtility.SetDirty(mat);
        return mat;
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
