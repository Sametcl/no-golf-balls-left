using UnityEngine;
using UnityEngine.Rendering;
using HardArtcore.ShoreLine;

namespace GolfPrototype
{
    /// <summary>
    /// Native HardArtcore ShoreLine <see cref="WaterEffectSource"/> that draws real-time GPU foam collars,
    /// concentric water-treading ripples, swimming V-wakes, and splash rings directly into ShoreLine's
    /// Surface Effects buffer whenever the attached Player or Golf Cart is in the river/pond,
    /// paired with subtle 3D airborne splash droplets!
    /// </summary>
    public class WaterBodyRipples : WaterEffectSource
    {
        [Header("References")]
        public Collider waterSurfaceCollider;
        [Tooltip("WaterInteractionStamp.mat asset referansı (boşsa shader otomatik bulunur).")]
        public Material stampMaterial;

        [Header("Body Footprint")]
        [Tooltip("Yarıçap (oyuncu ~0.48m, golf arabası ~1.35m).")]
        public float bodyRadius = 0.48f;
        [Tooltip("Ayak tabanından tepeye boy (oyuncu ~1.68m, golf arabası ~1.85m).")]
        public float bodyHeight = 1.68f;

        [Header("Foam & Ripple Tuning")]
        public float collarFoamStrength = 0.50f;
        public float collarWaveAmp = 0.052f;
        public float wakeFoamStrength = 0.65f;
        public float wakeWaveAmp = 0.085f;
        public float wakeSpacingMeters = 0.48f;
        public float wakeLifetime = 3.0f;
        [Tooltip("0 veya negatif = sabit dururken yapay sonar halkası çıkarma (en gerçekçi).")]
        public float idleRippleInterval = 0f;
        public bool spawnSplashDroplets = true;

        private struct RippleStamp
        {
            public bool active;
            public Vector2 centerXZ;
            public float innerRadius;
            public float outerRadius;
            public float age;
            public float lifetime;
            public float foamStrength;
            public float waveAmp;
            public float bandWidth;
            public float phaseSeed;
        }

        private const int MaxStamps = 32;
        private readonly RippleStamp[] stamps = new RippleStamp[MaxStamps];
        private int nextStampIdx;

        // Shared unit quad & shader material + per-draw MaterialPropertyBlocks (zero runtime GC!)
        private Mesh unitQuad;
        private Material stampMat;
        private MaterialPropertyBlock collarBlock;
        private MaterialPropertyBlock[] stampBlocks;

        private static readonly int PosRadiusId = Shader.PropertyToID("_StampPosRadius");
        private static readonly int ParamsId    = Shader.PropertyToID("_StampParams");
        private static readonly int FlowId      = Shader.PropertyToID("_StampFlow");

        // Waterline state tracking
        private bool isTouchingWaterSurface;
        private bool wasInWater;
        private float currentWaterY;
        private float collarIntensity;
        private Vector3 lastPos;
        private Vector2 lastWakePosXZ;
        private float idleTimer;
        private float smoothedHorizSpeed;

        // Optional 3D splash droplet ParticleSystem
        private ParticleSystem splashPS;
        private Texture2D dropletTex;
        private Material dropletMat;
        private float swimSplashAccum;

        protected override void OnEnable()
        {
            EnsureResources();
            lastPos = transform.position;
            lastWakePosXZ = new Vector2(lastPos.x, lastPos.z);
            base.OnEnable();
        }

        private void Start()
        {
            if (waterSurfaceCollider == null)
            {
                var waterObj = GameObject.Find("River_Water_Surface");
                if (waterObj != null) waterSurfaceCollider = waterObj.GetComponent<Collider>();
            }
            if (spawnSplashDroplets && splashPS == null)
            {
                SetupSplashDroplets();
            }
        }

        private void OnDestroy()
        {
            if (unitQuad != null) Destroy(unitQuad);
            if (stampMat != null && stampMat != stampMaterial) Destroy(stampMat);
            if (dropletTex != null) Destroy(dropletTex);
            if (dropletMat != null) Destroy(dropletMat);
        }

