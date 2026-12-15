using UnityEngine;
using UnityEngine.InputSystem;

namespace GolfPrototype
{
    /// <summary>
    /// Interactive realistic Cube Glass Showcase mounted on the rotating Stone Throne:
    /// - Remains locked until ThroneWallReveal finishes rotating to 0 deg (SetInteractable(true)).
    /// - Player approaches CubeGlassDome and presses [F] -> calls OpenShowcase():
    ///   1) CubeGlassDome smoothly rises ~1.30 units upward (with gentle forward clearance past the carved
    ///      golf-ball crest) and STAYS VISIBLE &amp; HOVERING IN MID-AIR (never destroyed or hidden!).
    ///   2) DomeFogParticles stops emitting (StopEmitting) while live mist puffs billow outward and fade over ~1.8s.
    ///   3) Warm golden Point Light fades in dramatically, casting bright glints on the GoldenBall &amp; hovering glass cube!
    ///   4) After 1.2s delay, GoldenBall's SphereCollider activates so the player can collect it!
    /// </summary>
    [DefaultExecutionOrder(30)]
    public class CubeShowcaseController : MonoBehaviour
    {
        [Header("Cube Showcase References (Auto-Wired)")]
        public Transform cubeGlassDome;
        public BoxCollider cubeGlassCollider;
        public ParticleSystem domeFogParticles;
        public GameObject goldenBall;
        public SphereCollider goldenBallCollider;
        public Light goldenBallLight;
        public ReflectionProbe showcaseReflectionProbe;

        [Header("Showcase Opening Animation")]
        [Tooltip("Yükselme mesafesi (~1.30 birim — taş taht kemerine çarpmadan havada asılı kalır!).")]
        public float domeRiseHeight = 1.30f;
        [Tooltip("Üstteki taş golf topu kabartmasından temiz geçmek için hafif öne kayma (metre).")]
        public float domeRiseForwardClearance = 0.16f;
        public float domeRiseDuration = 1.80f;
        public float fogDisperseDuration = 1.80f;
        public float ballUnlockDelay = 1.20f;

        [Header("Golden Light & Ball Presentation")]
        public float targetGoldLightIntensity = 7.5f;
        public float ballSpinSpeed = 36f;

        [Header("Interaction & Reward")]
        public float interactRange = 4.8f;
        public int goldenBallCoinBonus = 500;

        public bool IsInteractable { get; private set; } = true;
        public bool IsOpened { get; private set; }
        public bool IsBallCollectible { get; private set; }
        public bool IsCollected { get; private set; }

        private Vector3 domeClosedLocalPos;
        private float openElapsed;
        private bool animatingOpen;
        private bool fogDispersing;
        private bool probeRefreshedAfterGlow;
        private bool drivingFPrompt;
        private bool drivingBallEPrompt;
        private float collectedFadeTimer;

        private ParticleSystem.Particle[] fogBuffer;
        private Vector3[] fogStartVel;
        private float[] fogStartSize;
        private byte[] fogStartAlpha;
        private int fogLiveCount;

        private Camera cachedCam;
        private FPSController cachedFps;

        private void Awake()
        {
            if (cubeGlassDome != null)
            {
                domeClosedLocalPos = cubeGlassDome.localPosition;
                if (cubeGlassCollider == null) cubeGlassCollider = cubeGlassDome.GetComponent<BoxCollider>();
            }

            if (goldenBall != null && goldenBallCollider == null)
            {
                goldenBallCollider = goldenBall.GetComponent<SphereCollider>();
            }

            // Guarantee exact closed starting state: ball collider OFF, golden light OFF!
            if (goldenBallCollider != null) goldenBallCollider.enabled = false;
            if (cubeGlassCollider != null) cubeGlassCollider.enabled = true;
            if (goldenBallLight != null)
            {
                goldenBallLight.intensity = 0f;
                goldenBallLight.enabled = false;
            }
        }

        public void SetInteractable(bool interactable)
        {
            IsInteractable = interactable;
            if (!interactable)
            {
                ClearPromptsIfOwned();
            }
        }

