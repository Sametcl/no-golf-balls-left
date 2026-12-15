using UnityEngine;
using UnityEngine.InputSystem;

namespace GolfPrototype
{
    /// <summary>
    /// Interactive mystical fog-filled Glass Dome Showcase holding a gleaming Golden Golf Ball:
    /// - Closed state: dense swirling mist inside the glass dome conceals the Golden Ball (SphereCollider disabled).
    /// - Player aims at / approaches the dome and presses [E] -> calls OpenDome():
    ///   1) GlassDome smoothly levitates +1.8 units upward (SmoothStep) and gently fades out near the apex.
    ///   2) DomeFogParticles stops emitting (StopEmitting) while live mist puffs billow outward and fade over ~1.8s.
    ///   3) Warm golden Point Light fades in dramatically around the revealed Golden Golf Ball.
    ///   4) After 1.0s delay, GoldenBall's SphereCollider activates so the player can collect it with [E]!
    /// </summary>
    [DefaultExecutionOrder(30)]
    public class GoldenBallShowcaseController : MonoBehaviour
    {
        [Header("Showcase References (Auto-Wired)")]
        public Transform glassDome;
        public Collider glassDomeCollider;
        public Renderer glassDomeRenderer;
        public ParticleSystem domeFogParticles;
        public GameObject goldenBall;
        public SphereCollider goldenBallCollider;
        public Light goldenBallLight;

        [Header("Dome Opening Animation")]
        public float domeRiseHeight = 1.8f;
        public float domeRiseDuration = 1.85f;
        public bool fadeDomeOnRise = true;
        public float fogDisperseDuration = 1.80f;
        public float ballUnlockDelay = 1.0f;

        [Header("Golden Light & Ball Presentation")]
        public float targetGoldLightIntensity = 6.5f;
        public float ballSpinSpeed = 34f;

        [Header("Interaction & Reward")]
        public float interactRange = 4.8f;
        public int goldenBallCoinBonus = 250;

        public bool IsOpened { get; private set; }
        public bool IsBallCollectible { get; private set; }
        public bool IsCollected { get; private set; }

        private Vector3 domeClosedLocalPos;
        private float openElapsed;
        private bool animatingOpen;
        private bool fogDispersing;
        private bool drivingHudPrompt;
        private float collectedFadeTimer;

        private Material domeRuntimeMat;
        private Color domeBaseColor = new Color(0.82f, 0.94f, 1.00f, 0.22f);
        private ParticleSystem.Particle[] fogBuffer;
        private Vector3[] fogStartVel;
        private float[] fogStartSize;
        private byte[] fogStartAlpha;
        private int fogLiveCount;

        private Camera cachedCam;
        private FPSController cachedFps;