        private void EnsureResources()
        {
            if (unitQuad == null)
            {
                unitQuad = new Mesh { name = "WaterStampUnitQuad" };
                unitQuad.vertices = new[]
                {
                    new Vector3(-1f, 0f, -1f),
                    new Vector3( 1f, 0f, -1f),
                    new Vector3( 1f, 0f,  1f),
                    new Vector3(-1f, 0f,  1f)
                };
                unitQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                unitQuad.bounds = new Bounds(Vector3.zero, new Vector3(4f, 4f, 4f));
            }

            if (stampMat == null)
            {
                if (stampMaterial != null)
                {
                    stampMat = stampMaterial;
                }
                else
                {
                    Shader s = Shader.Find("Custom/WaterInteractionStamp");
                    if (s != null)
                    {
                        stampMat = new Material(s) { name = "WaterInteractionStampMat" };
                    }
                    else
                    {
                        Debug.LogWarning("[WaterBodyRipples] Custom/WaterInteractionStamp shader bulunamadı!");
                    }
                }
            }

            if (collarBlock == null) collarBlock = new MaterialPropertyBlock();
            if (stampBlocks == null)
            {
                stampBlocks = new MaterialPropertyBlock[MaxStamps];
                for (int i = 0; i < MaxStamps; i++) stampBlocks[i] = new MaterialPropertyBlock();
            }
        }

        private void SetupSplashDroplets()
        {
            const int sz = 32;
            dropletTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            dropletTex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < sz; y++)
            {
                float ny = (y / (float)(sz - 1)) * 2f - 1f;
                for (int x = 0; x < sz; x++)
                {
                    float nx = (x / (float)(sz - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01(1f - r);
                    dropletTex.SetPixel(x, y, new Color(0.92f, 0.98f, 1f, a * a * 0.92f));
                }
            }
            dropletTex.Apply();

            var psObj = new GameObject("WaterSplashDroplets");
            psObj.transform.SetParent(transform, false);
            splashPS = psObj.AddComponent<ParticleSystem>();

            var main = splashPS.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime   = new ParticleSystem.MinMaxCurve(0.32f, 0.68f);
            main.startSpeed      = new ParticleSystem.MinMaxCurve(1.1f, 2.8f);
            main.startSize       = new ParticleSystem.MinMaxCurve(0.06f, 0.16f);
            main.gravityModifier = 0.85f;
            main.maxParticles    = 96;
            main.startColor      = new ParticleSystem.MinMaxGradient(
                new Color(0.86f, 0.97f, 1f, 0.65f),
                new Color(1f, 1f, 1f, 0.90f)
            );

            var em = splashPS.emission;
            em.rateOverTime = 0f;

            var sh = splashPS.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius    = Mathf.Max(0.28f, bodyRadius * 0.78f);
            sh.rotation  = new Vector3(-90f, 0f, 0f);

            var colLife = splashPS.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.6f, 0.55f), new GradientAlphaKey(0f, 1f) }
            );
            colLife.color = grad;

