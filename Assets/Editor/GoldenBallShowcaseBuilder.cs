using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using GolfPrototype;

/// <summary>
/// Procedurally builds the low-poly stylized GoldenBallShowcase Glass Dome system (clean meshes, URP materials,
/// dense swirling interior DomeFogParticles, delayed GoldenBall reveal, and auto-wired GoldenBallShowcaseController)
/// as a reusable prefab (Assets/Prefabs/Cave/GoldenBallShowcase.prefab) and places it seamlessly onto the
/// Stone Throne's carved seat (Oturak) inside the cave crystal sanctuary!
/// </summary>
public static class GoldenBallShowcaseBuilder
{
    public const string ShowcaseMeshesFolder = "Assets/Models/Cave/Showcase";
    public const string ShowcaseMatsFolder   = "Assets/Materials/Cave/Showcase";
    public const string ShowcasePrefabPath   = "Assets/Prefabs/Cave/GoldenBallShowcase.prefab";

    private const string GolfBallFbxPath    = "Assets/Models/GolfBall/GolfBallLowPoly.fbx";
    private const string GolfBallNormalPath = "Assets/Models/GolfBall/Textures/NormalGolf.png";
    private const string StoneNormalPath    = "Assets/RockAndStoneMaterialPack/Textures/Stone_05/T_Stone_05_N.png";

