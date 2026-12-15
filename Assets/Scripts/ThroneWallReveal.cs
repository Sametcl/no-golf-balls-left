using UnityEngine;
using UnityEngine.Events;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

namespace GolfPrototype
{
    /// <summary>
    /// Controls the secret rotating Stone Throne &amp; circular stone dais built into the cave crystal cove wall:
    /// - Starts rotated 180 deg around its vertical center Y-axis so the throne front &amp; CubeGlassShowcase stay
    ///   hidden inside the rock wall, exposing only the natural cavern stone backing to the player.
    /// - Automatically triggers RevealThrone() the instant all normal golf balls in GolfBallFieldManager
    ///   (or PlayerWallet global goal) are collected — or whenever RevealThrone() is invoked directly.
    /// - Rotates smoothly around Y to exact 0 deg front-facing alignment with soft deceleration, refreshes
    ///   the showcase's ReflectionProbe, unlocks CubeShowcaseController, and fires onRevealStart / onRevealComplete!
    /// </summary>
    public class ThroneWallReveal : MonoBehaviour
    {
        [Header("Rotating Pivot & References")]
        public Transform rotatingPivot;
        public CubeShowcaseController showcaseController;
        public ReflectionProbe showcaseReflectionProbe;

        [Header("Reveal Rotation Settings")]
        public bool startHiddenRotated180 = true;
        public float hiddenAngleOffset = 180f;
        public float revealDuration = 3.8f;

        [Header("Lifecycle Events")]
        public UnityEvent onRevealStart = new UnityEvent();
        public UnityEvent onRevealComplete = new UnityEvent();

        public bool IsRevealing { get; private set; }
        public bool IsRevealed { get; private set; }

        private Quaternion revealedLocalRotation;
        private Quaternion hiddenLocalRotation;
        private float revealElapsed;
        private bool subscribedField;
        private bool subscribedWallet;

        private void Awake()
        {
            if (rotatingPivot == null) rotatingPivot = transform;
            revealedLocalRotation = rotatingPivot.localRotation;
            hiddenLocalRotation   = revealedLocalRotation * Quaternion.Euler(0f, hiddenAngleOffset, 0f);

            if (startHiddenRotated180)
            {
                rotatingPivot.localRotation = hiddenLocalRotation;
                IsRevealed = false;
                if (showcaseController != null)
                {
                    showcaseController.SetInteractable(false);
                }
            }
            else
            {
                IsRevealed = true;
                if (showcaseController != null)
                {
                    showcaseController.SetInteractable(true);
                }
            }
        }

        private void OnEnable()
        {
            TryBindCompletionSources();
        }

        private void Start()
        {
            TryBindCompletionSources();
            // Always capture initial probe cubemap once so RealisticCubeGlass NEVER samples uninitialized grey!
            if (showcaseReflectionProbe != null)
            {
                showcaseReflectionProbe.RenderProbe();
            }
        }

        private void OnDisable()
        {
            if (subscribedField && GolfBallFieldManager.Instance != null)
            {
                GolfBallFieldManager.Instance.OnAllBallsCollected -= HandleAllBallsCollected;
                subscribedField = false;
            }
            if (subscribedWallet && PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnWalletChanged -= HandleWalletChanged;
                subscribedWallet = false;
            }
        }

        private void TryBindCompletionSources()
        {
            if (!subscribedField && GolfBallFieldManager.Instance != null)
            {
                GolfBallFieldManager.Instance.OnAllBallsCollected += HandleAllBallsCollected;
                subscribedField = true;
            }
            if (!subscribedWallet && PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnWalletChanged += HandleWalletChanged;
                subscribedWallet = true;
            }
        }

        private void HandleAllBallsCollected()
        {
            RevealThrone();
        }

        private void HandleWalletChanged()
        {
            if (IsRevealed || IsRevealing) return;
            var field = GolfBallFieldManager.Instance;
            if (field != null && field.TotalSpawnedBalls > 0 && field.RemainingBallCount == 0)
            {
                RevealThrone();
                return;
            }

            var wallet = PlayerWallet.Instance;
            if (wallet != null && wallet.globalGoalBalls > 0 && wallet.totalPlayerCollectedBalls >= wallet.globalGoalBalls)
            {
                RevealThrone();
            }
        }

        /// <summary>
        /// Smoothly rotates RotatingThronePivot around Y from its hidden 180 deg orientation to exact 0 deg
        /// facing the player, firing onRevealStart and onRevealComplete!
        /// </summary>
        [ContextMenu("Reveal Throne Now")]
        public void RevealThrone()
        {
            if (IsRevealed || IsRevealing) return;
            IsRevealing = true;
            revealElapsed = 0f;

            if (showcaseController != null)
            {
                showcaseController.SetInteractable(false);
            }

            onRevealStart?.Invoke();
            GolfShopUI.Instance?.ShowToast("Mağaranın derinliklerinde gizli bir taş mekanizma dönüyor...");
            Debug.Log("[ThroneWallReveal] Gizli Taş Taht açılıyor (180° -> 0°)!");
        }

        private void Update()
        {
            if (!subscribedField || !subscribedWallet)
            {
                TryBindCompletionSources();
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Editor / Dev Build test shortcut (F6) so you can immediately preview the rotating throne reveal!
            if (!IsRevealed && !IsRevealing && Keyboard.current != null && Keyboard.current.f6Key.wasPressedThisFrame)
            {
                RevealThrone();
            }
#endif

            if (!IsRevealing) return;

            revealElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(revealElapsed / Mathf.Max(0.25f, revealDuration));

            // Heavy stone-mechanism curve: smooth startup + long velvety deceleration locking into 0 deg!
            float smooth = t * t * (3f - 2f * t);
            float softOut = 1f - Mathf.Pow(1f - t, 3f);
            float eased = Mathf.Lerp(smooth, softOut, 0.42f);

            float currentAngle = Mathf.Lerp(hiddenAngleOffset, 0f, eased);
            rotatingPivot.localRotation = revealedLocalRotation * Quaternion.Euler(0f, currentAngle, 0f);
            Physics.SyncTransforms();

            if (t >= 1f)
            {
                rotatingPivot.localRotation = revealedLocalRotation;
                Physics.SyncTransforms();

                IsRevealing = false;
                IsRevealed  = true;

                // Update the CubeGlassShowcase Reflection Probe now that the throne faces the glowing blue cavern!
                if (showcaseReflectionProbe != null)
                {
                    showcaseReflectionProbe.RenderProbe();
                }

                // Unlock the realistic Cube Glass Showcase for [F] interaction!
                if (showcaseController != null)
                {
                    showcaseController.SetInteractable(true);
                }

                onRevealComplete?.Invoke();
                GolfShopUI.Instance?.ShowToast("Gizli Taş Taht Ortaya Çıktı! Cam fanusu [F] ile açabilirsin.");
                Debug.Log("[ThroneWallReveal] Taş Taht 0° ön cephede sabitlendi, ReflectionProbe güncellendi ve fanus açıldı!");
            }
        }
    }
}
