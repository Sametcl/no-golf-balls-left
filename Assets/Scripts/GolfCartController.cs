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
        private FPSController driver;
        private Camera cam;

        private Quaternion steeringBaseLocalRot = Quaternion.identity;

        // Saved driver transforms for spotless exit restoration
        private Transform savedDriverParent;
        private Vector3 savedVisualLocalPos;
        private Quaternion savedVisualLocalRot;
        private Vector3 savedVisualLocalScale;

        // Driver skeleton bones + saved neutral local rotations
        private Transform boneSpine, boneHead;
        private Transform boneUpperLegL, boneLowerLegL;
        private Transform boneUpperLegR, boneLowerLegR;
        private Transform boneUpperArmL, boneLowerArmL, boneHandL;
        private Transform boneUpperArmR, boneLowerArmR, boneHandR;

        private Quaternion restSpine, restHead;
        private Quaternion restUpperLegL, restLowerLegL;
        private Quaternion restUpperLegR, restLowerLegR;
        private Quaternion restUpperArmL, restLowerArmL, restHandL;
        private Quaternion restUpperArmR, restLowerArmR, restHandR;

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
        private GUIStyle hudStyle;

        private void Awake()
        {
            cc = GetComponent<CharacterController>();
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
                        camPitch = isFirstPersonDriving ? 4f : 15f;
                        camInitialized = false;
                        smoothedCamDist = cameraDistance;
                        ApplyDrivingCameraVisuals();
                        Debug.Log(isFirstPersonDriving ? "Golf Arabası Kamera: FPS (180° Kokpit)" : "Golf Arabası Kamera: TPS");
                    }

                    if (enterCooldown <= 0f && kb.eKey.wasPressedThisFrame)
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
            bool near = dist <= enterDistance && !isMotorFlooded;

            if (near != isPromptShown)
            {
                isPromptShown = near;
                if (GolfShopUI.Instance != null)
                {
                    GolfShopUI.Instance.SetInteractPrompt(near, "[E] Golf Arabasına Bin");
                }
            }

            if (near && enterCooldown <= 0f && !PlayerToolController.IsTargetingBall && kb != null && kb.eKey.wasPressedThisFrame)
            {
                EnterCart(fps);
            }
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

                if (Mathf.Abs(throttle) > 0.01f)
                {
                    bool braking = (throttle > 0f && currentSpeed < -0.35f) || (throttle < 0f && currentSpeed > 0.35f);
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
                    // Coasting: rolling resistance + aerodynamic drag (still gently rolls downhill on slopes!)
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

            Vector3[] probes =
            {
                new Vector3( 0.58f, 0.65f,  1.15f),
                new Vector3(-0.58f, 0.65f,  1.15f),
                new Vector3( 0.58f, 0.65f, -1.15f),
                new Vector3(-0.58f, 0.65f, -1.15f),
            };

            Vector3 normalSum = Vector3.zero;
            int hits = 0;
            int mask = ~(1 << 4);
            for (int i = 0; i < probes.Length; i++)
            {
                Vector3 origin = transform.TransformPoint(probes[i]);
                if (Physics.Raycast(origin, Vector3.down, out RaycastHit h, 1.85f, mask, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider.transform.IsChildOf(transform)) continue;
                    // Ignore vertical railing/wall/tree hits (< 0.50), accept sloped hills & sand bunkers (>= 0.50)!
                    if (h.normal.y < 0.50f) continue;
                    normalSum += h.normal;
                    hits++;
                }
            }

            Vector3 avgNormal = hits > 0 ? (normalSum / hits).normalized : Vector3.up;
            smoothedGroundNormal = Vector3.Slerp(smoothedGroundNormal, avgNormal, 1f - Mathf.Exp(-10f * dt)).normalized;

            float tiltAngle = Vector3.Angle(Vector3.up, avgNormal);
            if (tiltAngle > 38f)
            {
                avgNormal = Vector3.Slerp(Vector3.up, avgNormal, 38f / tiltAngle);
                tiltAngle = 38f;
            }

            Vector3 localNormal = transform.InverseTransformDirection(avgNormal);
            Quaternion slopeRot = Quaternion.FromToRotation(Vector3.up, localNormal);
            Quaternion dynRot = Quaternion.Euler(currentBodyPitch, 0f, currentBodyRoll);
            visualModel.localRotation = Quaternion.Slerp(visualModel.localRotation, slopeRot * dynRot, 1f - Mathf.Exp(-slopeAlignSpeed * dt));

            // Subtle suspension lift on steep concave bunker/hill transitions so front wheels & bumper don't clip into sand!
            float targetLiftY = Mathf.Sin(tiltAngle * Mathf.Deg2Rad) * 0.16f;
            Vector3 lp = visualModel.localPosition;
            lp.y = Mathf.Lerp(lp.y, targetLiftY, 1f - Mathf.Exp(-8f * dt));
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
                steeringPivot.localRotation = steeringBaseLocalRot * Quaternion.Euler(0f, 0f, -currentSteerAngle * 2.4f);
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

            if (boneSpine != null) boneSpine.rotation = Quaternion.AngleAxis(11f, rightAxis) * boneSpine.rotation;
            if (boneHead != null)
            {
                float lookYaw = isFirstPersonDriving ? camYawOffset : (currentSteerAngle * 0.45f);
                boneHead.rotation = Quaternion.AngleAxis(lookYaw, upAxis)
                                  * Quaternion.AngleAxis(-9f, rightAxis)
                                  * boneHead.rotation;
            }

            if (boneUpperLegL != null)
            {
                boneUpperLegL.rotation = Quaternion.AngleAxis(-7f, upAxis)
                                       * Quaternion.AngleAxis(-86f, rightAxis)
                                       * boneUpperLegL.rotation;
            }
            if (boneUpperLegR != null)
            {
                boneUpperLegR.rotation = Quaternion.AngleAxis(7f, upAxis)
                                       * Quaternion.AngleAxis(-86f, rightAxis)
                                       * boneUpperLegR.rotation;
            }
            Quaternion kneeBend = Quaternion.AngleAxis(78f, rightAxis);
            if (boneLowerLegL != null) boneLowerLegL.rotation = kneeBend * boneLowerLegL.rotation;
            if (boneLowerLegR != null) boneLowerLegR.rotation = kneeBend * boneLowerLegR.rotation;

            if (gripLeft != null && boneUpperArmL != null && boneLowerArmL != null && boneHandL != null)
            {
                Vector3 poleL = boneUpperArmL.position - rightAxis * 0.45f - upAxis * 0.45f - fwdAxis * 0.15f;
                SolveTwoBoneArmIK(boneUpperArmL, boneLowerArmL, boneHandL, gripLeft.position, poleL);
            }
            if (gripRight != null && boneUpperArmR != null && boneLowerArmR != null && boneHandR != null)
            {
                Vector3 poleR = boneUpperArmR.position + rightAxis * 0.45f - upAxis * 0.45f - fwdAxis * 0.15f;
                SolveTwoBoneArmIK(boneUpperArmR, boneLowerArmR, boneHandR, gripRight.position, poleR);
            }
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
            driver = player;
            cam = player.playerCamera != null ? player.playerCamera : Camera.main;
            isOccupied = true;
            ActiveCart = this;
            enterCooldown = 0.35f;

            isFirstPersonDriving = !player.isThirdPerson;
            camYawOffset = 0f;
            camPitch = isFirstPersonDriving ? 4f : 15f;
            smoothedCamDist = cameraDistance;
            camInitialized = false;

            // Disable parked solid blocker while driving (so driver doesn't collide with cart interior)
            if (solidBlockerCollider != null) solidBlockerCollider.enabled = false;

            player.SetDrivingMode(true);

            Transform seatParent = visualModel != null ? visualModel : transform;
            savedDriverParent = player.transform.parent;
            player.transform.SetParent(seatParent, true);

            // Visually verified in Blender (seat_verify_side3.png):
            // Seat_Driver is at (0.317, +0.26, 0.92) -> root at -0.45m & scale 0.90 plants green shorts & thighs
            // 100% FLUSH on top of the tan leather cushion, sneakers clear front edge, head below roof, hands on wheel!
            if (seatDriver != null)
            {
                player.transform.position = seatDriver.position + seatParent.up * -0.45f;
                player.transform.rotation = seatParent.rotation;
            }
            else
            {
                player.transform.localPosition = new Vector3(-0.317f, 0.47f, -0.26f);
                player.transform.localRotation = Quaternion.identity;
            }

            if (player.characterVisual != null)
            {
                savedVisualLocalPos = player.characterVisual.transform.localPosition;
                savedVisualLocalRot = player.characterVisual.transform.localRotation;
                savedVisualLocalScale = player.characterVisual.transform.localScale;

                player.characterVisual.transform.localPosition = Vector3.zero;
                player.characterVisual.transform.localRotation = Quaternion.identity;
                player.characterVisual.transform.localScale = Vector3.one * 0.90f;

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
            boneSpine = boneHead = null;
            boneUpperLegL = boneLowerLegL = boneUpperLegR = boneLowerLegR = null;
            boneUpperArmL = boneLowerArmL = boneHandL = null;
            boneUpperArmR = boneLowerArmR = boneHandR = null;

            foreach (Transform t in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "Spine":      boneSpine = t;     restSpine = t.localRotation; break;
                    case "Head":       boneHead = t;      restHead = t.localRotation; break;
                    case "UpperLeg.L": boneUpperLegL = t; restUpperLegL = t.localRotation; break;
                    case "LowerLeg.L": boneLowerLegL = t; restLowerLegL = t.localRotation; break;
                    case "UpperLeg.R": boneUpperLegR = t; restUpperLegR = t.localRotation; break;
                    case "LowerLeg.R": boneLowerLegR = t; restLowerLegR = t.localRotation; break;
                    case "UpperArm.L": boneUpperArmL = t; restUpperArmL = t.localRotation; break;
                    case "LowerArm.L": boneLowerArmL = t; restLowerArmL = t.localRotation; break;
                    case "Hand.L":     boneHandL = t;     restHandL = t.localRotation; break;
                    case "UpperArm.R": boneUpperArmR = t; restUpperArmR = t.localRotation; break;
                    case "LowerArm.R": boneLowerArmR = t; restLowerArmR = t.localRotation; break;
                    case "Hand.R":     boneHandR = t;     restHandR = t.localRotation; break;
                }
            }
        }

        private void RestoreDriverRestBones()
        {
            if (boneSpine != null)     boneSpine.localRotation = restSpine;
            if (boneHead != null)      boneHead.localRotation = restHead;
            if (boneUpperLegL != null) boneUpperLegL.localRotation = restUpperLegL;
            if (boneLowerLegL != null) boneLowerLegL.localRotation = restLowerLegL;
            if (boneUpperLegR != null) boneUpperLegR.localRotation = restUpperLegR;
            if (boneLowerLegR != null) boneLowerLegR.localRotation = restLowerLegR;
            if (boneUpperArmL != null) boneUpperArmL.localRotation = restUpperArmL;
            if (boneLowerArmL != null) boneLowerArmL.localRotation = restLowerArmL;
            if (boneHandL != null)     boneHandL.localRotation = restHandL;
            if (boneUpperArmR != null) boneUpperArmR.localRotation = restUpperArmR;
            if (boneLowerArmR != null) boneLowerArmR.localRotation = restLowerArmR;
            if (boneHandR != null)     boneHandR.localRotation = restHandR;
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

            boneSpine = boneHead = null;
            boneUpperLegL = boneLowerLegL = boneUpperLegR = boneLowerLegR = null;
            boneUpperArmL = boneLowerArmL = boneHandL = null;
            boneUpperArmR = boneLowerArmR = boneHandR = null;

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
                // Cockpit True-FPS Driving View: seated driver eye height, looking cleanly over hands & steering wheel!
                Transform seatFrame = visualModel != null ? visualModel : transform;
                Vector3 eyePos;
                if (boneHead != null)
                {
                    eyePos = boneHead.position + seatFrame.up * 0.14f + seatFrame.forward * 0.13f;
                }
                else if (seatDriver != null)
                {
                    eyePos = seatDriver.position + seatFrame.up * 0.66f + seatFrame.forward * 0.12f;
                }
                else
                {
                    eyePos = seatFrame.TransformPoint(new Vector3(-0.317f, 1.38f, -0.12f));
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

        private void OnGUI()
        {
            if (!isOccupied) return;

            if (hudStyle == null)
            {
                hudStyle = new GUIStyle(GUI.skin.box)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.white }
                };
            }

            int kmh = Mathf.RoundToInt(Mathf.Abs(currentSpeed) * 3.6f);
            string camLabel = isFirstPersonDriving ? "FPS" : "TPS";
            string label = isInWater
                ? $"SUYA BATIYOR!  |  {kmh} km/s  |  V: {camLabel}  |  E: Arabadan İn"
                : $"GOLF ARABASI ({camLabel})  |  {kmh} km/s  |  WASD: Sür  |  Shift: Sport  |  Space: Fren  |  V: FPS/TPS  |  E: İn";
            float w = 720f;
            GUI.Box(new Rect((Screen.width - w) * 0.5f, Screen.height - 54f, w, 36f), label, hudStyle);
        }
    }
}
