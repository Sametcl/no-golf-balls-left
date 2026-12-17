using UnityEngine;
using UnityEngine.InputSystem;

namespace GolfPrototype
{
    [RequireComponent(typeof(CharacterController))]
    public class GolfCartController : MonoBehaviour
    {
        public static GolfCartController ActiveCart { get; private set; }

        [Header("Realistic Driving Physics")]
        public float maxForwardSpeed = 13.5f;      // ~49 km/h flat cruise
        public float turboSpeed = 17.5f;           // ~63 km/h sport mode (Shift)
        public float maxDownhillSpeed = 21.5f;     // ~77 km/h natural downhill momentum!
        public float maxReverseSpeed = 5.2f;       // ~19 km/h controlled reverse
        public float acceleration = 6.2f;          // Smooth progressive electric motor force
        public float slopeGravityStrength = 9.2f;  // Realistic gravity: slows uphill, accelerates downhill!
        public float brakeDeceleration = 15.5f;    // Firm progressive brake
        public float handbrakeDeceleration = 24f;  // Low-speed final stop bite (Space)
        public float coastDeceleration = 2.6f;     // Natural rolling resistance

        [Header("Handbrake Drift (Yan Verme)")]
        [Tooltip("El freni çekiliyken yüksek hızda yumuşak kayma yavaşlaması.")]
        public float handbrakeSlideDecel = 13.8f;
        [Tooltip("El freniyle hafif yan vermenin başlaması için minimum hız (m/s).")]
        public float handbrakeMinDriftSpeed = 3.0f;
        [Tooltip("El freninde yön verirken eklenen kontrollü kuyruk savrulma hızı (derece/sn).")]
        [Range(15f, 110f)]
        public float handbrakeDriftTurnBoost = 56f;
        [Tooltip("Direksiyon düzken Space basıldığında oluşan çok ufak arka savrulma oranı.")]
        [Range(0f, 0.8f)]
        public float handbrakeStraightKick = 0.42f;
        [Tooltip("Tek el freni çekişinde izin verilen maksimum kontrollü spin açısı (derece).")]
        [Range(20f, 110f)]
        public float maxHandbrakeSpinAngle = 68f;
        [Tooltip("El freni sırasında yan tutuş (düşük = daha akıcı yan kayma).")]
        [Range(1.0f, 8.0f)]
        public float handbrakeLateralGrip = 2.8f;
        [Tooltip("Normal sürüşte yan tutuş (yüksek = ray gibi stabil dönüş).")]
        [Range(6.0f, 20.0f)]
        public float normalLateralGrip = 11.5f;
        public float turnSpeed = 66f;
        public float steerResponse = 5.0f;
        public float gravity = -22f;
        public float slopeAlignSpeed = 8.0f;
        public float wheelRadius = 0.31f;

        [Header("Water Sinking")]
        public float waterSinkSpeed = -1.05f;      // Slow realistic sinking speed in river
        public float waterSubmergeStallDepth = 0.52f;

        [Header("Fuel System (Yakıt)")]
        public float maxFuel = 100f;
        [Range(0f, 100f)]
        public float currentFuel = 100f;
        [Tooltip("Gaz basarken saniyede harcanan yakıt (100 yakıt / 0.55 ~= 3 dakika aktif sürüş).")]
        public float fuelBurnPerSecond = 0.55f;
        [Tooltip("Shift (Sport/Turbo) basılıyken yakıt tüketim çarpanı.")]
        public float turboFuelBurnMultiplier = 1.45f;

        // Public live HUD telemetry properties
        public bool IsOccupied => isOccupied;
        public float CurrentSpeedMps => Mathf.Abs(currentSpeed);
        public float CurrentSpeedKmh => Mathf.Abs(currentSpeed) * 3.6f;
        public float FuelNormalized => maxFuel > 0.01f ? Mathf.Clamp01(currentFuel / maxFuel) : 0f;
        public int FuelPercent => Mathf.RoundToInt(FuelNormalized * 100f);
        public bool HasFuel => currentFuel > 0.01f;

        public void RefillFuel(float amount = 100f)
        {
            currentFuel = Mathf.Clamp(currentFuel + amount, 0f, maxFuel);
        }

        [Header("Interaction & Camera")]
        public float enterDistance = 4.8f;
        public float cameraDistance = 6.2f;
        public float cameraHeight = 2.45f;
        public float cameraMouseSensitivity = 0.14f;
        public bool isFirstPersonDriving = false;
        [Tooltip("FPS sürüşte başın sağa-sola toplam dönüş sınırı (90 = ±90° => toplam 180°).")]
        public float fpsMaxLookYaw = 90f;

        [Header("References (Auto-Found)")]
        public Transform visualModel;
        public Transform seatDriver;
        public Transform exitLeft;
        public Transform exitRight;
        public Transform steeringPivot;
        public Transform gripLeft;
        public Transform gripRight;
        public Transform steerFL;
        public Transform steerFR;
        public Transform wheelFL;
        public Transform wheelFR;
        public Transform wheelRL;
        public Transform wheelRR;
        public BoxCollider solidBlockerCollider;
        public Collider waterSurfaceCollider;

        private CharacterController cc;
        private SimpleWheelGrounder wheelGrounder;
        private FPSController driver;
        private Camera cam;

        private Quaternion steeringBaseLocalRot = Quaternion.identity;
        // Exact Steering_Pivot local orthonormal axes auto-measured from FBX geometry (immune to axis import conventions!)
        private Vector3 wheelLeftLocal = Vector3.left;
        private Vector3 wheelUpLocal = Vector3.up;
        private Vector3 wheelAxisLocal = Vector3.back;
        private bool wheelAxesReady;

        // Saved driver transforms for spotless exit restoration
        private Transform savedDriverParent;
        private Vector3 savedVisualLocalPos;
        private Quaternion savedVisualLocalRot;
        private Vector3 savedVisualLocalScale;

        // Driver skeleton bones + saved neutral local rotations & scales
        private Transform boneHips, boneSpine, boneChest, boneNeck, boneHead;
        private Transform boneUpperLegL, boneLowerLegL, boneFootL;
        private Transform boneUpperLegR, boneLowerLegR, boneFootR;
        private Transform boneShoulderL, boneUpperArmL, boneLowerArmL, boneHandL;
        private Transform boneShoulderR, boneUpperArmR, boneLowerArmR, boneHandR;

        private Quaternion restHips, restSpine, restChest, restNeck, restHead;
        private Quaternion restUpperLegL, restLowerLegL, restFootL;
        private Quaternion restUpperLegR, restLowerLegR, restFootR;
        private Quaternion restShoulderL, restUpperArmL, restLowerArmL, restHandL;
        private Quaternion restShoulderR, restUpperArmR, restLowerArmR, restHandR;

        private Vector3 restScaleUpperArmL = Vector3.one, restScaleLowerArmL = Vector3.one, restScaleHandL = Vector3.one;
        private Vector3 restScaleUpperArmR = Vector3.one, restScaleLowerArmR = Vector3.one, restScaleHandR = Vector3.one;
        private Quaternion handRestOffsetL = Quaternion.identity;
        private Quaternion handRestOffsetR = Quaternion.identity;
        private Vector3 handLocalThumbL = Vector3.forward;
        private Vector3 handLocalThumbR = Vector3.forward;
        private int armLenAxisL = 1;
        private int armLenAxisR = 1;
        private bool handBasisReady;

        private bool isOccupied;
        private bool isPromptShown;
        private bool isInWater;
        private bool isMotorFlooded;
        private bool hitSteepWallThisFrame;
        private float currentWaterY;
        private Vector3 smoothedGroundNormal = Vector3.up;
        private float currentSpeed;
        private float smoothedSteerInput;
        private float currentBodyPitch;
        private float currentBodyRoll;
        private float verticalVelocity;
        private float currentSteerAngle;
        private float frontWheelSpinAngle;
        private float rearWheelSpinAngle;

        // Subtle controllable handbrake drift / tail-slide state
        private float lateralSlideSpeed;
        private float activeDriftSign = 1f;
        private float driftYawAccumulated;
        private bool wasHandbraking;
        private bool isHandbrakeLockingRear;
        private int straightKickToggle = 1;

        // Smooth jitter-free LateUpdate camera state
        private float camYawOffset;
        private float camPitch = 15f;
        private float smoothedCamDist = 6.2f;
        private Vector3 smoothedCamPivot;
        private bool camInitialized;

        private float enterCooldown;
        private FPSController cachedPlayer;

        private void Awake()
        {
            cc = GetComponent<CharacterController>();
            wheelGrounder = GetComponent<SimpleWheelGrounder>();
            // Tiny 14cm stepOffset blocks climbing bridge railings, while 58 deg slopeLimit climbs EVERY sand bunker & golf hill smoothly!
            cc.stepOffset = 0.14f;
            cc.slopeLimit = 58f;
            AutoBindParts();
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            // Distinguish true steep obstacles (bridge railings, fences, trees, walls: normal.y < 0.45)
            // from drivable sloped terrain & sand bunker banks (normal.y >= 0.45)!
            if (hit.normal.y < 0.45f)
            {
                hitSteepWallThisFrame = true;
            }
        }

        private void Start()
        {
            if (waterSurfaceCollider == null)
            {
                var waterObj = GameObject.Find("River_Water_Surface");
                if (waterObj != null) waterSurfaceCollider = waterObj.GetComponent<Collider>();
            }
            Physics.IgnoreLayerCollision(gameObject.layer, 4, true);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0)
            {
                Physics.IgnoreLayerCollision(gameObject.layer, boundaryLayer, false);
            }
        }

        /// <summary>
        /// Safely teleports the golf cart (along with any seated driver) back to a verified in-bounds point,
        /// zeroing drive speed, water flooding, and camera interpolation cleanly.
        /// </summary>
        public void TeleportToSafePosition(Vector3 targetPos, Quaternion? targetRot = null)
        {
            if (cc != null) cc.enabled = false;

            Vector3 groundedPos = targetPos;
            int mask = ~(1 << 4);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);
            if (Physics.Raycast(targetPos + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f, mask, QueryTriggerInteraction.Ignore))
            {
                groundedPos = hit.point + Vector3.up * 0.12f;
            }

            transform.position = groundedPos;
            if (targetRot.HasValue)
            {
                Vector3 e = targetRot.Value.eulerAngles;
                transform.rotation = Quaternion.Euler(0f, e.y, 0f);
            }