            var rend = psObj.GetComponent<ParticleSystemRenderer>();
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (s == null) s = Shader.Find("Particles/Standard Unlit");
            if (s != null)
            {
                dropletMat = new Material(s) { name = "WaterSplashDropletMat" };
                if (dropletMat.HasProperty("_BaseMap")) dropletMat.SetTexture("_BaseMap", dropletTex);
                else dropletMat.mainTexture = dropletTex;
                if (dropletMat.HasProperty("_Surface")) dropletMat.SetFloat("_Surface", 1f);
                dropletMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                dropletMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                dropletMat.SetInt("_ZWrite", 0);
                dropletMat.renderQueue = 3008;
                rend.sharedMaterial = dropletMat;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (waterSurfaceCollider == null)
            {
                var waterObj = GameObject.Find("River_Water_Surface");
                if (waterObj != null) waterSurfaceCollider = waterObj.GetComponent<Collider>();
            }

            // Advance active ripple/wake ring stamps
            for (int i = 0; i < MaxStamps; i++)
            {
                if (!stamps[i].active) continue;
                stamps[i].age += dt;
                if (stamps[i].age >= stamps[i].lifetime)
                {
                    stamps[i].active = false;
                }
            }

            Vector3 pos = transform.position;
            Vector3 vel = (pos - lastPos) / dt;
            lastPos = pos;
            float horizSpeed = new Vector2(vel.x, vel.z).magnitude;
            smoothedHorizSpeed = Mathf.Lerp(smoothedHorizSpeed, horizSpeed, Mathf.Clamp01(dt * 8f));

            // Detect whether body intersects River_Water_Surface (wading, swimming, diving through surface)
            bool touchingSurface = false;
            bool inWaterAtAll = false;
            float submergeFrac = 0f;

            Ray ray = new Ray(new Vector3(pos.x, pos.y + 18f, pos.z), Vector3.down);
            bool hitWater = (waterSurfaceCollider != null && waterSurfaceCollider.Raycast(ray, out RaycastHit hit, 36f))
                         || Physics.Raycast(ray, out hit, 36f, 1 << 4, QueryTriggerInteraction.Ignore);
            if (hitWater)
            {
                currentWaterY = hit.point.y;
                float depthAtFeet = currentWaterY - pos.y;
                // Intersecting surface when feet are below water AND head is not deep underwater (>0.45m below surface)
                if (depthAtFeet > 0.08f)
                {
                    inWaterAtAll = true;
                    float headAbove = (pos.y + bodyHeight) - currentWaterY;
                    if (headAbove > -0.45f)
                    {
                        touchingSurface = true;
                        submergeFrac = Mathf.Clamp01(depthAtFeet / 0.55f);
                    }
                }
            }

            isTouchingWaterSurface = touchingSurface;
            float targetCollar = touchingSurface ? submergeFrac : 0f;
            collarIntensity = Mathf.MoveTowards(collarIntensity, targetCollar, dt * (touchingSurface ? 5.5f : 3.0f));

            Vector2 posXZ = new Vector2(pos.x, pos.z);

            // 1) Entry Splash Burst when jumping/falling into water or breaching back to the surface!
            if (touchingSurface && !wasInWater)
            {
                float impactBoost = Mathf.Clamp(Mathf.Abs(vel.y) * 0.16f + horizSpeed * 0.08f, 0.35f, 1.35f);
                EmitRing(
                    posXZ,
                    bodyRadius * 0.85f,
                    bodyRadius * 4.4f + impactBoost * 1.4f,
                    wakeLifetime * 1.25f,
                    Mathf.Min(1.0f, wakeFoamStrength * (0.95f + impactBoost * 0.25f)),
                    wakeWaveAmp * (1.25f + impactBoost * 0.55f),
                    0.34f
                );
                EmitSplashBurst(posXZ, Mathf.RoundToInt(14 + impactBoost * 18));
                lastWakePosXZ = posXZ;
                idleTimer = 0f;
            }
            wasInWater = inWaterAtAll;

            if (touchingSurface)
            {
                float speedFactor = Mathf.Clamp01(smoothedHorizSpeed / 6.5f);
                float moved = Vector2.Distance(posXZ, lastWakePosXZ);

                // 2) Swimming / Wading Wake Trail Rings (crisp expanding rings + bubbly V-wake behind swimmer!)
                if (moved >= wakeSpacingMeters)
                {
                    float spread = bodyRadius * (4.2f + speedFactor * 3.4f);
                    EmitRing(
                        posXZ,
                        bodyRadius * 0.78f,
                        spread,
                        Mathf.Lerp(1.85f, wakeLifetime * 1.15f, speedFactor),
                        wakeFoamStrength * Mathf.Lerp(0.76f, 1.0f, speedFactor),
                        wakeWaveAmp * Mathf.Lerp(0.75f, 1.30f, speedFactor),
                        Mathf.Lerp(0.30f, 0.44f, speedFactor)
                    );
                    lastWakePosXZ = posXZ;
                    idleTimer = 0f;

                    // Subtle arm-stroke / tire splash droplets while moving fast in water
                    if (smoothedHorizSpeed > 1.2f)
                    {
                        swimSplashAccum += moved * (1.8f + speedFactor * 3.5f);
                        int burst = Mathf.FloorToInt(swimSplashAccum);
                        if (burst >= 1)
                        {
                            swimSplashAccum -= burst;
                            EmitSplashBurst(posXZ, Mathf.Min(burst, 6));
                        }
                    }
                }
                else if (idleRippleInterval > 0.01f)
                {
                    // Optional gentle idle ripple ONLY if user explicitly sets idleRippleInterval > 0
                    idleTimer += dt;
                    if (idleTimer >= idleRippleInterval)
                    {
                        idleTimer = 0f;
                        EmitRing(
                            posXZ,
                            bodyRadius * 0.85f,
                            bodyRadius * 3.4f,
                            1.6f,
                            collarFoamStrength * 0.28f,
                            collarWaveAmp * 0.35f,
                            0.26f
                        );
                    }
                }
            }
            else
            {
                idleTimer = 0f;
            }
        }