        /// <summary>
        /// Opens the Cube Glass Showcase: smoothly levitates CubeGlassDome +1.30 units (staying visible &amp; suspended!),
        /// stops &amp; disperses DomeFogParticles over ~1.8s, illuminates GoldenBall + glass glints, and unlocks pickup after 1.2s!
        /// </summary>
        [ContextMenu("Open Showcase Now")]
        public void OpenShowcase()
        {
            if (IsOpened) return;
            IsOpened = true;
            animatingOpen = true;
            openElapsed = 0f;
            probeRefreshedAfterGlow = false;

            ClearPromptsIfOwned();

            // Disable cube interaction collider once open so crosshair targets GoldenBall cleanly underneath!
            if (cubeGlassCollider != null)
            {
                cubeGlassCollider.enabled = false;
            }

            // Stop emitting new fog immediately & disperse live mist puffs softly outward over ~1.8s!
            if (domeFogParticles != null)
            {
                domeFogParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);

                int maxP = Mathf.Max(64, domeFogParticles.main.maxParticles);
                fogBuffer     = new ParticleSystem.Particle[maxP];
                fogStartVel   = new Vector3[maxP];
                fogStartSize  = new float[maxP];
                fogStartAlpha = new byte[maxP];

                fogLiveCount = domeFogParticles.GetParticles(fogBuffer);
                for (int i = 0; i < fogLiveCount; i++)
                {
                    Vector3 p = fogBuffer[i].position;
                    Vector3 radial = new Vector3(p.x, Mathf.Max(0.05f, p.y * 0.40f), p.z);
                    if (radial.sqrMagnitude < 0.0004f)
                    {
                        float ang = i * 2.39996f;
                        radial = new Vector3(Mathf.Cos(ang), 0.30f, Mathf.Sin(ang));
                    }
                    radial.Normalize();
                    fogStartVel[i]   = radial * Random.Range(0.26f, 0.54f) + Vector3.up * Random.Range(0.10f, 0.28f);
                    fogStartSize[i]  = fogBuffer[i].startSize;
                    fogStartAlpha[i] = fogBuffer[i].startColor.a;
                    fogBuffer[i].remainingLifetime = Mathf.Max(fogBuffer[i].remainingLifetime, fogDisperseDuration + 0.25f);
                    fogBuffer[i].startLifetime = Mathf.Max(fogBuffer[i].startLifetime, fogBuffer[i].remainingLifetime);
                }
                domeFogParticles.SetParticles(fogBuffer, fogLiveCount);
                fogDispersing = fogLiveCount > 0;
            }

            if (goldenBallLight != null)
            {
                goldenBallLight.enabled = true;
                goldenBallLight.intensity = 0f;
            }
        }

        public void CollectGoldenBall()
        {
            if (!IsBallCollectible || IsCollected) return;
            IsCollected = true;
            IsBallCollectible = false;

            if (goldenBallCollider != null) goldenBallCollider.enabled = false;
            if (goldenBall != null) goldenBall.SetActive(false);

            var wallet = PlayerWallet.Instance;
            if (wallet != null)
            {
                wallet.TryCollectBall(1);
                if (goldenBallCoinBonus > 0)
                {
                    wallet.AddBonusCoins(goldenBallCoinBonus);
                }
            }

            GolfGameHUD.Instance?.ShowBallPickupFeed(1, true);
            GolfShopUI.Instance?.ShowToast($"Efsanevi Altın Golf Topu Alındı! (+{goldenBallCoinBonus} Altın)");

            ClearPromptsIfOwned();
            collectedFadeTimer = 0.001f;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;

            if (animatingOpen)
            {
                UpdateOpeningSequence(dt);
            }

            if (IsOpened && !IsCollected)
            {
                if (goldenBall != null)
                {
                    goldenBall.transform.Rotate(Vector3.up, ballSpinSpeed * dt, Space.Self);
                }
                if (goldenBallLight != null && !animatingOpen)
                {
                    float pulse = 1.0f + 0.08f * Mathf.Sin(Time.time * 2.8f);
                    goldenBallLight.intensity = targetGoldLightIntensity * pulse;
                }
            }
            else if (IsCollected && collectedFadeTimer > 0f && goldenBallLight != null)
            {
                collectedFadeTimer += dt;
                float ft = Mathf.Clamp01(1f - collectedFadeTimer / 0.90f);
                goldenBallLight.intensity = targetGoldLightIntensity * ft;
                if (ft <= 0.001f)
                {
                    goldenBallLight.enabled = false;
                    collectedFadeTimer = 0f;
                }
            }

            HandlePlayerInteraction();
        }

        private void UpdateOpeningSequence(float dt)
        {
            openElapsed += dt;

            // 1) Smooth upward levitation (+1.30m) — STAYS 100% VISIBLE & SUSPENDED IN MID-AIR (never disappears!)
            if (cubeGlassDome != null)
            {
                float riseT = Mathf.Clamp01(openElapsed / Mathf.Max(0.1f, domeRiseDuration));
                float eased = Mathf.SmoothStep(0f, 1f, riseT);
                Vector3 offset = new Vector3(0f, domeRiseHeight * eased, domeRiseForwardClearance * eased);
                cubeGlassDome.localPosition = domeClosedLocalPos + offset;
            }

            // 2) Fog puffs drift gently outward & dissolve over ~1.8s
            if (fogDispersing && domeFogParticles != null && fogBuffer != null)
            {
                float fogT = Mathf.Clamp01(openElapsed / Mathf.Max(0.1f, fogDisperseDuration));
                float fadeAlpha = 1f - Mathf.SmoothStep(0f, 1f, fogT);
                float sizeBoost = Mathf.Lerp(1.0f, 1.85f, fogT);

                int count = domeFogParticles.GetParticles(fogBuffer);
                int n = Mathf.Min(count, fogLiveCount);
                for (int i = 0; i < n; i++)
                {
                    fogBuffer[i].position += fogStartVel[i] * dt;
                    fogBuffer[i].velocity = fogStartVel[i] * (1f - fogT * 0.65f);
                    fogBuffer[i].startSize = fogStartSize[i] * sizeBoost;
                    Color32 col = fogBuffer[i].startColor;
                    col.a = (byte)Mathf.RoundToInt(fogStartAlpha[i] * fadeAlpha);
                    fogBuffer[i].startColor = col;
                }
                domeFogParticles.SetParticles(fogBuffer, count);

                if (fogT >= 1.0f)
                {
                    domeFogParticles.Clear(true);
                    fogDispersing = false;
                }
            }

            // 3) Warm golden Point Light fades in smoothly, illuminating the golden ball & inner glass glints!
            if (goldenBallLight != null && !IsCollected)
            {
                float glowT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((openElapsed - 0.12f) / 1.50f));
                goldenBallLight.intensity = targetGoldLightIntensity * glowT;
            }