            currentSpeed = 0f;
            lateralSlideSpeed = 0f;
            driftYawAccumulated = 0f;
            wasHandbraking = false;
            isHandbrakeLockingRear = false;
            verticalVelocity = 0f;
            smoothedSteerInput = 0f;
            currentBodyPitch = 0f;
            currentBodyRoll = 0f;
            isInWater = false;
            isMotorFlooded = false;
            camInitialized = false;

            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();
        }

        private void AutoBindParts()
        {
            if (visualModel == null)
            {
                var m = transform.Find("GolfCart_Model");
                if (m != null) visualModel = m;
            }

            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "Seat_Driver":    seatDriver = t; break;
                    case "Exit_Left":      exitLeft = t; break;
                    case "Exit_Right":     exitRight = t; break;
                    case "Steering_Pivot": steeringPivot = t; steeringBaseLocalRot = t.localRotation; break;
                    case "Grip_Left":      gripLeft = t; break;
                    case "Grip_Right":     gripRight = t; break;
                    case "Steer_FL":       steerFL = t; break;
                    case "Steer_FR":       steerFR = t; break;
                    case "Wheel_FL":       wheelFL = t; break;
                    case "Wheel_FR":       wheelFR = t; break;
                    case "Wheel_RL":       wheelRL = t; break;
                    case "Wheel_RR":       wheelRR = t; break;
                    case "Cart_SolidBlocker":
                        if (solidBlockerCollider == null) solidBlockerCollider = t.GetComponent<BoxCollider>();
                        break;
                }
            }

            CalibrateSteeringWheelAxes();
        }

        private void CalibrateSteeringWheelAxes()
        {
            if (steeringPivot == null) return;
            Transform refFrame = visualModel != null ? visualModel : transform;

            // Measure exact Left-side direction on the steering wheel rim from FBX Grip_Left -> Grip_Right
            Vector3 leftLoc;
            if (gripLeft != null && gripRight != null && (gripLeft.localPosition - gripRight.localPosition).sqrMagnitude > 0.001f)
            {
                // Direksiyon modeli ters ölçekli (-1) gelebiliyor: yönü ölçekten arındır
                leftLoc = steeringPivot.InverseTransformDirection(gripLeft.position - gripRight.position).normalized;
            }
            else
            {
                leftLoc = steeringPivot.InverseTransformDirection(-refFrame.right).normalized;
            }

            // Pick the steering column spin axis (always the local axis closest to pointing back toward the driver!)
            Vector3 toDriverWorld = seatDriver != null
                ? (seatDriver.position + refFrame.up * 0.35f - steeringPivot.position).normalized
                : (-refFrame.forward * 0.87f + refFrame.up * 0.49f).normalized;
            Vector3 toDriverLocal = steeringPivot.InverseTransformDirection(toDriverWorld);

            Vector3[] candidates = { Vector3.forward, Vector3.back, Vector3.up, Vector3.down, Vector3.right, Vector3.left };
            Vector3 bestAxis = Vector3.forward;
            float bestDot = -2f;
            for (int i = 0; i < candidates.Length; i++)
            {
                // Spin axis must be perpendicular to the left-right rim line
                if (Mathf.Abs(Vector3.Dot(candidates[i], leftLoc)) > 0.35f) continue;
                float d = Vector3.Dot(candidates[i], toDriverLocal);
                if (d > bestDot)
                {
                    bestDot = d;
                    bestAxis = candidates[i];
                }
            }

            wheelAxisLocal = bestAxis.normalized;
            wheelLeftLocal = Vector3.ProjectOnPlane(leftLoc, wheelAxisLocal).normalized;
            wheelUpLocal = Vector3.Cross(wheelLeftLocal, wheelAxisLocal).normalized;
            if (Vector3.Dot(steeringPivot.TransformDirection(wheelUpLocal), refFrame.up) < 0f)
            {
                wheelUpLocal = -wheelUpLocal;
            }
            wheelAxesReady = true;
        }

        private void Update()
        {
            if (enterCooldown > 0f) enterCooldown -= Time.deltaTime;

            var kb = Keyboard.current;

            if (isOccupied)
            {
                if (kb != null)
                {
                    if (kb.escapeKey.wasPressedThisFrame)
                    {
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.visible = true;
                    }
                    else if (Cursor.lockState != CursorLockMode.Locked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                    {
                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                    }

                    if (kb.vKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame)
                    {
                        isFirstPersonDriving = !isFirstPersonDriving;
                        camYawOffset = Mathf.Clamp(camYawOffset, -fpsMaxLookYaw, fpsMaxLookYaw);
                        camPitch = isFirstPersonDriving ? 11f : 15f;
                        camInitialized = false;
                        smoothedCamDist = cameraDistance;
                        ApplyDrivingCameraVisuals();
                        Debug.Log(isFirstPersonDriving ? "Golf Arabası Kamera: FPS (180° Kokpit)" : "Golf Arabası Kamera: TPS");
                    }

                    if (enterCooldown <= 0f && kb.fKey.wasPressedThisFrame)
                    {
                        ExitCart();
                        return;
                    }
                }

                HandleDrivingUpdate(kb);
                return;
            }

            HandleUnoccupiedPhysics();

            if (ActiveCart != null) return;
            if (GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen)
            {
                ClearPrompt();
                return;
            }

            var fps = FindDriverCandidate();
            if (fps == null || fps.IsDriving)
            {
                ClearPrompt();
                return;
            }

            float dist = Vector3.Distance(transform.position + Vector3.up * 0.8f, fps.transform.position + Vector3.up * 0.8f);
            bool lookingAtCart = dist <= enterDistance && !isMotorFlooded && IsPlayerLookingAtCart(fps);

            if (lookingAtCart != isPromptShown)
            {
                isPromptShown = lookingAtCart;
                if (GolfShopUI.Instance != null)
                {
                    GolfShopUI.Instance.SetInteractPrompt(lookingAtCart, "[F] Golf Arabasına Bin");
                }
            }

            if (lookingAtCart && enterCooldown <= 0f && kb != null && kb.fKey.wasPressedThisFrame)
            {
                EnterCart(fps);
            }
        }

        private bool IsPlayerLookingAtCart(FPSController fps)
        {
            if (fps == null) return false;
            Camera playerCam = fps.playerCamera != null ? fps.playerCamera : Camera.main;
            if (playerCam == null) return false;

            Vector3 cartCenter = transform.position + Vector3.up * 0.95f;
            Vector3 playerRef = fps.transform.position + Vector3.up * 1.0f;
            Vector3 camFwd = playerCam.transform.forward;

            // Strictly require the cart to be in front of the player's camera look direction (rejects back-turned in FPS & TPS!)
            Vector3 toCartFlat = new Vector3(cartCenter.x - playerRef.x, 0f, cartCenter.z - playerRef.z);
            Vector3 camFwdFlat = new Vector3(camFwd.x, 0f, camFwd.z);
            if (toCartFlat.sqrMagnitude > 0.04f && camFwdFlat.sqrMagnitude > 0.001f)
            {
                if (Vector3.Dot(camFwdFlat.normalized, toCartFlat.normalized) < 0.30f)
                    return false;
            }

            Ray aimRay = playerCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float camToPlayer = Vector3.Distance(playerCam.transform.position, playerRef);
            float maxRayDist = enterDistance + camToPlayer + 2.5f;
            float playerAlongRay = Vector3.Dot(playerRef - aimRay.origin, aimRay.direction);
            float minHitDist = Mathf.Max(0.1f, playerAlongRay - 0.85f);

            int mask = ~(1 << 4);
            RaycastHit[] hits = Physics.RaycastAll(aimRay, maxRayDist, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.collider != null && h.collider.transform.IsChildOf(transform) && h.distance >= minHitDist)
                {
                    return true;
                }
            }

            // Tight oriented local bounding box check matching the golf cart chassis
            Vector3 localOrigin = transform.InverseTransformPoint(aimRay.origin);
            Vector3 localDir = transform.InverseTransformDirection(aimRay.direction);
            Ray localRay = new Ray(localOrigin, localDir);
            Bounds cartLocalBounds = new Bounds(new Vector3(0f, 1.00f, 0f), new Vector3(1.76f, 2.05f, 3.80f));
            if (cartLocalBounds.IntersectRay(localRay, out float hitDist))
            {
                return hitDist >= minHitDist && hitDist <= maxRayDist;
            }

            return false;
        }

        private void HandleDrivingUpdate(Keyboard kb)
        {
            float dt = Time.deltaTime;
            if (dt <= 0.00001f) return;

            float throttle = 0f;
            float rawSteer = 0f;
            bool handbrake = false;
            bool turbo = false;

            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) throttle += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) throttle -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) rawSteer += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) rawSteer -= 1f;
                handbrake = kb.spaceKey.isPressed;
                turbo = kb.leftShiftKey.isPressed;
            }

            // Smooth progressive steering input (feels weighted and steady, never twitchy!)
            smoothedSteerInput = Mathf.MoveTowards(smoothedSteerInput, rawSteer, steerResponse * dt);

            // Check river water depth: cart NEVER floats/swims — it drags heavily and slowly sinks!
            float submergeDepth = SampleWaterSubmergeDepth(out currentWaterY);
            isInWater = submergeDepth > 0.08f;
            isMotorFlooded = submergeDepth > waterSubmergeStallDepth;

            float prevSpeed = currentSpeed;
            Vector3 prevHorizVel = transform.forward * currentSpeed + transform.right * lateralSlideSpeed;

            // Compute exact hill slope along cart heading:
            // uphillSin > 0 when climbing uphill (gravity pulls back), uphillSin < 0 when descending downhill (gravity accelerates!)
            float uphillSin = Mathf.Clamp(-Vector3.Dot(transform.forward, smoothedGroundNormal), -0.65f, 0.65f);
            float slopeAccel = (!isInWater && cc.isGrounded) ? (-slopeGravityStrength * uphillSin) : 0f;

            isHandbrakeLockingRear = handbrake && !isMotorFlooded;

            if (isMotorFlooded)
            {
                currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, 5.5f * dt);
            }
            else if (handbrake)
            {
                // Smooth slide deceleration at speed, firm lock bite as cart nears a stop
                float brakeRate = Mathf.Abs(currentSpeed) > 2.5f ? handbrakeSlideDecel : handbrakeDeceleration;
                currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, brakeRate * dt);
            }
            else
            {
                float waterSlow = isInWater ? Mathf.Lerp(1f, 0.30f, Mathf.Clamp01(submergeDepth / waterSubmergeStallDepth)) : 1f;
                float flatCruise = (turbo ? turboSpeed : maxForwardSpeed) * waterSlow;
                float maxRev = maxReverseSpeed * waterSlow;

                // Apply realistic slope gravity first (uphill slows smoothly, downhill builds natural speed!)
                currentSpeed += slopeAccel * dt;

                // Consume fuel only while actively driving under engine power (never drains while parked!)
                bool hasThrottle = Mathf.Abs(throttle) > 0.01f;
                bool braking = (throttle > 0f && currentSpeed < -0.35f) || (throttle < 0f && currentSpeed > 0.35f);
                if (hasThrottle && !braking && HasFuel)
                {
                    float burn = fuelBurnPerSecond * (turbo ? turboFuelBurnMultiplier : 1.0f);
                    currentFuel = Mathf.Max(0f, currentFuel - burn * dt);
                }

                if (hasThrottle && (braking || HasFuel))
                {
                    if (braking)
                    {
                        currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, brakeDeceleration * dt);
                    }
                    else if (throttle > 0f)
                    {
                        // Smooth engine drive up to flatCruise; if already going faster downhill, let downhill gravity carry up to maxDownhillSpeed!
                        // Uphill: engine power naturally balances against slopeAccel so speed drops gracefully (e.g. 49 -> 24-35 km/h), NEVER slams to 0!
                        float uphillPenalty = Mathf.Max(0f, uphillSin);
                        float effectiveMaxFwd = flatCruise * Mathf.Lerp(1.0f, 0.56f, Mathf.Clamp01(uphillPenalty / 0.50f));
                        if (currentSpeed < effectiveMaxFwd)
                        {
                            float motorForce = (acceleration * (turbo ? 1.32f : 1.0f) + uphillPenalty * slopeGravityStrength * 0.55f) * waterSlow;
                            currentSpeed = Mathf.MoveTowards(currentSpeed, effectiveMaxFwd, motorForce * dt);
                        }
                        else if (uphillSin >= -0.03f)
                        {
                            // Gently ease excess downhill speed back to cruise once back on flat/uphill
                            currentSpeed = Mathf.MoveTowards(currentSpeed, effectiveMaxFwd, coastDeceleration * 1.4f * dt);
                        }
                    }
                    else
                    {
                        // Reverse gear
                        float motorForce = acceleration * 0.85f * waterSlow;
                        if (currentSpeed > -maxRev)
                        {
                            currentSpeed = Mathf.MoveTowards(currentSpeed, -maxRev, motorForce * dt);
                        }
                    }
                }
                else
                {
                    // Coasting (or out of fuel): rolling resistance + aerodynamic drag (still gently rolls downhill on slopes!)
                    float drag = coastDeceleration + (isInWater ? 4.5f : 0f);
                    currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, drag * dt);
                }

                // Clamp absolute speed bounds (higher forward ceiling for thrilling downhill coasting!)
                float topCap = (uphillSin < -0.05f ? maxDownhillSpeed : flatCruise) * waterSlow;
                currentSpeed = Mathf.Clamp(currentSpeed, -maxRev * 1.25f, Mathf.Max(topCap, flatCruise * waterSlow));
            }

            // Realistic speed-sensitive steering + subtle controllable handbrake tail-slide ("yan verme")!
            float speedMag = Mathf.Abs(currentSpeed);
            float dirSign = currentSpeed >= 0f ? 1f : -1f;
            float totalYawDelta = 0f;

            if (speedMag > 0.12f && Mathf.Abs(smoothedSteerInput) > 0.01f)
            {
                float lowSpeedRamp = Mathf.Clamp01(speedMag / 2.4f);
                float highSpeedStability = Mathf.Lerp(1.0f, 0.62f, Mathf.Clamp01((speedMag - 6f) / 10f));
                totalYawDelta += smoothedSteerInput * turnSpeed * lowSpeedRamp * highSpeedStability * dirSign * dt;
            }

            bool canHandbrakeSlide = handbrake && !isInWater && cc.isGrounded && speedMag >= handbrakeMinDriftSpeed;
            if (handbrake && !wasHandbraking)
            {
                driftYawAccumulated = 0f;
                if (Mathf.Abs(smoothedSteerInput) > 0.08f)
                {
                    activeDriftSign = Mathf.Sign(smoothedSteerInput);
                }
                else
                {
                    // Pick subtle natural kick direction from side-camber (or alternate left/right on flat ground)
                    float sideSlope = Vector3.Dot(transform.right, smoothedGroundNormal);
                    if (Mathf.Abs(sideSlope) > 0.03f)
                        activeDriftSign = Mathf.Sign(sideSlope);
                    else
                    {
                        activeDriftSign = straightKickToggle;
                        straightKickToggle = -straightKickToggle;
                    }
                }
            }
            else if (handbrake && Mathf.Abs(smoothedSteerInput) > 0.18f)
            {
                // Player actively steers into or out of the slide -> follow steering cleanly
                activeDriftSign = Mathf.Sign(smoothedSteerInput);
            }
            else if (!handbrake)
            {
                driftYawAccumulated = 0f;
            }
            wasHandbraking = handbrake;

            if (canHandbrakeSlide)
            {
                bool steeringHard = Mathf.Abs(smoothedSteerInput) > 0.08f;
                float activeMaxSpin = steeringHard ? maxHandbrakeSpinAngle : (maxHandbrakeSpinAngle * 0.44f);
                float remainingRatio = Mathf.Clamp01(1f - driftYawAccumulated / Mathf.Max(10f, activeMaxSpin));
                float speedRamp = Mathf.Clamp01((speedMag - 1.5f) / 7.5f);
                float steerMag = steeringHard ? Mathf.Clamp01(Mathf.Abs(smoothedSteerInput)) : handbrakeStraightKick;

                float driftYaw = activeDriftSign * steerMag * handbrakeDriftTurnBoost * speedRamp * remainingRatio * dirSign * dt;
                totalYawDelta += driftYaw;
                driftYawAccumulated += Mathf.Abs(driftYaw);
            }

            if (Mathf.Abs(totalYawDelta) > 0.0001f)
            {
                transform.Rotate(0f, totalYawDelta, 0f, Space.World);
            }

            // Project prior horizontal momentum into the newly rotated frame for authentic sideways grass slide!
            float projectedLat = Vector3.Dot(prevHorizVel, transform.right);
            if (canHandbrakeSlide)
            {
                // Keep real outward momentum during handbrake drift so the tail genuinely steps out sideways!
                lateralSlideSpeed = Mathf.Lerp(lateralSlideSpeed, projectedLat, 1f - Mathf.Exp(-14f * dt));
                lateralSlideSpeed = Mathf.Lerp(lateralSlideSpeed, 0f, 1f - Mathf.Exp(-handbrakeLateralGrip * dt));
                lateralSlideSpeed = Mathf.Clamp(lateralSlideSpeed, -6.2f, 6.2f);
            }
            else
            {
                // Crisp normal tire grip quickly straightens any residual slide when Space is released
                float grip = isInWater ? 6.5f : normalLateralGrip;
                lateralSlideSpeed = Mathf.Lerp(lateralSlideSpeed, 0f, 1f - Mathf.Exp(-grip * dt));
                if (Mathf.Abs(lateralSlideSpeed) < 0.02f) lateralSlideSpeed = 0f;
            }

            // Vertical physics: slow steady sinking in river, rock-steady smooth grounding on land (zero hopping!)
            if (isInWater)
            {
                if (cc.isGrounded)
                {
                    verticalVelocity = -0.35f; // Resting peacefully on riverbed
                }
                else
                {
                    // Slowly sink downward through water (NO floating!)
                    verticalVelocity = Mathf.Lerp(verticalVelocity, waterSinkSpeed, 1f - Mathf.Exp(-3.5f * dt));
                }
            }
            else if (cc.isGrounded)
            {
                // Match downhill slope descent rate smoothly so CharacterController NEVER flickers airborne or hops!
                float downhillDrop = Mathf.Max(0f, -uphillSin) * Mathf.Abs(currentSpeed);
                verticalVelocity = -Mathf.Max(3.5f, downhillDrop + 2.5f);
            }
            else
            {
                verticalVelocity += gravity * dt;
            }

            // Execute full-length Front & Rear Bumper sweep ONLY against true steep walls/trees/rocks/railings (>72 deg)
            // so driving uphill NEVER falsely zeroes out speed!
            hitSteepWallThisFrame = false;
            float moveStep = currentSpeed * dt;
            if (Mathf.Abs(moveStep) > 0.0001f)
            {
                if (IsBumperBlocked(moveStep > 0f, Mathf.Abs(moveStep) + 0.06f, out Vector3 blockNormal))
                {
                    // Slide/damp gracefully against true vertical walls instead of harsh zeroing on hills
                    float headOn = Mathf.Abs(Vector3.Dot(transform.forward, new Vector3(blockNormal.x, 0f, blockNormal.z).normalized));
                    if (headOn > 0.65f)
                    {
                        currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, 38f * dt);
                    }
                    else
                    {
                        currentSpeed *= Mathf.Clamp01(1f - headOn * 6f * dt);
                    }
                    Vector3 pushOut = new Vector3(blockNormal.x, 0f, blockNormal.z);
                    if (pushOut.sqrMagnitude > 0.01f)
                    {
                        cc.Move(pushOut.normalized * (0.9f * dt));
                    }
                }
            }

            Vector3 beforePos = transform.position;
            Vector3 moveVel = transform.forward * currentSpeed + transform.right * lateralSlideSpeed;
            moveVel.y = verticalVelocity;
            CollisionFlags flags = cc.Move(moveVel * dt);
            BoundaryResetZone.ClampControllerInsideFence(transform, cc, 0.45f);

            if ((flags & CollisionFlags.Sides) != 0 && hitSteepWallThisFrame)
            {
                Vector3 moved = transform.position - beforePos;
                moved.y = 0f;
                float forwardProjected = Vector3.Dot(moved / dt, transform.forward);
                currentSpeed = Mathf.Lerp(currentSpeed, forwardProjected * 0.65f, 1f - Mathf.Exp(-18f * dt));
                lateralSlideSpeed *= 0.35f;
            }

            // Continuous bumper clearance depenetration (prevents rotating a front/rear corner into a wall/cliff!)
            PushCornersOutOfSteepWalls(dt);

            // Subtle realistic body pitch (nose dip on brake/handbrake, slight squat on accel) & cornering/drift roll
            float accelActual = (currentSpeed - prevSpeed) / dt;
            float targetPitch = Mathf.Clamp(-accelActual * 0.35f + (canHandbrakeSlide ? 1.6f : 0f), -3.5f, 4.2f);
            float driftRoll = Mathf.Clamp(-lateralSlideSpeed * 0.58f, -2.6f, 2.6f);
            float targetRoll = Mathf.Clamp(smoothedSteerInput * Mathf.Clamp01(speedMag / 8f) * 3.0f + driftRoll, -5.2f, 5.2f);
            currentBodyPitch = Mathf.Lerp(currentBodyPitch, targetPitch, 1f - Mathf.Exp(-7f * dt));
            currentBodyRoll = Mathf.Lerp(currentBodyRoll, targetRoll, 1f - Mathf.Exp(-8f * dt));

            AlignVisualToTerrainSlope(dt);
            UpdateWheelVisuals(smoothedSteerInput, dt);

            if (transform.position.y < -18f)
            {
                currentSpeed = 0f;
                verticalVelocity = 0f;
                cc.enabled = false;
                transform.position = new Vector3(0f, 12f, -35f);
                transform.rotation = Quaternion.identity;
                cc.enabled = true;
            }
        }

        private bool IsBumperBlocked(bool forward, float extraDist, out Vector3 hitNormal)
        {
            hitNormal = Vector3.zero;
            // Align sweep direction gently with current terrain slope so uphill slopes NEVER trigger false wall hits!
            Vector3 slopeFwd = Vector3.ProjectOnPlane(transform.forward, smoothedGroundNormal).normalized;
            if (slopeFwd.sqrMagnitude < 0.01f) slopeFwd = transform.forward;
            Vector3 castDir = forward ? slopeFwd : -slopeFwd;

            Vector3 startCenter = transform.position + transform.up * 0.98f + castDir * 0.55f;
            Vector3 halfExtents = new Vector3(0.70f, 0.34f, 0.20f);
            float castDist = 1.06f + extraDist;

            int mask = ~(1 << 4);
            RaycastHit[] hits = Physics.BoxCastAll(startCenter, halfExtents, castDir, transform.rotation, castDist, mask, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            bool blocked = false;

            for (int i = 0; i < hits.Length; i++)
            {
                var h = hits[i];
                if (h.collider == null) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (driver != null && h.collider.transform.IsChildOf(driver.transform)) continue;

                // STRICTLY block ONLY true vertical walls, trees, rocks, fences, store walls & bridge railings (>72 deg => normal.y < 0.30)!
                // Any drivable golf hill, fairway, or smoothed sand bunker NEVER triggers this!
                if (h.normal.y < 0.30f && Vector3.Dot(h.normal, castDir) < -0.20f)
                {
                    if (h.distance < nearest)
                    {
                        nearest = h.distance;
                        hitNormal = h.normal;
                        blocked = true;
                    }
                }
            }
            return blocked;
        }

        private void PushCornersOutOfSteepWalls(float dt)
        {
            Vector3[] corners =
            {
                new Vector3( 0.68f, 0.96f,  1.56f),
                new Vector3(-0.68f, 0.96f,  1.56f),
                new Vector3( 0.68f, 0.96f, -1.56f),
                new Vector3(-0.68f, 0.96f, -1.56f),
            };
            int mask = ~(1 << 4);
            Vector3 totalPush = Vector3.zero;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 wp = transform.TransformPoint(corners[i]);
                Vector3 fromCenter = wp - (transform.position + transform.up * 0.96f);
                float len = fromCenter.magnitude;
                if (len < 0.05f) continue;

                if (Physics.Raycast(transform.position + transform.up * 0.96f, fromCenter / len, out RaycastHit h, len + 0.12f, mask, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
                    if (driver != null && h.collider.transform.IsChildOf(driver.transform)) continue;
                    if (h.normal.y < 0.30f)
                    {
                        float pen = (len + 0.12f) - h.distance;
                        Vector3 nFlat = new Vector3(h.normal.x, 0f, h.normal.z);
                        if (nFlat.sqrMagnitude > 0.01f)
                        {
                            totalPush += nFlat.normalized * Mathf.Clamp(pen, 0f, 0.30f);
                        }
                    }
                }
            }
            if (totalPush.sqrMagnitude > 0.0001f)
            {
                cc.Move(totalPush * Mathf.Clamp01(dt * 12f));
            }
        }

        private void HandleUnoccupiedPhysics()
        {
            float dt = Time.deltaTime;
            if (dt <= 0.00001f) return;

            float submergeDepth = SampleWaterSubmergeDepth(out currentWaterY);
            isInWater = submergeDepth > 0.08f;
            isMotorFlooded = submergeDepth > waterSubmergeStallDepth;

            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, (coastDeceleration * 1.8f + (isInWater ? 5f : 0f)) * dt);
            lateralSlideSpeed = Mathf.Lerp(lateralSlideSpeed, 0f, 1f - Mathf.Exp(-10f * dt));
            wasHandbraking = false;
            isHandbrakeLockingRear = false;
            driftYawAccumulated = 0f;
            smoothedSteerInput = Mathf.MoveTowards(smoothedSteerInput, 0f, steerResponse * dt);
            currentBodyPitch = Mathf.Lerp(currentBodyPitch, 0f, 1f - Mathf.Exp(-6f * dt));
            currentBodyRoll = Mathf.Lerp(currentBodyRoll, 0f, 1f - Mathf.Exp(-6f * dt));

            if (isInWater)
            {
                // Continues sinking slowly to the riverbed even after driver hops out!
                verticalVelocity = cc.isGrounded
                    ? -0.35f
                    : Mathf.Lerp(verticalVelocity, waterSinkSpeed, 1f - Mathf.Exp(-3.5f * dt));
            }
            else if (cc.isGrounded)
            {
                if (verticalVelocity < 0f) verticalVelocity = -2.5f;
            }
            else
            {
                verticalVelocity += gravity * dt;
            }

            if (Mathf.Abs(currentSpeed) > 0.02f || !cc.isGrounded || (isInWater && !cc.isGrounded))
            {
                Vector3 moveVel = transform.forward * currentSpeed;
                moveVel.y = verticalVelocity;
                cc.Move(moveVel * dt);
                BoundaryResetZone.ClampControllerInsideFence(transform, cc, 0.45f);
            }

            AlignVisualToTerrainSlope(dt);
            UpdateWheelVisuals(smoothedSteerInput, dt);
        }

        private float SampleWaterSubmergeDepth(out float waterY)
        {
            waterY = 0f;
            if (waterSurfaceCollider == null) return 0f;
            Ray wr = new Ray(transform.position + Vector3.up * 12f, Vector3.down);
            if (waterSurfaceCollider.Raycast(wr, out RaycastHit wh, 22f))
            {
                waterY = wh.point.y;
                return waterY - transform.position.y;
            }
            return 0f;
        }

        private void AlignVisualToTerrainSlope(float dt)
        {
            if (visualModel == null) return;

            // Cast 4 symmetric chassis probes (FL, FR, RL, RR) to sample BOTH continuous 3D contact heights AND normals.
            // Using a plane fitted through the 4 contact points is C0-continuous across triangle & bridge boundaries,
            // completely eliminating the normal-step jitter/vibration when crossing wooden bridges or slopes!
            Vector3[] probes =
            {
                new Vector3(-0.58f, 0.72f,  1.15f), // 0: FL
                new Vector3( 0.58f, 0.72f,  1.15f), // 1: FR
                new Vector3(-0.58f, 0.72f, -1.15f), // 2: RL
                new Vector3( 0.58f, 0.72f, -1.15f), // 3: RR
            };

            Vector3[] hitPts = new Vector3[4];
            bool[] hasHit = new bool[4];
            Vector3 normalSum = Vector3.zero;
            int hits = 0;

            int mask = ~(1 << 4);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);
            int vehicleLayer = LayerMask.NameToLayer("Vehicle");
            if (vehicleLayer >= 0) mask &= ~(1 << vehicleLayer);

            for (int i = 0; i < probes.Length; i++)
            {
                Vector3 origin = transform.TransformPoint(probes[i]);
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit h, 2.05f, mask, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider == null || h.collider.transform.IsChildOf(transform)) continue;
                    // Ignore vertical railing/wall/tree hits (< 0.50), accept smooth bridge deck, roads, hills & sand bunkers!
                    if (h.normal.y < 0.50f) continue;
                    hitPts[i] = h.point;
                    hasHit[i] = true;
                    normalSum += h.normal;
                    hits++;
                }
            }

            Vector3 targetNormal = Vector3.up;
            if (hasHit[0] && hasHit[1] && hasHit[2] && hasHit[3])
            {
                // Continuous ground-plane normal from 4 wheel contact heights (ZERO triangle-edge jumps!)
                Vector3 frontMid = (hitPts[0] + hitPts[1]) * 0.5f;
                Vector3 rearMid  = (hitPts[2] + hitPts[3]) * 0.5f;
                Vector3 rightMid = (hitPts[1] + hitPts[3]) * 0.5f;
                Vector3 leftMid  = (hitPts[0] + hitPts[2]) * 0.5f;
                Vector3 planeN = Vector3.Cross(frontMid - rearMid, rightMid - leftMid);
                if (planeN.y < 0f) planeN = -planeN;
                if (planeN.sqrMagnitude > 0.0001f)
                {
                    targetNormal = planeN.normalized;
                }
                else if (hits > 0)
                {
                    targetNormal = (normalSum / hits).normalized;
                }
            }
            else if (hits > 0)
            {
                targetNormal = (normalSum / hits).normalized;
            }

            // Smoothly filter ground normal BEFORE deriving visual tilt so single-frame spikes NEVER shake the cabin or camera!
            smoothedGroundNormal = Vector3.Slerp(smoothedGroundNormal, targetNormal, 1f - Mathf.Exp(-9.5f * dt)).normalized;

            Vector3 visualNormal = smoothedGroundNormal;
            float tiltAngle = Vector3.Angle(Vector3.up, visualNormal);
            if (tiltAngle > 36f)
            {
                visualNormal = Vector3.Slerp(Vector3.up, visualNormal, 36f / tiltAngle);
                tiltAngle = 36f;
            }

            Vector3 localNormal = transform.InverseTransformDirection(visualNormal);
            Quaternion slopeRot = Quaternion.FromToRotation(Vector3.up, localNormal);
            // Do NOT feed wheelGrounder suspension pitch/roll back into visualModel (its own parent!),
            // preventing the rayOrigin <-> cabin-tilt oscillation loop while driving across arched bridges!
            Quaternion dynRot = Quaternion.Euler(currentBodyPitch, 0f, currentBodyRoll);
            visualModel.localRotation = Quaternion.Slerp(visualModel.localRotation, slopeRot * dynRot, 1f - Mathf.Exp(-slopeAlignSpeed * dt));

            // Gentle, heavily smoothed suspension clearance on steep transitions (derived from filtered tiltAngle -> zero chatter!)
            float targetLiftY = Mathf.Clamp(Mathf.Sin(tiltAngle * Mathf.Deg2Rad) * 0.12f, 0f, 0.08f);
            Vector3 lp = visualModel.localPosition;
            lp.y = Mathf.Lerp(lp.y, targetLiftY, 1f - Mathf.Exp(-7f * dt));
            visualModel.localPosition = lp;
        }

        private void UpdateWheelVisuals(float steerInput, float dt)
        {
            float targetSteer = steerInput * 28f;
            currentSteerAngle = Mathf.Lerp(currentSteerAngle, targetSteer, 1f - Mathf.Exp(-10f * dt));

            if (steerFL != null) steerFL.localRotation = Quaternion.Euler(0f, currentSteerAngle, 0f);
            if (steerFR != null) steerFR.localRotation = Quaternion.Euler(0f, currentSteerAngle, 0f);

            if (steeringPivot != null)
            {
                if (!wheelAxesReady) CalibrateSteeringWheelAxes();
                // Max ±40° wheel turn at ±28° front-wheel steer: crisp visual turning while keeping BOTH gloved hands 100% locked on the rim!
                float wheelSpinDeg = currentSteerAngle * 1.43f;
                steeringPivot.localRotation = steeringBaseLocalRot * Quaternion.AngleAxis(wheelSpinDeg, wheelAxisLocal);
            }

            float radPerSec = currentSpeed / Mathf.Max(0.15f, wheelRadius);
            float spinDelta = radPerSec * Mathf.Rad2Deg * dt;
            frontWheelSpinAngle = (frontWheelSpinAngle + spinDelta) % 360f;
            // Lock rear wheels visually while pulling the handbrake (Space)!
            if (!isHandbrakeLockingRear)
            {
                rearWheelSpinAngle = (rearWheelSpinAngle + spinDelta) % 360f;
            }
            Quaternion frontSpin = Quaternion.Euler(frontWheelSpinAngle, 0f, 0f);
            Quaternion rearSpin  = Quaternion.Euler(rearWheelSpinAngle, 0f, 0f);

            if (wheelFL != null) wheelFL.localRotation = frontSpin;
            if (wheelFR != null) wheelFR.localRotation = frontSpin;
            if (wheelRL != null) wheelRL.localRotation = rearSpin;
            if (wheelRR != null) wheelRR.localRotation = rearSpin;
        }

        private void LateUpdate()
        {
            if (!isOccupied || driver == null) return;

            // 1) Update seated bone pose + hands-on-steering-wheel 2-bone IK
            UpdateSeatedDriverPose();

            // 2) Update chase camera in LateUpdate AFTER cart & visual movement for zero jitter!
            UpdateDriverCamera();
        }

        private void UpdateSeatedDriverPose()
        {
            RestoreDriverRestBones();

            Transform refFrame = visualModel != null ? visualModel : transform;
            Vector3 rightAxis = refFrame.right;
            Vector3 upAxis = refFrame.up;
            Vector3 fwdAxis = refFrame.forward;

            // Natural torso lean & subtle twist into turns so outside shoulder reaches comfortably around steering wheel!
            float wheelSpinDeg = currentSteerAngle * 1.43f;
            float extraLean = Mathf.Abs(wheelSpinDeg) * 0.08f;

            if (boneHips != null)
            {
                // Subtle seated pelvic back-tilt (-6°) plants butt & shorts 100% flush ON TOP of leather cushion!
                boneHips.rotation = Quaternion.AngleAxis(-6f, rightAxis) * boneHips.rotation;
            }
            if (boneSpine != null)
            {
                boneSpine.rotation = Quaternion.AngleAxis(wheelSpinDeg * 0.18f, upAxis)
                                   * Quaternion.AngleAxis(15f + extraLean * 0.5f, rightAxis)
                                   * boneSpine.rotation;
            }
            if (boneChest != null)
            {
                boneChest.rotation = Quaternion.AngleAxis(wheelSpinDeg * 0.24f, upAxis)
                                   * Quaternion.AngleAxis(12f + extraLean * 0.5f, rightAxis)
                                   * boneChest.rotation;
            }
            if (boneHead != null)
            {
                float lookYaw = isFirstPersonDriving ? camYawOffset : (currentSteerAngle * 0.45f - wheelSpinDeg * 0.35f);
                boneHead.rotation = Quaternion.AngleAxis(lookYaw, upAxis)
                                  * Quaternion.AngleAxis(-19f, rightAxis)
                                  * boneHead.rotation;
            }

            // Seated Legs: thighs rest cleanly ON TOP of leather cushion and clear front lip;
            // knees bend 65° in splayed thigh plane so shins & sneakers hang 100% clear in front of white seat box!
            const float thighPitch = -80f;
            const float thighSplay = 11f;
            const float kneeBendDeg = 65f;
            const float footPitchDeg = 16f;

            Vector3 kneeAxisL = Quaternion.AngleAxis(-thighSplay, upAxis) * rightAxis;
            Vector3 kneeAxisR = Quaternion.AngleAxis( thighSplay, upAxis) * rightAxis;

            if (boneUpperLegL != null)
            {
                boneUpperLegL.rotation = Quaternion.AngleAxis(-thighSplay, upAxis)
                                       * Quaternion.AngleAxis(thighPitch, rightAxis)
                                       * boneUpperLegL.rotation;
            }
            if (boneUpperLegR != null)
            {
                boneUpperLegR.rotation = Quaternion.AngleAxis(thighSplay, upAxis)
                                       * Quaternion.AngleAxis(thighPitch, rightAxis)
                                       * boneUpperLegR.rotation;
            }
            if (boneLowerLegL != null) boneLowerLegL.rotation = Quaternion.AngleAxis(kneeBendDeg, kneeAxisL) * boneLowerLegL.rotation;
            if (boneLowerLegR != null) boneLowerLegR.rotation = Quaternion.AngleAxis(kneeBendDeg, kneeAxisR) * boneLowerLegR.rotation;
            if (boneFootL != null)     boneFootL.rotation     = Quaternion.AngleAxis(footPitchDeg, kneeAxisL) * boneFootL.rotation;
            if (boneFootR != null)     boneFootR.rotation     = Quaternion.AngleAxis(footPitchDeg, kneeAxisR) * boneFootR.rotation;

            // Steering wheel rim grip just above 9-and-3
            if (steeringPivot != null)
            {
                if (!wheelAxesReady) CalibrateSteeringWheelAxes();

                const float rimRadius = 0.193f;
                float slip = wheelSpinDeg * (1f - WheelGripFollow);
                float angL = (WheelGripAngle - slip) * Mathf.Deg2Rad, angR = (WheelGripAngle + slip) * Mathf.Deg2Rad;

                Vector3 localRimL =  wheelLeftLocal * (rimRadius * Mathf.Cos(angL)) + wheelUpLocal * (rimRadius * Mathf.Sin(angL));
                Vector3 localRimR = -wheelLeftLocal * (rimRadius * Mathf.Cos(angR)) + wheelUpLocal * (rimRadius * Mathf.Sin(angR));
                Vector3 localTanL = (-wheelLeftLocal * Mathf.Sin(angL) + wheelUpLocal * Mathf.Cos(angL)).normalized;
                Vector3 localTanR = ( wheelLeftLocal * Mathf.Sin(angR) + wheelUpLocal * Mathf.Cos(angR)).normalized;

                Vector3 wheelCenter = steeringPivot.position;
                Vector3 wheelAxisW = steeringPivot.TransformDirection(wheelAxisLocal).normalized;

                float wheelScale = Mathf.Abs(steeringPivot.lossyScale.x);
                Vector3 rimLW = wheelCenter + steeringPivot.TransformDirection(localRimL) * wheelScale;
                Vector3 rimRW = wheelCenter + steeringPivot.TransformDirection(localRimR) * wheelScale;
                Vector3 outLW = (rimLW - wheelCenter).normalized;
                Vector3 outRW = (rimRW - wheelCenter).normalized;
                Vector3 tanLW = steeringPivot.TransformDirection(localTanL).normalized;
                Vector3 tanRW = steeringPivot.TransformDirection(localTanR).normalized;

                float charScale = driver.characterVisual != null ? driver.characterVisual.transform.lossyScale.y : 0.88f;

                if (!GripWheel(true, boneUpperArmL, boneLowerArmL, boneHandL, rimLW, tanLW, -wheelAxisW, rightAxis, upAxis, fwdAxis, charScale))
                SolveDrivingArmIK(true,  boneShoulderL, boneUpperArmL, boneLowerArmL, boneHandL,
                    restScaleUpperArmL, restScaleLowerArmL, restScaleHandL, armLenAxisL,
                    handRestOffsetL, handLocalThumbL,
                    rimLW, outLW, tanLW, wheelAxisW, rightAxis, upAxis, fwdAxis, charScale);

                if (!GripWheel(false, boneUpperArmR, boneLowerArmR, boneHandR, rimRW, tanRW, -wheelAxisW, rightAxis, upAxis, fwdAxis, charScale))
                SolveDrivingArmIK(false, boneShoulderR, boneUpperArmR, boneLowerArmR, boneHandR,
                    restScaleUpperArmR, restScaleLowerArmR, restScaleHandR, armLenAxisR,
                    handRestOffsetR, handLocalThumbR,
                    rimRW, outRW, tanRW, wheelAxisW, rightAxis, upAxis, fwdAxis, charScale);
            }
        }

        private void SolveDrivingArmIK(
            bool isLeft,
            Transform shoulder, Transform upper, Transform lower, Transform hand,
            Vector3 restScaleUpper, Vector3 restScaleLower, Vector3 restScaleHand, int lenAxis,
            Quaternion handRestOffset, Vector3 handLocalThumb,
            Vector3 rimPosW, Vector3 rimOutW, Vector3 rimTanW, Vector3 wheelAxisW,
            Vector3 rightAxis, Vector3 upAxis, Vector3 fwdAxis, float charScale)
        {
            if (upper == null || lower == null || hand == null) return;

            // 1) Compute exact palm-wrapped Hand orientation around the steering wheel rim tube
            Vector3 naturalApproach = (rimPosW - upper.position).normalized;
            Vector3 tFwd = (naturalApproach * 0.65f - wheelAxisW * 0.35f - rimOutW * 0.25f).normalized;
            Vector3 tPalm = Vector3.ProjectOnPlane(-rimOutW, tFwd);
            if (tPalm.sqrMagnitude < 0.0001f) tPalm = isLeft ? rightAxis : -rightAxis;
            tPalm.Normalize();

            // Unity LookRotation(fwd, up) has +X = Cross(up, fwd).
            // Left hand rest basis has +X = Palm (inward), Right hand rest basis has +X = Back (-Palm, outward)!
            Vector3 desiredX = isLeft ? tPalm : -tPalm;
            Vector3 tThumb = Vector3.Cross(tFwd, desiredX).normalized;
            if (Vector3.Dot(tThumb, rimTanW) < 0f)
            {
                tThumb = -tThumb;
            }
            Quaternion desiredHandRot = handBasisReady
                ? Quaternion.LookRotation(tFwd, tThumb) * handRestOffset
                : hand.rotation;

            // 2) Compute exact WRIST target so the INNER GLOVED PALM POCKET wraps flush around the black rim tube!
            Vector3 palmOffsetW = tFwd * (0.094f * charScale) + tPalm * (0.018f * charScale);
            Vector3 wristTargetW = rimPosW - palmOffsetW;

            // 3) Natural Clavicle / Shoulder protraction (up to 26° toward the wheel rim!)
            if (shoulder != null)
            {
                Vector3 shCurDir = (upper.position - shoulder.position).normalized;
                Vector3 shToTgt = (wristTargetW - shoulder.position).normalized;
                if (shCurDir.sqrMagnitude > 0.001f && shToTgt.sqrMagnitude > 0.001f)
                {
                    Vector3 shDesired = (shCurDir * 0.60f + shToTgt * 0.40f).normalized;
                    float ang = Vector3.Angle(shCurDir, shDesired);
                    Quaternion qSh = Quaternion.FromToRotation(shCurDir, shDesired);
                    if (ang > 26f)
                    {
                        qSh = Quaternion.Slerp(Quaternion.identity, qSh, 26f / ang);
                    }
                    shoulder.rotation = qSh * shoulder.rotation;
                }
            }

            // 4) 2-Bone Arm IK with subtle soft reach reserve (<= 1.16x ONLY at extreme full-lock steering!)
            Vector3 a = upper.position;
            Vector3 b = lower.position;
            Vector3 c = hand.position;
            float len1 = Vector3.Distance(a, b);
            float len2 = Vector3.Distance(b, c);
            if (len1 < 0.001f || len2 < 0.001f) return;

            float dist = Vector3.Distance(a, wristTargetW);
            if (dist > (len1 + len2 - 0.006f))
            {
                float reachScale = Mathf.Min(1.16f, (dist + 0.006f) / (len1 + len2));
                upper.localScale = ScaleAlongAxis(restScaleUpper, lenAxis, reachScale);
                lower.localScale = ScaleAlongAxis(restScaleLower, lenAxis, reachScale);
                // Counter-scale hand along length axis so the white glove stays 100% true size!
                hand.localScale  = ScaleAlongAxis(restScaleHand,  lenAxis, 1f / (reachScale * reachScale));

                a = upper.position;
                b = lower.position;
                c = hand.position;
                len1 = Vector3.Distance(a, b);
                len2 = Vector3.Distance(b, c);
            }

            // Relaxed elevated driving elbow pole -> keeps wrist smooth & prevents forearm skin poking through glove cuff!
            float sideSign = isLeft ? -1f : 1f;
            Vector3 polePos = a + rightAxis * (sideSign * 0.48f) - fwdAxis * 0.20f - upAxis * 0.24f;
            SolveTwoBoneArmIK(upper, lower, hand, wristTargetW, polePos);

            // 5) Forearm pronation/supination twist along forearm axis to match glove thumb plane (zero wrist twist pinch!)
            if (handBasisReady)
            {
                Vector3 forearmAxis = (hand.position - lower.position).normalized;
                Vector3 curThumbW = hand.TransformDirection(handLocalThumb).normalized;
                Vector3 projNow = Vector3.ProjectOnPlane(curThumbW, forearmAxis);
                Vector3 projTgt = Vector3.ProjectOnPlane(tThumb, forearmAxis);
                if (projNow.sqrMagnitude > 0.0004f && projTgt.sqrMagnitude > 0.0004f)
                {
                    Quaternion qTwist = Quaternion.FromToRotation(projNow.normalized, projTgt.normalized);
                    lower.rotation = qTwist * lower.rotation;
                }

                // 6) Lock Hand rotation cleanly onto the wheel rim!
                hand.rotation = desiredHandRot;
            }
        }

        private static Vector3 ScaleAlongAxis(Vector3 baseScale, int axis, float factor)
        {
            if (axis == 0) baseScale.x *= factor;
            else if (axis == 2) baseScale.z *= factor;
            else baseScale.y *= factor;
            return baseScale;
        }

        private static int DetectBoneLengthAxis(Transform parentBone, Transform childBone)
        {
            if (parentBone == null || childBone == null) return 1;
            Vector3 lp = childBone.localPosition;
            float ax = Mathf.Abs(lp.x), ay = Mathf.Abs(lp.y), az = Mathf.Abs(lp.z);
            if (ax >= ay && ax >= az) return 0;
            if (az >= ax && az >= ay) return 2;
            return 1;
        }

        private static void SolveTwoBoneArmIK(Transform upper, Transform lower, Transform endEffector, Vector3 targetPos, Vector3 polePos)
        {
            Vector3 a = upper.position;
            Vector3 b = lower.position;
            Vector3 c = endEffector.position;

            float len1 = Vector3.Distance(a, b);
            float len2 = Vector3.Distance(b, c);
            if (len1 < 0.001f || len2 < 0.001f) return;

            Vector3 toTarget = targetPos - a;
            float dist = toTarget.magnitude;
            if (dist < 0.001f) return;

            Vector3 dir = toTarget / dist;
            float clampedDist = Mathf.Clamp(dist, Mathf.Abs(len1 - len2) + 0.005f, len1 + len2 - 0.005f);

            float cosAngle = Mathf.Clamp((len1 * len1 + clampedDist * clampedDist - len2 * len2) / (2f * len1 * clampedDist), -1f, 1f);
            float angle = Mathf.Acos(cosAngle);

            Vector3 bendPlane = Vector3.ProjectOnPlane(polePos - a, dir);
            if (bendPlane.sqrMagnitude < 0.0001f) bendPlane = Vector3.down;
            bendPlane.Normalize();

            Vector3 upperDirTarget = (dir * Mathf.Cos(angle) + bendPlane * Mathf.Sin(angle)).normalized;
            Vector3 upperDirNow = (b - a).normalized;
            upper.rotation = Quaternion.FromToRotation(upperDirNow, upperDirTarget) * upper.rotation;

            Vector3 bNow = lower.position;
            Vector3 cNow = endEffector.position;
            Vector3 lowerDirNow = (cNow - bNow).normalized;
            Vector3 lowerDirTarget = (targetPos - bNow).normalized;
            if (lowerDirNow.sqrMagnitude > 0.0001f && lowerDirTarget.sqrMagnitude > 0.0001f)
            {
                lower.rotation = Quaternion.FromToRotation(lowerDirNow, lowerDirTarget) * lower.rotation;
            }
        }

        private FPSController FindDriverCandidate()
        {
            if (cachedPlayer == null) cachedPlayer = FindFirstObjectByType<FPSController>();
            return cachedPlayer;
        }

        private void ClearPrompt()
        {
            if (isPromptShown)
            {
                isPromptShown = false;
                if (GolfShopUI.Instance != null)
                {
                    GolfShopUI.Instance.SetInteractPrompt(false, "");
                }
            }
        }

        private void EnterCart(FPSController player)
        {
            if (player == null) return;

            ClearPrompt();
            player.EndInspect();
            driver = player;
            cam = player.playerCamera != null ? player.playerCamera : Camera.main;
            isOccupied = true;
            ActiveCart = this;
            enterCooldown = 0.35f;

            isFirstPersonDriving = !player.isThirdPerson;
            camYawOffset = 0f;
            camPitch = isFirstPersonDriving ? 11f : 15f;
            smoothedCamDist = cameraDistance;
            camInitialized = false;

            // Disable parked solid blocker while driving (so driver doesn't collide with cart interior)
            if (solidBlockerCollider != null) solidBlockerCollider.enabled = false;

            player.SetDrivingMode(true);

            Transform seatParent = visualModel != null ? visualModel : transform;
            savedDriverParent = player.transform.parent;
            player.transform.SetParent(seatParent, true);

            // Visually verified across 6 Blender V3 renders (v3_cart_side / 34 / fps_straight / fps_left / fps_right):
            // +0.175m forward & -0.488m Y (yeni karakterin kalçası daha yukarıda) at scale 0.88 plants butt & green shorts 100% FLUSH ON TOP of the leather cushion
            // (zero seat clipping, zero shoe-vs-front-wall clipping, 6cm headroom under roof, both gloved hands locked at 10 & 2!)
            if (seatDriver != null)
            {
                player.transform.position = seatDriver.position
                                          + seatParent.forward * 0.175f
                                          + seatParent.up * -0.488f;
                player.transform.rotation = seatParent.rotation;
            }
            else
            {
                player.transform.localPosition = new Vector3(-0.317f, 0.432f, -0.085f);
                player.transform.localRotation = Quaternion.identity;
            }

            if (player.characterVisual != null)
            {
                savedVisualLocalPos = player.characterVisual.transform.localPosition;
                savedVisualLocalRot = player.characterVisual.transform.localRotation;
                savedVisualLocalScale = player.characterVisual.transform.localScale;

                player.characterVisual.transform.localPosition = Vector3.zero;
                player.characterVisual.transform.localRotation = Quaternion.identity;
                player.characterVisual.transform.localScale = Vector3.one * 0.88f;

                CacheDriverBones(player.characterVisual.transform);
            }

            if (cam != null)
            {
                cam.transform.SetParent(null, true);
            }

            ApplyDrivingCameraVisuals();

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void ApplyDrivingCameraVisuals()
        {
            if (driver != null)
            {
                driver.SetHeadHiddenForFirstPerson(isFirstPersonDriving);
            }
            if (cam != null)
            {
                cam.nearClipPlane = isFirstPersonDriving ? 0.05f : 0.12f;
            }
        }

        private void CacheDriverBones(Transform visualRoot)
        {
            boneHips = boneSpine = boneChest = boneNeck = boneHead = null;
            boneUpperLegL = boneLowerLegL = boneFootL = null;
            boneUpperLegR = boneLowerLegR = boneFootR = null;
            boneShoulderL = boneUpperArmL = boneLowerArmL = boneHandL = null;
            boneShoulderR = boneUpperArmR = boneLowerArmR = boneHandR = null;
            handBasisReady = false;

            foreach (Transform t in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "Hips":       boneHips = t;       restHips = t.localRotation; break;
                    case "Spine":      boneSpine = t;      restSpine = t.localRotation; break;
                    case "Chest":      boneChest = t;      restChest = t.localRotation; break;
                    case "Neck":       boneNeck = t;       restNeck = t.localRotation; break;
                    case "Head":       boneHead = t;       restHead = t.localRotation; break;
                    case "UpperLeg.L": boneUpperLegL = t;  restUpperLegL = t.localRotation; break;
                    case "LowerLeg.L": boneLowerLegL = t;  restLowerLegL = t.localRotation; break;
                    case "Foot.L":     boneFootL = t;      restFootL = t.localRotation; break;
                    case "UpperLeg.R": boneUpperLegR = t;  restUpperLegR = t.localRotation; break;
                    case "LowerLeg.R": boneLowerLegR = t;  restLowerLegR = t.localRotation; break;
                    case "Foot.R":     boneFootR = t;      restFootR = t.localRotation; break;
                    case "Shoulder.L": boneShoulderL = t;  restShoulderL = t.localRotation; break;
                    case "UpperArm.L": boneUpperArmL = t;  restUpperArmL = t.localRotation; restScaleUpperArmL = t.localScale; break;
                    case "LowerArm.L": boneLowerArmL = t;  restLowerArmL = t.localRotation; restScaleLowerArmL = t.localScale; break;
                    case "Hand.L":     boneHandL = t;      restHandL = t.localRotation;     restScaleHandL = t.localScale; break;
                    case "Shoulder.R": boneShoulderR = t;  restShoulderR = t.localRotation; break;
                    case "UpperArm.R": boneUpperArmR = t;  restUpperArmR = t.localRotation; restScaleUpperArmR = t.localScale; break;
                    case "LowerArm.R": boneLowerArmR = t;  restLowerArmR = t.localRotation; restScaleLowerArmR = t.localScale; break;
                    case "Hand.R":     boneHandR = t;      restHandR = t.localRotation;     restScaleHandR = t.localScale; break;
                }
            }

            wheelGripL = boneHandL != null ? HandGrip.Create(visualRoot, boneHandL, true) : null;
            wheelGripR = boneHandR != null ? HandGrip.Create(visualRoot, boneHandR, false) : null;
            wheelArmL.Settled = wheelArmR.Settled = false;

            // Capture exact coordinate-invariant rest Hand orientation offsets while standing in neutral Idle!
            Transform refFrame = visualModel != null ? visualModel : transform;
            if (boneLowerArmL != null && boneHandL != null && boneLowerArmR != null && boneHandR != null)
            {
                Vector3 fwdL = (boneHandL.position - boneLowerArmL.position).normalized;
                Vector3 thumbL = Vector3.ProjectOnPlane(refFrame.forward, fwdL).normalized;
                if (fwdL.sqrMagnitude > 0.01f && thumbL.sqrMagnitude > 0.01f)
                {
                    Quaternion restBasisL = Quaternion.LookRotation(fwdL, thumbL);
                    handRestOffsetL = Quaternion.Inverse(restBasisL) * boneHandL.rotation;
                    handLocalThumbL = boneHandL.InverseTransformDirection(thumbL).normalized;
                }

                Vector3 fwdR = (boneHandR.position - boneLowerArmR.position).normalized;
                Vector3 thumbR = Vector3.ProjectOnPlane(refFrame.forward, fwdR).normalized;
                if (fwdR.sqrMagnitude > 0.01f && thumbR.sqrMagnitude > 0.01f)
                {
                    Quaternion restBasisR = Quaternion.LookRotation(fwdR, thumbR);
                    handRestOffsetR = Quaternion.Inverse(restBasisR) * boneHandR.rotation;
                    handLocalThumbR = boneHandR.InverseTransformDirection(thumbR).normalized;
                }

                armLenAxisL = DetectBoneLengthAxis(boneUpperArmL, boneLowerArmL);
                armLenAxisR = DetectBoneLengthAxis(boneUpperArmR, boneLowerArmR);
                handBasisReady = true;
            }
        }

        // Yeni karakterin parmak kemikleri varsa direksiyon gerçekten kavranır
        private HandGrip wheelGripL, wheelGripR;
        public float WheelReachError { get; private set; } // elin direksiyona uzaklığı (test için)
        private const float WheelTube = 0.0185f; // direksiyon borusunun yarıçapı (modelden ölçüldü)

        private class WheelArm { public float Swivel, Roll, Tilt = 14f; public bool Settled; }
        private readonly WheelArm wheelArmL = new WheelArm(), wheelArmR = new WheelArm();
        private const float WheelGripAngle = 20f;  // eller saat 9-3'ün biraz üstünde: ön kol direksiyona düz gelir
        private const float WheelGripFollow = 0.7f; // sert dönüşte eldiven jantta hafifçe kayar, kol kendini zorlamaz

        /// <summary>
        /// Direksiyonu, bilek ön kolun devamında kalacak şekilde kavrar: elin jant etrafındaki yeri ve dirseğin duruşu
        /// her karede birlikte aranır (aletlerdeki kol hesabının aynısı).
        /// </summary>
        private bool GripWheel(bool left, Transform upper, Transform lower, Transform hand, Vector3 rim, Vector3 rimTan, Vector3 away,
            Vector3 rightAxis, Vector3 upAxis, Vector3 fwdAxis, float charScale)
        {
            HandGrip grip = left ? wheelGripL : wheelGripR;
            if (grip == null || upper == null || lower == null || hand == null) return false;
            HandGrip.Shape shape = grip.Solve(WheelTube / 0.88f, 0.55f);
            WheelArm arm = left ? wheelArmL : wheelArmR;
            float side = left ? -1f : 1f, l1 = Vector3.Distance(upper.position, lower.position), l2 = Vector3.Distance(lower.position, hand.position);
            Vector3 along = rimTan.normalized, natural = Vector3.ProjectOnPlane(away, along).normalized;
            Vector3 rest = rightAxis * (side * 0.35f) - upAxis * 0.55f - fwdAxis * 0.25f;

            // Omuz, uzanan bir sürücüdeki gibi öne gelir: kol tam gerilmeden direksiyona yetişir
            Hand(arm.Roll, arm.Tilt, out Vector3 wrist, out _, out _);
            Transform clavicle = upper.parent;
            for (int i = 0; clavicle != null && i < 3 && Vector3.Distance(upper.position, wrist) > (l1 + l2) * 0.95f; i++)
            {
                Quaternion pull = Quaternion.FromToRotation(upper.position - clavicle.position, wrist - clavicle.position);
                float ang = Quaternion.Angle(Quaternion.identity, pull);
                if (ang > 0.1f) clavicle.rotation = Quaternion.Slerp(Quaternion.identity, pull, Mathf.Min(1f, 9f / ang)) * clavicle.rotation;
            }

            Vector3 shoulder = upper.position;
            float best = float.MaxValue, swivel = 0f, roll = 0f, tilt = 14f;
            for (float q = -40f; q <= 80.1f; q += 15f)
                for (float r = -100f; r <= 100f; r += 20f) Try(q, r);
            for (float step = 8f; step > 0.9f; step *= 0.5f)
            {
                float q = swivel, r = roll;
                Try(q - step, r); Try(q + step, r); Try(swivel, r - step); Try(swivel, r + step);
            }
            float k = arm.Settled ? 1f - Mathf.Exp(-14f * Time.deltaTime) : 1f;
            arm.Swivel = Mathf.Lerp(arm.Swivel, swivel, k);
            arm.Roll = Mathf.Lerp(arm.Roll, roll, k);
            arm.Tilt = Mathf.Lerp(arm.Tilt, tilt, k);
            arm.Settled = true;

            Hand(arm.Roll, arm.Tilt, out wrist, out Vector3 fingers, out Vector3 thumb);
            SolveTwoBoneArmIK(upper, lower, hand, wrist, GolfClubPoseAnimator.ElbowAt(shoulder, l1, l2, wrist, rest, side * arm.Swivel));
            WheelReachError = Vector3.Distance(hand.position, wrist);

            // Dönüşü ön kol üstlenir, bilek burulmaz
            Vector3 axis = (hand.position - lower.position).normalized;
            Vector3 now = Vector3.ProjectOnPlane(-hand.forward, axis), want = Vector3.ProjectOnPlane(thumb, axis);
            if (now.sqrMagnitude > 0.001f && want.sqrMagnitude > 0.001f)
                lower.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(now, want, axis), axis) * lower.rotation;
            hand.rotation = Quaternion.LookRotation(-thumb, fingers);
            grip.Apply(shape, arm.Tilt, 1f);
            return true;

            void Hand(float r, float t, out Vector3 w, out Vector3 f, out Vector3 th)
                => GolfClubPoseAnimator.HandPose(left, shape.Reach, shape.Depth, rim, along, natural, r, t, charScale, out w, out f, out th);

            void Try(float q, float r)
            {
                q = Mathf.Clamp(q, -40f, 80f);
                r = Mathf.Clamp(r, -100f, 100f);
                Hand(r, arm.Tilt, out Vector3 w, out _, out _);
                Vector3 elbow = GolfClubPoseAnimator.ElbowAt(shoulder, l1, l2, w, rest, side * q);
                float cost = GolfClubPoseAnimator.Strain(shoulder, w, elbow, along, natural, r, side, rightAxis, upAxis, out float t)
                           + (q / 75f) * (q / 75f) * 0.5f;
                if (arm.Settled) cost += (arm.Roll - r) / 90f * ((arm.Roll - r) / 90f) * 0.08f; // eşit iki duruş arasında gidip gelmesin
                if (cost < best) { best = cost; swivel = q; roll = r; tilt = t; }
            }
        }

        private void RestoreDriverRestBones()
        {
            if (boneHips != null)      boneHips.localRotation = restHips;
            if (boneSpine != null)     boneSpine.localRotation = restSpine;
            if (boneChest != null)     boneChest.localRotation = restChest;
            if (boneNeck != null)      boneNeck.localRotation = restNeck;
            if (boneHead != null)      boneHead.localRotation = restHead;
            if (boneUpperLegL != null) boneUpperLegL.localRotation = restUpperLegL;
            if (boneLowerLegL != null) boneLowerLegL.localRotation = restLowerLegL;
            if (boneFootL != null)     boneFootL.localRotation = restFootL;
            if (boneUpperLegR != null) boneUpperLegR.localRotation = restUpperLegR;
            if (boneLowerLegR != null) boneLowerLegR.localRotation = restLowerLegR;
            if (boneFootR != null)     boneFootR.localRotation = restFootR;
            if (boneShoulderL != null) boneShoulderL.localRotation = restShoulderL;
            if (boneUpperArmL != null) { boneUpperArmL.localRotation = restUpperArmL; boneUpperArmL.localScale = restScaleUpperArmL; }
            if (boneLowerArmL != null) { boneLowerArmL.localRotation = restLowerArmL; boneLowerArmL.localScale = restScaleLowerArmL; }
            if (boneHandL != null)     { boneHandL.localRotation = restHandL;         boneHandL.localScale = restScaleHandL; }
            if (boneShoulderR != null) boneShoulderR.localRotation = restShoulderR;
            if (boneUpperArmR != null) { boneUpperArmR.localRotation = restUpperArmR; boneUpperArmR.localScale = restScaleUpperArmR; }
            if (boneLowerArmR != null) { boneLowerArmR.localRotation = restLowerArmR; boneLowerArmR.localScale = restScaleLowerArmR; }
            if (boneHandR != null)     { boneHandR.localRotation = restHandR;         boneHandR.localScale = restScaleHandR; }
        }

        private void ExitCart()
        {
            if (driver == null) return;

            isOccupied = false;
            ActiveCart = null;
            enterCooldown = 0.35f;

            RestoreDriverRestBones();
            if (steeringPivot != null) steeringPivot.localRotation = steeringBaseLocalRot;

            Vector3 exitPos = FindSafeExitPosition();

            driver.transform.SetParent(savedDriverParent, true);
            driver.transform.position = exitPos;
            driver.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

            if (driver.characterVisual != null)
            {
                driver.characterVisual.transform.localPosition = savedVisualLocalPos;
                driver.characterVisual.transform.localRotation = savedVisualLocalRot;
                driver.characterVisual.transform.localScale = savedVisualLocalScale;
            }

            boneHips = boneSpine = boneChest = boneNeck = boneHead = null;
            boneUpperLegL = boneLowerLegL = boneFootL = null;
            boneUpperLegR = boneLowerLegR = boneFootR = null;
            boneShoulderL = boneUpperArmL = boneLowerArmL = boneHandL = null;
            boneShoulderR = boneUpperArmR = boneLowerArmR = boneHandR = null;
            handBasisReady = false;

            driver.isThirdPerson = !isFirstPersonDriving;
            driver.SetDrivingMode(false);
            BoundaryResetZone.ClampControllerInsideFence(driver.transform, driver.GetComponent<CharacterController>(), 0f);
            driver = null;

            // Re-enable full-length solid blocker when parked so Player can NEVER walk inside the cart!
            if (solidBlockerCollider != null) solidBlockerCollider.enabled = true;
        }

        private Vector3 FindSafeExitPosition()
        {
            // If cart is sinking/submerged in river, eject player safely at surface height so player swims cleanly!
            if (isInWater)
            {
                Vector3 side = transform.position + transform.right * -1.8f;
                return new Vector3(side.x, Mathf.Max(transform.position.y + 1.2f, currentWaterY - 0.55f), side.z);
            }

            Transform[] candidates = { exitLeft, exitRight };
            foreach (var c in candidates)
            {
                if (c == null) continue;
                Vector3 probe = c.position + Vector3.up * 2.5f;
                if (!Physics.CheckSphere(c.position + Vector3.up * 0.9f, 0.35f, ~(1 << 4)))
                {
                    if (Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 12f, ~(1 << 4)))
                    {
                        return hit.point + Vector3.up * 0.05f;
                    }
                    return c.position;
                }
            }

            Vector3 fallback = transform.position + transform.right * -1.8f + Vector3.up * 2.0f;
            if (Physics.Raycast(fallback, Vector3.down, out RaycastHit fh, 12f, ~(1 << 4)))
            {
                return fh.point + Vector3.up * 0.05f;
            }
            return transform.position + Vector3.up * 2.4f;
        }

        private void UpdateDriverCamera()
        {
            if (cam == null) return;
            float dt = Time.deltaTime;

            var mouse = Mouse.current;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 delta = mouse.delta.ReadValue();
                camYawOffset += delta.x * cameraMouseSensitivity;
                if (isFirstPersonDriving)
                {
                    // Strict 180-degree head turn range: -90° left <-> +90° right!
                    camYawOffset = Mathf.Clamp(camYawOffset, -fpsMaxLookYaw, fpsMaxLookYaw);
                    camPitch = Mathf.Clamp(camPitch - delta.y * cameraMouseSensitivity, -26f, 54f);
                }
                else
                {
                    camPitch = Mathf.Clamp(camPitch - delta.y * cameraMouseSensitivity, 5f, 50f);
                }
            }

            if (isFirstPersonDriving)
            {
                // Cockpit True-FPS Driving View: frames BOTH gloved hands gripping the steering wheel at 10 & 2 + wide view ahead!
                Transform seatFrame = visualModel != null ? visualModel : transform;
                Vector3 eyePos;
                if (boneHead != null)
                {
                    eyePos = boneHead.position + seatFrame.up * 0.13f - seatFrame.forward * 0.10f;
                }
                else if (seatDriver != null)
                {
                    eyePos = seatDriver.position + seatFrame.up * 0.69f + seatFrame.forward * 0.04f;
                }
                else
                {
                    eyePos = seatFrame.TransformPoint(new Vector3(-0.317f, 1.61f, -0.22f));
                }

                // Prevent waterline clipping if cart drives into river
                if (waterSurfaceCollider != null)
                {
                    Ray wRay = new Ray(new Vector3(eyePos.x, eyePos.y + 20f, eyePos.z), Vector3.down);
                    if (waterSurfaceCollider.Raycast(wRay, out RaycastHit wHit, 40f))
                    {
                        float wy = wHit.point.y;
                        float dy = eyePos.y - wy;
                        if (dy > -0.14f && dy < 0.22f)
                        {
                            eyePos.y = (isInWater && dy < 0.02f) ? (wy - 0.16f) : (wy + 0.24f);
                        }
                    }
                }

                camYawOffset = Mathf.Clamp(camYawOffset, -fpsMaxLookYaw, fpsMaxLookYaw);
                Quaternion cockpitRot = seatFrame.rotation * Quaternion.Euler(camPitch, camYawOffset, 0f);
                cam.transform.position = eyePos;
                cam.transform.rotation = cockpitRot;
                return;
            }

            if (Mathf.Abs(currentSpeed) > 1.5f)
            {
                camYawOffset = Mathf.Lerp(camYawOffset, 0f, 1f - Mathf.Exp(-1.6f * dt));
            }

            Vector3 desiredPivot = transform.position + Vector3.up * 1.60f;
            if (!camInitialized)
            {
                smoothedCamPivot = desiredPivot;
                camInitialized = true;
            }
            else
            {
                // Smooth vertical bounce while following horizontal position tightly -> zero camera jitter!
                smoothedCamPivot.x = desiredPivot.x;
                smoothedCamPivot.z = desiredPivot.z;
                smoothedCamPivot.y = Mathf.Lerp(smoothedCamPivot.y, desiredPivot.y, 1f - Mathf.Exp(-12f * dt));
            }

            float targetYaw = transform.eulerAngles.y + camYawOffset;
            Quaternion rot = Quaternion.Euler(camPitch, targetYaw, 0f);
            Vector3 desiredBack = rot * Vector3.back;

            // Self-ignoring SphereCastAll + smooth distance damping (never snaps/jitters!)
            float targetDist = cameraDistance;
            int mask = ~(1 << 4);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);
            RaycastHit[] hits = Physics.SphereCastAll(smoothedCamPivot, 0.28f, desiredBack, cameraDistance, mask, QueryTriggerInteraction.Ignore);
            float nearest = cameraDistance;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null) continue;
                if (hits[i].collider.transform.IsChildOf(transform)) continue;
                if (driver != null && hits[i].collider.transform.IsChildOf(driver.transform)) continue;
                if (hits[i].distance < nearest) nearest = hits[i].distance;
            }
            if (nearest < cameraDistance)
            {
                targetDist = Mathf.Max(2.0f, nearest - 0.22f);
            }

            float distRate = targetDist < smoothedCamDist ? 22f : 8f;
            smoothedCamDist = Mathf.Lerp(smoothedCamDist, targetDist, 1f - Mathf.Exp(-distRate * dt));

            Vector3 finalPos = smoothedCamPivot + desiredBack * smoothedCamDist + Vector3.up * (cameraHeight - 1.60f) * 0.25f;
            if (waterSurfaceCollider != null)
            {
                Ray wRay = new Ray(new Vector3(finalPos.x, finalPos.y + 20f, finalPos.z), Vector3.down);
                if (waterSurfaceCollider.Raycast(wRay, out RaycastHit wHit, 40f))
                {
                    float wy = wHit.point.y;
                    float dy = finalPos.y - wy;
                    if (dy > -0.14f && dy < 0.26f)
                    {
                        finalPos.y = (isInWater && dy < 0.02f) ? (wy - 0.16f) : (wy + 0.28f);
                    }
                }
            }
            cam.transform.position = finalPos;
            cam.transform.LookAt(smoothedCamPivot + transform.forward * 1.4f);
        }
    }
}