    [MenuItem("Golf Prototype/Spawn Golden Ball Showcase At Origin")]
    public static void SpawnAtOriginMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[GoldenBallShowcaseBuilder] Play Mode aktifken sahne düzenlenemez.");
            return;
        }
        GameObject prefab = BuildOrUpdateShowcasePrefab();
        var existing = GameObject.Find("GoldenBallShowcase");
        if (existing != null) Object.DestroyImmediate(existing);

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        inst.name = "GoldenBallShowcase";
        inst.transform.position = Vector3.zero;
        inst.transform.rotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Selection.activeGameObject = inst;
        Debug.Log("[GoldenBallShowcaseBuilder] GoldenBallShowcase (0, 0, 0) konumuna kuruldu!");
    }

    /// <summary>
    /// Instantiates the GoldenBallShowcase cleanly centered &amp; flush on the Stone Throne's seat (Oturak)!
    /// Seat measurements from Golf_Tahti.blend -> Prop_StoneThrone local Unity space:
    ///   Oturak top Y = +1.366, center X = 0.0, center Z between backrest (-0.974) &amp; front lip (+0.124) = -0.425.
    /// </summary>
    public static GameObject InstantiateShowcaseOnThroneSeat(GameObject throneInstance, Transform parent)
    {
        if (throneInstance == null) return null;
        GameObject prefab = BuildOrUpdateShowcasePrefab();
        if (prefab == null) return null;

        // Exact seat top surface center on Prop_StoneThrone (automatically accounts for throneScale = 0.74f!)
        Vector3 seatWorldPos = throneInstance.transform.TransformPoint(new Vector3(0.0f, 1.364f, -0.425f));
        Quaternion seatRot   = throneInstance.transform.rotation;

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        inst.name = "GoldenBallShowcase";
        inst.transform.position   = seatWorldPos;
        inst.transform.rotation   = seatRot;
        inst.transform.localScale = Vector3.one;
        return inst;
    }

    public static GameObject BuildOrUpdateShowcasePrefab()
    {
        EnsureFolder("Assets", "Models");
        EnsureFolder("Assets/Models", "Cave");
        EnsureFolder("Assets/Models/Cave", "Showcase");
        EnsureFolder("Assets", "Materials");
        EnsureFolder("Assets/Materials", "Cave");
        EnsureFolder("Assets/Materials/Cave", "Showcase");
        EnsureFolder("Assets", "Prefabs");
        EnsureFolder("Assets/Prefabs", "Cave");

        // 1) Persistent procedural low-poly meshes
        Mesh pedestalMesh = SaveOrUpdateMeshAsset($"{ShowcaseMeshesFolder}/Mesh_Showcase_PedestalBase.asset", CreateBeveledPedestalMesh());
        Mesh teeMesh      = SaveOrUpdateMeshAsset($"{ShowcaseMeshesFolder}/Mesh_Showcase_GolfTee.asset", CreateLowPolyGolfTeeMesh());
        Mesh domeMesh     = SaveOrUpdateMeshAsset($"{ShowcaseMeshesFolder}/Mesh_Showcase_GlassDome.asset", CreateHollowGlassDomeMesh());
        Mesh ballMesh     = LoadDimpledGolfBallMesh();

        // 2) URP Materials (Matte dark stone pedestal, brushed brass tee, 24K Metallic=1 Smoothness=0.85 gold ball,
        //    URP/Lit Transparent Alpha=0.22 Smoothness=0.92 glass dome, and soft dense swirling dome fog!)
        Material pedestalMat = CreateOrUpdatePedestalMaterial();
        Material teeMat      = CreateOrUpdateGolfTeeMaterial();
        Material goldBallMat = CreateOrUpdateGoldenBallMaterial();
        Material glassMat    = CreateOrUpdateGlassDomeMaterial();
        Material fogMat      = CreateOrUpdateDomeFogMaterial();

        // 3) Assemble clean GoldenBallShowcase hierarchy at local (0, 0, 0)
        var root = new GameObject("GoldenBallShowcase");
        root.transform.position   = Vector3.zero;
        root.transform.rotation   = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        // 3a) PedestalBase (Y: 0.00 .. 0.13m, beveled cylindrical matte dark carved stone plinth)
        var pedestalObj = new GameObject("PedestalBase");
        pedestalObj.transform.SetParent(root.transform, false);
        pedestalObj.transform.localPosition = Vector3.zero;
        pedestalObj.layer = 10;
        var pedMf = pedestalObj.AddComponent<MeshFilter>();
        pedMf.sharedMesh = pedestalMesh;
        var pedMr = pedestalObj.AddComponent<MeshRenderer>();
        pedMr.sharedMaterial = pedestalMat;
        pedMr.shadowCastingMode = ShadowCastingMode.On;
        pedMr.receiveShadows = true;
        var pedMc = pedestalObj.AddComponent<MeshCollider>();
        pedMc.sharedMesh = pedestalMesh;

        // 3b) GolfTee (Y: 0.125 .. 0.315m, centered on pedestal with cupped top cradle!)
        var teeObj = new GameObject("GolfTee");
        teeObj.transform.SetParent(root.transform, false);
        teeObj.transform.localPosition = new Vector3(0f, 0.124f, 0f);
        var teeMf = teeObj.AddComponent<MeshFilter>();
        teeMf.sharedMesh = teeMesh;
        var teeMr = teeObj.AddComponent<MeshRenderer>();
        teeMr.sharedMaterial = teeMat;
        teeMr.shadowCastingMode = ShadowCastingMode.On;
        teeMr.receiveShadows = true;

        // 3c) GoldenBall (dimpled GolfBallLowPoly mesh scaled cleanly to 0.17m diameter sitting snugly in tee cup!)
        var ballObj = new GameObject("GoldenBall");
        ballObj.transform.SetParent(root.transform, false);
        const float targetBallDiam = 0.17f;
        float srcDiam = (ballMesh != null && ballMesh.bounds.size.y > 0.0001f) ? ballMesh.bounds.size.y : 1.0f;
        float ballScale = targetBallDiam / srcDiam;
        float ballCenterY = 0.124f + 0.182f + (targetBallDiam * 0.46f); // Seated snugly inside tee cup!
        ballObj.transform.localPosition = new Vector3(0f, ballCenterY, 0f);
        ballObj.transform.localScale = Vector3.one * ballScale;
        var ballMf = ballObj.AddComponent<MeshFilter>();
        ballMf.sharedMesh = ballMesh;
        var ballMr = ballObj.AddComponent<MeshRenderer>();
        ballMr.sharedMaterial = goldBallMat;
        ballMr.shadowCastingMode = ShadowCastingMode.On;
        ballMr.receiveShadows = true;
        var ballCol = ballObj.AddComponent<SphereCollider>();
        // Generous world-equivalent radius (0.14m) for comfortable crosshair targeting once unlocked; disabled initially!
        ballCol.center = ballMesh != null ? ballMesh.bounds.center : Vector3.zero;
        ballCol.radius = 0.14f / Mathf.Max(0.001f, ballScale);
        ballCol.enabled = false;

        // 3d) GlassDome (hollow bell-jar dome seated cleanly in pedestal groove at Y=0.122m, interactive CapsuleCollider!)
        var domeObj = new GameObject("GlassDome");
        domeObj.transform.SetParent(root.transform, false);
        domeObj.transform.localPosition = new Vector3(0f, 0.122f, 0f);
        var domeMf = domeObj.AddComponent<MeshFilter>();
        domeMf.sharedMesh = domeMesh;
        var domeMr = domeObj.AddComponent<MeshRenderer>();
        domeMr.sharedMaterial = glassMat;
        domeMr.shadowCastingMode = ShadowCastingMode.Off;
        domeMr.receiveShadows = false;
        var domeCol = domeObj.AddComponent<CapsuleCollider>();
        domeCol.center = new Vector3(0f, 0.315f, 0f);
        domeCol.radius = 0.315f;
        domeCol.height = 0.66f;
        domeCol.enabled = true;

        // 3e) DomeFogParticles (dense swirling mystical fog completely concealing GoldenBall inside closed glass!)
        ParticleSystem fogPs = CreateDomeFogParticles(root.transform, fogMat);

        // 3f) GoldenBallLight (warm golden Point Light — intensity=0 & disabled until OpenDome() reveals the ball!)
        var lightObj = new GameObject("GoldenBallLight");
        lightObj.transform.SetParent(root.transform, false);
        lightObj.transform.localPosition = new Vector3(0f, ballCenterY + 0.08f, 0f);
        var goldLight = lightObj.AddComponent<Light>();
        goldLight.type = LightType.Point;
        goldLight.color = new Color(1.00f, 0.80f, 0.26f);
        goldLight.intensity = 0f;
        goldLight.range = 5.5f;
        goldLight.shadows = LightShadows.None; // Zero shadow atlas cost!
        goldLight.enabled = false;

        // 3g) Auto-wire GoldenBallShowcaseController on root!
        var ctrl = root.AddComponent<GoldenBallShowcaseController>();
        ctrl.glassDome          = domeObj.transform;
        ctrl.glassDomeCollider  = domeCol;
        ctrl.glassDomeRenderer  = domeMr;
        ctrl.domeFogParticles   = fogPs;
        ctrl.goldenBall         = ballObj;
        ctrl.goldenBallCollider = ballCol;
        ctrl.goldenBallLight    = goldLight;
        ctrl.domeRiseHeight           = 1.8f;
        ctrl.domeRiseDuration         = 1.85f;
        ctrl.fadeDomeOnRise           = false;
        ctrl.fogDisperseDuration      = 1.80f;
        ctrl.ballUnlockDelay          = 1.0f;
        ctrl.targetGoldLightIntensity = 6.5f;
        ctrl.interactRange            = 4.8f;
        ctrl.goldenBallCoinBonus      = 250;

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, ShowcasePrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        return savedPrefab;
    }

    // =========================================================================
    // DENSE SWIRLING DOME INTERIOR FOG PARTICLE SYSTEM
    // =========================================================================
    private static ParticleSystem CreateDomeFogParticles(Transform root, Material fogMat)
    {
        var fogObj = new GameObject("DomeFogParticles");
        fogObj.transform.SetParent(root, false);
        // Centered right around the GoldenBall & upper tee inside the hollow dome interior
        fogObj.transform.localPosition = new Vector3(0f, 0.39f, 0f);

        var ps = fogObj.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 3.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.01f, 0.03f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.26f, 0.38f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        // Dense luminous cool-pearl mist obscuring the Golden Ball cleanly while glass is closed!
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.76f, 0.88f, 0.94f, 0.84f),
            new Color(0.90f, 0.96f, 0.99f, 0.94f));
        main.gravityModifier = 0f;
        main.maxParticles = 68;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 24f;

        // Tightly bounded sphere inside r=0.295m glass wall so fog fills dome densely without poking outside!
        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.145f;
        sh.radiusThickness = 1.0f;

        // Gentle orbital swirl inside the dome cylinder
        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.orbitalY = new ParticleSystem.MinMaxCurve(0.72f);
        vel.radial = new ParticleSystem.MinMaxCurve(-0.02f);

        // Smooth fade-in and fade-out over particle lifetime so mist breathes organically
        var colLife = ps.colorOverLifetime;
        colLife.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[]
            {
                new GradientAlphaKey(0.0f, 0.00f),
                new GradientAlphaKey(1.0f, 0.22f),
                new GradientAlphaKey(1.0f, 0.76f),
                new GradientAlphaKey(0.0f, 1.00f)
            });
        colLife.color = grad;

        var rotLife = ps.rotationOverLifetime;
        rotLife.enabled = true;
        rotLife.z = new ParticleSystem.MinMaxCurve(-0.35f, 0.35f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.032f;
        noise.frequency = 1.25f;
        noise.scrollSpeed = 0.35f;

        var rend = fogObj.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = fogMat;
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rend.receiveShadows = false;
        rend.renderMode = ParticleSystemRenderMode.Billboard;
        rend.sortMode = ParticleSystemSortMode.Distance;

        return ps;
    }

    // =========================================================================
    // PROCEDURAL LOW-POLY STYLIZED SHOWCASE MESHES
    // =========================================================================
    private static Mesh CreateBeveledPedestalMesh()
    {
        // 16-sided stepped & chamfered dark stone showcase pedestal (Y: 0.00 .. 0.13m, max R: 0.345m)
        var profile = new (float r, float y)[]
        {
            (0.000f, 0.000f), // bottom center
            (0.345f, 0.000f), // base outer foot
            (0.345f, 0.032f), // lower plinth lip
            (0.320f, 0.048f), // chamfer step
            (0.320f, 0.105f), // main cylindrical shaft
            (0.300f, 0.130f), // top outer bevel
            (0.278f, 0.130f), // glass dome seating rim
            (0.268f, 0.122f), // subtle inner dome groove
            (0.000f, 0.124f), // center flat deck for tee
        };
        return BuildLatheMesh("Mesh_Showcase_PedestalBase", profile, segments: 16, flatFaceted: true);
    }

    private static Mesh CreateLowPolyGolfTeeMesh()
    {
        // 12-sided authentic low-poly golf tee with tapered stem & sculpted concave ball cup (Y: 0.00 .. 0.190m)
        var profile = new (float r, float y)[]
        {
            (0.000f, 0.000f),
            (0.022f, 0.000f), // flared base collar seated cleanly on pedestal
            (0.018f, 0.018f),
            (0.015f, 0.085f), // slim tapered stem
            (0.013f, 0.135f), // neck below cup
            (0.024f, 0.158f), // lower cup flare
            (0.048f, 0.186f), // wide cup rim
            (0.044f, 0.190f), // top cup lip
            (0.032f, 0.180f), // concave cup inner slope
            (0.000f, 0.174f), // cup bottom center
        };
        return BuildLatheMesh("Mesh_Showcase_GolfTee", profile, segments: 12, flatFaceted: false);
    }

    private static Mesh CreateHollowGlassDomeMesh()
    {
        // 20-sided smooth hollow bell-jar dome (Y: 0.00 .. 0.635m, radius 0.295m)
        // Outer glassy wall + crisp bottom flange lip + petite top finial knob!
        var pts = new List<(float r, float y)>();
        const float domeR = 0.295f;
        const float cylH  = 0.315f;

        pts.Add((domeR - 0.012f, 0.000f)); // inner bottom rim
        pts.Add((domeR + 0.004f, 0.000f)); // outer seated lip
        pts.Add((domeR,          0.018f));
        pts.Add((domeR,          cylH * 0.50f));
        pts.Add((domeR,          cylH));

        // Smooth 8-ring hemispherical crown above cylindrical skirt
        const int domeRings = 8;
        for (int i = 1; i <= domeRings; i++)
        {
            float ang = (Mathf.PI * 0.5f) * (i / (float)domeRings);
            float r = Mathf.Cos(ang) * domeR;
            float y = cylH + Mathf.Sin(ang) * domeR;
            if (i < domeRings)
            {
                pts.Add((r, y));
            }
            else
            {
                // Petite stylized glass finial bead crowning the dome apex
                pts.Add((0.030f, cylH + domeR - 0.004f));
                pts.Add((0.036f, cylH + domeR + 0.016f));
                pts.Add((0.022f, cylH + domeR + 0.032f));
                pts.Add((0.000f, cylH + domeR + 0.038f));
            }
        }
        return BuildLatheMesh("Mesh_Showcase_GlassDome", pts.ToArray(), segments: 20, flatFaceted: false);
    }

    private static Mesh BuildLatheMesh(string name, (float r, float y)[] profile, int segments, bool flatFaceted)
    {
        var verts = new List<Vector3>();
        var uvs   = new List<Vector2>();
        var tris  = new List<int>();

        int rings = profile.Length;

        if (!flatFaceted)
        {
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

                    // Winding chosen so outward normals point radially away from Y-axis
                    tris.Add(i00); tris.Add(i10); tris.Add(i11);
                    tris.Add(i00); tris.Add(i11); tris.Add(i01);
                }
            }
        }
        else
        {
            // Flat-shaded faceted low-poly lathe (crisp beveled edges!)
            for (int r = 0; r < rings - 1; r++)
            {
                float v0 = r / (float)(rings - 1);
                float v1 = (r + 1) / (float)(rings - 1);
                for (int s = 0; s < segments; s++)
                {
                    float u0 = s / (float)segments;
                    float u1 = (s + 1) / (float)segments;
                    float a0 = u0 * Mathf.PI * 2f;
                    float a1 = u1 * Mathf.PI * 2f;

                    Vector3 p00 = new Vector3(Mathf.Cos(a0) * profile[r].r,     profile[r].y,     Mathf.Sin(a0) * profile[r].r);
                    Vector3 p01 = new Vector3(Mathf.Cos(a1) * profile[r].r,     profile[r].y,     Mathf.Sin(a1) * profile[r].r);
                    Vector3 p10 = new Vector3(Mathf.Cos(a0) * profile[r + 1].r, profile[r + 1].y, Mathf.Sin(a0) * profile[r + 1].r);
                    Vector3 p11 = new Vector3(Mathf.Cos(a1) * profile[r + 1].r, profile[r + 1].y, Mathf.Sin(a1) * profile[r + 1].r);

                    int idx = verts.Count;
                    verts.Add(p00); verts.Add(p10); verts.Add(p11); verts.Add(p01);
                    uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u0, v1));
                    uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u1, v0));

                    tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                    tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
                }
            }
        }

        var mesh = new Mesh { name = name };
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
        // Fallback clean sphere mesh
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
    // URP MATERIALS FOR SHOWCASE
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

    private static Material CreateOrUpdatePedestalMaterial()
    {
        Material mat = CreateOrUpdateUrpLitMat($"{ShowcaseMatsFolder}/Mat_Showcase_Pedestal.mat", "Mat_Showcase_Pedestal");
        mat.SetColor("_BaseColor", new Color(0.16f, 0.18f, 0.21f, 1f));
        mat.SetFloat("_Metallic", 0.08f);
        mat.SetFloat("_Smoothness", 0.16f);
        Texture2D stoneNrm = AssetDatabase.LoadAssetAtPath<Texture2D>(StoneNormalPath);
        if (stoneNrm != null && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", stoneNrm);
            mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_BumpScale", 0.35f);
        }
        mat.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateGolfTeeMaterial()
    {
        Material mat = CreateOrUpdateUrpLitMat($"{ShowcaseMatsFolder}/Mat_Showcase_GolfTee.mat", "Mat_Showcase_GolfTee");
        // Warm brushed antique brass tee cradling the 24K golden golf ball
        mat.SetColor("_BaseColor", new Color(0.84f, 0.70f, 0.36f, 1f));
        mat.SetFloat("_Metallic", 0.80f);
        mat.SetFloat("_Smoothness", 0.60f);
        mat.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateGoldenBallMaterial()
    {
        Material mat = CreateOrUpdateUrpLitMat($"{ShowcaseMatsFolder}/Mat_Showcase_GoldenBall.mat", "Mat_Showcase_GoldenBall");
        // Spec: high-gloss Metallic=1.0, Smoothness=0.85 radiant gold + dimpled NormalGolf map!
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
        // Subtle warm golden inner sheen so metallic gold still gleams visibly inside dark cool cave shadows!
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", new Color(1.00f, 0.74f, 0.16f, 1f) * 0.24f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateGlassDomeMaterial()
    {
        Material mat = CreateOrUpdateUrpLitMat($"{ShowcaseMatsFolder}/Mat_Showcase_GlassDome.mat", "Mat_Showcase_GlassDome");
        // Spec: URP/Lit Surface Type = Transparent, Alpha ~0.22, Smoothness ~0.92, pale blue-white glass reflection!
        mat.SetFloat("_Surface", 1f); // Transparent
        mat.SetFloat("_Blend", 0f);   // Alpha
        mat.SetFloat("_AlphaClip", 0f);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
        mat.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_Cull", 2f); // Back-face cull for crisp outer glass bell reflection
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        // Render strictly AFTER DomeFogParticles (3014) so glass reflections shimmer OVER the trapped fog!
        mat.renderQueue = 3020;

        mat.SetColor("_BaseColor", new Color(0.82f, 0.94f, 1.00f, 0.22f));
        mat.SetFloat("_Metallic", 0.05f);
        mat.SetFloat("_Smoothness", 0.92f);
        if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 1f);
        if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 1f);
        mat.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static Material CreateOrUpdateDomeFogMaterial()
    {
        const string texPath = ShowcaseMatsFolder + "/Tex_ShowcaseDomeFog.png";
        const string matPath = ShowcaseMatsFolder + "/Mat_Showcase_DomeFog.mat";

        // Generate soft dense-core radial mist puff sprite (64x64 RGBA32)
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
                    // Plush dense center + ultra-soft feathery rim so overlapping puffs hide the golden ball cleanly!
                    float alpha = Mathf.SmoothStep(0f, 1f, edge);
                    alpha = Mathf.Pow(alpha, 1.35f) * 0.96f;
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
        if (mat.HasProperty("_SoftParticlesEnabled")) mat.SetFloat("_SoftParticlesEnabled", 1f);
        if (mat.HasProperty("_SoftParticlesNearFadeDistance")) mat.SetFloat("_SoftParticlesNearFadeDistance", 0.05f);
        if (mat.HasProperty("_SoftParticlesFarFadeDistance")) mat.SetFloat("_SoftParticlesFarFadeDistance", 0.45f);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.EnableKeyword("_SOFTPARTICLES_ON");
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        // Strictly inside GlassDome (renderQueue 3020)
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
