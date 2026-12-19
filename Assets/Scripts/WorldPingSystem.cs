using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace GolfPrototype
{
    /// <summary>
    /// Middle-click tactical ping &amp; live distance marker system:
    /// - Press Middle Mouse Button while aiming to mark any ground, structure, water surface, cave surface, or vehicle.
    /// - Displays a crisp HUD diamond pin + live distance readout in meters ("42m") locked to the 3D world point.
    /// - Clamps smoothly to the screen border with a rotating directional arrow when the marked spot is off-screen.
    /// - Spawns a surface-aligned 3D pulsing sonar ring and a soft vertical holographic light beacon at the target.
    /// - Middle-click directly over the active marker to cancel/clear it, or click elsewhere to move it immediately.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public class WorldPingSystem : MonoBehaviour
    {
        public static WorldPingSystem Instance { get; private set; }

        [Header("Ping Behavior")]
        [Tooltip("Maximum raycast distance in meters for placing a ping.")]
        public float maxPingDistance = 500f;

        [Tooltip("How long a ping remains active in seconds (0 = stays until cancelled or moved).")]
        public float pingLifetime = 20f;

        [Tooltip("Duration of the smooth fade-out at the end of the ping's lifetime.")]
        public float fadeOutDuration = 1.25f;

        [Tooltip("Screen-space radius (in 1920x1080 reference pixels) around the active ping where middle-click cancels it.")]
        public float cancelScreenRadiusPx = 46f;

        [Header("Visuals & Audio")]
        public Color accentColor = new Color(0.97f, 0.80f, 0.20f, 1.00f);
        public bool enableSound = true;
        [Range(0f, 1f)]
        public float pingSoundVolume = 0.24f;

        public bool HasActivePing => pingActive;
        public Vector3 ActivePingPosition => pingWorldPos;
        public float ActivePingDistanceMeters => currentDistanceMeters;

        // Cached scene references
        private FPSController fpsController;
        private UnderwaterCameraFX underwaterFx;
        private Camera cachedCamera;
        private int raycastLayerMask;
        private readonly RaycastHit[] rayHits = new RaycastHit[32];

        // Active ping state
        private bool pingActive;
        private Vector3 pingWorldPos;
        private Vector3 pingNormal = Vector3.up;
        private Transform attachedTransform;
        private Vector3 attachedLocalPos;
        private Vector3 attachedLocalNormal = Vector3.up;
        private float pingAge;
        private float currentDistanceMeters;
        private int lastDisplayedMeters = -1;
        private bool isAimingAtActivePing;

        // 2D Overlay HUD elements
        private Canvas pingCanvas;
        private RectTransform canvasRect;
        private GameObject markerRootObj;
        private RectTransform markerRootRt;
        private CanvasGroup markerCanvasGroup;

        private RectTransform onScreenGroupRt;
        private RectTransform pinVisualRt;
        private Image pinDiamondImg;
        private Image pinTipImg;
        private Image uiSonarRingImg;
        private RectTransform uiSonarRingRt;
        private RectTransform distancePillRt;
        private Image distancePillBg;
        private Text distanceText;
        private GameObject cancelHintObj;
        private Text cancelHintText;
        private RectTransform offscreenArrowRt;
        private Image offscreenArrowImg;

        // Generated UI textures/sprites & fonts
        private Font uiFontBold;
        private Font uiFontRegular;
        private Sprite spPinDiamond;
        private Sprite spPinTip;
        private Sprite spSonarRing;
        private Sprite spDistancePill;
        private Sprite spOffscreenArrow;

        // 3D World-space beacon elements
        private GameObject beaconRoot;
        private Transform baseRingT;
        private Transform rippleRingT;
        private Transform beamT;
        private Mesh ringMesh;
        private Mesh beamMesh;
        private Material baseRingMat;
        private Material rippleRingMat;
        private Material beamMat;
        private Texture2D beamFadeTex;

        // Procedural audio
        private AudioSource audioSource;
        private AudioClip placeClip;
        private AudioClip cancelClip;

        // Layout constants (1920x1080 reference space)
        private const float EdgePadX = 68f;
        private const float EdgePadTop = 112f;
        private const float EdgePadBottom = 132f;
        private const float PillHeight = 34f;
        private const float OnScreenPillOffsetY = 56f;
        private const float OnScreenPinOffsetY = 24f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance != null) return;
            if (FindFirstObjectByType<WorldPingSystem>() != null) return;

            // Attach automatically in any playable scene with a player or camera
            if (FindFirstObjectByType<FPSController>() == null && Camera.main == null) return;

            var host = new GameObject("WorldPingSystem");
            host.AddComponent<WorldPingSystem>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            BuildRaycastMask();
            InitFonts();
            BuildProceduralSprites();
            BuildPingOverlayUI();
            BuildWorldBeacon();
            BuildProceduralAudio();
        }

        private void Start()
        {
            ResolveSceneReferences();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;

            if (pingCanvas != null) Destroy(pingCanvas.gameObject);
            if (beaconRoot != null) Destroy(beaconRoot);

            DestroySpriteAndTexture(spPinDiamond);
            DestroySpriteAndTexture(spPinTip);
            DestroySpriteAndTexture(spSonarRing);
            DestroySpriteAndTexture(spDistancePill);
            DestroySpriteAndTexture(spOffscreenArrow);

            if (ringMesh != null) Destroy(ringMesh);
            if (beamMesh != null) Destroy(beamMesh);
            if (baseRingMat != null) Destroy(baseRingMat);
            if (rippleRingMat != null) Destroy(rippleRingMat);
            if (beamMat != null) Destroy(beamMat);
            if (beamFadeTex != null) Destroy(beamFadeTex);
            if (placeClip != null) Destroy(placeClip);
            if (cancelClip != null) Destroy(cancelClip);
        }

        private void Update()
        {
            ResolveSceneReferences();

            bool uiBlocked = IsGameplayUiBlocked();
            if (uiBlocked) return;

            var mouse = Mouse.current;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked && mouse.middleButton.wasPressedThisFrame)
            {
                HandleMiddleClick();
            }
        }

        private void LateUpdate()
        {
            if (!pingActive) return;

            Camera cam = GetActiveCamera();
            if (cam == null)
            {
                SetVisualsActive(false);
                return;
            }

            bool uiBlocked = IsGameplayUiBlocked();

            // Update attached moving target (e.g., Golf Cart or Ragdoll) if any
            if (attachedTransform != null)
            {
                GolfCartController activeCart = (fpsController != null && fpsController.IsDriving)
                    ? GolfCartController.ActiveCart
                    : null;
                if (activeCart != null && attachedTransform == activeCart.transform)
                {
                    ClearPing(false);
                    return;
                }

                if (!attachedTransform.gameObject.activeInHierarchy)
                {
                    attachedTransform = null;
                }
                else
                {
                    pingWorldPos = attachedTransform.TransformPoint(attachedLocalPos);
                    pingNormal = attachedTransform.TransformDirection(attachedLocalNormal).normalized;
                    if (pingNormal.sqrMagnitude < 0.01f) pingNormal = Vector3.up;
                }
            }

            // Advance ping lifetime only while gameplay is active (pauses cleanly while browsing Shop/Quests)
            if (!uiBlocked)
            {
                pingAge += Time.deltaTime;
                if (pingLifetime > 0f && pingAge >= pingLifetime)
                {
                    ClearPing(false);
                    return;
                }
            }

            // Compute fade alpha near expiration
            float lifeAlpha = 1f;
            if (pingLifetime > 0f && fadeOutDuration > 0.01f)
            {
                float remaining = pingLifetime - pingAge;
                if (remaining < fadeOutDuration)
                {
                    lifeAlpha = Mathf.Clamp01(remaining / fadeOutDuration);
                    lifeAlpha = lifeAlpha * lifeAlpha * (3f - 2f * lifeAlpha);
                }
            }

            // Distance measured from the player's actual position (accurate in both FPS & TPS!)
            Vector3 measureOrigin = GetDistanceOrigin(cam);
            currentDistanceMeters = Vector3.Distance(measureOrigin, pingWorldPos);

            // Always update 3D beacon (stays visible in world)
            UpdateWorldBeacon(lifeAlpha, currentDistanceMeters);

            // Hide 2D overlay while Shop / Quests / Café / Inspect camera is open
            if (uiBlocked)
            {
                if (markerRootObj != null && markerRootObj.activeSelf) markerRootObj.SetActive(false);
                isAimingAtActivePing = false;
                return;
            }

            if (markerRootObj != null && !markerRootObj.activeSelf) markerRootObj.SetActive(true);
            UpdateOverlayMarker(cam, lifeAlpha);
        }

        // ---------------------------------------------------------------------
        // PUBLIC API
        // ---------------------------------------------------------------------
        public void PlacePing(Vector3 worldPos, Vector3 normal, Transform dynamicAttach = null)
        {
            pingActive = true;
            pingWorldPos = worldPos;
            pingNormal = normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.up;
            attachedTransform = dynamicAttach;
            if (attachedTransform != null)
            {
                attachedLocalPos = attachedTransform.InverseTransformPoint(worldPos);
                attachedLocalNormal = attachedTransform.InverseTransformDirection(pingNormal).normalized;
            }

            pingAge = 0f;
            lastDisplayedMeters = -1;
            isAimingAtActivePing = false;

            SetVisualsActive(true);
            PlayPingSound(placeClip, pingSoundVolume);
        }

        public void ClearPing(bool playSound = true)
        {
            if (!pingActive) return;
            pingActive = false;
            attachedTransform = null;
            isAimingAtActivePing = false;
            lastDisplayedMeters = -1;

            SetVisualsActive(false);

            if (playSound)
            {
                PlayPingSound(cancelClip, pingSoundVolume * 0.65f);
            }
        }

        // ---------------------------------------------------------------------
        // INPUT & RAYCASTING
        // ---------------------------------------------------------------------
        private void HandleMiddleClick()
        {
            Camera cam = GetActiveCamera();
            if (cam == null) return;

            // If aiming directly at the active on-screen ping (computed on the current frame), middle-click cancels it
            if (pingActive && IsCrosshairOverActivePing(cam))
            {
                ClearPing(true);
                return;
            }

            Ray ray = GetAimRay(cam);
            if (TryRaycastPingTarget(ray, cam, out RaycastHit bestHit))
            {
                Transform attachTarget = ResolveDynamicAttachTarget(bestHit.collider);
                PlacePing(bestHit.point, bestHit.normal, attachTarget);
            }
        }

        private bool IsCrosshairOverActivePing(Camera cam)
        {
            if (canvasRect == null || cam == null) return false;

            Vector3 camLocal = cam.transform.InverseTransformPoint(pingWorldPos);
            if (camLocal.z <= 0.05f) return false;

            Vector3 screenPt = cam.WorldToScreenPoint(pingWorldPos);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, new Vector2(screenPt.x, screenPt.y), null, out Vector2 localPt))
                return false;

            return localPt.magnitude <= cancelScreenRadiusPx;
        }

        private bool TryRaycastPingTarget(Ray ray, Camera cam, out RaycastHit bestHit)
        {
            bestHit = default;

            int mask = raycastLayerMask;
            // When camera is underwater, ignore the water surface layer so the player can ping underwater terrain/balls
            if (underwaterFx != null && underwaterFx.IsCameraUnderwater)
            {
                mask &= ~(1 << 4);
            }

            int hitCount = Physics.RaycastNonAlloc(ray, rayHits, maxPingDistance, mask, QueryTriggerInteraction.Ignore);
            if (hitCount <= 0) return false;

            // Sort only the returned hits by distance (insertion sort — tiny array, zero GC)
            for (int i = 1; i < hitCount; i++)
            {
                RaycastHit key = rayHits[i];
                int j = i - 1;
                while (j >= 0 && rayHits[j].distance > key.distance)
                {
                    rayHits[j + 1] = rayHits[j];
                    j--;
                }
                rayHits[j + 1] = key;
            }

            GolfCartController activeCart = (fpsController != null && fpsController.IsDriving)
                ? GolfCartController.ActiveCart
                : null;
            bool handsBusy = fpsController != null && fpsController.HandsBusy;

            // In TPS camera mode, determine a reference plane at the player's body so foliage behind the player's back isn't pinged accidentally
            bool filterBehindPlayer = false;
            Vector3 playerPlaneRef = Vector3.zero;
            if (fpsController != null && !IsDevNoclipActive())
            {
                bool drivingFps = activeCart != null && activeCart.isFirstPersonDriving;
                bool walkingTps = activeCart == null && fpsController.isThirdPerson;
                bool drivingTps = activeCart != null && !drivingFps;
                if (walkingTps || drivingTps)
                {
                    filterBehindPlayer = true;
                    playerPlaneRef = fpsController.cameraPivot != null
                        ? fpsController.cameraPivot.position
                        : (fpsController.transform.position + Vector3.up * 1.35f);
                }
            }

            bool hasFallback = false;
            RaycastHit fallbackHit = default;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = rayHits[i];
                Collider col = hit.collider;
                if (col == null) continue;

                // Skip player's own colliders / equipped tools
                if (fpsController != null && col.transform.IsChildOf(fpsController.transform))
                    continue;

                // Skip active Golf Cart colliders while driving
                if (activeCart != null && col.transform.IsChildOf(activeCart.transform))
                    continue;

                // Skip friend ragdoll if currently carried right in front of the player's face
                if (handsBusy && hit.distance < 2.2f && col.GetComponentInParent<FriendRagdollPart>() != null)
                    continue;

                if (filterBehindPlayer)
                {
                    float ahead = Vector3.Dot(hit.point - playerPlaneRef, ray.direction);
                    if (ahead < -0.15f)
                    {
                        if (!hasFallback)
                        {
                            fallbackHit = hit;
                            hasFallback = true;
                        }
                        continue;
                    }
                }

                bestHit = hit;
                return true;
            }

            if (hasFallback)
            {
                bestHit = fallbackHit;
                return true;
            }

            return false;
        }

        private static Transform ResolveDynamicAttachTarget(Collider col)
        {
            if (col == null) return null;

            var cart = col.GetComponentInParent<GolfCartController>();
            if (cart != null) return cart.transform;

            var friendPart = col.GetComponentInParent<FriendRagdollPart>();
            if (friendPart != null) return friendPart.transform;

            Rigidbody rb = col.attachedRigidbody;
            if (rb != null && !rb.isKinematic) return rb.transform;

            return null;
        }

        // ---------------------------------------------------------------------
        // 2D OVERLAY MARKER UPDATE (Screen Projection + Off-Screen Clamping)
        // ---------------------------------------------------------------------
        private void UpdateOverlayMarker(Camera cam, float lifeAlpha)
        {
            if (canvasRect == null || markerRootRt == null) return;

            // Update distance readout string only when integer meters change (zero GC!)
            int meters = Mathf.Max(0, Mathf.RoundToInt(currentDistanceMeters));
            if (meters != lastDisplayedMeters && distanceText != null)
            {
                lastDisplayedMeters = meters;
                string label = meters + "m";
                distanceText.text = label;

                if (distancePillRt != null)
                {
                    float pillW = Mathf.Clamp(28f + label.Length * 13.5f, 60f, 128f);
                    distancePillRt.sizeDelta = new Vector2(pillW, PillHeight);
                }
            }

            // Compute canvas half-extents & safe viewport margins
            Rect cRect = canvasRect.rect;
            float halfW = cRect.width * 0.5f;
            float halfH = cRect.height * 0.5f;
            float minX = -halfW + EdgePadX;
            float maxX = halfW - EdgePadX;
            float minY = -halfH + EdgePadBottom;
            float maxY = halfH - EdgePadTop;

            Vector3 camLocal = cam.transform.InverseTransformPoint(pingWorldPos);
            bool inFront = camLocal.z > 0.05f;
            bool offscreen;
            Vector2 canvasPos;
            Vector2 offscreenDir = Vector2.up;

            if (inFront)
            {
                Vector3 screenPt = cam.WorldToScreenPoint(pingWorldPos);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, new Vector2(screenPt.x, screenPt.y), null, out Vector2 localPt);

                if (localPt.x >= minX && localPt.x <= maxX && localPt.y >= minY && localPt.y <= maxY)
                {
                    offscreen = false;
                    canvasPos = localPt;
                }
                else
                {
                    offscreen = true;
                    offscreenDir = localPt.sqrMagnitude > 0.0001f ? localPt.normalized : Vector2.up;
                    canvasPos = IntersectRayWithBox(offscreenDir, minX, maxX, minY, maxY);
                }
            }
            else
            {
                offscreen = true;
                Vector2 dir = new Vector2(camLocal.x, camLocal.y);
                offscreenDir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.down;
                canvasPos = IntersectRayWithBox(offscreenDir, minX, maxX, minY, maxY);
            }

            markerRootRt.anchoredPosition = canvasPos;

            // Elastic pop-in bounce over the first 0.20s
            float popScale = 1f;
            float dropY = 0f;
            if (pingAge < 0.08f)
            {
                float t = pingAge / 0.08f;
                popScale = Mathf.Lerp(1.55f, 0.92f, t);
                dropY = Mathf.Lerp(26f, 0f, t);
            }
            else if (pingAge < 0.20f)
            {
                float t = (pingAge - 0.08f) / 0.12f;
                popScale = Mathf.Lerp(0.92f, 1.0f, t * t * (3f - 2f * t));
            }

            // Detect whether crosshair is aimed directly over the on-screen ping (for quick cancel feedback)
            isAimingAtActivePing = !offscreen && canvasPos.magnitude <= cancelScreenRadiusPx;
            float hoverScale = isAimingAtActivePing ? 1.08f : 1.0f;

            if (!offscreen)
            {
                if (onScreenGroupRt != null && !onScreenGroupRt.gameObject.activeSelf)
                    onScreenGroupRt.gameObject.SetActive(true);
                if (offscreenArrowRt != null && offscreenArrowRt.gameObject.activeSelf)
                    offscreenArrowRt.gameObject.SetActive(false);

                // Subtle smooth bob on pin + distance pill while anchor tip stays locked to the ground point
                float bobY = Mathf.Sin(pingAge * 3.8f) * 2.2f;
                if (pinVisualRt != null)
                {
                    pinVisualRt.anchoredPosition = new Vector2(0f, OnScreenPinOffsetY + bobY + dropY);
                    pinVisualRt.localScale = Vector3.one * (popScale * hoverScale);
                }

                if (distancePillRt != null)
                {
                    distancePillRt.anchoredPosition = new Vector2(0f, OnScreenPillOffsetY + bobY * 0.85f + dropY);
                    distancePillRt.localScale = Vector3.one * popScale;
                }

                if (cancelHintObj != null && cancelHintObj.activeSelf != isAimingAtActivePing)
                {
                    cancelHintObj.SetActive(isAimingAtActivePing);
                }

                // Expanding UI sonar ring on spawn + gentle periodic radar pulse
                UpdateUiSonarRing(lifeAlpha);
            }
            else
            {
                if (onScreenGroupRt != null && onScreenGroupRt.gameObject.activeSelf)
                    onScreenGroupRt.gameObject.SetActive(false);
                if (cancelHintObj != null && cancelHintObj.activeSelf)
                    cancelHintObj.SetActive(false);

                if (distancePillRt != null)
                {
                    distancePillRt.anchoredPosition = Vector2.zero;
                    distancePillRt.localScale = Vector3.one * (0.94f * popScale);
                }

                if (offscreenArrowRt != null)
                {
                    if (!offscreenArrowRt.gameObject.activeSelf)
                        offscreenArrowRt.gameObject.SetActive(true);

                    float hw = distancePillRt != null ? distancePillRt.sizeDelta.x * 0.5f : 34f;
                    float hh = distancePillRt != null ? distancePillRt.sizeDelta.y * 0.5f : 17f;
                    offscreenArrowRt.anchoredPosition = new Vector2(offscreenDir.x * (hw + 14f), offscreenDir.y * (hh + 14f));
                    float angleDeg = Mathf.Atan2(offscreenDir.y, offscreenDir.x) * Mathf.Rad2Deg - 90f;
                    offscreenArrowRt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
                }
            }

            if (markerCanvasGroup != null)
            {
                float baseAlpha = offscreen ? 0.90f : 1.0f;
                markerCanvasGroup.alpha = baseAlpha * lifeAlpha;
            }
        }

        private void UpdateUiSonarRing(float lifeAlpha)
        {
            if (uiSonarRingImg == null || uiSonarRingRt == null) return;

            // Initial punchy ripple (0..0.52s), then calm periodic pulse every 2.2s
            float cycleT = -1f;
            float maxAlpha = 0.85f;
            if (pingAge < 0.52f)
            {
                cycleT = pingAge / 0.52f;
                maxAlpha = 0.92f;
            }
            else
            {
                float rep = Mathf.Repeat(pingAge - 0.52f, 2.2f);
                if (rep < 0.65f)
                {
                    cycleT = rep / 0.65f;
                    maxAlpha = 0.42f;
                }
            }

            if (cycleT >= 0f)
            {
                float eased = 1f - (1f - cycleT) * (1f - cycleT);
                float sc = Mathf.Lerp(0.45f, 2.75f, eased);
                uiSonarRingRt.localScale = new Vector3(sc, sc, 1f);
                Color c = accentColor;
                c.a = (1f - cycleT) * (1f - cycleT) * maxAlpha * lifeAlpha;
                uiSonarRingImg.color = c;
                if (!uiSonarRingImg.gameObject.activeSelf) uiSonarRingImg.gameObject.SetActive(true);
            }
            else if (uiSonarRingImg.gameObject.activeSelf)
            {
                uiSonarRingImg.gameObject.SetActive(false);
            }
        }

        private static Vector2 IntersectRayWithBox(Vector2 dir, float minX, float maxX, float minY, float maxY)
        {
            float tx = Mathf.Abs(dir.x) > 1e-5f ? (dir.x > 0f ? maxX / dir.x : minX / dir.x) : float.MaxValue;
            float ty = Mathf.Abs(dir.y) > 1e-5f ? (dir.y > 0f ? maxY / dir.y : minY / dir.y) : float.MaxValue;
            float t = Mathf.Min(tx, ty);
            return new Vector2(Mathf.Clamp(dir.x * t, minX, maxX), Mathf.Clamp(dir.y * t, minY, maxY));
        }

        // ---------------------------------------------------------------------
        // 3D WORLD-SPACE BEACON UPDATE (Surface Ring + Ripple + Vertical Beam)
        // ---------------------------------------------------------------------
        private void UpdateWorldBeacon(float lifeAlpha, float distMeters)
        {
            if (beaconRoot == null) return;

            beaconRoot.transform.position = pingWorldPos + pingNormal * 0.035f;
            Quaternion surfaceRot = Quaternion.FromToRotation(Vector3.up, pingNormal);

            // Gentle distance scaling so the ground ring remains neat close-up and visible across the fairway
            float baseRadius = Mathf.Clamp(0.26f + distMeters * 0.0085f, 0.28f, 1.55f);
            float breathe = 1f + 0.055f * Mathf.Sin(pingAge * 4.2f);
            float spawnScale = pingAge < 0.14f ? Mathf.Lerp(0.35f, 1.0f, 1f - Mathf.Pow(1f - pingAge / 0.14f, 3f)) : 1f;

            if (baseRingT != null)
            {
                baseRingT.rotation = surfaceRot;
                float r = baseRadius * breathe * spawnScale;
                baseRingT.localScale = new Vector3(r, 1f, r);
                SetMaterialColor(baseRingMat, new Color(accentColor.r, accentColor.g, accentColor.b, 0.90f * lifeAlpha));
            }

            if (rippleRingT != null)
            {
                rippleRingT.rotation = surfaceRot;
                float pulseT = -1f;
                float pulsePeak = 0.85f;
                if (pingAge < 0.58f)
                {
                    pulseT = pingAge / 0.58f;
                    pulsePeak = 0.92f;
                }
                else
                {
                    float rep = Mathf.Repeat(pingAge - 0.58f, 1.85f);
                    if (rep < 0.72f)
                    {
                        pulseT = rep / 0.72f;
                        pulsePeak = 0.48f;
                    }
                }

                if (pulseT >= 0f)
                {
                    if (!rippleRingT.gameObject.activeSelf) rippleRingT.gameObject.SetActive(true);
                    float eased = 1f - (1f - pulseT) * (1f - pulseT);
                    float rr = baseRadius * Mathf.Lerp(0.55f, 2.55f, eased);
                    rippleRingT.localScale = new Vector3(rr, 1f, rr);
                    float a = (1f - pulseT) * (1f - pulseT) * pulsePeak * lifeAlpha;
                    SetMaterialColor(rippleRingMat, new Color(1f, 0.93f, 0.58f, a));
                }
                else if (rippleRingT.gameObject.activeSelf)
                {
                    rippleRingT.gameObject.SetActive(false);
                }
            }

            if (beamT != null)
            {
                // Show sleek vertical beacon column on floors/slopes/water; suppress on ceilings/overhangs
                bool showBeam = pingNormal.y >= -0.05f;
                if (beamT.gameObject.activeSelf != showBeam) beamT.gameObject.SetActive(showBeam);

                if (showBeam)
                {
                    beamT.rotation = Quaternion.identity;
                    float slopeFactor = Mathf.Clamp01(Mathf.InverseLerp(-0.05f, 0.45f, pingNormal.y));
                    float beamRadius = Mathf.Clamp(0.055f + distMeters * 0.0022f, 0.055f, 0.34f);
                    float beamHeight = Mathf.Lerp(1.6f, Mathf.Clamp(3.4f + distMeters * 0.048f, 3.4f, 11.5f), slopeFactor);
                    float heightGrow = pingAge < 0.18f ? Mathf.SmoothStep(0.15f, 1f, pingAge / 0.18f) : 1f;

                    beamT.localScale = new Vector3(beamRadius, beamHeight * heightGrow, beamRadius);
                    float beamAlpha = (0.34f + 0.06f * Mathf.Sin(pingAge * 4.2f)) * (0.45f + 0.55f * slopeFactor) * lifeAlpha;
                    SetMaterialColor(beamMat, new Color(accentColor.r, accentColor.g, accentColor.b, beamAlpha));
                }
            }
        }

        // ---------------------------------------------------------------------
        // SCENE HELPERS
        // ---------------------------------------------------------------------
        private void ResolveSceneReferences()
        {
            if (fpsController == null) fpsController = FindFirstObjectByType<FPSController>();
            if (underwaterFx == null) underwaterFx = FindFirstObjectByType<UnderwaterCameraFX>();
        }

        private Camera GetActiveCamera()
        {
            if (fpsController != null && fpsController.playerCamera != null && fpsController.playerCamera.isActiveAndEnabled)
                return fpsController.playerCamera;

            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
                cachedCamera = Camera.main;

            return cachedCamera;
        }

        private Ray GetAimRay(Camera cam)
        {
            if (fpsController != null && !fpsController.IsDriving && !IsDevNoclipActive())
            {
                return fpsController.AimRay;
            }
            return cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        }

        private static bool IsDevNoclipActive()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return DevNoclipController.IsNoclipActive;
