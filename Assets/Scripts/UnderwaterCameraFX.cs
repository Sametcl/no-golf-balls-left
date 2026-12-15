using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GolfPrototype
{
    /// <summary>
    /// Realistic URP underwater atmosphere controller:
    /// - Replaces flat 2D screen tint boxes with real HDR URP Volume post-processing
    ///   (optical red-absorption ColorFilter, soft aquatic DepthOfField, subtle Bloom & Vignette)
    /// - Physically shifts sunlight & ambient lighting toward cool sunlit aqua while submerged
    /// - Blends natural exponential visibility fog (clear near riverbed, deep marine teal at distance)
    /// - Spawns drifting 3D volumetric underwater plankton/micro-bubble motes around the camera!
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class UnderwaterCameraFX : MonoBehaviour
    {
        [Header("Water Detection")]
        public Collider waterSurfaceCollider;
        [Tooltip("Su yüzeyinin birkaç cm üstünden yumuşak geçiş başlatır (su hizası boşluğunu engeller).")]
        public float transitionStartAboveWater = 0.08f;
        public float fullUnderwaterDepth = 0.08f;

        [Header("Underwater Visibility Fog")]
        public Color shallowUnderwaterFog = new Color(0.05f, 0.34f, 0.44f, 1f);
        public Color deepUnderwaterFog    = new Color(0.02f, 0.18f, 0.28f, 1f);
        public Color caveUnderwaterFog    = new Color(0.078f, 0.24f, 0.32f, 1f);
        public float minUnderwaterFogDensity  = 0.050f;
        public float maxUnderwaterFogDensity  = 0.095f;
        public float caveUnderwaterFogDensity = 0.034f;

        [Header("Underwater Lighting Filter")]
        public Color underwaterSunColor     = new Color(0.56f, 0.88f, 0.96f, 1f);
        public float underwaterSunScale     = 0.62f;
        public Color underwaterAmbientSky   = new Color(0.14f, 0.46f, 0.56f, 1f);
        public Color underwaterAmbientEq    = new Color(0.08f, 0.32f, 0.42f, 1f);
        public Color underwaterAmbientGnd   = new Color(0.03f, 0.14f, 0.20f, 1f);
        public Color caveAmbientSky         = new Color(0.145f, 0.32f, 0.40f, 1f);
        public Color caveAmbientEq          = new Color(0.105f, 0.24f, 0.31f, 1f);
        public Color caveAmbientGnd         = new Color(0.075f, 0.17f, 0.23f, 1f);

        public bool IsCameraUnderwater { get; private set; }
        public float CameraSubmergeDepth { get; private set; }
        public float UnderwaterBlend { get; private set; }

        // Saved above-water lighting & fog state
        private bool savedEnvironmentState;
        private bool origFogEnabled;
        private FogMode origFogMode;
        private Color origFogColor;
        private float origFogStart;
        private float origFogEnd;
        private float origFogDensity;

        private Light mainSun;
        private Color origSunColor;
        private float origSunIntensity;
        private float origSunShadowStrength;
        private Color origAmbientSky;
        private Color origAmbientEq;
        private Color origAmbientGnd;

        // Runtime URP HDR Volume for realistic underwater post-processing
        private Volume underwaterVolume;
        private VolumeProfile runtimeProfile;
        private ColorAdjustments colorAdj;
        private Vignette vignette;

        // 3D volumetric underwater drifting micro-particles & rising swim bubbles
        private ParticleSystem underwaterParticles;
        private Texture2D bubbleTex;
        private Material bubbleMat;

        private void Awake()
        {
            SaveAboveWaterEnvironment();
            SetupUnderwaterVolume();
            SetupUnderwaterParticles();
        }

        private void Start()
        {
            if (waterSurfaceCollider == null)
            {
                var waterObj = GameObject.Find("River_Water_Surface");
                if (waterObj != null) waterSurfaceCollider = waterObj.GetComponent<Collider>();
            }
        }

        private void SaveAboveWaterEnvironment()
        {
            if (savedEnvironmentState) return;
            origFogEnabled = RenderSettings.fog;
            origFogMode    = RenderSettings.fogMode;
            origFogColor   = RenderSettings.fogColor;
            origFogStart   = RenderSettings.fogStartDistance;
            origFogEnd     = RenderSettings.fogEndDistance;
            origFogDensity = RenderSettings.fogDensity;

            origAmbientSky = RenderSettings.ambientSkyColor;
            origAmbientEq  = RenderSettings.ambientEquatorColor;
            origAmbientGnd = RenderSettings.ambientGroundColor;

            mainSun = RenderSettings.sun;
            if (mainSun != null)
            {
                origSunColor          = mainSun.color;
                origSunIntensity      = mainSun.intensity;
                origSunShadowStrength = mainSun.shadowStrength;
            }
            savedEnvironmentState = true;
        }

        private void RestoreAboveWaterEnvironment()
        {
            if (!savedEnvironmentState) return;
            RenderSettings.fog              = origFogEnabled;
            RenderSettings.fogMode          = origFogMode;
            RenderSettings.fogColor         = origFogColor;
            RenderSettings.fogStartDistance = origFogStart;
            RenderSettings.fogEndDistance   = origFogEnd;
            RenderSettings.fogDensity       = origFogDensity;

            RenderSettings.ambientSkyColor     = origAmbientSky;
            RenderSettings.ambientEquatorColor = origAmbientEq;
            RenderSettings.ambientGroundColor  = origAmbientGnd;

            if (mainSun != null)
            {
                mainSun.color          = origSunColor;
                mainSun.intensity      = origSunIntensity;
                mainSun.shadowStrength = origSunShadowStrength;
            }

            if (underwaterVolume != null) underwaterVolume.weight = 0f;
            if (underwaterParticles != null)
            {
                var em = underwaterParticles.emission;
                em.enabled = false;
                underwaterParticles.Clear();
            }
        }

        private void SetupUnderwaterVolume()
        {
            var volObj = new GameObject("UnderwaterPostFX_Volume");
            volObj.transform.SetParent(transform, false);
            underwaterVolume = volObj.AddComponent<Volume>();
            underwaterVolume.isGlobal = true;
            underwaterVolume.priority = 12f;
            underwaterVolume.weight = 0f;

            runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();

            // True optical red-light attenuation & rich marine color grading (NO flat plastic 2D overlay!)
            colorAdj = runtimeProfile.Add<ColorAdjustments>(true);
            colorAdj.colorFilter.overrideState  = true;
            colorAdj.colorFilter.value          = new Color(0.60f, 0.92f, 0.98f, 1f);
            colorAdj.postExposure.overrideState = true;
            colorAdj.postExposure.value         = -0.14f;
            colorAdj.contrast.overrideState     = true;
            colorAdj.contrast.value             = 12f;
            colorAdj.saturation.overrideState   = true;
            colorAdj.saturation.value           = 8f;

            // Gentle aquatic lens vignette around screen edges
            vignette = runtimeProfile.Add<Vignette>(true);
            vignette.color.overrideState      = true;
            vignette.color.value              = new Color(0.01f, 0.14f, 0.22f, 1f);
            vignette.intensity.overrideState  = true;
            vignette.intensity.value          = 0.26f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value         = 0.65f;

            // Subtle sunlit underwater distance softness (keeps player & near rocks sharp!)
            var dof = runtimeProfile.Add<DepthOfField>(true);
            dof.mode.overrideState               = true;
            dof.mode.value                       = DepthOfFieldMode.Gaussian;
            dof.gaussianStart.overrideState      = true;
            dof.gaussianStart.value              = 7.5f;
            dof.gaussianEnd.overrideState        = true;
            dof.gaussianEnd.value                = 28f;
            dof.gaussianMaxRadius.overrideState  = true;
            dof.gaussianMaxRadius.value          = 0.45f;

            // Soft glow on overhead sunlit water ripples & bubbles
            var bloom = runtimeProfile.Add<Bloom>(true);
            bloom.threshold.overrideState = true;
            bloom.threshold.value         = 0.85f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value         = 0.36f;
            bloom.scatter.overrideState   = true;
            bloom.scatter.value           = 0.70f;

            underwaterVolume.profile = runtimeProfile;
        }

        private void SetupUnderwaterParticles()
        {
            // Procedural soft circular bubble/plankton glow sprite
            const int sz = 32;
            bubbleTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            bubbleTex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < sz; y++)
            {
                float ny = (y / (float)(sz - 1)) * 2f - 1f;
                for (int x = 0; x < sz; x++)
                {
                    float nx = (x / (float)(sz - 1)) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    // Soft sunlit ring + gentle center glow like real tiny water bubbles / dust motes
                    float core = Mathf.Clamp01(1f - r);
                    float alpha = core * core * 0.85f;
                    bubbleTex.SetPixel(x, y, new Color(0.82f, 0.96f, 1f, alpha));
                }
            }
            bubbleTex.Apply();

            var psObj = new GameObject("UnderwaterMicroParticles");
            psObj.transform.SetParent(transform, false);
            psObj.transform.localPosition = new Vector3(0f, -0.3f, 2.2f);
            underwaterParticles = psObj.AddComponent<ParticleSystem>();

            var main = underwaterParticles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime   = new ParticleSystem.MinMaxCurve(2.2f, 4.5f);
            main.startSpeed      = new ParticleSystem.MinMaxCurve(0.08f, 0.32f);
            main.startSize       = new ParticleSystem.MinMaxCurve(0.025f, 0.085f);
            main.startColor      = new ParticleSystem.MinMaxGradient(
                new Color(0.68f, 0.94f, 1f, 0.42f),
                new Color(0.88f, 0.98f, 1f, 0.70f)
            );
            main.gravityModifier = -0.06f; // Gently drift upward like micro-bubbles!
            main.maxParticles    = 140;

            var em = underwaterParticles.emission;
            em.rateOverTime = 34f;
            em.enabled = false;

            var sh = underwaterParticles.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale     = new Vector3(9f, 4.5f, 9f);

            var colLife = underwaterParticles.colorOverLifetime;
            colLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) }
            );
            colLife.color = grad;

            var noise = underwaterParticles.noise;
            noise.enabled   = true;
            noise.strength  = 0.22f;
            noise.frequency = 0.45f;

            var rend = psObj.GetComponent<ParticleSystemRenderer>();
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (s == null) s = Shader.Find("Particles/Standard Unlit");
            if (s != null)
            {
                bubbleMat = new Material(s) { name = "UnderwaterBubbleParticleMat" };
                if (bubbleMat.HasProperty("_BaseMap")) bubbleMat.SetTexture("_BaseMap", bubbleTex);
                else bubbleMat.mainTexture = bubbleTex;
                if (bubbleMat.HasProperty("_Surface")) bubbleMat.SetFloat("_Surface", 1f);
                bubbleMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                bubbleMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                bubbleMat.SetInt("_ZWrite", 0);
                bubbleMat.renderQueue = 3005;
                rend.sharedMaterial = bubbleMat;
            }
        }

        private void OnDisable()
        {
            if (IsCameraUnderwater || UnderwaterBlend > 0f)
            {
                RestoreAboveWaterEnvironment();
                IsCameraUnderwater = false;
                UnderwaterBlend = 0f;
            }
        }

        private void OnDestroy()
        {
            RestoreAboveWaterEnvironment();
            if (runtimeProfile != null) Destroy(runtimeProfile);
            if (bubbleTex != null) Destroy(bubbleTex);
            if (bubbleMat != null) Destroy(bubbleMat);
        }

        private void LateUpdate()
        {
            if (waterSurfaceCollider == null)
            {
                var waterObj = GameObject.Find("River_Water_Surface");
                if (waterObj != null) waterSurfaceCollider = waterObj.GetComponent<Collider>();
            }

            Vector3 camPos = transform.position;
            float depth = -999f;
            bool overWater = false;

            Ray ray = new Ray(new Vector3(camPos.x, camPos.y + 25f, camPos.z), Vector3.down);
            bool hitWater = (waterSurfaceCollider != null && waterSurfaceCollider.Raycast(ray, out RaycastHit hit, 48f))
                         || Physics.Raycast(ray, out hit, 48f, 1 << 4, QueryTriggerInteraction.Ignore);
            if (hitWater)
            {
                overWater = true;
                depth = hit.point.y - camPos.y;
            }

            float blend = 0f;
            if (overWater && depth > -transitionStartAboveWater)
            {
                float span = Mathf.Max(0.02f, transitionStartAboveWater + fullUnderwaterDepth);
                blend = Mathf.Clamp01((depth + transitionStartAboveWater) / span);
                blend = blend * blend * (3f - 2f * blend);
            }

            UnderwaterBlend = blend;
            CameraSubmergeDepth = overWater ? Mathf.Max(0f, depth) : 0f;

            if (blend > 0.01f)
            {
                if (!IsCameraUnderwater)
                {
                    SaveAboveWaterEnvironment();
                    IsCameraUnderwater = true;
                }

                float depthT = Mathf.Clamp01(Mathf.Max(0f, depth) / 4.2f);
                float caveBlend = 0f;
                if (camPos.z > -50f && camPos.z < 30f && camPos.x > 64f)
                {
                    // Smooth natural tunnel-length transition from sunny outdoor river -> moody cave water!
                    float rawCave = Mathf.Clamp01((camPos.x - 65.5f) / 28.0f);
                    caveBlend = rawCave * rawCave * (3f - 2f * rawCave);
                }

                // 1) Crisp, deep physical aquatic visibility fog (outdoor water untouched; inside cave crystal-clear turquoise!)
                Color waterFog = Color.Lerp(shallowUnderwaterFog, deepUnderwaterFog, depthT);
                waterFog = Color.Lerp(waterFog, caveUnderwaterFog, caveBlend);

                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = Color.Lerp(origFogColor, waterFog, Mathf.Clamp01(blend * 1.15f));
                float outdoorDensity = Mathf.Lerp(minUnderwaterFogDensity, maxUnderwaterFogDensity, depthT);
                float targetDensity  = Mathf.Lerp(outdoorDensity, caveUnderwaterFogDensity, caveBlend);
                RenderSettings.fogDensity = Mathf.Lerp(0.008f, targetDensity, blend);

                // 2) Optical sunlight & ambient water filtering (keeps cave underwater clearly lit by crystal aqua bounce!)
                if (mainSun != null)
                {
                    float sunAtten = Mathf.Lerp(1f, underwaterSunScale * (1f - depthT * 0.25f) * (1f - caveBlend * 0.45f), blend);
                    mainSun.color          = Color.Lerp(origSunColor, underwaterSunColor, blend * 0.88f);
                    mainSun.intensity      = origSunIntensity * sunAtten;
                    mainSun.shadowStrength = Mathf.Lerp(origSunShadowStrength, 0.42f, blend);
                }
                RenderSettings.ambientSkyColor     = Color.Lerp(origAmbientSky, Color.Lerp(underwaterAmbientSky, caveAmbientSky, caveBlend), blend);
                RenderSettings.ambientEquatorColor = Color.Lerp(origAmbientEq,  Color.Lerp(underwaterAmbientEq,  caveAmbientEq,  caveBlend), blend);
                RenderSettings.ambientGroundColor  = Color.Lerp(origAmbientGnd, Color.Lerp(underwaterAmbientGnd, caveAmbientGnd, caveBlend), blend);

                // 3) Smooth URP HDR Volume post-processing (bright crystal clarity inside cave underwater, outdoor unchanged!)
                if (underwaterVolume != null)
                {
                    underwaterVolume.weight = blend;
                    if (colorAdj != null)
                    {
                        Color shallowFilter = new Color(0.64f, 0.94f, 0.99f, 1f);
                        Color deepFilter    = new Color(0.42f, 0.78f, 0.90f, 1f);
                        Color caveFilter    = new Color(0.72f, 0.92f, 0.98f, 1f);
                        Color outFilter     = Color.Lerp(shallowFilter, deepFilter, depthT);
                        colorAdj.colorFilter.value  = Color.Lerp(outFilter, caveFilter, caveBlend);
                        float outExposure = Mathf.Lerp(-0.08f, -0.32f, depthT);
                        // Balanced with above-water cave (-0.14 EV) -> clear riverbed visibility with ZERO bright flash!
                        colorAdj.postExposure.value = Mathf.Lerp(outExposure, -0.02f, caveBlend);
                    }
                    if (vignette != null)
                    {
                        float outVig = Mathf.Lerp(0.22f, 0.38f, depthT);
                        vignette.intensity.value = Mathf.Lerp(outVig, 0.19f, caveBlend);
                    }
                }

                // 4) Enable 3D volumetric drifting underwater micro-particles (both outdoors & inside cave!)
                if (underwaterParticles != null)
                {
                    var em = underwaterParticles.emission;
                    em.enabled = (blend > 0.25f);
                }
            }
            else if (IsCameraUnderwater)
            {
                IsCameraUnderwater = false;
                RestoreAboveWaterEnvironment();
            }
        }
    }
}