        private void EmitRing(Vector2 centerXZ, float innerR, float outerR, float life, float foam, float amp, float band)
        {
            stamps[nextStampIdx] = new RippleStamp
            {
                active       = true,
                centerXZ     = centerXZ,
                innerRadius  = innerR,
                outerRadius  = outerR,
                age          = 0f,
                lifetime     = Mathf.Max(0.25f, life),
                foamStrength = foam,
                waveAmp      = amp,
                bandWidth    = band,
                phaseSeed    = Random.Range(0f, 6.283f)
            };
            nextStampIdx = (nextStampIdx + 1) % MaxStamps;
        }

        private void EmitSplashBurst(Vector2 posXZ, int count)
        {
            if (splashPS == null || count <= 0) return;
            splashPS.transform.position = new Vector3(posXZ.x, currentWaterY + 0.06f, posXZ.y);
            splashPS.Emit(count);
        }

        public override void Draw(RasterCommandBuffer cmd, in SurfaceEffectsContext context)
        {
            if (stampMat == null || unitQuad == null) return;

            Rect rect = context.WorldRect;

            // 1) Continuous body contact foam collar with organic understated fluid shimmer when floating still,
            //    ramping up naturally as you swim (never a frozen flat cutout and never a rigid sonar bullseye!)
            if (collarIntensity > 0.01f)
            {
                Vector3 pos = transform.position;
                float moveBlend = Mathf.Clamp01(smoothedHorizSpeed / 2.4f);
                float outerR = bodyRadius * Mathf.Lerp(2.85f, 3.85f, moveBlend);
                if (pos.x + outerR >= rect.xMin && pos.x - outerR <= rect.xMax &&
                    pos.z + outerR >= rect.yMin && pos.z - outerR <= rect.yMax)
                {
                    float foamScale = Mathf.Lerp(0.96f, 1.12f, moveBlend);
                    float waveScale = Mathf.Lerp(0.42f, 1.0f, moveBlend);
                    collarBlock.SetVector(PosRadiusId, new Vector4(pos.x, pos.z, outerR, bodyRadius));
                    collarBlock.SetVector(ParamsId, new Vector4(
                        0f,
                        0f,
                        collarFoamStrength * collarIntensity * foamScale,
                        collarWaveAmp * collarIntensity * waveScale
                    ));
                    collarBlock.SetVector(FlowId, new Vector4(0f, 0f, 0.26f, 0f));
                    cmd.DrawMesh(unitQuad, Matrix4x4.identity, stampMat, 0, 0, collarBlock);
                }
            }

            // 2) Active expanding wake / ripple / splash rings
            for (int i = 0; i < MaxStamps; i++)
            {
                ref RippleStamp s = ref stamps[i];
                if (!s.active) continue;

                float r = s.outerRadius;
                if (s.centerXZ.x + r < rect.xMin || s.centerXZ.x - r > rect.xMax ||
                    s.centerXZ.y + r < rect.yMin || s.centerXZ.y - r > rect.yMax)
                    continue;

                float age01 = Mathf.Clamp01(s.age / s.lifetime);
                var blk = stampBlocks[i];
                blk.SetVector(PosRadiusId, new Vector4(s.centerXZ.x, s.centerXZ.y, s.outerRadius, s.innerRadius));
                blk.SetVector(ParamsId, new Vector4(1f, age01, s.foamStrength, s.waveAmp));
                blk.SetVector(FlowId, new Vector4(0f, 0f, s.bandWidth, s.phaseSeed));
                cmd.DrawMesh(unitQuad, Matrix4x4.identity, stampMat, 0, 0, blk);
            }
        }
    }
}