            // Refresh reflection probe once the dome is aloft & golden glow is active so glass catches golden reflections!
            if (!probeRefreshedAfterGlow && openElapsed >= domeRiseDuration * 0.92f)
            {
                probeRefreshedAfterGlow = true;
                if (showcaseReflectionProbe != null)
                {
                    showcaseReflectionProbe.RenderProbe();
                }
            }

            // 4) Enable GoldenBall SphereCollider cleanly after 1.2s delay!
            if (!IsBallCollectible && !IsCollected && openElapsed >= ballUnlockDelay)
            {
                IsBallCollectible = true;
                if (goldenBallCollider != null)
                {
                    goldenBallCollider.enabled = true;
                }
            }

            float totalDur = Mathf.Max(domeRiseDuration, Mathf.Max(fogDisperseDuration, ballUnlockDelay)) + 0.1f;
            if (openElapsed >= totalDur && !fogDispersing)
            {
                animatingOpen = false;
            }
        }

        private void HandlePlayerInteraction()
        {
            if (!IsInteractable || IsCollected)
            {
                ClearPromptsIfOwned();
                return;
            }

            if (cachedCam == null) cachedCam = Camera.main;
            if (cachedFps == null) cachedFps = FindFirstObjectByType<FPSController>();
            if (cachedCam == null) return;

            if (cachedFps != null && (cachedFps.IsUiOpen || cachedFps.IsDriving))
            {
                ClearPromptsIfOwned();
                return;
            }

            Vector3 refPos = cachedFps != null ? cachedFps.transform.position : cachedCam.transform.position;
            float dist = Vector3.Distance(refPos, transform.position + Vector3.up * 0.35f);
            if (dist > interactRange)
            {
                ClearPromptsIfOwned();
                return;
            }

            Ray aimRay = cachedCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            bool targetingCube = false;
            bool targetingBall = false;

            if (!IsOpened && cubeGlassCollider != null && cubeGlassCollider.enabled)
            {
                if (cubeGlassCollider.Raycast(aimRay, out _, interactRange + 2.2f))
                {
                    targetingCube = true;
                }
                else if (dist <= 3.3f)
                {
                    Vector3 toCube = (cubeGlassCollider.bounds.center - aimRay.origin).normalized;
                    if (Vector3.Dot(aimRay.direction, toCube) > 0.88f) targetingCube = true;
                }
            }
            else if (IsBallCollectible && goldenBallCollider != null && goldenBallCollider.enabled)
            {
                if (goldenBallCollider.Raycast(aimRay, out _, interactRange + 2.2f))
                {
                    targetingBall = true;
                }
                else if (dist <= 3.4f)
                {
                    Vector3 toBall = (goldenBallCollider.bounds.center - aimRay.origin).normalized;
                    if (Vector3.Dot(aimRay.direction, toBall) > 0.93f) targetingBall = true;
                }
            }

            var kb = Keyboard.current;

            if (targetingCube)
            {
                if (drivingBallEPrompt)
                {
                    drivingBallEPrompt = false;
                    GolfGameHUD.Instance?.SetBallPickupPrompt(false);
                }
                drivingFPrompt = true;
                GolfShopUI.Instance?.SetInteractPrompt(true, "[F] Cam Fanusu Aç");

                if (kb != null && kb.fKey.wasPressedThisFrame)
                {
                    OpenShowcase();
                }
            }
            else if (targetingBall)
            {
                if (drivingFPrompt)
                {
                    drivingFPrompt = false;
                    GolfShopUI.Instance?.SetInteractPrompt(false, "");
                }
                drivingBallEPrompt = true;
                GolfGameHUD.Instance?.SetBallPickupPrompt(true, "E", "ALTIN TOPU AL", false);

                if (kb != null && (kb.eKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame))
                {
                    CollectGoldenBall();
                }
            }
            else
            {
                ClearPromptsIfOwned();
            }
        }

        private void ClearPromptsIfOwned()
        {
            if (drivingFPrompt)
            {
                drivingFPrompt = false;
                GolfShopUI.Instance?.SetInteractPrompt(false, "");
            }
            if (drivingBallEPrompt)
            {
                drivingBallEPrompt = false;
                GolfGameHUD.Instance?.SetBallPickupPrompt(false);
            }
        }
    }
}