#else
            return false;
#endif
        }

        private Vector3 GetDistanceOrigin(Camera cam)
        {
            if (fpsController != null)
            {
                if (fpsController.IsDriving && GolfCartController.ActiveCart != null)
                {
                    return GolfCartController.ActiveCart.transform.position;
                }
                return fpsController.transform.position;
            }
            return cam.transform.position;
        }

        private bool IsGameplayUiBlocked()
        {
            if (GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen) return true;
            if (GolfGameHUD.Instance != null && GolfGameHUD.Instance.IsQuestsOpen) return true;
            if (PlayerEmoteController.IsAnyWheelOpen) return true;
            if (fpsController != null && (fpsController.IsUiOpen || fpsController.IsInspecting)) return true;
            return false;
        }

        private void BuildRaycastMask()
        {
            int mask = ~0;
            mask &= ~(1 << 2); // Ignore Raycast
            mask &= ~(1 << 5); // UI
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);
            raycastLayerMask = mask;
        }

        private void SetVisualsActive(bool active)
        {
            if (markerRootObj != null) markerRootObj.SetActive(active);
            if (beaconRoot != null) beaconRoot.SetActive(active);
        }

        // ---------------------------------------------------------------------
        // BUILD 2D HUD OVERLAY
        // ---------------------------------------------------------------------
        private void InitFonts()
        {
            try
            {
                uiFontBold = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Bold", "Segoe UI Semibold", "Arial Bold", "Tahoma Bold" }, 22);
                uiFontRegular = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Semibold", "Segoe UI", "Arial" }, 16);
            }
            catch
            {
                uiFontBold = null;
                uiFontRegular = null;
            }

            Font fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFontBold == null) uiFontBold = fallback;
            if (uiFontRegular == null) uiFontRegular = fallback;
        }

        private void BuildPingOverlayUI()
        {
            var canvasObj = new GameObject("WorldPingHUDCanvas");
            pingCanvas = canvasObj.AddComponent<Canvas>();
            pingCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            pingCanvas.sortingOrder = 5; // Cleanly beneath main HUD (10) and Shop modal (20)

            var scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasRect = canvasObj.GetComponent<RectTransform>();

            // Root container positioned at projected world point (or clamped screen edge)
            markerRootObj = new GameObject("PingMarkerRoot");
            markerRootObj.transform.SetParent(canvasObj.transform, false);
            markerRootRt = markerRootObj.AddComponent<RectTransform>();
            markerRootRt.anchorMin = markerRootRt.anchorMax = markerRootRt.pivot = new Vector2(0.5f, 0.5f);
            markerRootRt.sizeDelta = new Vector2(140f, 120f);
            markerCanvasGroup = markerRootObj.AddComponent<CanvasGroup>();
            markerCanvasGroup.blocksRaycasts = false;
            markerCanvasGroup.interactable = false;

            // On-screen elements (anchor tip, expanding sonar ring, diamond emblem)
            var onScreenObj = new GameObject("OnScreenVisuals");
            onScreenObj.transform.SetParent(markerRootObj.transform, false);
            onScreenGroupRt = onScreenObj.AddComponent<RectTransform>();
            onScreenGroupRt.anchorMin = onScreenGroupRt.anchorMax = onScreenGroupRt.pivot = new Vector2(0.5f, 0.5f);
            onScreenGroupRt.anchoredPosition = Vector2.zero;
            onScreenGroupRt.sizeDelta = new Vector2(120f, 120f);

            // Expanding sonar ring centered at exact projected point (0, 0)
            var sonarObj = new GameObject("SonarRing");
            sonarObj.transform.SetParent(onScreenObj.transform, false);
            uiSonarRingImg = sonarObj.AddComponent<Image>();
            uiSonarRingImg.sprite = spSonarRing;
            uiSonarRingImg.color = accentColor;
            uiSonarRingImg.raycastTarget = false;
            uiSonarRingRt = uiSonarRingImg.rectTransform;
            uiSonarRingRt.anchorMin = uiSonarRingRt.anchorMax = uiSonarRingRt.pivot = new Vector2(0.5f, 0.5f);
            uiSonarRingRt.anchoredPosition = Vector2.zero;
            uiSonarRingRt.sizeDelta = new Vector2(36f, 36f);

            // Pin visual (diamond + downward pointer tip)
            var pinObj = new GameObject("PinVisual");
            pinObj.transform.SetParent(onScreenObj.transform, false);
            pinVisualRt = pinObj.AddComponent<RectTransform>();
            pinVisualRt.anchorMin = pinVisualRt.anchorMax = pinVisualRt.pivot = new Vector2(0.5f, 0.5f);
            pinVisualRt.anchoredPosition = new Vector2(0f, OnScreenPinOffsetY);
            pinVisualRt.sizeDelta = new Vector2(40f, 44f);

            var diamondObj = new GameObject("DiamondIcon");
            diamondObj.transform.SetParent(pinObj.transform, false);
            pinDiamondImg = diamondObj.AddComponent<Image>();
            pinDiamondImg.sprite = spPinDiamond;
            pinDiamondImg.color = Color.white;
            pinDiamondImg.raycastTarget = false;
            var dRt = pinDiamondImg.rectTransform;
            dRt.anchorMin = dRt.anchorMax = dRt.pivot = new Vector2(0.5f, 0.5f);
            dRt.anchoredPosition = new Vector2(0f, 3f);
            dRt.sizeDelta = new Vector2(34f, 34f);

            var tipObj = new GameObject("PointerTip");
            tipObj.transform.SetParent(pinObj.transform, false);
            pinTipImg = tipObj.AddComponent<Image>();
            pinTipImg.sprite = spPinTip;
            pinTipImg.color = Color.white;
            pinTipImg.raycastTarget = false;
            var tRt = pinTipImg.rectTransform;
            tRt.anchorMin = tRt.anchorMax = tRt.pivot = new Vector2(0.5f, 0.5f);
            tRt.anchoredPosition = new Vector2(0f, -15f);
            tRt.sizeDelta = new Vector2(15f, 12f);

            // Distance Pill ("42m") — visible in both on-screen and off-screen modes!
            var pillObj = new GameObject("DistancePill");
            pillObj.transform.SetParent(markerRootObj.transform, false);
            distancePillBg = pillObj.AddComponent<Image>();
            distancePillBg.sprite = spDistancePill;
            distancePillBg.type = Image.Type.Sliced;
            distancePillBg.color = Color.white;
            distancePillBg.raycastTarget = false;
            distancePillRt = distancePillBg.rectTransform;
            distancePillRt.anchorMin = distancePillRt.anchorMax = distancePillRt.pivot = new Vector2(0.5f, 0.5f);
            distancePillRt.anchoredPosition = new Vector2(0f, OnScreenPillOffsetY);
            distancePillRt.sizeDelta = new Vector2(72f, PillHeight);

            var distTxtObj = new GameObject("DistanceText");
            distTxtObj.transform.SetParent(pillObj.transform, false);
            distanceText = distTxtObj.AddComponent<Text>();
            distanceText.font = uiFontBold;
            distanceText.fontStyle = FontStyle.Bold;
            distanceText.fontSize = 19;
            distanceText.alignment = TextAnchor.MiddleCenter;
            distanceText.color = Color.white;
            distanceText.text = "0m";
            distanceText.raycastTarget = false;
            distanceText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var dtRt = distanceText.rectTransform;
            dtRt.anchorMin = Vector2.zero;
            dtRt.anchorMax = Vector2.one;
            dtRt.offsetMin = Vector2.zero;
            dtRt.offsetMax = Vector2.zero;
            var dtShadow = distTxtObj.AddComponent<Shadow>();
            dtShadow.effectColor = new Color(0f, 0f, 0f, 0.78f);
            dtShadow.effectDistance = new Vector2(1.2f, -1.2f);

            // Subtle "Kaldır" label shown ONLY when aiming directly over the ping marker
            cancelHintObj = new GameObject("CancelHint");
            cancelHintObj.transform.SetParent(markerRootObj.transform, false);
            cancelHintText = cancelHintObj.AddComponent<Text>();
            cancelHintText.font = uiFontRegular;
            cancelHintText.fontStyle = FontStyle.Bold;
            cancelHintText.fontSize = 13;
            cancelHintText.alignment = TextAnchor.MiddleCenter;
            cancelHintText.color = new Color(1f, 0.90f, 0.55f, 0.95f);
            cancelHintText.text = "Orta Tık: Kaldır";
            cancelHintText.raycastTarget = false;
            cancelHintText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var chRt = cancelHintText.rectTransform;
            chRt.anchorMin = chRt.anchorMax = chRt.pivot = new Vector2(0.5f, 0.5f);
            chRt.anchoredPosition = new Vector2(0f, -20f);
            chRt.sizeDelta = new Vector2(130f, 22f);
            var chOutline = cancelHintObj.AddComponent<Outline>();
            chOutline.effectColor = new Color(0.03f, 0.05f, 0.08f, 0.88f);
            chOutline.effectDistance = new Vector2(1.1f, -1.1f);
            cancelHintObj.SetActive(false);

            // Off-screen rotating directional arrow
            var arrowObj = new GameObject("OffscreenArrow");
            arrowObj.transform.SetParent(markerRootObj.transform, false);
            offscreenArrowImg = arrowObj.AddComponent<Image>();
            offscreenArrowImg.sprite = spOffscreenArrow;
            offscreenArrowImg.color = Color.white;
            offscreenArrowImg.raycastTarget = false;
            offscreenArrowRt = offscreenArrowImg.rectTransform;
            offscreenArrowRt.anchorMin = offscreenArrowRt.anchorMax = offscreenArrowRt.pivot = new Vector2(0.5f, 0.5f);
            offscreenArrowRt.anchoredPosition = Vector2.zero;
            offscreenArrowRt.sizeDelta = new Vector2(22f, 22f);
            offscreenArrowRt.gameObject.SetActive(false);

            markerRootObj.SetActive(false);
        }

        // ---------------------------------------------------------------------
        // BUILD 3D WORLD BEACON (Procedural Ring & Soft Gradient Vertical Beam)
        // ---------------------------------------------------------------------
        private void BuildWorldBeacon()
        {
            beaconRoot = new GameObject("WorldPingBeacon");

            ringMesh = CreateAnnulusMesh(48, 0.72f, 1.0f);
            beamMesh = CreateCylinderBeamMesh(16, 1.0f, 1.0f);
            beamFadeTex = CreateVerticalBeamGradientTexture(8, 128);

            baseRingMat = CreateTransparentUrpMat("PingBaseRingMat", Texture2D.whiteTexture, false, 3020);
            rippleRingMat = CreateTransparentUrpMat("PingRippleRingMat", Texture2D.whiteTexture, true, 3021);
            beamMat = CreateTransparentUrpMat("PingBeamMat", beamFadeTex, true, 3019);

            baseRingT = CreateBeaconPart(beaconRoot.transform, "BaseRing", ringMesh, baseRingMat);
            rippleRingT = CreateBeaconPart(beaconRoot.transform, "RippleRing", ringMesh, rippleRingMat);
            beamT = CreateBeaconPart(beaconRoot.transform, "LightBeam", beamMesh, beamMat);

            beaconRoot.SetActive(false);
        }

        private static Transform CreateBeaconPart(Transform parent, string name, Mesh mesh, Material mat)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.layer = 2; // Ignore Raycast so beacon visuals never block subsequent pings
            var mf = obj.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = obj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return obj.transform;
        }

        private static Material CreateTransparentUrpMat(string matName, Texture2D mainTex, bool additive, int renderQueue)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");

            var mat = new Material(sh) { name = matName };
            if (mainTex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                else mat.mainTexture = mainTex;
            }
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f); // Double-sided
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = renderQueue;
            return mat;
        }

        private static void SetMaterialColor(Material mat, Color color)
        {
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
        }

        private static Mesh CreateAnnulusMesh(int segments, float innerR, float outerR)
        {
            var verts = new Vector3[segments * 2];
            var uvs = new Vector2[segments * 2];
            var tris = new int[segments * 6];

            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                verts[i * 2]     = new Vector3(c * innerR, 0f, s * innerR);
                verts[i * 2 + 1] = new Vector3(c * outerR, 0f, s * outerR);
                uvs[i * 2]       = new Vector2(i / (float)segments, 0f);
                uvs[i * 2 + 1]   = new Vector2(i / (float)segments, 1f);

                int next = (i + 1) % segments;
                int ti = i * 6;
                tris[ti + 0] = i * 2;
                tris[ti + 1] = next * 2 + 1;
                tris[ti + 2] = i * 2 + 1;
                tris[ti + 3] = i * 2;
                tris[ti + 4] = next * 2;
                tris[ti + 5] = next * 2 + 1;
            }

            var mesh = new Mesh { name = "PingAnnulusMesh" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh CreateCylinderBeamMesh(int segments, float radius, float height)
        {
            int vertCount = (segments + 1) * 2;
            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                float a = u * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);

                // Slightly tapered upward so the light column looks sleek & aerodynamic
                verts[i * 2]     = new Vector3(c * radius, 0f, s * radius);
                verts[i * 2 + 1] = new Vector3(c * radius * 0.42f, height, s * radius * 0.42f);
                uvs[i * 2]       = new Vector2(u, 0f);
                uvs[i * 2 + 1]   = new Vector2(u, 1f);
            }

            for (int i = 0; i < segments; i++)
            {
                int ti = i * 6;
                int v0 = i * 2;
                int v1 = v0 + 1;
                int v2 = v0 + 2;
                int v3 = v0 + 3;

                tris[ti + 0] = v0;
                tris[ti + 1] = v1;
                tris[ti + 2] = v3;
                tris[ti + 3] = v0;
                tris[ti + 4] = v3;
                tris[ti + 5] = v2;
            }

            var mesh = new Mesh { name = "PingLightBeamMesh" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Texture2D CreateVerticalBeamGradientTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = y / (float)(height - 1);
                // Smooth soft entrance at the ground, luminous lower core, seamless fade to 0 at top
                float bottomFade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(v / 0.06f));
                float topFade = Mathf.Pow(1f - v, 1.85f);
                float a = bottomFade * topFade;
                Color col = new Color(1f, 0.96f, 0.84f, a);
                for (int x = 0; x < width; x++)
                {
                    pixels[y * width + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        // ---------------------------------------------------------------------
        // PROCEDURAL ANTI-ALIASED UI SPRITES (Crisp at any resolution)
        // ---------------------------------------------------------------------
        private void BuildProceduralSprites()
        {
            spDistancePill = GolfGameHUD.CreateRoundedRectSprite(
                64, 12f, 2.2f,
                new Color(0.09f, 0.12f, 0.17f, 0.88f),
                new Color(accentColor.r, accentColor.g, accentColor.b, 0.92f));

            spPinDiamond = CreateDiamondPinSprite(128, accentColor);
            spPinTip = CreateDownArrowSprite(64, accentColor);
            spSonarRing = GolfGameHUD.CreateCircleSprite(128, 7.5f, Color.clear, Color.white);
            spOffscreenArrow = CreateUpChevronSprite(64, accentColor);
        }

        private static Sprite CreateDiamondPinSprite(int size, Color gold)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                mipMapBias = -0.35f,
                anisoLevel = 4
            };

            var pixels = new Color[size * size];
            float half = size * 0.5f;
            float outerR = half * 0.72f;
            float borderW = size * 0.055f;
            float coreR = half * 0.28f;
            float roundness = size * 0.08f;

            Color darkStroke = new Color(0.05f, 0.07f, 0.11f, 0.94f);
            Color goldTop = Color.Lerp(gold, Color.white, 0.22f);
            Color goldBottom = Color.Lerp(gold, new Color(0.76f, 0.44f, 0.04f, 1f), 0.28f);

            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1);
                Color gradGold = Color.Lerp(goldBottom, goldTop, ny);

                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) - half;
                    float py = (y + 0.5f) - half;

                    // Rotate 45 deg for crisp rounded diamond SDF
                    float rx = (px + py) * 0.70710678f;
                    float ry = (-px + py) * 0.70710678f;

                    float qx = Mathf.Abs(rx) - (outerR * 0.70710678f - roundness);
                    float qy = Mathf.Abs(ry) - (outerR * 0.70710678f - roundness);
                    float distOuter = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                                    + Mathf.Min(Mathf.Max(qx, qy), 0f) - roundness;

                    float outerA = Mathf.Clamp01(0.5f - distOuter);
                    if (outerA <= 0.001f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    float fillA = Mathf.Clamp01(0.5f - (distOuter + borderW));
                    Color col = Color.Lerp(darkStroke, gradGold, fillA);

                    // Crisp white inner diamond core
                    float distCore = (Mathf.Abs(px) + Mathf.Abs(py)) * 0.70710678f - coreR * 0.70710678f;
                    float coreA = Mathf.Clamp01(0.5f - distCore);
                    col = Color.Lerp(col, Color.white, coreA);

                    col.a *= outerA;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(true, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateDownArrowSprite(int size, Color gold)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                mipMapBias = -0.35f,
                anisoLevel = 4
            };

            var pixels = new Color[size * size];
            Color darkStroke = new Color(0.05f, 0.07f, 0.11f, 0.94f);
            Vector2 p0 = new Vector2(size * 0.14f, size * 0.84f);
            Vector2 p1 = new Vector2(size * 0.86f, size * 0.84f);
            Vector2 p2 = new Vector2(size * 0.50f, size * 0.14f);
            float borderW = size * 0.085f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = SignedDistanceTriangle(p, p0, p1, p2) - 1.5f;
                    float outerA = Mathf.Clamp01(0.5f - d);
                    if (outerA <= 0.001f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }
                    float innerA = Mathf.Clamp01(0.5f - (d + borderW));
                    Color col = Color.Lerp(darkStroke, gold, innerA);
                    col.a *= outerA;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(true, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateUpChevronSprite(int size, Color gold)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                mipMapBias = -0.35f,
                anisoLevel = 4
            };

            var pixels = new Color[size * size];
            Color darkStroke = new Color(0.05f, 0.07f, 0.11f, 0.94f);
            Vector2 p0 = new Vector2(size * 0.14f, size * 0.18f);
            Vector2 p1 = new Vector2(size * 0.86f, size * 0.18f);
            Vector2 p2 = new Vector2(size * 0.50f, size * 0.88f);
            float borderW = size * 0.085f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = SignedDistanceTriangle(p, p0, p1, p2) - 1.5f;
                    float outerA = Mathf.Clamp01(0.5f - d);
                    if (outerA <= 0.001f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }
                    float innerA = Mathf.Clamp01(0.5f - (d + borderW));
                    Color col = Color.Lerp(darkStroke, gold, innerA);
                    col.a *= outerA;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(true, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static float SignedDistanceTriangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
            Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d = Vector2.Min(
                Vector2.Min(
                    new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                    new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }

        private static void DestroySpriteAndTexture(Sprite sp)
        {
            if (sp == null) return;
            Texture2D tex = sp.texture;
            Destroy(sp);
            if (tex != null) Destroy(tex);
        }

        // ---------------------------------------------------------------------
        // PROCEDURAL TACTICAL PING AUDIO (Zero external asset dependencies)
        // ---------------------------------------------------------------------
        private void BuildProceduralAudio()
        {
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f; // Crisp 2D UI feedback

            placeClip = CreatePingChimeClip("PingPlaceSFX", 880f, 1320f, 0.20f);
            cancelClip = CreatePingChimeClip("PingCancelSFX", 620f, 420f, 0.11f);
        }

        private void PlayPingSound(AudioClip clip, float volume)
        {
            if (!enableSound || audioSource == null || clip == null || volume <= 0.001f) return;
            audioSource.PlayOneShot(clip, volume);
        }

        private static AudioClip CreatePingChimeClip(string clipName, float freqA, float freqB, float durationSec)
        {
            const int sampleRate = 44100;
            int sampleCount = Mathf.Max(64, Mathf.RoundToInt(sampleRate * durationSec));
            var samples = new float[sampleCount];

            double phase = 0.0;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleRate;
                float u = i / (float)(sampleCount - 1);

                // Smooth micro-attack to avoid clicks + crystalline exponential decay
                float attack = Mathf.Clamp01(t / 0.006f);
                float env = attack * Mathf.Exp(-u * 5.2f);

                // Phase-continuous two-note chime transition at 28% of duration
                float freq = u < 0.28f ? freqA : freqB;
                phase += (2.0 * Math.PI * freq) / sampleRate;

                float tone = Mathf.Sin((float)phase) * 0.72f
                           + Mathf.Sin((float)(phase * 2.0)) * 0.22f * Mathf.Exp(-u * 7.5f);

                samples[i] = Mathf.Clamp(tone * env, -1f, 1f);
            }

            var clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
