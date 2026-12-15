using UnityEngine;
using UnityEngine.Rendering;

namespace GolfPrototype
{
    /// <summary>
    /// Localized moody cavern fog, eye-adaptation post-processing volume, ambient dimming &amp; natural
    /// daylight-spill attenuation controller.
    /// - Activates STRICTLY when the camera is inside the cave tunnel (below the outdoor golf grass!)
    ///   or inside the shifted cathedral hall outside the fence (X &gt;= 117).
    /// - Uses a silky 30m entrance-mouth daylight-spill &amp; eye-adaptation curve so entering from the
    ///   sunny golf course OR exiting back into daylight feels completely natural with ZERO pop!
    /// - Runs at DefaultExecutionOrder(60) strictly AFTER UnderwaterCameraFX(50) and cross-blends
    ///   seamlessly across the waterline so above-water cave and underwater cave stay balanced with ZERO flash.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public class CaveAtmosphereFogZone : MonoBehaviour
    {
        [Header("Moody Misty Cave Fog")]
        public Color caveMistFogColor = new Color(0.118f, 0.178f, 0.228f, 1f);
        [Range(0.005f, 0.06f)]
        public float caveMistFogDensity = 0.0205f;

        [Header("Subterranean Ambient & Natural Daylight Spill")]
        public Color caveAmbientSky = new Color(0.132f, 0.186f, 0.232f, 1f);
        public Color caveAmbientEq  = new Color(0.098f, 0.138f, 0.174f, 1f);
        public Color caveAmbientGnd = new Color(0.064f, 0.092f, 0.118f, 1f);
        public Color caveSunTint    = new Color(0.68f, 0.80f, 0.90f, 1f);
        [Range(0.0f, 0.5f)]
        public float caveSunScale   = 0.18f;

        [Header("Synchronized Local Post-Processing Profile")]
        [Tooltip("CaveAtmosphereProfile.asset — driven smoothly by CaveBlend so exposure/bloom/vignette adapt seamlessly with zero 1m pop or grass bleed!")]
        public VolumeProfile caveVolumeProfile;

        [Header("Eye-Adaptation Transition Speeds")]
        public float enterAdaptSpeed = 2.2f;
        public float exitAdaptSpeed  = 3.0f;

        public float CaveBlend { get; private set; }
        public float SunDimBlend { get; private set; }

        private static readonly int CaveCameraInsideId = Shader.PropertyToID("_CaveCameraInside");

        private UnderwaterCameraFX underwaterFx;
        private Volume smoothCaveVolume;
        private bool savedOutdoorBaseline;
        private bool wasApplyingCave;

        private bool origFogEnabled;
        private FogMode origFogMode;
        private Color origFogColor;
        private float origFogStart;
        private float origFogEnd;
        private float origFogDensity;

        private Color origAmbientSky;
        private Color origAmbientEq;
        private Color origAmbientGnd;

        private Light mainSun;
        private Color origSunColor;
        private float origSunIntensity;
        private float origSunShadowStrength;

        private void Awake()
        {
            underwaterFx = GetComponent<UnderwaterCameraFX>();
            SaveOutdoorBaseline();
            SetupSmoothCaveVolume();
            Shader.SetGlobalFloat(CaveCameraInsideId, 0f);
        }

        private void Start()
        {
            if (underwaterFx == null)
            {
                underwaterFx = GetComponent<UnderwaterCameraFX>();
            }
            if (!savedOutdoorBaseline)
            {
                SaveOutdoorBaseline();
            }
            if (smoothCaveVolume == null)
            {
                SetupSmoothCaveVolume();
            }
        }

        private void SetupSmoothCaveVolume()
        {
            if (caveVolumeProfile == null) return;
            var existing = transform.Find("CaveSmoothEyeAdapt_Volume");
            GameObject volObj = existing != null ? existing.gameObject : new GameObject("CaveSmoothEyeAdapt_Volume");
            if (existing == null) volObj.transform.SetParent(transform, false);

            smoothCaveVolume = volObj.GetComponent<Volume>();
            if (smoothCaveVolume == null) smoothCaveVolume = volObj.AddComponent<Volume>();
            smoothCaveVolume.isGlobal = true;
            smoothCaveVolume.priority = 10f; // Safely below UnderwaterCameraFX (12f)
            smoothCaveVolume.weight = 0f;
            smoothCaveVolume.sharedProfile = caveVolumeProfile;
        }

        private void SaveOutdoorBaseline()
        {
            if (savedOutdoorBaseline) return;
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
            savedOutdoorBaseline = true;
        }

        private void RestoreOutdoorBaseline()
        {
            if (!savedOutdoorBaseline) return;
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
            if (smoothCaveVolume != null) smoothCaveVolume.weight = 0f;
            wasApplyingCave = false;
        }

        private static float SmoothStep01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        /// <summary>
        /// Computes BOTH ambient/mist depth (caveTarget) AND natural daylight-spill attenuation (sunTarget)
        /// with a strict tunnel-ceiling height guard so walking on the sunny golf grass directly above the
        /// tunnel ALWAYS evaluates strictly to 0.
        /// </summary>
        private static void EvaluateCaveTargets(Vector3 camPos, out float caveTarget, out float sunTarget)
        {
            // 1) Shifted Cathedral Hall strictly outside the wooden fence (X >= 117.0)
            if (camPos.x >= 117.0f)
            {
                if (camPos.z > -48.0f && camPos.z < 26.0f && camPos.y < 18.8f)
                {
                    caveTarget = 1.0f;
                    sunTarget  = 1.0f;
                    return;
                }
                caveTarget = 0.0f;
                sunTarget  = 0.0f;
                return;
            }

            // 2) Sloping Arched Entrance Throat Tunnel (X in [66.0 .. 117.0], Z in [-30.8 .. -18.8])
            //    Starts easing gently right under the outer arch boulders (X=66) and deepens gradually over
            //    30-40m so outdoor daylight spills naturally into the cave mouth and warms cleanly on exit!
            if (camPos.x > 66.0f && camPos.z > -30.8f && camPos.z < -18.8f)
            {
                float uSlope = Mathf.Clamp01((112.0f - camPos.x) / (112.0f - 68.8f));
                float maxTunnelY = (camPos.x > 112.0f)
                    ? Mathf.Lerp(5.45f, 9.60f, Mathf.Clamp01((camPos.x - 112.0f) / 5.0f))
                    : (5.45f + 3.45f * uSlope);

                if (camPos.y < maxTunnelY)
                {
                    // Soft lateral feather right at the outer mouth boulders (X < 71) so grazing outside edge stays crisp
                    float lateralMargin = Mathf.Min(camPos.z - (-30.8f), (-18.8f) - camPos.z);
                    float mouthEdgeFeather = camPos.x < 72.0f ? Mathf.Clamp01(lateralMargin / 1.4f) : 1.0f;

                    // Ambient & mist ease smoothly across X = 66.5 -> 98.0 (31.5m silky cavern transition!)
                    caveTarget = SmoothStep01((camPos.x - 66.5f) / 31.5f) * mouthEdgeFeather;

                    // Sunlight spills deeper into the mouth before fading across X = 68.5 -> 109.0 (natural light filtering!)
                    sunTarget  = SmoothStep01((camPos.x - 68.5f) / 40.5f) * mouthEdgeFeather;
                    return;
                }
            }

            caveTarget = 0.0f;
            sunTarget  = 0.0f;
        }

        private void OnDisable()
        {
            if (wasApplyingCave && (underwaterFx == null || underwaterFx.UnderwaterBlend <= 0.01f))
            {
                RestoreOutdoorBaseline();
            }
            if (smoothCaveVolume != null) smoothCaveVolume.weight = 0f;
            CaveBlend = 0f;
            SunDimBlend = 0f;
            Shader.SetGlobalFloat(CaveCameraInsideId, 0f);
        }

        private void OnDestroy()
        {
            if (wasApplyingCave && (underwaterFx == null || underwaterFx.UnderwaterBlend <= 0.01f))
            {
                RestoreOutdoorBaseline();
            }
            Shader.SetGlobalFloat(CaveCameraInsideId, 0f);
        }

        private void LateUpdate()
        {
            if (!savedOutdoorBaseline) SaveOutdoorBaseline();

            EvaluateCaveTargets(transform.position, out float targetCave, out float targetSun);

            float dt = Time.deltaTime;
            float caveRate = (targetCave >= CaveBlend) ? enterAdaptSpeed : exitAdaptSpeed;
            float sunRate  = (targetSun >= SunDimBlend) ? enterAdaptSpeed : exitAdaptSpeed;
            float kCave = 1f - Mathf.Exp(-Mathf.Max(0.1f, caveRate) * dt);
            float kSun  = 1f - Mathf.Exp(-Mathf.Max(0.1f, sunRate) * dt);

            CaveBlend   = Mathf.Lerp(CaveBlend,   targetCave, kCave);
            SunDimBlend = Mathf.Lerp(SunDimBlend, targetSun,  kSun);
            if (targetCave <= 0.0001f && CaveBlend < 0.0015f) CaveBlend = 0f;
            if (targetSun  <= 0.0001f && SunDimBlend < 0.0015f) SunDimBlend = 0f;

            // Broadcast live eye-adaptation state to CaveTriplanar_URP & CaveEntranceVeil shaders!
            Shader.SetGlobalFloat(CaveCameraInsideId, CaveBlend);

            float uwBlend = (underwaterFx != null) ? underwaterFx.UnderwaterBlend : 0f;

            // Keep synchronized eye-adaptation Volume weight smoothly paired with CaveBlend & yielding underwater!
            if (smoothCaveVolume != null)
            {
                smoothCaveVolume.weight = CaveBlend * (1f - uwBlend);
            }

            // Yield 100% when fully submerged so UnderwaterCameraFX keeps balanced cave-water visibility!
            if (uwBlend >= 0.99f)
            {
                return;
            }

            // Smooth waterline cross-blend when breaching/diving inside the cave (ZERO 1-frame sunny flash!)
            if (uwBlend > 0.01f)
            {
                if (CaveBlend > 0.002f)
                {
                    float caveWeight = CaveBlend * (1f - uwBlend);
                    float sunWeight  = SunDimBlend * (1f - uwBlend);

                    RenderSettings.fog = true;
                    RenderSettings.fogMode = FogMode.ExponentialSquared;
                    RenderSettings.fogColor   = Color.Lerp(RenderSettings.fogColor, caveMistFogColor, caveWeight);
                    RenderSettings.fogDensity = Mathf.Lerp(RenderSettings.fogDensity, caveMistFogDensity, caveWeight);

                    RenderSettings.ambientSkyColor     = Color.Lerp(RenderSettings.ambientSkyColor, caveAmbientSky, caveWeight);
                    RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, caveAmbientEq, caveWeight);
                    RenderSettings.ambientGroundColor  = Color.Lerp(RenderSettings.ambientGroundColor, caveAmbientGnd, caveWeight);

                    if (mainSun != null)
                    {
                        mainSun.color     = Color.Lerp(mainSun.color, caveSunTint, sunWeight * 0.65f);
                        mainSun.intensity = Mathf.Lerp(mainSun.intensity, origSunIntensity * caveSunScale, sunWeight);
                    }
                    wasApplyingCave = true;
                }
                return;
            }

            // Above water: silky zero-pop outdoor <-> cave atmospheric transition!
            if (CaveBlend > 0.002f || SunDimBlend > 0.002f)
            {
                wasApplyingCave = true;

                // Cubic density start from near-zero (0.00015) matches Linear 150-500m outdoor horizon seamlessly
                // -> ZERO visible fog pop when crossing the cave entrance arch in either direction!
                float fogEase = CaveBlend * CaveBlend * (3f - 2f * CaveBlend);
                if (CaveBlend > 0.025f)
                {
                    RenderSettings.fog = true;
                    RenderSettings.fogMode = FogMode.ExponentialSquared;
                    RenderSettings.fogColor   = Color.Lerp(origFogColor, caveMistFogColor, Mathf.Clamp01(CaveBlend * 1.10f));
                    RenderSettings.fogDensity = Mathf.Lerp(0.00015f, caveMistFogDensity, fogEase);
                }
                else
                {
                    // Right at the outer arch threshold: preserve exact outdoor Linear horizon fog until inside arch!
                    RenderSettings.fog              = origFogEnabled;
                    RenderSettings.fogMode          = origFogMode;
                    RenderSettings.fogColor         = origFogColor;
                    RenderSettings.fogStartDistance = origFogStart;
                    RenderSettings.fogEndDistance   = origFogEnd;
                    RenderSettings.fogDensity       = origFogDensity;
                }

                RenderSettings.ambientSkyColor     = Color.Lerp(origAmbientSky, caveAmbientSky, CaveBlend);
                RenderSettings.ambientEquatorColor = Color.Lerp(origAmbientEq,  caveAmbientEq,  CaveBlend);
                RenderSettings.ambientGroundColor  = Color.Lerp(origAmbientGnd, caveAmbientGnd, CaveBlend);

                if (mainSun != null)
                {
                    mainSun.color          = Color.Lerp(origSunColor, caveSunTint, SunDimBlend * 0.65f);
                    mainSun.intensity      = Mathf.Lerp(origSunIntensity, origSunIntensity * caveSunScale, SunDimBlend);
                    mainSun.shadowStrength = Mathf.Lerp(origSunShadowStrength, 0.28f, SunDimBlend);
                }
            }
            else if (wasApplyingCave)
            {
                RestoreOutdoorBaseline();
            }
        }
    }
}