        private void Awake()
        {
            if (glassDome != null)
            {
                domeClosedLocalPos = glassDome.localPosition;
                if (glassDomeCollider == null) glassDomeCollider = glassDome.GetComponent<Collider>();
                if (glassDomeRenderer == null) glassDomeRenderer = glassDome.GetComponent<Renderer>();
            }

            if (goldenBall != null && goldenBallCollider == null)
            {
                goldenBallCollider = goldenBall.GetComponent<SphereCollider>();
            }

            // Guarantee closed starting state per specification
            if (goldenBallCollider != null) goldenBallCollider.enabled = false;
            if (glassDomeCollider != null) glassDomeCollider.enabled = true;
            if (goldenBallLight != null)
            {
                goldenBallLight.intensity = 0f;
                goldenBallLight.enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (domeRuntimeMat != null)
            {
                Destroy(domeRuntimeMat);
                domeRuntimeMat = null;
            }
        }

        /// <summary>
        /// Triggers the dramatic showcase opening: lifts GlassDome +1.8 units, disperses interior fog over 1.8s,
        /// illuminates the Golden Golf Ball with warm golden light, and unlocks pickup after 1.0s!
        /// </summary>
        public void OpenDome()
        {
            if (IsOpened) return;
            IsOpened = true;
            animatingOpen = true;
            openElapsed = 0f;

            // Disable dome collider immediately so the player can cleanly inspect & target the Golden Ball inside
            if (glassDomeCollider != null)
            {
                glassDomeCollider.enabled = false;
            }

            // Instance dome material for smooth per-instance transparency fade without mutating shared asset
            if (fadeDomeOnRise && glassDomeRenderer != null)
            {
                domeRuntimeMat = glassDomeRenderer.material;
                if (domeRuntimeMat.HasProperty("_BaseColor"))
                {
                    domeBaseColor = domeRuntimeMat.GetColor("_BaseColor");
                }
            }

            // Stop emitting new mist & capture all live fog puffs for smooth outward expansion + fade out!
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
                    Vector3 radial = new Vector3(p.x, Mathf.Max(0.06f, p.y * 0.45f), p.z);
                    if (radial.sqrMagnitude < 0.0004f)
                    {
                        float ang = i * 2.39996f;
                        radial = new Vector3(Mathf.Cos(ang), 0.35f, Mathf.Sin(ang));
                    }
                    radial.Normalize();
                    fogStartVel[i]   = radial * Random.Range(0.28f, 0.56f) + Vector3.up * Random.Range(0.14f, 0.34f);
                    fogStartSize[i]  = fogBuffer[i].startSize;
                    fogStartAlpha[i] = fogBuffer[i].startColor.a;
                    // Extend remaining lifetime so our controlled fade curve finishes smoothly without abrupt pop
                    fogBuffer[i].remainingLifetime = Mathf.Max(fogBuffer[i].remainingLifetime, fogDisperseDuration + 0.2f);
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

        /// <summary>
        /// Collects the revealed Golden Golf Ball into PlayerWallet with celebratory feedback!
        /// </summary>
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
            GolfShopUI.Instance?.ShowToast($"Altın Golf Topu Alındı! (+{goldenBallCoinBonus} Altın)");

            ClearHudPromptIfOwned();
            collectedFadeTimer = 0.001f;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;

            // 1) Animate dome rise, fog dispersion, delayed ball unlock, and golden glow!
            if (animatingOpen)
            {
                UpdateOpeningSequence(dt);
            }

            // 2) Subtle majestic spin & warm light shimmer once revealed and not yet collected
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
                float ft = Mathf.Clamp01(1f - collectedFadeTimer / 0.85f);
                goldenBallLight.intensity = targetGoldLightIntensity * ft;
                if (ft <= 0.001f)
                {
                    goldenBallLight.enabled = false;
                    collectedFadeTimer = 0f;
                }
            }

            // 3) Crosshair Raycast + Proximity [E] Interaction (runs in LateUpdate cleanly after PlayerToolController!)
            HandlePlayerInteraction();
        }

        private void UpdateOpeningSequence(float dt)
        {
            openElapsed += dt;

            // a) Smooth upward dome elevation (+1.8 units via SmoothStep) + optional soft fade near apex
            if (glassDome != null)
            {
                float riseT = Mathf.Clamp01(openElapsed / Mathf.Max(0.05f, domeRiseDuration));
                float eased = Mathf.SmoothStep(0f, 1f, riseT);
                glassDome.localPosition = domeClosedLocalPos + Vector3.up * (domeRiseHeight * eased);

                if (fadeDomeOnRise && domeRuntimeMat != null && domeRuntimeMat.HasProperty("_BaseColor"))
                {
                    // Stay clearly visible during lift, then softly vanish across the last 45% of the ascent
                    float alphaFade = 1f - Mathf.SmoothStep(0.50f, 1.0f, riseT);
                    Color c = domeBaseColor;
                    c.a = domeBaseColor.a * alphaFade;
                    domeRuntimeMat.SetColor("_BaseColor", c);
                    if (domeRuntimeMat.HasProperty("_Smoothness"))
                    {
                        domeRuntimeMat.SetFloat("_Smoothness", 0.92f * alphaFade);
                    }
                    if (riseT >= 1.0f && glassDome.gameObject.activeSelf)
                    {
                        glassDome.gameObject.SetActive(false);
                    }
                }
            }

            // b) Outward fog billow & smooth alpha fade out over ~1.8 seconds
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

            // c) Smoothly illuminate the golden golf ball as mist clears
            if (goldenBallLight != null && !IsCollected)
            {
                float glowT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((openElapsed - 0.15f) / 1.45f));
                goldenBallLight.intensity = targetGoldLightIntensity * glowT;
            }

