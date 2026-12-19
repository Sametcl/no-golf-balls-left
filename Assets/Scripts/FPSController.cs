using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GolfPrototype
{
    [RequireComponent(typeof(CharacterController))]
    public class FPSController : MonoBehaviour
    {
        [Header("Movement")]
        public float walkSpeed = 3.2f;       // Realistic brisk walk (~11.5 km/h, matches Walk stride cleanly)
        public float sprintSpeed = 6.0f;     // Energetic sprint (~21.6 km/h, realistically slower than Golf Cart!)
        public float jumpHeight = 1.65f;
        public float gravity = -20f;

        [Header("Stamina & Fatigue")]
        public float maxStamina = 100f;
        public float sprintStaminaDrain = 9.5f;          // ~10.5 seconds of continuous full sprint before getting exhausted
        public float staminaRegenIdle = 28f;             // Faster recovery when resting still
        public float staminaRegenWalk = 17f;             // Steady recovery while walking
        public float staminaRegenExhaustedMult = 0.72f;  // Slightly slower recovery right after exhausting
        public float staminaRegenDelay = 0.60f;          // Short pause before stamina refills
        public float exhaustedRecoveryRatio = 0.28f;     // Must recover to 28% before sprinting again
        public float exhaustedWalkSpeedMult = 0.78f;     // Noticeably slower tired walk while exhausted

        [Header("Water Buoyancy, Swimming & Diving")]
        public Collider waterSurfaceCollider;
        public float swimSpeed = 2.8f;
        public float swimSprintSpeed = 4.4f;
        public float diveVerticalSpeed = 3.4f;
        public float ascendVerticalSpeed = 3.8f;
        public float floatSubmergeDepth = 0.88f;
        public float buoyancyStrength = 14f;
        public float waterExitJumpSpeed = 8.5f;

        [Header("Camera & FPS/TPS")]
        public Transform cameraPivot;
        public Camera playerCamera;
        public GameObject characterVisual;
        public Animator characterAnimator;
        public bool isThirdPerson = true;
        public Vector3 fpsCamOffset = new Vector3(0f, 1.55f, 0f);
        public Vector3 tpsCamOffset = new Vector3(0f, 0.50f, -4.4f);
        public float cameraTransitionSpeed = 10f;

        [Header("Mouse Look")]
        public float mouseSensitivity = 0.14f;
        public float minPitch = -75f;
        public float maxPitch = 82f;

        [Header("Inspect Camera (hold Alt)")]
        public float inspectDistance = 2.1f;
        public float inspectMinDistance = 0.45f;
        public float inspectMaxDistance = 4.0f;

        [Header("Head Bob (FPS Only)")]
        public float bobSpeed = 9f;
        public float bobAmount = 0.04f;

        private CharacterController cc;
        private Vector3 startPos;
        private float verticalVelocity;
        private float pitch = 10f;
        private float bobTimer;
        private bool cursorLocked = true;

        // Alt basılıyken karakterin çevresinde dönen inceleme kamerası
        private bool inspecting, inspectFromFps;
        private float inspectBlend, inspectYaw, inspectPitch, inspectDist, inspectDistSmooth, inspectSafeDist, inspectLift;
        private float pitchBeforeInspect;
        private Vector3 inspectHands;
        private Transform inspectHandL, inspectHandR;
        private Ray aimRay;
        private GUIStyle inspectHudStyle;

        /// <summary>Alt ile karakter incelenirken true (tekerlek yakınlaştırır, nişangâh gizlenir).</summary>
        public bool IsInspecting => inspecting;
        internal bool CursorLocked => cursorLocked;

        /// <summary>Oyuncunun nişan ışını. İnceleme kamerası dönse de karakterin gerçek bakış yönünü verir.</summary>
        public Ray AimRay => inspectBlend > 0f || playerCamera == null
            ? aimRay
            : playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        private float currentTpsDistance = 0f;
        private float smoothedSafeDist = 4.4f;
        private float smoothedPivotY = 0f;
        private bool pivotYInitialized = false;
        private bool isInWater = false;
        private bool wasInWater = false;
        private bool uiOpen = false;
        private bool isDriving = false;
        private float currentStamina = 100f;
        private float staminaRegenCooldown = 0f;
        private bool isExhausted = false;
        private float animSpeedParam = 0f;
        private float animMoveXParam = 0f;
        private float animMoveZParam = 0f;
        private bool hasDirectionalAnimator = false;
        private bool hasSwimAnimator = false;
        private bool hasLocoRateParam = false;
        private float animLocoRate = 1f;
        // Adımların hazırlandığı gerçek hızlar (m/sn): sakin yürüyüş, hafif koşu, koşu
        private const float StrollPace = 1.7f, JogPace = 3.2f, RunPace = 6.0f;
        private bool hasJumpedParam = false; // çömelip sıçrama ile yerden düşmeyi ayırır
        private bool animatorParamsChecked = false;

        // True Full-Body First-Person (FPS) head/body visibility & adaptive camera state
        private readonly List<Renderer> headRenderers = new List<Renderer>();
        private readonly List<Renderer> bodyRenderers = new List<Renderer>();
        private bool renderersCached = false;
        private Vector3 visualBaseLocalPos = new Vector3(0f, -0.02f, 0f);
        private Quaternion visualBaseLocalRot = Quaternion.identity;
        private Vector3 smoothedFpsLocalPivot = new Vector3(0f, 1.46f, 0.12f);
        private bool fpsPivotInitialized = false;

        // Natural Turn-In-Place & Upper-Body Look-Around state (eliminates ice-skating spin while standing!)
        private float lastMouseYawDelta = 0f;
        private float visualYawOffset = 0f;
        private bool isTurningInPlace = false;
        private float turnDirection = 1f;
        private bool turnStepLeadRight = true;
        private float turnStepPhase = 0f;
        private float turnFootworkWeight = 0f;
        private float smoothedLookYaw = 0f;
        private float smoothedLookPitch = 0f;

        // Anti-stutter slope grounding & jump state
        private float airborneTime = 0f;
        private bool isJumping = false;
        private bool isExitingWaterJump = false;

        // Procedural swimming & 3D diving pose state
        private float swimPhase = 0f;
        private float swimHorizBlend = 0f;
        private float swimInputX = 0f;
        private float swimInputZ = 0f;
        private float swimVerticalPitch = 0f;
        private bool swimSprintActive = false;
        private bool isDivingUnderwater = false;
        private bool swimBonesCached = false;
        private Transform bHips, bSpine, bChest, bNeck, bHead;
        private Transform bUpperLegL, bLowerLegL, bFootL, bUpperLegR, bLowerLegR, bFootR;
        private Transform bUpperArmL, bLowerArmL, bUpperArmR, bLowerArmR;
        private Quaternion rHips, rSpine, rHead;
        private Quaternion rUpperLegL, rLowerLegL, rUpperLegR, rLowerLegR;
        private Quaternion rUpperArmL, rLowerArmL, rUpperArmR, rLowerArmR;

        private float baseWalkSpeed;
        private float baseSprintSpeed;
        private float baseJumpHeight;
        private float baseSwimSpeed;
        private float baseSwimSprintSpeed;
        private float baseMaxStamina;
        private float baseSprintDrain;
        private float baseRegenIdle;
        private float baseRegenWalk;
        private bool infiniteSprintUnlocked;

        // Temporary consumables buffs from Parking Lot Café (Büfe)
        private float cafeSpeedMult = 1f;
        private float cafeSpeedTimer = 0f;
        private float cafeDrainMult = 1f;
        private float cafeDrainTimer = 0f;
        private float cafeRegenMult = 1f;
        private float cafeRegenTimer = 0f;

        public bool HasActiveCafeBuff => cafeSpeedTimer > 0f || cafeDrainTimer > 0f || cafeRegenTimer > 0f;

        public void RestoreFullStamina()
        {
            currentStamina = maxStamina;
            isExhausted = false;
            staminaRegenCooldown = 0f;
        }

        public void ApplyCafeBuff(float speedMult, float drainMult, float regenMult, float durationSeconds)
        {
            RestoreFullStamina();
            if (speedMult > 1.001f)
            {
                cafeSpeedMult = Mathf.Max(cafeSpeedMult, speedMult);
                cafeSpeedTimer = Mathf.Max(cafeSpeedTimer, durationSeconds);
            }
            if (drainMult < 0.999f)
            {
                cafeDrainMult = Mathf.Min(cafeDrainMult, drainMult);
                cafeDrainTimer = Mathf.Max(cafeDrainTimer, durationSeconds);
            }
            if (regenMult > 1.001f)
            {
                cafeRegenMult = Mathf.Max(cafeRegenMult, regenMult);
                cafeRegenTimer = Mathf.Max(cafeRegenTimer, durationSeconds);
            }
        }

        public string GetActiveCafeBuffText()
        {
            var parts = new List<string>(3);
            if (cafeSpeedTimer > 0f) parts.Add($"Hız +{Mathf.RoundToInt((cafeSpeedMult - 1f) * 100f)}% ({Mathf.CeilToInt(cafeSpeedTimer)}sn)");
            if (cafeRegenTimer > 0f) parts.Add($"Yenilenme +{Mathf.RoundToInt((cafeRegenMult - 1f) * 100f)}% ({Mathf.CeilToInt(cafeRegenTimer)}sn)");
            if (cafeDrainTimer > 0f) parts.Add($"Dayanıklılık ({Mathf.CeilToInt(cafeDrainTimer)}sn)");
            return parts.Count > 0 ? string.Join("  |  ", parts) : string.Empty;
        }

        public void SetUiOpen(bool open)
        {
            uiOpen = open;
            SetCursorLock(!open);
        }

        public bool IsDriving => isDriving;
        public FriendCarryController Friend { get; private set; }
        public bool HandsBusy => Friend != null && Friend.HandsBusy;
        public bool IsUiOpen => uiOpen;
        public bool IsInWater => isInWater;
        public bool IsSprinting { get; private set; }
        public float HorizontalSpeed { get; private set; }
        /// <summary>Ayaklar yerde mi? (yokuşta anlık temas kaybı sayılmaz)</summary>
        public bool FeetOnGround => cc != null && !isInWater && !isJumping && !isExitingWaterJump && (cc.isGrounded || airborneTime < 0.22f);
        public bool IsTurningInPlace => turnFootworkWeight > 0.005f;
        public float StaminaNormalized => maxStamina > 0f ? Mathf.Clamp01(currentStamina / maxStamina) : 1f;
        public bool IsExhausted => isExhausted;

        /// <summary>
        /// Safely teleports the CharacterController player to a verified in-bounds point,
        /// resetting vertical velocity, swimming state, and camera pivot damping without sticking.
        /// </summary>
        public void TeleportToSafePosition(Vector3 targetPos, Quaternion? targetRot = null)
        {
            if (isDriving)
            {
                // Character rests & catches breath naturally while riding inside the Golf Cart
                if (currentStamina < maxStamina)
                {
                    currentStamina = Mathf.Min(maxStamina, currentStamina + staminaRegenIdle * Time.deltaTime);
                    if (isExhausted && currentStamina >= maxStamina * exhaustedRecoveryRatio)
                    {
                        isExhausted = false;
                    }
                }
                IsSprinting = false;
                HorizontalSpeed = 0f;
                return;
            }

            if (wasInWater)
            {
                ExitSwimMode();
            }

            if (cc != null) cc.enabled = false;
            transform.position = targetPos;
            if (targetRot.HasValue)
            {
                Vector3 e = targetRot.Value.eulerAngles;
                transform.rotation = Quaternion.Euler(0f, e.y, 0f);
            }

            verticalVelocity = 0f;
            isJumping = false;
            isExitingWaterJump = false;
            airborneTime = 0f;
            isInWater = false;
            pivotYInitialized = false;
            ResetTurnInPlaceState();

            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();
        }

        private void ResetTurnInPlaceState()
        {
            lastMouseYawDelta = 0f;
            visualYawOffset = 0f;
            isTurningInPlace = false;
            turnStepPhase = 0f;
            turnFootworkWeight = 0f;
            smoothedLookYaw = 0f;
            smoothedLookPitch = 0f;
            if (characterVisual != null && renderersCached)
            {
                characterVisual.transform.localRotation = visualBaseLocalRot;
            }
        }

        public void SetDrivingMode(bool driving)
        {
            StopInspect(true);
            isDriving = driving;
            if (cc != null) cc.enabled = !driving;

            animSpeedParam = 0f;
            verticalVelocity = 0f;
            airborneTime = 0f;
            isJumping = false;
            isExitingWaterJump = false;
            ResetTurnInPlaceState();

            if (wasInWater)
            {
                ExitSwimMode();
            }

            if (driving)
            {
                if (characterVisual != null)
                {
                    characterVisual.SetActive(true);
                    characterVisual.transform.localPosition = visualBaseLocalPos;
                    characterVisual.transform.localRotation = visualBaseLocalRot;
                    SetHeadShadowOnlyMode(false);
                }
                if (characterAnimator != null)
                {
                    EnsureAnimatorCapabilities();
                    animMoveXParam = 0f;
                    animMoveZParam = 0f;
                    if (hasDirectionalAnimator)
                    {
                        characterAnimator.SetFloat("MoveX", 0f);
                        characterAnimator.SetFloat("MoveZ", 0f);
                    }
                    if (hasSwimAnimator)
                    {
                        characterAnimator.SetBool("IsSwimming", false);
                    }
                    characterAnimator.SetFloat("Speed", 0f);
                    characterAnimator.SetBool("IsGrounded", true);
                    characterAnimator.Play(hasDirectionalAnimator ? "Locomotion" : "Idle", 0, 0f);
                    characterAnimator.Update(0f);
                    characterAnimator.enabled = false;
                }
            }
            else
            {
                if (characterAnimator != null)
                {
                    EnsureAnimatorCapabilities();
                    characterAnimator.enabled = true;
                    animMoveXParam = 0f;
                    animMoveZParam = 0f;
                    if (hasDirectionalAnimator)
                    {
                        characterAnimator.SetFloat("MoveX", 0f);
                        characterAnimator.SetFloat("MoveZ", 0f);
                    }
                    if (hasSwimAnimator)
                    {
                        characterAnimator.SetBool("IsSwimming", false);
                    }
                    characterAnimator.SetFloat("Speed", 0f);
                    characterAnimator.SetBool("IsGrounded", true);
                    characterAnimator.Play(hasDirectionalAnimator ? "Locomotion" : "Idle", 0, 0f);
                    characterAnimator.Update(0f);
                }
                if (playerCamera != null && cameraPivot != null)
                {
                    playerCamera.transform.SetParent(cameraPivot, false);
                    playerCamera.transform.localPosition = Vector3.zero;
                    playerCamera.transform.localRotation = Quaternion.identity;
                }
                pivotYInitialized = false;
                ApplyViewModeVisuals();
            }
        }

        public void ApplyMovementUpgrades(float speedMult, float jumpMult, float swimMult)
        {
            if (baseWalkSpeed <= 0f)
            {
                baseWalkSpeed = walkSpeed;
                baseSprintSpeed = sprintSpeed;
                baseJumpHeight = jumpHeight;
                baseSwimSpeed = swimSpeed;
                baseSwimSprintSpeed = swimSprintSpeed;
            }
            walkSpeed = baseWalkSpeed * speedMult;
            sprintSpeed = baseSprintSpeed * speedMult;
            jumpHeight = baseJumpHeight * jumpMult;
            swimSpeed = baseSwimSpeed * swimMult;
            swimSprintSpeed = baseSwimSprintSpeed * swimMult;
        }

        public void ApplyStaminaUpgrades(float bonusMaxStamina, float drainMultiplier, float regenMultiplier, bool infiniteSprint)
        {
            if (baseMaxStamina <= 0f)
            {
                baseMaxStamina = maxStamina;
                baseSprintDrain = sprintStaminaDrain;
                baseRegenIdle = staminaRegenIdle;
                baseRegenWalk = staminaRegenWalk;
            }
            float prevRatio = maxStamina > 0.01f ? Mathf.Clamp01(currentStamina / maxStamina) : 1f;
            maxStamina = baseMaxStamina + bonusMaxStamina;
            sprintStaminaDrain = infiniteSprint ? 0f : Mathf.Max(1.5f, baseSprintDrain * drainMultiplier);
            staminaRegenIdle = baseRegenIdle * regenMultiplier;
            staminaRegenWalk = baseRegenWalk * regenMultiplier;
            infiniteSprintUnlocked = infiniteSprint;

            if (infiniteSprintUnlocked)
            {
                isExhausted = false;
                currentStamina = maxStamina;
            }
            else
            {
                currentStamina = Mathf.Clamp(prevRatio * maxStamina, 0f, maxStamina);
            }
        }

        private void Awake()
        {
            cc = GetComponent<CharacterController>();
            Friend = gameObject.AddComponent<FriendCarryController>();
            startPos = transform.position;
            Physics.IgnoreLayerCollision(gameObject.layer, 4, true);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0)
            {
                Physics.IgnoreLayerCollision(gameObject.layer, boundaryLayer, false);
            }

            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>();
            }
            // Enforce crisp 16x Anisotropic Filtering + 4x MSAA + SMAA High so Golf Store & distant hills never blur or shimmer!
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            if (playerCamera != null)
            {
                playerCamera.allowMSAA = true;
                var uacd = playerCamera.GetComponent<UniversalAdditionalCameraData>();
                if (uacd != null)
                {
                    uacd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                    uacd.antialiasingQuality = AntialiasingQuality.High;
                    uacd.stopNaN = true;
                }
            }
            if (cameraPivot == null && playerCamera != null)
            {
                cameraPivot = playerCamera.transform.parent;
            }
            if (characterAnimator == null && characterVisual != null)
            {
                characterAnimator = characterVisual.GetComponentInChildren<Animator>();
            }
        }

        private void Start()
        {
            SetCursorLock(true);
            CacheCharacterRenderersAndBones();
            ApplyViewModeVisuals();

            if (waterSurfaceCollider == null)
            {
                var waterObj = GameObject.Find("River_Water_Surface");
                if (waterObj != null) waterSurfaceCollider = waterObj.GetComponent<Collider>();
            }

            Debug.Log("Karakter aktif! WASD: Yürü | Shift: Koş | Space: Zıpla / Yukarı Yüz | Ctrl/C: Suya Dal | V: FPS/TPS | E: Mağaza / Golf Arabası");
        }

        private void Update()
        {
            // Tick temporary Café (Büfe) buffs cleanly
            float buffDt = Time.deltaTime;
            if (cafeSpeedTimer > 0f)
            {
                cafeSpeedTimer -= buffDt;
                if (cafeSpeedTimer <= 0f) { cafeSpeedTimer = 0f; cafeSpeedMult = 1f; }
            }
            if (cafeDrainTimer > 0f)
            {
                cafeDrainTimer -= buffDt;
                if (cafeDrainTimer <= 0f) { cafeDrainTimer = 0f; cafeDrainMult = 1f; }
            }
            if (cafeRegenTimer > 0f)
            {
                cafeRegenTimer -= buffDt;
                if (cafeRegenTimer <= 0f) { cafeRegenTimer = 0f; cafeRegenMult = 1f; }
            }

            if (isDriving)
            {
                IsSprinting = false;
                HorizontalSpeed = 0f;
                lastMouseYawDelta = 0f;
                return;
            }

            if (uiOpen)
            {
                IsSprinting = false;
                HorizontalSpeed = 0f;
                lastMouseYawDelta = 0f;
                turnFootworkWeight = Mathf.MoveTowards(turnFootworkWeight, 0f, Time.deltaTime * 10f);
                UpdateCharacterAnimation(0f, 0f, 0f, !isInWater, isInWater);
                return;
            }

            lastMouseYawDelta = 0f;
            bool emoteWheelOpen = PlayerEmoteController.IsAnyWheelOpen;
            if (!emoteWheelOpen)
            {
                HandleCursorAndModeToggle();
                HandleInspectInput();
            }
            if (cursorLocked && !inspecting && !emoteWheelOpen)
            {
                HandleLook();
            }
            HandleMovement();

            if (transform.position.y < -12f)
            {
                cc.enabled = false;
                transform.position = startPos;
                verticalVelocity = 0f;
                pivotYInitialized = false;
                cc.enabled = true;
            }
        }

        private void LateUpdate()
        {
            if (uiOpen) StopInspect(true);
            if (isDriving)
            {
                // Character rests & catches breath naturally while riding inside the Golf Cart
                if (currentStamina < maxStamina)
                {
                    currentStamina = Mathf.Min(maxStamina, currentStamina + staminaRegenIdle * Time.deltaTime);
                    if (isExhausted && currentStamina >= maxStamina * exhaustedRecoveryRatio)
                    {
                        isExhausted = false;
                    }
                }
                IsSprinting = false;
                HorizontalSpeed = 0f;
                return;
            }

            if (isInWater && swimBonesCached)
            {
                if (hasSwimAnimator && characterAnimator != null && characterAnimator.isActiveAndEnabled)
                {
                    // Blender Swim_* clips drive full body & limbs via SwimLocomotion 2D BlendTree;
                    // apply ONLY subtle additive 3D dive/ascend pitch when actively diving/surfacing!
                    if (bHips != null && Mathf.Abs(swimVerticalPitch) > 0.25f)
                    {
                        float backAtten = 1f - Mathf.Clamp01(-swimInputZ) * 0.65f;
                        bHips.rotation = Quaternion.AngleAxis(swimVerticalPitch * backAtten, transform.right) * bHips.rotation;
                    }
                }
                else
                {
                    ApplyProceduralSwimPose();
                }
            }
            else if (!isInWater && swimBonesCached)
            {
                // 1) Natural head/shoulder look-around & grounded alternating footwork during Turn-In-Place!
                ApplyIdleLookAndTurnPose();

                // 2) Subtle natural athletic forearm lift ONLY in FPS while walking on land so white golf gloves
                //    enter the lower view edges organically (zero effect in TPS!)
                if (!isThirdPerson && animSpeedParam > 0.08f)
                {
                    float walkCarry = Mathf.Clamp01(animSpeedParam * 1.4f) * (1f - Mathf.Clamp01((animSpeedParam - 0.65f) / 0.35f) * 0.55f);
                    if (walkCarry > 0.02f)
                    {
                        float liftDeg = -16f * walkCarry;
                        if (bLowerArmL != null) bLowerArmL.rotation = Quaternion.AngleAxis(liftDeg, transform.right) * bLowerArmL.rotation;
                        if (bLowerArmR != null) bLowerArmR.rotation = Quaternion.AngleAxis(liftDeg, transform.right) * bLowerArmR.rotation;
                    }
                }
            }

            UpdateCameraPosition();
            ApplyInspectCamera();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) StopInspect(true); // Alt+Tab'da Alt'ın bırakıldığı görülmez
        }

        private void OnDisable() => StopInspect(true); // F5 serbest uçuşu bu bileşeni kapatır

        private void HandleInspectInput()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool held = kb != null && cursorLocked && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
            if (!held)
            {
                StopInspect(false);
                return;
            }
            if (!inspecting) StartInspect();
            if (mouse == null) return;

            Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;
            if (mouse.rightButton.isPressed)
            {
                inspectLift = Mathf.Clamp(inspectLift + delta.y * 0.02f, -0.75f, 0.85f);
            }
            else
            {
                inspectYaw += delta.x * 1.6f;
                inspectPitch = Mathf.Clamp(inspectPitch - delta.y * 1.3f, -50f, 80f);
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 20f) scroll /= 120f; // bazı fareler çentik başına 120 gönderir
            inspectDist = Mathf.Clamp(inspectDist * Mathf.Exp(-Mathf.Clamp(scroll, -1f, 1f) * 0.16f), inspectMinDistance, inspectMaxDistance);
        }

        private void StartInspect()
        {
            if (inspectBlend <= 0f)
            {
                inspectFromFps = !isThirdPerson;
                if (inspectFromFps)
                {
                    pitchBeforeInspect = pitch;
                    isThirdPerson = true;
                    ApplyViewModeVisuals();
                }
                inspectPitch = 12f;
                inspectYaw = 0f;
                inspectLift = 0f;
                inspectDist = inspectDistance;
                inspectDistSmooth = inspectSafeDist = smoothedSafeDist;
                inspectHands = Vector3.zero;
            }
            inspecting = true;
        }

        /// <summary>İncelemeyi hemen kapatır ve önceki bakış moduna (FPS/TPS) döner.</summary>
        public void EndInspect() => StopInspect(true);

        /// <summary>Kamerayı yerine döndürür; instant ise geçişsiz.</summary>
        private void StopInspect(bool instant)
        {
            if (!inspecting && (!instant || inspectBlend <= 0f)) return;
            if (inspecting && inspectBlend >= 1f) inspectYaw = Mathf.DeltaAngle(0f, inspectYaw); // en kısa yoldan dön
            inspecting = false;
            if (!instant && !inspectFromFps) return;

            inspectBlend = 0f;
            if (inspectFromFps)
            {
                inspectFromFps = false;
                isThirdPerson = false;
                pitch = pitchBeforeInspect;
                if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                ApplyViewModeVisuals();
            }
            else if (playerCamera != null)
            {
                playerCamera.nearClipPlane = isThirdPerson ? 0.12f : 0.05f;
                UpdateCameraPosition();
            }
        }

        private void ApplyInspectCamera()
        {
            if (cameraPivot == null || playerCamera == null) return;
            Transform cam = playerCamera.transform;
            if (!inspecting && inspectBlend <= 0f) return;

            float dt = Time.deltaTime;
            aimRay = new Ray(cam.position, cam.forward);
            inspectBlend = Mathf.MoveTowards(inspectBlend, inspecting ? 1f : 0f, dt * 3.6f);
            if (inspectBlend <= 0f)
            {
                playerCamera.nearClipPlane = 0.12f;
                return;
            }
            float k = inspectBlend * inspectBlend * (3f - 2f * inspectBlend);
            inspectDistSmooth = Mathf.Lerp(inspectDistSmooth, inspectDist, 1f - Mathf.Exp(-12f * dt));

            // Odak: uzaktayken gövde, yaklaştıkça eller
            Vector3 body = new Vector3(0f, 0.86f, 0f);
            if (inspectHandL == null || inspectHandR == null) FindInspectHands();
            Vector3 hands = inspectHandL != null && inspectHandR != null
                ? transform.InverseTransformPoint((inspectHandL.position + inspectHandR.position) * 0.5f)
                : body;
            inspectHands = inspectHands == Vector3.zero ? hands : Vector3.Lerp(inspectHands, hands, 1f - Mathf.Exp(-9f * dt));
            float near = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.7f, 0.8f, inspectDistSmooth));
            Vector3 local = Vector3.Lerp(body, inspectHands, near);
            local.y = Mathf.Clamp(local.y + inspectLift, 0.06f, 1.65f);

            // Normal kamera da "odak + açı + uzaklık" olarak yazılır; ikisi arasında karakterin içinden geçmeden dönülür
            Vector3 focus = Vector3.Lerp(cameraPivot.TransformPoint(new Vector3(0f, tpsCamOffset.y, 0f)), transform.TransformPoint(local), k);
            Quaternion rot = Quaternion.Euler(Mathf.Lerp(pitch, inspectPitch, k), transform.eulerAngles.y + inspectYaw * k, 0f);
            float dist = Mathf.Lerp(smoothedSafeDist, inspectDistSmooth, k);

            int mask = ~(1 << 4);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);
            float safe = dist;
            foreach (RaycastHit hit in Physics.SphereCastAll(focus, 0.10f, rot * Vector3.back, dist, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == null || hit.distance <= 0f || hit.collider.transform.IsChildOf(transform)) continue;
                safe = Mathf.Min(safe, hit.distance);
            }
            inspectSafeDist = safe < inspectSafeDist ? safe : Mathf.Lerp(inspectSafeDist, safe, 1f - Mathf.Exp(-10f * dt));

            playerCamera.nearClipPlane = 0.04f;
            cam.SetPositionAndRotation(focus + rot * Vector3.back * Mathf.Min(inspectSafeDist, dist), rot);
        }

        private void FindInspectHands()
        {
            if (characterVisual == null) return;
            foreach (var t in characterVisual.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Hand.L") inspectHandL = t;
                else if (t.name == "Hand.R") inspectHandR = t;
            }
        }

        private void HandleCursorAndModeToggle()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    SetCursorLock(false);
                }

                if (kb.vKey.wasPressedThisFrame && !inspecting && inspectBlend <= 0f)
                {
                    isThirdPerson = !isThirdPerson;
                    ApplyViewModeVisuals();
                    Debug.Log(isThirdPerson ? "Kamera Modu: TPS (Üçüncü Şahıs)" : "Kamera Modu: FPS (Birinci Şahıs)");
                }
            }

            if (!cursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                SetCursorLock(true);
            }
        }

        private void CacheCharacterRenderersAndBones()
        {
            if (characterVisual == null) return;
            if (!renderersCached)
            {
                visualBaseLocalPos = characterVisual.transform.localPosition;
                visualBaseLocalRot = characterVisual.transform.localRotation;
                headRenderers.Clear();
                bodyRenderers.Clear();
                foreach (var r in characterVisual.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is SkinnedMeshRenderer smr)
                    {
                        // Prevent Unity frustum culling from ever hiding HeadMesh when looking steeply down in TPS!
                        smr.updateWhenOffscreen = true;
                    }
                    if (r.name.IndexOf("Head", System.StringComparison.OrdinalIgnoreCase) >= 0)
                        headRenderers.Add(r);
                    else
                        bodyRenderers.Add(r);
                }
                renderersCached = true;
            }
            if (!swimBonesCached)
            {
                CacheSwimBones();
            }
        }

        public void SetHeadHiddenForFirstPerson(bool hideHead)
        {
            CacheCharacterRenderersAndBones();
            if (headRenderers.Count > 0)
            {
                SetHeadShadowOnlyMode(hideHead);
            }
        }

        private void SetHeadShadowOnlyMode(bool shadowsOnly)
        {
            ShadowCastingMode mode = shadowsOnly ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            for (int i = 0; i < headRenderers.Count; i++)
            {
                if (headRenderers[i] != null)
                {
                    if (!headRenderers[i].gameObject.activeSelf) headRenderers[i].gameObject.SetActive(true);
                    headRenderers[i].enabled = true;
                    headRenderers[i].shadowCastingMode = mode;
                }
            }
            for (int i = 0; i < bodyRenderers.Count; i++)
            {
                if (bodyRenderers[i] != null)
                {
                    bodyRenderers[i].enabled = true;
                    bodyRenderers[i].shadowCastingMode = ShadowCastingMode.On;
                }
            }
        }

        /// <summary>
        /// Forces Animator, view-mode camera placement, and head visibility back into full sync
        /// (called after exiting Dev Noclip or restoring visual active state).
        /// </summary>
        public void EnsureVisualsAndHeadSynced()
        {
            if (characterVisual != null && !characterVisual.activeSelf)
            {
                characterVisual.SetActive(true);
            }
            if (characterAnimator != null)
            {
                characterAnimator.enabled = true;
                animatorParamsChecked = false;
                EnsureAnimatorCapabilities();
            }
            ApplyViewModeVisuals();
        }

        private void ApplyViewModeVisuals()
        {
            CacheCharacterRenderersAndBones();
            ResetTurnInPlaceState();

            float targetDist = isThirdPerson ? Mathf.Abs(tpsCamOffset.z) : 0f;
            currentTpsDistance = targetDist;
            smoothedSafeDist = targetDist;
            pivotYInitialized = false;
            fpsPivotInitialized = false;

            if (isThirdPerson)
            {
                pitch = Mathf.Clamp(pitch, -35f, 65f);
                if (cameraPivot != null) cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            if (characterVisual != null)
            {
                if (headRenderers.Count > 0)
                {
                    // True Full-Body FPS: keep entire body + hands + legs visible; set ONLY HeadMesh to ShadowsOnly!
                    characterVisual.SetActive(true);
                    SetHeadShadowOnlyMode(!isThirdPerson);
                }
                else
                {
                    // Fallback if character mesh isn't split into HeadMesh/BodyMesh
                    characterVisual.SetActive(isThirdPerson);
                }

                // Snap visual offset cleanly on the exact same frame as the camera cut (zero headless transition!)
                if (isThirdPerson)
                {
                    characterVisual.transform.localPosition = visualBaseLocalPos;
                    animatorParamsChecked = false;
                }
                else if (headRenderers.Count > 0)
                {
                    Vector3 fpsVisPos = visualBaseLocalPos;
                    float lookDown01 = Mathf.Clamp01((pitch - 22f) / 52f);
                    fpsVisPos.z = visualBaseLocalPos.z - (isInWater ? 0.12f : Mathf.Lerp(0.13f, 0.25f, lookDown01));
                    characterVisual.transform.localPosition = fpsVisPos;
                }
            }
            if (playerCamera != null)
            {
                playerCamera.nearClipPlane = isThirdPerson ? 0.12f : 0.05f;
            }

            // Cut camera immediately on the same frame so camera NEVER zooms into a headless neck!
            UpdateCameraPosition();
        }

        private void SetCursorLock(bool locked)
        {
            cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void HandleLook()
        {
            var mouse = Mouse.current;
            if (mouse == null || cameraPivot == null) return;

            Vector2 delta = mouse.delta.ReadValue();
            lastMouseYawDelta = delta.x * mouseSensitivity;
            transform.Rotate(Vector3.up, lastMouseYawDelta);

            float minP = isThirdPerson ? -35f : minPitch;
            // Allow overhead throws and keep the view steady until the player looks back down.
            minP = HandsBusy ? -90f : Mathf.Min(minP, pitch);
            float maxP = isThirdPerson ? 65f : maxPitch;
            pitch = Mathf.Clamp(pitch - delta.y * mouseSensitivity, minP, maxP);
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        private void HandleMovement()
        {
            float dt = Time.deltaTime;
            var kb = Keyboard.current;
            float moveX = 0f;
            float moveZ = 0f;
            bool sprint = false;
            bool jumpPressed = false;
            bool ascendHeld = false;
            bool diveHeld = false;

            if (kb != null)
            {
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveX += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveX -= 1f;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) moveZ += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) moveZ -= 1f;
                sprint = kb.leftShiftKey.isPressed;
                jumpPressed = kb.spaceKey.wasPressedThisFrame;
                ascendHeld = kb.spaceKey.isPressed;
                diveHeld = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.cKey.isPressed;
            }

            Vector3 moveDir = transform.right * moveX + transform.forward * moveZ;
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();
            bool hasMoveInput = moveDir.sqrMagnitude > 0.01f;

            // Stamina & Fatigue (Yorgunluk) update: draining while sprinting, entering exhausted state at 0 until recovered!
            bool wantsSprint = sprint && hasMoveInput;
            bool canSprintNow = wantsSprint && (infiniteSprintUnlocked || (!isExhausted && currentStamina > 0.5f));
            if (infiniteSprintUnlocked)
            {
                currentStamina = maxStamina;
                isExhausted = false;
            }
            else if (canSprintNow)
            {
                currentStamina -= sprintStaminaDrain * cafeDrainMult * dt;
                staminaRegenCooldown = staminaRegenDelay;
                if (currentStamina <= 0f)
                {
                    currentStamina = 0f;
                    isExhausted = true;
                    canSprintNow = false;
                    staminaRegenCooldown = 0.85f; // Brief catch-breath pause when fully winded
                }
            }
            else
            {
                if (staminaRegenCooldown > 0f)
                {
                    staminaRegenCooldown = Mathf.Max(0f, staminaRegenCooldown - dt);
                }
                else if (currentStamina < maxStamina)
                {
                    float regenRate = (hasMoveInput ? staminaRegenWalk : staminaRegenIdle) * cafeRegenMult;
                    if (isExhausted) regenRate *= staminaRegenExhaustedMult;
                    currentStamina = Mathf.Min(maxStamina, currentStamina + regenRate * dt);
                    if (isExhausted && currentStamina >= maxStamina * exhaustedRecoveryRatio)
                    {
                        isExhausted = false;
                    }
                }
            }

            sprint = canSprintNow;
            float effectiveWalkSpeed = (isExhausted ? (walkSpeed * exhaustedWalkSpeedMult) : walkSpeed) * cafeSpeedMult;
            float effectiveSprintSpeed = sprintSpeed * cafeSpeedMult;
            float effectiveSwimSpeed = (isExhausted ? (swimSpeed * 0.84f) : swimSpeed) * cafeSpeedMult;
            float effectiveSwimSprintSpeed = swimSprintSpeed * cafeSpeedMult;
            IsSprinting = sprint;
            HorizontalSpeed = hasMoveInput ? (sprint ? effectiveSprintSpeed : effectiveWalkSpeed) : 0f;

            // Check water surface directly above/below player (38m ray range supports full deep underwater diving!)
            // Uses outdoor River_Water_Surface first (unchanged), falling back to any other Layer 4 ("Water") MeshCollider (e.g. Cave_Water_Surface).
            isInWater = false;
            float waterSurfaceY = 0f;
            Ray waterRay = new Ray(new Vector3(transform.position.x, transform.position.y + 25f, transform.position.z), Vector3.down);
            bool hitWater = (waterSurfaceCollider != null && waterSurfaceCollider.Raycast(waterRay, out RaycastHit wHit, 38f))
                         || Physics.Raycast(waterRay, out wHit, 38f, 1 << 4, QueryTriggerInteraction.Ignore);
            if (hitWater)
            {
                waterSurfaceY = wHit.point.y;
                // While intentionally leaping out onto a bank, let upward motion clear the waterline cleanly
                if (isExitingWaterJump && verticalVelocity > 0.5f)
                {
                    isInWater = false;
                }
                else
                {
                    // Hysteresis prevents gentle wave/buoyancy bob from flickering out of swim mode
                    float enterThreshold = wasInWater ? 0.30f : 0.48f;
                    if (transform.position.y < waterSurfaceY - enterThreshold)
                    {
                        isInWater = true;
                        isExitingWaterJump = false;
                    }
                }
            }

            // Transition smoothly into / out of procedural Swimming mode (stops land Running animation in water!)
            if (isInWater && !wasInWater)
            {
                EnterSwimMode();
            }
            else if (!isInWater && wasInWater)
            {
                bool exitingAirborne = isExitingWaterJump || isJumping || !cc.isGrounded;
                ExitSwimMode(exitingAirborne);
            }

            float speed;
            if (isInWater)
            {
                isJumping = false;
                airborneTime = 0f;
                speed = sprint ? effectiveSwimSprintSpeed : effectiveSwimSpeed;
                swimSprintActive = sprint;

                float submergeDepth = waterSurfaceY - transform.position.y;
                float surfaceFloatY = waterSurfaceY - floatSubmergeDepth;

                // Support both explicit Dive (Ctrl / C) AND 3D look-directed diving when swimming forward looking downward!
                float lookVerticalInput = 0f;
                if (moveZ > 0.1f)
                {
                    // Positive pitch looks DOWN in FPSController; negative pitch looks UP
                    if (pitch > 20f)
                    {
                        lookVerticalInput = -Mathf.Clamp01((pitch - 20f) / 38f);
                    }
                    else if (pitch < -14f && submergeDepth > floatSubmergeDepth + 0.12f)
                    {
                        lookVerticalInput = Mathf.Clamp01((-pitch - 14f) / 34f);
                    }
                }

                bool activelyDiving = diveHeld || lookVerticalInput < -0.05f;
                bool nearSurface = submergeDepth <= floatSubmergeDepth + 0.28f;
                bool launchedBankExit = false;

                if (activelyDiving)
                {
                    isDivingUnderwater = true;
                }
                else if (nearSurface && !diveHeld)
                {
                    isDivingUnderwater = false;
                }

                float targetVertVel = 0f;
                float swimEffort = hasMoveInput ? 1f : 0f;

                if (diveHeld)
                {
                    targetVertVel = -(sprint ? diveVerticalSpeed * 1.25f : diveVerticalSpeed);
                    swimEffort = 1f;
                }
                else if (ascendHeld)
                {
                    if (nearSurface && jumpPressed && IsNearClimbableBank(waterSurfaceY, moveDir))
                    {
                        // Crisp shore-exit jump ONLY when near a bank/rock/shallow edge -> stays in Jump pose, NEVER Walk!
                        verticalVelocity = waterExitJumpSpeed;
                        isJumping = true;
                        isExitingWaterJump = true;
                        airborneTime = 0.30f;
                        isDivingUnderwater = false;
                        launchedBankExit = true;
                    }
                    else
                    {
                        // In deep open water, Space smoothly ascends / treads at surface without popping into land walking!
                        targetVertVel = sprint ? ascendVerticalSpeed * 1.2f : ascendVerticalSpeed;
                        if (transform.position.y >= surfaceFloatY + 0.04f)
                        {
                            targetVertVel = Mathf.Min(targetVertVel, (surfaceFloatY - transform.position.y) * 8f);
                        }
                        swimEffort = 1f;
                    }
                }
                else if (Mathf.Abs(lookVerticalInput) > 0.05f)
                {
                    targetVertVel = lookVerticalInput * (sprint ? diveVerticalSpeed * 1.15f : diveVerticalSpeed);
                    swimEffort = 1f;
                }
                else if (isDivingUnderwater && submergeDepth > floatSubmergeDepth + 0.30f)
                {
                    // Neutral underwater buoyancy while exploring below the surface (stays cleanly submerged!)
                    targetVertVel = 0f;
                }
                else
                {
                    // Gentle surface floating bob when near the top of the river
                    float targetFloatY = surfaceFloatY + Mathf.Sin(Time.time * 2.3f) * 0.05f;
                    targetVertVel = (targetFloatY - transform.position.y) * buoyancyStrength;
                }

                if (!launchedBankExit)
                {
                    verticalVelocity = Mathf.Lerp(verticalVelocity, targetVertVel, 1f - Mathf.Exp(-7f * dt));
                    // Clamp upward velocity at the surface when NOT performing a bank-exit jump so character never pops out in mid-river!
                    if (transform.position.y + verticalVelocity * dt > surfaceFloatY + 0.06f)
                    {
                        verticalVelocity = Mathf.Min(verticalVelocity, (surfaceFloatY - transform.position.y) * 9f);
                    }
                }

                Vector2 localSwimIn = new Vector2(moveX, moveZ);
                if (localSwimIn.sqrMagnitude > 1f) localSwimIn.Normalize();
                float dirSmooth = 1f - Mathf.Exp(-7.5f * dt);
                swimInputX = Mathf.Lerp(swimInputX, localSwimIn.x, dirSmooth);
                swimInputZ = Mathf.Lerp(swimInputZ, localSwimIn.y, dirSmooth);

                swimHorizBlend = Mathf.Lerp(swimHorizBlend, swimEffort, 1f - Mathf.Exp(-6f * dt));
                float desiredBodyPitch = Mathf.Clamp(-verticalVelocity * 8.5f, -34f, 34f);
                swimVerticalPitch = Mathf.Lerp(swimVerticalPitch, desiredBodyPitch, 1f - Mathf.Exp(-6f * dt));
                float strokeRate = swimEffort > 0.2f ? (sprint ? 7.2f : 5.4f) : 2.8f;
                swimPhase += dt * strokeRate;
            }
            else
            {
                speed = sprint ? effectiveSprintSpeed : effectiveWalkSpeed;
                bool nearGround = CheckNearGround();

                if (cc.isGrounded)
                {
                    isJumping = false;
                    isExitingWaterJump = false;
                    airborneTime = 0f;
                    // Strong downward slope-stick force keeps CharacterController glued smoothly on downhill hills!
                    if (verticalVelocity < 0f) verticalVelocity = -7.5f;
                    if (jumpPressed)
                    {
                        verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                        isJumping = true;
                    }
                }
                else
                {
                    if (!isJumping && nearGround && verticalVelocity <= 0f)
                    {
                        // Running downhill over a low-poly ridge -> keep grounded smoothly instead of micro-hopping!
                        airborneTime = 0f;
                        verticalVelocity = Mathf.Min(verticalVelocity, -7.5f);
                        if (jumpPressed)
                        {
                            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                            isJumping = true;
                        }
                    }
                    else
                    {
                        airborneTime += dt;
                    }
                }
                verticalVelocity += gravity * dt;
            }

            Vector3 finalVelocity = moveDir * speed;
            finalVelocity.y = verticalVelocity;
            cc.Move(finalVelocity * dt);
            BoundaryResetZone.ClampControllerInsideFence(transform, cc, 0f);

            // Drive unified Blender 2D Directional Animator (both Land Walk/Run 4-way AND Water Slow/Fast 4-way!)
            Vector2 localMoveInput = new Vector2(moveX, moveZ);
            if (localMoveInput.sqrMagnitude > 1f) localMoveInput.Normalize();
            float speedTier = hasMoveInput ? (sprint ? 2.0f : 1.0f) : 0f;

            if (isInWater)
            {
                if (hasSwimAnimator)
                {
                    float targetAnimSpeed = hasMoveInput ? (sprint ? 1.0f : 0.5f) : 0f;
                    UpdateCharacterAnimation(localMoveInput.x * speedTier, localMoveInput.y * speedTier, targetAnimSpeed, false, true);
                }
            }
            else
            {
                // Debounce IsGrounded (0.22s grace unless explicitly jumped or leaping out of water) so Walk/Run NEVER stutters on slopes
                // AND jumping out of water NEVER flashes into land Walk/Idle while airborne!
                float targetAnimSpeed = hasMoveInput ? (sprint ? 1.0f : 0.5f) : 0f;
                bool animGrounded = !isJumping && !isExitingWaterJump && (cc.isGrounded || airborneTime < 0.22f);
                float landTier = hasLocoRateParam ? GaitTier(HorizontalSpeed) : speedTier;
                UpdateCharacterAnimation(localMoveInput.x * landTier, localMoveInput.y * landTier, targetAnimSpeed, animGrounded, false);
            }

            // Subtle walking head-bob only in FPS on land
            if (!isThirdPerson && !isInWater && cc.isGrounded && hasMoveInput)
            {
                bobTimer += dt * (sprint ? bobSpeed * 1.35f : bobSpeed);
            }
            else
            {
                bobTimer = 0f;
            }

            // Natural grounded Turn-In-Place (keeps feet planted during small looks, steps organically beyond deadzone!)
            bool standingGrounded = !isInWater && !isJumping && !isExitingWaterJump && (cc.isGrounded || airborneTime < 0.22f);
            UpdateTurnInPlace(hasMoveInput, standingGrounded, dt);
        }

        private void UpdateTurnInPlace(bool hasMoveInput, bool grounded, float dt)
        {
            if (characterVisual == null) return;
            CacheCharacterRenderersAndBones();

            if (hasMoveInput || isInWater || !grounded || HandsBusy)
            {
                // Rapidly & smoothly align lower body into movement/swim/jump direction (zero snapping!)
                isTurningInPlace = false;
                float alignSpeed = Mathf.Max(260f, Mathf.Abs(visualYawOffset) * 12f);
                visualYawOffset = Mathf.MoveTowards(visualYawOffset, 0f, alignSpeed * dt);
                turnFootworkWeight = Mathf.MoveTowards(turnFootworkWeight, 0f, dt * 12f);
                characterVisual.transform.localRotation = visualBaseLocalRot * Quaternion.Euler(0f, visualYawOffset, 0f);
                return;
            }

            // Standing still on land: counter-rotate visual yaw so sneakers stay 100% glued to turf (ZERO sliding!)
            visualYawOffset = Mathf.DeltaAngle(0f, visualYawOffset - lastMouseYawDelta);
            visualYawOffset = Mathf.Clamp(visualYawOffset, -92f, 92f);

            float triggerDeg = isThirdPerson ? 48f : 36f;
            if (!isTurningInPlace && Mathf.Abs(visualYawOffset) >= triggerDeg)
            {
                isTurningInPlace = true;
                turnDirection = visualYawOffset < 0f ? 1f : -1f; // +1 = turn RIGHT clockwise, -1 = turn LEFT
                turnStepLeadRight = (turnDirection > 0f);
                turnStepPhase = 0f;
            }

            if (isTurningInPlace)
            {
                turnDirection = visualYawOffset < 0f ? 1f : -1f;
                float absRem = Mathf.Abs(visualYawOffset);

                // Human step-pivot rhythm: accelerates slightly while lead foot is lifted, settles cleanly on plant!
                float baseSpeed = Mathf.Clamp(165f + absRem * 3.4f, 175f, 460f);
                float stepPulse = 0.72f + 0.48f * Mathf.Abs(Mathf.Sin(turnStepPhase));
                float stepDeg = Mathf.Min(absRem, baseSpeed * stepPulse * dt);

                visualYawOffset = Mathf.MoveTowards(visualYawOffset, 0f, stepDeg);
                turnStepPhase += (stepDeg / 50f) * Mathf.PI;
                turnFootworkWeight = Mathf.MoveTowards(turnFootworkWeight, 1f, dt * 11f);

                if (Mathf.Abs(visualYawOffset) <= 1.2f)
                {
                    visualYawOffset = 0f;
                    isTurningInPlace = false;
                }
            }
            else
            {
                // Smoothly plant any mid-step foot back flat on the grass!
                turnFootworkWeight = Mathf.MoveTowards(turnFootworkWeight, 0f, dt * 9f);
            }

            characterVisual.transform.localRotation = visualBaseLocalRot * Quaternion.Euler(0f, visualYawOffset, 0f);
        }

        private void ApplyIdleLookAndTurnPose()
        {
            if (characterVisual == null || !swimBonesCached) return;

            float dt = Time.deltaTime;
            Transform visTr = characterVisual.transform;
            Vector3 visUp    = visTr.up;
            Vector3 visRight = visTr.right;
            Vector3 visFwd   = visTr.forward;

            // 1) Smooth organic Upper-Body Look-Around (Head -> Neck -> Chest -> Spine follow camera while feet stay planted!)
            float targetLookYaw = Mathf.Clamp(-visualYawOffset, -76f, 76f);
            smoothedLookYaw = Mathf.Lerp(smoothedLookYaw, targetLookYaw, 1f - Mathf.Exp(-14f * dt));
            if (Mathf.Abs(smoothedLookYaw) < 0.05f && Mathf.Abs(targetLookYaw) < 0.05f) smoothedLookYaw = 0f;

            float targetLookPitch = (isThirdPerson && animSpeedParam < 0.15f) ? Mathf.Clamp(pitch, -24f, 30f) * 0.48f : 0f;
            smoothedLookPitch = Mathf.Lerp(smoothedLookPitch, targetLookPitch, 1f - Mathf.Exp(-11f * dt));
            if (Mathf.Abs(smoothedLookPitch) < 0.05f && Mathf.Abs(targetLookPitch) < 0.05f) smoothedLookPitch = 0f;

            // 2) Grounded Alternating Footwork during stepped Turn-In-Place (apply Hips FIRST in parent-to-child order!)
            float liftL = 0f;
            float liftR = 0f;
            if (turnFootworkWeight > 0.005f)
            {
                float sinP = Mathf.Sin(turnStepPhase);
                float leadLift  = Mathf.Max(0f,  sinP) * turnFootworkWeight;
                float trailLift = Mathf.Max(0f, -sinP) * turnFootworkWeight;
                liftR = turnStepLeadRight ? leadLift : trailLift;
                liftL = turnStepLeadRight ? trailLift : leadLift;

                if (bHips != null)
                {
                    // Subtle weight shift onto planted standing leg + athletic pelvic anticipation!
                    float hipRoll  = 3.2f * (liftR - liftL);
                    float hipTwist = 4.5f * (liftR - liftL) * turnDirection;
                    Quaternion hipDelta = Quaternion.AngleAxis(hipTwist, visUp) * Quaternion.AngleAxis(hipRoll, visFwd);
                    bHips.rotation = hipDelta * bHips.rotation;
                }
            }

            // 3) Distribute Look-Around Yaw & Pitch anatomically up the spine (Parent -> Child order!)
            if (Mathf.Abs(smoothedLookYaw) > 0.05f || Mathf.Abs(smoothedLookPitch) > 0.05f)
            {
                float spineShare = bChest != null ? 0.12f : 0.34f;
                float chestShare = bChest != null ? 0.22f : 0.0f;
                float neckShare  = bNeck  != null ? 0.26f : 0.0f;
                float headShare  = bNeck  != null ? 0.40f : 0.66f;

                if (bSpine != null && Mathf.Abs(smoothedLookYaw) > 0.05f)
                {
                    bSpine.rotation = Quaternion.AngleAxis(smoothedLookYaw * spineShare, visUp) * bSpine.rotation;
                }
                if (bChest != null && Mathf.Abs(smoothedLookYaw) > 0.05f)
                {
                    bChest.rotation = Quaternion.AngleAxis(smoothedLookYaw * chestShare, visUp) * bChest.rotation;
                }

                // In TPS, rotate Neck + Head naturally toward camera target (in FPS Head is ShadowsOnly)
                if (isThirdPerson)
                {
                    Vector3 headRight = Quaternion.AngleAxis(smoothedLookYaw * 0.60f, visUp) * visRight;
                    if (bNeck != null)
                    {
                        bNeck.rotation = Quaternion.AngleAxis(smoothedLookYaw * neckShare, visUp)
                                       * Quaternion.AngleAxis(smoothedLookPitch * 0.35f, headRight)
                                       * bNeck.rotation;
                    }
                    if (bHead != null)
                    {
                        bHead.rotation = Quaternion.AngleAxis(smoothedLookYaw * headShare, visUp)
                                       * Quaternion.AngleAxis(smoothedLookPitch * 0.65f, headRight)
                                       * bHead.rotation;
                    }
                }
            }

            // 4) Alternating Foot-Lift, Knee-Bend & Ankle-Level + Subtle Arm Balance during Turn-In-Place!
            if (turnFootworkWeight > 0.005f)
            {
                // Left leg step & planted-pivot soft knee (knee & ankle bend strictly in the turned thigh plane!)
                float thighL  = -26f * liftL - 5f * liftR;
                float kneeL   =  48f * liftL + 9f * liftR;
                float footL   = -18f * liftL - 4f * liftR;
                float toeYawL = turnDirection * 12f * liftL;
                Vector3 kneeAxisL = Quaternion.AngleAxis(toeYawL, visUp) * visRight;

                if (bUpperLegL != null)
                {
                    bUpperLegL.rotation = Quaternion.AngleAxis(toeYawL, visUp)
                                        * Quaternion.AngleAxis(thighL, visRight)
                                        * bUpperLegL.rotation;
                }
                if (bLowerLegL != null)
                {
                    bLowerLegL.rotation = Quaternion.AngleAxis(kneeL, kneeAxisL) * bLowerLegL.rotation;
                }
                if (bFootL != null)
                {
                    bFootL.rotation = Quaternion.AngleAxis(footL, kneeAxisL) * bFootL.rotation;
                }

                // Right leg step & planted-pivot soft knee
                float thighR  = -26f * liftR - 5f * liftL;
                float kneeR   =  48f * liftR + 9f * liftL;
                float footR   = -18f * liftR - 4f * liftL;
                float toeYawR = turnDirection * 12f * liftR;
                Vector3 kneeAxisR = Quaternion.AngleAxis(toeYawR, visUp) * visRight;

                if (bUpperLegR != null)
                {
                    bUpperLegR.rotation = Quaternion.AngleAxis(toeYawR, visUp)
                                        * Quaternion.AngleAxis(thighR, visRight)
                                        * bUpperLegR.rotation;
                }
                if (bLowerLegR != null)
                {
                    bLowerLegR.rotation = Quaternion.AngleAxis(kneeR, kneeAxisR) * bLowerLegR.rotation;
                }
                if (bFootR != null)
                {
                    bFootR.rotation = Quaternion.AngleAxis(footR, kneeAxisR) * bFootR.rotation;
                }

                // Natural subtle arm counter-balance while stepping in place
                float armSwing = 9.0f * (liftR - liftL);
                if (bUpperArmL != null) bUpperArmL.rotation = Quaternion.AngleAxis(-armSwing, visRight) * bUpperArmL.rotation;
                if (bUpperArmR != null) bUpperArmR.rotation = Quaternion.AngleAxis( armSwing, visRight) * bUpperArmR.rotation;
            }
        }

        private bool CheckNearGround()
        {
            Vector3 origin = transform.position + Vector3.up * 0.35f;
            int mask = ~(1 << 4);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);

            if (Physics.SphereCast(origin, cc.radius * 0.85f, Vector3.down, out RaycastHit hit, 0.55f, mask, QueryTriggerInteraction.Ignore))
            {
                // Only walkable ground surfaces count as ground (prevents wall-jumping or sticking to fences/Boundary walls!)
                if (!hit.collider.transform.IsChildOf(transform) && hit.normal.y >= 0.50f)
                {
                    return true;
                }
            }
            return false;
        }

        private void EnterSwimMode()
        {
            wasInWater = true;
            swimHorizBlend = 0f;
            swimInputX = 0f;
            swimInputZ = 0f;

            EnsureAnimatorCapabilities();

            if (characterAnimator != null)
            {
                if (hasSwimAnimator)
                {
                    // Keep Animator active to play handcrafted Blender Swim_* clips via SwimLocomotion 2D BlendTree!
                    characterAnimator.enabled = true;
                    characterAnimator.SetBool("IsSwimming", true);
                    characterAnimator.SetBool("IsGrounded", false);
                }
                else
                {
                    characterAnimator.SetFloat("Speed", 0f);
                    characterAnimator.SetBool("IsGrounded", true);
                    characterAnimator.Play("Idle", 0, 0f);
                    characterAnimator.Update(0f);
                    characterAnimator.enabled = false;
                }
            }

            CacheSwimBones();
        }

        /// <summary>
        /// True when the swimmer is right beside a climbable shoreline, boulder, bridge edge, or shallow floor
        /// so Space performs a clean bank-exit jump; false in deep open water so Space keeps them smoothly swimming!
        /// </summary>
        private bool IsNearClimbableBank(float waterSurfaceY, Vector3 moveDir)
        {
            int mask = ~(1 << 4);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);

            // 1) Shallow walkable riverbed right beneath feet
            if (Physics.SphereCast(transform.position + Vector3.up * 0.45f, cc.radius * 0.85f, Vector3.down, out RaycastHit floorHit, 1.05f, mask, QueryTriggerInteraction.Ignore))
            {
                if (!floorHit.collider.transform.IsChildOf(transform) && floorHit.normal.y >= 0.40f)
                {
                    return true;
                }
            }

            // 2) Solid riverbank / rock / shore directly ahead or within shoreline reach
            Vector3 probeDir = moveDir.sqrMagnitude > 0.04f ? moveDir.normalized : transform.forward;
            probeDir.y = 0f;
            if (probeDir.sqrMagnitude < 0.01f) probeDir = transform.forward;
            probeDir.Normalize();

            Vector3 chestPos = new Vector3(transform.position.x, waterSurfaceY + 0.15f, transform.position.z);
            if (Physics.SphereCast(chestPos, 0.32f, probeDir, out RaycastHit bankHit, 1.55f, mask, QueryTriggerInteraction.Ignore))
            {
                if (!bankHit.collider.transform.IsChildOf(transform))
                {
                    return true;
                }
            }

            // 3) Water surface ends within 1.5m ahead (dry shoreline immediately in front!)
            if (waterSurfaceCollider != null)
            {
                Vector3 ahead = transform.position + probeDir * 1.55f;
                if (!waterSurfaceCollider.Raycast(new Ray(new Vector3(ahead.x, waterSurfaceY + 6f, ahead.z), Vector3.down), out _, 12f))
                {
                    return true;
                }
            }

            return false;
        }

        private void ExitSwimMode(bool intoJump = false)
        {
            wasInWater = false;
            isDivingUnderwater = false;
            swimVerticalPitch = 0f;
            swimInputX = 0f;
            swimInputZ = 0f;

            EnsureAnimatorCapabilities();

            if (!hasSwimAnimator)
            {
                RestoreSwimRestBones();
            }

            if (characterAnimator != null)
            {
                characterAnimator.enabled = true;
                if (hasSwimAnimator)
                {
                    characterAnimator.SetBool("IsSwimming", false);
                    characterAnimator.SetBool("IsGrounded", !intoJump);
                    if (intoJump)
                    {
                        characterAnimator.CrossFadeInFixedTime("Jump", 0.08f, 0, 0.1f); // suda çömelme yok, doğrudan sıçrayış
                    }
                }
                else
                {
                    characterAnimator.SetFloat("Speed", 0f);
                    characterAnimator.SetBool("IsGrounded", !intoJump);
                    characterAnimator.Play(intoJump ? "Jump" : "Idle", 0, 0f);
                    characterAnimator.Update(0f);
                }
            }
        }

        private void CacheSwimBones()
        {
            if (characterVisual == null) return;
            bHips = bSpine = bChest = bNeck = bHead = null;
            bUpperLegL = bLowerLegL = bFootL = bUpperLegR = bLowerLegR = bFootR = null;
            bUpperArmL = bLowerArmL = bUpperArmR = bLowerArmR = null;

            foreach (Transform t in characterVisual.GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "Hips":       bHips = t;      rHips = t.localRotation; break;
                    case "Spine":      bSpine = t;     rSpine = t.localRotation; break;
                    case "Chest":      bChest = t;     break;
                    case "Neck":       bNeck = t;      break;
                    case "Head":       bHead = t;      rHead = t.localRotation; break;
                    case "UpperLeg.L": bUpperLegL = t; rUpperLegL = t.localRotation; break;
                    case "LowerLeg.L": bLowerLegL = t; rLowerLegL = t.localRotation; break;
                    case "Foot.L":     bFootL = t;     break;
                    case "UpperLeg.R": bUpperLegR = t; rUpperLegR = t.localRotation; break;
                    case "LowerLeg.R": bLowerLegR = t; rLowerLegR = t.localRotation; break;
                    case "Foot.R":     bFootR = t;     break;
                    case "UpperArm.L": bUpperArmL = t; rUpperArmL = t.localRotation; break;
                    case "LowerArm.L": bLowerArmL = t; rLowerArmL = t.localRotation; break;
                    case "UpperArm.R": bUpperArmR = t; rUpperArmR = t.localRotation; break;
                    case "LowerArm.R": bLowerArmR = t; rLowerArmR = t.localRotation; break;
                }
            }
            swimBonesCached = bHips != null;
        }

        private void RestoreSwimRestBones()
        {
            if (!swimBonesCached) return;
            if (bHips != null)      bHips.localRotation = rHips;
            if (bSpine != null)     bSpine.localRotation = rSpine;
            if (bHead != null)      bHead.localRotation = rHead;
            if (bUpperLegL != null) bUpperLegL.localRotation = rUpperLegL;
            if (bLowerLegL != null) bLowerLegL.localRotation = rLowerLegL;
            if (bUpperLegR != null) bUpperLegR.localRotation = rUpperLegR;
            if (bLowerLegR != null) bLowerLegR.localRotation = rLowerLegR;
            if (bUpperArmL != null) bUpperArmL.localRotation = rUpperArmL;
            if (bLowerArmL != null) bLowerArmL.localRotation = rLowerArmL;
            if (bUpperArmR != null) bUpperArmR.localRotation = rUpperArmR;
            if (bLowerArmR != null) bLowerArmR.localRotation = rLowerArmR;
        }

        private void ApplyProceduralSwimPose()
        {
            RestoreSwimRestBones();

            Vector3 rightAx = transform.right;
            Vector3 upAx    = transform.up;
            Vector3 fwdAx   = transform.forward;

            // Directional swim weights (camera-facing torso: W = freestyle, S = backstroke, A/D = sidestroke)
            float wFwd   = Mathf.Clamp01(swimInputZ);
            float wBack  = Mathf.Clamp01(-swimInputZ);
            float wRight = Mathf.Clamp01(swimInputX);
            float wLeft  = Mathf.Clamp01(-swimInputX);
            float moveMag = Mathf.Clamp01(new Vector2(swimInputX, swimInputZ).magnitude);

            float dirSum = wFwd + wBack + wRight + wLeft;
            float nFwd   = dirSum > 0.001f ? (wFwd / dirSum) : 0f;
            float nBack  = dirSum > 0.001f ? (wBack / dirSum) : 0f;
            float nRight = dirSum > 0.001f ? (wRight / dirSum) : 0f;
            float nLeft  = dirSum > 0.001f ? (wLeft / dirSum) : 0f;
            float nSide  = nRight + nLeft;
            float nZ     = nFwd + nBack;

            float s = Mathf.Sin(swimPhase);
            float c = Mathf.Cos(swimPhase);

            // 1) Torso (Hips + subtle Spine arch/curl)
            //    Idle: upright treading (+14 deg)
            //    W (Forward): horizontal freestyle (+65 deg)
            //    S (Backstroke): reclined on back (-48 deg) with olympic shoulder roll
            //    A/D (Sidestroke): banked smoothly into travel direction (+/-36 deg roll, +/-20 deg twist)
            float dirPitch = nFwd * 65f + nBack * -48f + nSide * 22f;
            float diveTiltScale = 1f - (nBack * moveMag) * 0.65f;
            float bodyPitch = Mathf.Lerp(14f, dirPitch, moveMag) + swimVerticalPitch * diveTiltScale;

            float fwdRoll  = s * 12f;
            float backRoll = -c * 14f; // Dips pulling shoulder slightly deeper into water
            float sideRoll = (nLeft - nRight) * 36f + s * 7f;
            float dirRoll  = nFwd * fwdRoll + nBack * backRoll + nSide * sideRoll;
            float bodyRoll = Mathf.Lerp(s * 3f, dirRoll, moveMag);

            float bodyYaw = Mathf.Lerp(0f, (nRight - nLeft) * 20f, moveMag);

            Quaternion hipsDelta = Quaternion.AngleAxis(bodyYaw, upAx)
                                 * Quaternion.AngleAxis(bodyRoll, fwdAx)
                                 * Quaternion.AngleAxis(bodyPitch, rightAx);
            if (bHips != null)
            {
                bHips.rotation = hipsDelta * bHips.rotation;
            }

            // Gentle spine flexibility (slight chest curl on backstroke so head/shoulders float comfortably)
            float spinePitch = Mathf.Lerp(0f, nFwd * -6f + nBack * 12f + nSide * 4f, moveMag);
            Quaternion spineDelta = Quaternion.AngleAxis(spinePitch, hipsDelta * rightAx);
            if (bSpine != null)
            {
                bSpine.rotation = spineDelta * bSpine.rotation;
            }

            Quaternion torsoRot = spineDelta * hipsDelta;
            Vector3 torsoRight  = torsoRot * rightAx;
            Vector3 torsoFwd    = torsoRot * fwdAx;

            // 2) Head stays level & looking forward in camera direction across ALL swim modes
            float fwdHeadPitch  = isDivingUnderwater ? -28f : -52f;
            float backHeadPitch = isDivingUnderwater ? 18f : 30f;
            float sideHeadPitch = -16f;
            float dirHeadPitch  = nFwd * fwdHeadPitch + nBack * backHeadPitch + nSide * sideHeadPitch;
            float headPitch     = Mathf.Lerp(-10f, dirHeadPitch, moveMag);
            float headYaw       = -bodyYaw;
            float headRoll      = Mathf.Lerp(0f, (nRight - nLeft) * 26f, moveMag);

            if (bHead != null)
            {
                bHead.rotation = Quaternion.AngleAxis(headYaw, upAx)
                               * Quaternion.AngleAxis(headRoll, fwdAx)
                               * Quaternion.AngleAxis(headPitch, torsoRight)
                               * bHead.rotation;
            }

            // 3) Legs: Flutter kick (Forward / Backstroke) + Sidestroke Scissor Kick (A/D)
            Vector3 hipsRight = hipsDelta * rightAx;
            Vector3 hipsFwd   = hipsDelta * fwdAx;

            float sprintMult = swimSprintActive ? 1.2f : 1f;
            float kickAmp = Mathf.Lerp(18f, (nFwd * 34f + nBack * 30f + nSide * 20f), moveMag) * sprintMult;
            float kickL = Mathf.Sin(swimPhase * 2f) * kickAmp;
            float kickR = -kickL;

            // Lateral scissor kick component when swimming sideways (A/D)
            float scissorAmp = nSide * moveMag * 26f * sprintMult;
            float scissor = Mathf.Sin(swimPhase * 1.5f) * scissorAmp;
            float legSpreadL = -Mathf.Abs(scissor) * 0.55f - scissor * 0.45f;
            float legSpreadR =  Mathf.Abs(scissor) * 0.55f - scissor * 0.45f;

            Quaternion qLegL = Quaternion.AngleAxis(kickL, hipsRight) * Quaternion.AngleAxis(legSpreadL, hipsFwd);
            Quaternion qLegR = Quaternion.AngleAxis(kickR, hipsRight) * Quaternion.AngleAxis(legSpreadR, hipsFwd);

            if (bUpperLegL != null) bUpperLegL.rotation = qLegL * bUpperLegL.rotation;
            if (bUpperLegR != null) bUpperLegR.rotation = qLegR * bUpperLegR.rotation;

            float baseKnee = Mathf.Lerp(28f, nFwd * 14f + nBack * 16f + nSide * 24f, moveMag);
            float kneeBendL = baseKnee + Mathf.Lerp(Mathf.Max(0f, -kickL * 0.6f), Mathf.Max(0f, kickL * 0.45f), nBack * moveMag);
            float kneeBendR = baseKnee + Mathf.Lerp(Mathf.Max(0f, -kickR * 0.6f), Mathf.Max(0f, kickR * 0.45f), nBack * moveMag);

            if (bLowerLegL != null) bLowerLegL.rotation = Quaternion.AngleAxis(kneeBendL, qLegL * hipsRight) * bLowerLegL.rotation;
            if (bLowerLegR != null) bLowerLegR.rotation = Quaternion.AngleAxis(kneeBendR, qLegR * hipsRight) * bLowerLegR.rotation;

            // 4) Arms in torso-aligned coordinates (blended via Quaternion.Slerp -> zero unwinding!)
            //    Idle: gentle sculling
            Quaternion qIdleArmL = Quaternion.AngleAxis(-36f + s * 18f, torsoRight) * Quaternion.AngleAxis(-26f - c * 16f, torsoFwd);
            Quaternion qIdleArmR = Quaternion.AngleAxis(-36f - s * 18f, torsoRight) * Quaternion.AngleAxis( 26f + c * 16f, torsoFwd);
            float elbIdleL = -28f;
            float elbIdleR = -28f;

            //    Forward (W): crisp alternating freestyle reach & pull
            Quaternion qFwdArmL = Quaternion.AngleAxis(-102f + s * 62f, torsoRight) * Quaternion.AngleAxis(-20f - c * 22f, torsoFwd);
            Quaternion qFwdArmR = Quaternion.AngleAxis(-102f - s * 62f, torsoRight) * Quaternion.AngleAxis( 20f + c * 22f, torsoFwd);
            float elbFwdL = -22f - Mathf.Max(0f,  c) * 32f;
            float elbFwdR = -22f - Mathf.Max(0f, -c) * 32f;

            //    Backward (S): authentic alternating 360-deg backstroke windmill!
            //    0 deg = recovery straight up; 90 deg = reach back past head; 180 deg = wide deep scoop; 270 deg = push forward past thighs
            float phaseDegL = swimPhase * Mathf.Rad2Deg;
            float phaseDegR = (swimPhase + Mathf.PI) * Mathf.Rad2Deg;
            float backSpreadL = -36f + 22f * c; // -14 deg above shoulder in air, -58 deg wide pulling underwater
            float backSpreadR =  36f + 22f * c; // +58 deg wide pulling underwater when L is in air, +14 deg in air
            Quaternion qBackArmL = Quaternion.AngleAxis(-90f - phaseDegL, torsoRight) * Quaternion.AngleAxis(backSpreadL, torsoFwd);
            Quaternion qBackArmR = Quaternion.AngleAxis(-90f - phaseDegR, torsoRight) * Quaternion.AngleAxis(backSpreadR, torsoFwd);
            float elbBackL = -10f - 38f * Mathf.Max(0f, -c);
            float elbBackR = -10f - 38f * Mathf.Max(0f,  c);

            //    Sidestroke Right (D): Right arm leads reaching right & pulling inward; Left arm pushes water left
            Quaternion qRightArmR = Quaternion.AngleAxis(-52f + s * 26f, torsoRight) * Quaternion.AngleAxis( 62f + c * 34f, torsoFwd);
            Quaternion qRightArmL = Quaternion.AngleAxis(-42f - s * 22f, torsoRight) * Quaternion.AngleAxis(-46f - c * 26f, torsoFwd);
            float elbRightR = -20f - Mathf.Max(0f, -c) * 40f;
            float elbRightL = -24f - Mathf.Max(0f,  c) * 32f;

            //    Sidestroke Left (A): exact mirror — Left arm leads reaching left & pulling inward; Right arm pushes water right
            Quaternion qLeftArmL = Quaternion.AngleAxis(-52f + s * 26f, torsoRight) * Quaternion.AngleAxis(-62f - c * 34f, torsoFwd);
            Quaternion qLeftArmR = Quaternion.AngleAxis(-42f - s * 22f, torsoRight) * Quaternion.AngleAxis( 46f + c * 26f, torsoFwd);
            float elbLeftL = -20f - Mathf.Max(0f, -c) * 40f;
            float elbLeftR = -24f - Mathf.Max(0f,  c) * 32f;

            // Combine Z-axis pose (Forward vs Backstroke) and X-axis pose (Right vs Left), then blend with Idle
            Quaternion qZArmL = nFwd >= nBack ? qFwdArmL : qBackArmL;
            Quaternion qZArmR = nFwd >= nBack ? qFwdArmR : qBackArmR;
            float elbZL = nFwd >= nBack ? elbFwdL : elbBackL;
            float elbZR = nFwd >= nBack ? elbFwdR : elbBackR;

            Quaternion qXArmL = nRight >= nLeft ? qRightArmL : qLeftArmL;
            Quaternion qXArmR = nRight >= nLeft ? qRightArmR : qLeftArmR;
            float elbXL = nRight >= nLeft ? elbRightL : elbLeftL;
            float elbXR = nRight >= nLeft ? elbRightR : elbLeftR;

            float sideRatio = (nZ + nSide) > 0.001f ? (nSide / (nZ + nSide)) : 0f;
            Quaternion qDirArmL = Quaternion.Slerp(qZArmL, qXArmL, sideRatio);
            Quaternion qDirArmR = Quaternion.Slerp(qZArmR, qXArmR, sideRatio);
            float elbDirL = Mathf.Lerp(elbZL, elbXL, sideRatio);
            float elbDirR = Mathf.Lerp(elbZR, elbXR, sideRatio);

            Quaternion qFinalArmL = Quaternion.Slerp(qIdleArmL, qDirArmL, moveMag);
            Quaternion qFinalArmR = Quaternion.Slerp(qIdleArmR, qDirArmR, moveMag);
            float elbFinalL = Mathf.Lerp(elbIdleL, elbDirL, moveMag);
            float elbFinalR = Mathf.Lerp(elbIdleR, elbDirR, moveMag);

            if (bUpperArmL != null) bUpperArmL.rotation = qFinalArmL * bUpperArmL.rotation;
            if (bUpperArmR != null) bUpperArmR.rotation = qFinalArmR * bUpperArmR.rotation;

            if (bLowerArmL != null) bLowerArmL.rotation = Quaternion.AngleAxis(elbFinalL, qFinalArmL * torsoRight) * bLowerArmL.rotation;
            if (bLowerArmR != null) bLowerArmR.rotation = Quaternion.AngleAxis(elbFinalR, qFinalArmR * torsoRight) * bLowerArmR.rotation;
        }

        private void EnsureAnimatorCapabilities()
        {
            if (animatorParamsChecked || characterAnimator == null || characterAnimator.runtimeAnimatorController == null)
                return;

            // Never latch false before the Animator playable graph is active and initialized!
            if (!characterAnimator.isActiveAndEnabled || !characterAnimator.isInitialized)
                return;

            var parms = characterAnimator.parameters;
            if (parms == null || parms.Length == 0)
                return;

            animatorParamsChecked = true;
            hasDirectionalAnimator = false;
            hasSwimAnimator = false;
            hasJumpedParam = false;
            hasLocoRateParam = false;
            foreach (var p in parms)
            {
                if (p.name == "MoveX") hasDirectionalAnimator = true;
                else if (p.name == "IsSwimming") hasSwimAnimator = true;
                else if (p.name == "Jumped") hasJumpedParam = true;
                else if (p.name == "LocoRate") hasLocoRateParam = true;
            }
        }

        /// <summary>Gerçek hızı adım türüne çevirir: 0.5 sakin yürüyüş, 1 hafif koşu, 2 koşu.</summary>
        private static float GaitTier(float v)
        {
            if (v < 0.05f) return 0f;
            if (v <= StrollPace) return 0.5f;
            if (v <= JogPace) return Mathf.Lerp(0.5f, 1f, (v - StrollPace) / (JogPace - StrollPace));
            return Mathf.Lerp(1f, 2f, (v - JogPace) / (RunPace - JogPace));
        }

        private void UpdateCharacterAnimation(float targetMoveX, float targetMoveZ, float targetSpeed, bool grounded, bool swimming)
        {
            EnsureAnimatorCapabilities();

            float smooth = 1f - Mathf.Exp(-(swimming ? 7.5f : 11.5f) * Time.deltaTime);
            animMoveXParam = Mathf.Lerp(animMoveXParam, targetMoveX, smooth);
            animMoveZParam = Mathf.Lerp(animMoveZParam, targetMoveZ, smooth);
            if (Mathf.Abs(animMoveXParam) < 0.01f && Mathf.Abs(targetMoveX) < 0.01f) animMoveXParam = 0f;
            if (Mathf.Abs(animMoveZParam) < 0.01f && Mathf.Abs(targetMoveZ) < 0.01f) animMoveZParam = 0f;

            animSpeedParam = Mathf.Lerp(animSpeedParam, targetSpeed, Time.deltaTime * 10f);
            if (animSpeedParam < 0.01f && targetSpeed == 0f) animSpeedParam = 0f;

            if (characterAnimator != null && characterAnimator.isActiveAndEnabled)
            {
                if (hasDirectionalAnimator)
                {
                    characterAnimator.SetFloat("MoveX", animMoveXParam);
                    characterAnimator.SetFloat("MoveZ", animMoveZParam);
                }
                if (hasSwimAnimator)
                {
                    characterAnimator.SetBool("IsSwimming", swimming);
                }
                characterAnimator.SetFloat("Speed", animSpeedParam);
                if (hasLocoRateParam)
                {
                    // Geçişler dışında oran 1'dir; yalnız en yavaş ve en hızlı uçlarda tempo hıza göre değişir
                    float v = HorizontalSpeed;
                    float rate = swimming || v < 0.05f ? 1f : Mathf.Clamp(v < StrollPace ? v / StrollPace : v > RunPace ? v / RunPace : 1f, 0.5f, 1.8f);
                    animLocoRate = Mathf.Lerp(animLocoRate, rate, smooth);
                    characterAnimator.SetFloat("LocoRate", animLocoRate);
                }
                if (hasJumpedParam) characterAnimator.SetBool("Jumped", isJumping || isExitingWaterJump);
                characterAnimator.SetBool("IsGrounded", grounded);
            }
        }

        private void UpdateCameraPosition()
        {
            if (cameraPivot == null || playerCamera == null) return;

            float dt = Time.deltaTime;
            // Instant crisp TPS <-> FPS cut (never slowly zooms into the back of the character's head/neck!)
            currentTpsDistance = isThirdPerson ? Mathf.Abs(tpsCamOffset.z) : 0f;
            if (headRenderers.Count > 0)
            {
                // Only hide HeadMesh when truly in First-Person AND the camera is physically right at the head (< 0.58m)!
                Vector3 headRefPos = bHead != null ? bHead.position : (transform.position + Vector3.up * 1.48f);
                float camToHeadDist = Vector3.Distance(playerCamera.transform.position, headRefPos);
                bool hideHeadNow = !isThirdPerson && !inspecting && inspectBlend <= 0.01f && currentTpsDistance < 0.5f && camToHeadDist < 0.65f;
                SetHeadShadowOnlyMode(hideHeadNow);
            }

            float bobY = (!isThirdPerson && bobTimer > 0f) ? Mathf.Sin(bobTimer) * bobAmount : 0f;

            // Keep True-FPS body positioned cleanly behind the neck collar so looking down shows shirt, shorts,
            // hands & stepping sneakers cleanly (ZERO hollow neck stump!) and swimming puts hands right in front!
            if (characterVisual != null && headRenderers.Count > 0)
            {
                Vector3 desiredVisPos = visualBaseLocalPos;
                if (!isThirdPerson)
                {
                    if (isInWater)
                    {
                        desiredVisPos.z = visualBaseLocalPos.z - 0.12f;
                    }
                    else
                    {
                        float lookDown01 = Mathf.Clamp01((pitch - 22f) / 52f);
                        desiredVisPos.z = visualBaseLocalPos.z - Mathf.Lerp(0.13f, 0.25f, lookDown01);
                    }
                }
                characterVisual.transform.localPosition = Vector3.Lerp(
                    characterVisual.transform.localPosition,
                    desiredVisPos,
                    1f - Mathf.Exp(-16f * dt)
                );
            }

            if (isThirdPerson)
            {
                float desiredWorldPivotY = transform.position.y + fpsCamOffset.y + 0.12f;
                if (!pivotYInitialized)
                {
                    smoothedPivotY = desiredWorldPivotY;
                    pivotYInitialized = true;
                }
                else
                {
                    smoothedPivotY = Mathf.Lerp(smoothedPivotY, desiredWorldPivotY, 1f - Mathf.Exp(-14f * dt));
                }
                float localPivotY = Mathf.Clamp(smoothedPivotY - transform.position.y, fpsCamOffset.y - 0.35f, fpsCamOffset.y + 0.45f);
                cameraPivot.localPosition = new Vector3(0f, localPivotY, 0f);
            }
            else
            {
                // True Full-Body FPS Camera Pivot:
                //   On land: crisp eye height slightly ahead of collar so feet & swinging gloves frame naturally!
                //   In water: smoothly tracks the animated Head bone forward of collar so swimming arms sweep in front!
                Vector3 targetFpsPivot = new Vector3(0f, 1.44f + bobY, 0.11f);
                if (isInWater && bHead != null)
                {
                    Vector3 headLocal = transform.InverseTransformPoint(bHead.position);
                    targetFpsPivot = new Vector3(
                        Mathf.Clamp(headLocal.x * 0.35f, -0.18f, 0.18f),
                        Mathf.Clamp(headLocal.y + 0.12f, 0.72f, 1.50f),
                        Mathf.Clamp(headLocal.z + 0.22f, -0.25f, 0.65f)
                    );
                }

                if (!fpsPivotInitialized)
                {
                    smoothedFpsLocalPivot = targetFpsPivot;
                    fpsPivotInitialized = true;
                }
                else
                {
                    smoothedFpsLocalPivot = Vector3.Lerp(smoothedFpsLocalPivot, targetFpsPivot, 1f - Mathf.Exp(-12f * dt));
                }
                cameraPivot.localPosition = smoothedFpsLocalPivot;
            }

            if (currentTpsDistance > 0.05f)
            {
                Vector3 pivotWorld = cameraPivot.position;
                Vector3 backDir = -cameraPivot.forward;
                float targetSafeDist = currentTpsDistance;

                int mask = ~(1 << 4);
                int boundaryLayer = LayerMask.NameToLayer("Boundary");
                if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);
                RaycastHit[] hits = Physics.SphereCastAll(pivotWorld, 0.22f, backDir, currentTpsDistance, mask, QueryTriggerInteraction.Ignore);
                float nearest = currentTpsDistance;
                for (int i = 0; i < hits.Length; i++)
                {
                    if (hits[i].collider == null) continue;
                    if (hits[i].collider.transform.IsChildOf(transform)) continue;
                    if (hits[i].distance < nearest)
                    {
                        nearest = hits[i].distance;
                    }
                }
                if (nearest < currentTpsDistance)
                {
                    targetSafeDist = Mathf.Max(0.75f, nearest - 0.18f);
                }

                float dampRate = targetSafeDist < smoothedSafeDist ? 22f : 8f;
                smoothedSafeDist = Mathf.Lerp(smoothedSafeDist, targetSafeDist, 1f - Mathf.Exp(-dampRate * dt));
                // A quick overhead aim can swing the camera below the floor before damping catches up.
                if (pitch < -35f) smoothedSafeDist = Mathf.Min(smoothedSafeDist, targetSafeDist);

                playerCamera.transform.localPosition = new Vector3(0f, isThirdPerson ? tpsCamOffset.y : 0f, -smoothedSafeDist);
                playerCamera.transform.localRotation = Quaternion.identity;
            }
            else
            {
                smoothedSafeDist = 0f;
                playerCamera.transform.localPosition = Vector3.zero;
                playerCamera.transform.localRotation = Quaternion.identity;
            }

            // Prevent camera near-clip plane from straddling the exact water surface (eliminates empty-void split view at waterline!)
            if (waterSurfaceCollider != null)
            {
                Vector3 camW = playerCamera.transform.position;
                Ray wRay = new Ray(new Vector3(camW.x, camW.y + 20f, camW.z), Vector3.down);
                if (waterSurfaceCollider.Raycast(wRay, out RaycastHit wHit, 40f))
                {
                    float wy = wHit.point.y;
                    float dy = camW.y - wy;
                    if (dy > -0.14f && dy < 0.24f)
                    {
                        // Snap cleanly just below water if diving/looking under, or cleanly above water if at surface
                        bool preferUnder = isDivingUnderwater || (isInWater && dy < 0.04f);
                        camW.y = preferUnder ? (wy - 0.16f) : (wy + 0.26f);
                        playerCamera.transform.position = camW;
                    }
                }
            }
        }

        private void OnGUI()
        {
            if (inspecting)
            {
                if (inspectHudStyle == null)
                {
                    inspectHudStyle = new GUIStyle(GUI.skin.box)
                    {
                        fontSize = 14,
                        fontStyle = FontStyle.Bold,
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = Color.white }
                    };
                }
                const float iw = 700f;
                GUI.Box(new Rect((Screen.width - iw) * 0.5f, 18f, iw, 34f),
                    "İNCELEME  |  Fare: Döndür  |  Tekerlek: Yakınlaş  |  Sağ Tık + Fare: Yukarı / Aşağı  |  Alt'ı Bırak: Çık", inspectHudStyle);
            }
        }
    }
}