            // d) Activate GoldenBall SphereCollider after 1.0s delay so player can pick it up!
            if (!IsBallCollectible && !IsCollected && openElapsed >= ballUnlockDelay)
            {
                IsBallCollectible = true;
                if (goldenBallCollider != null)
                {
                    goldenBallCollider.enabled = true;
                }
            }

            // Finish animation once both dome rise and fog dispersion complete
            float totalDur = Mathf.Max(domeRiseDuration, Mathf.Max(fogDisperseDuration, ballUnlockDelay)) + 0.1f;
            if (openElapsed >= totalDur && !fogDispersing)
            {
                animatingOpen = false;
            }
        }

        private void HandlePlayerInteraction()
        {
            if (IsCollected)
            {
                ClearHudPromptIfOwned();
                return;
            }

            if (cachedCam == null) cachedCam = Camera.main;
            if (cachedFps == null) cachedFps = FindFirstObjectByType<FPSController>();
            if (cachedCam == null) return;

            if (cachedFps != null && (cachedFps.IsUiOpen || cachedFps.IsDriving))
            {
                ClearHudPromptIfOwned();
                return;
            }

            Vector3 refPos = cachedFps != null ? cachedFps.transform.position : cachedCam.transform.position;
            float dist = Vector3.Distance(refPos, transform.position + Vector3.up * 0.4f);
            if (dist > interactRange)
            {
                ClearHudPromptIfOwned();
                return;
            }

            Ray aimRay = cachedCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            bool targetingDome = false;
            bool targetingBall = false;

            if (!IsOpened && glassDomeCollider != null && glassDomeCollider.enabled)
            {
                // Direct crosshair hit on GlassDome collider OR close-range direct gaze toward showcase center
                if (glassDomeCollider.Raycast(aimRay, out _, interactRange + 2.2f))
                {
                    targetingDome = true;
                }
                else if (dist <= 3.1f)
                {
                    Vector3 toDome = (glassDomeCollider.bounds.center - aimRay.origin).normalized;
                    if (Vector3.Dot(aimRay.direction, toDome) > 0.90f) targetingDome = true;
                }
            }
            else if (IsBallCollectible && goldenBallCollider != null && goldenBallCollider.enabled)
            {
                if (goldenBallCollider.Raycast(aimRay, out _, interactRange + 2.2f))
                {
                    targetingBall = true;
                }
                else if (dist <= 3.2f)
                {
                    Vector3 toBall = (goldenBallCollider.bounds.center - aimRay.origin).normalized;
                    if (Vector3.Dot(aimRay.direction, toBall) > 0.94f) targetingBall = true;
                }
            }

            var kb = Keyboard.current;

            if (targetingDome)
            {
                drivingHudPrompt = true;
                GolfGameHUD.Instance?.SetBallPickupPrompt(true, "E", "FANUSU AÇ", false);
                if (kb != null && kb.eKey.wasPressedThisFrame)
                {
                    OpenDome();
                    ClearHudPromptIfOwned();
                }
            }
            else if (targetingBall)
            {
                drivingHudPrompt = true;
                GolfGameHUD.Instance?.SetBallPickupPrompt(true, "E", "ALTIN TOPU AL", false);
                if (kb != null && kb.eKey.wasPressedThisFrame)
                {
                    CollectGoldenBall();
                }
            }
            else
            {
                ClearHudPromptIfOwned();
            }
        }

        private void ClearHudPromptIfOwned()
        {
            if (!drivingHudPrompt) return;
            drivingHudPrompt = false;
            GolfGameHUD.Instance?.SetBallPickupPrompt(false);
        }
    }
}
