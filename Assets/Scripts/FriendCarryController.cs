using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace GolfPrototype
{
    // Read the click before the tool controller and before a click can re-lock the cursor.
    [DefaultExecutionOrder(-10), DisallowMultipleComponent]
    public sealed class FriendCarryController : MonoBehaviour
    {
        const float Radius = 0.27f, Height = 1.72f, Pivot = 0.88f;
        const float Reach = 1.85f, LiftTime = 0.26f, ReleaseTime = 0.20f;
        internal const int WaterMask = 1 << 4;
        const int Solid = Physics.DefaultRaycastLayers & ~WaterMask;
        const float FullChargeTime = 1.5f;

        FPSController player;
        CharacterController friend;
        Transform model;
        Animator animator;
        FriendRagdoll ragdoll;
        Vector3 liftStart;
        Quaternion liftRotation;
        float lift, release, blockedUntil, dropSpeed, chargeStart;
        bool held, grounded, throwing, showingPrompt, charging;
        float Power => charging ? Mathf.Clamp01((Time.time - chargeStart) / FullChargeTime) : 0f;

        public bool HandsBusy => held || release > 0f;
        public float ArmWeight => held ? Mathf.SmoothStep(0f, 1f, lift * 1.7f) : Mathf.SmoothStep(0f, 1f, release);
        public float Push => throwing ? release : 0f;

        void Awake() => player = GetComponent<FPSController>();

        void CreateFriend()
        {
            // Copy only the animated golfer, never the player, input, camera or inventory.
            var root = new GameObject("PracticeFriend");
            root.SetActive(false);
            player.GetComponent<GolfClubPoseAnimator>()?.RestoreOffsets();
            model = Instantiate(player.characterVisual, root.transform, false).transform;
            model.name = "FriendVisual";
            model.gameObject.SetActive(true);
            foreach (Transform child in model.GetComponentsInChildren<Transform>(true))
            {
                if (!child.name.StartsWith("Equipped_", System.StringComparison.Ordinal)) continue;
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            foreach (var mesh in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                mesh.enabled = true;
                mesh.shadowCastingMode = ShadowCastingMode.On;
            }
            animator = model.GetComponent<Animator>();
            friend = root.AddComponent<CharacterController>();
            friend.excludeLayers = WaterMask;
            friend.height = Height;
            friend.radius = Radius;
            friend.center = Vector3.up * Pivot;
            friend.skinWidth = 0.02f;
            friend.minMoveDistance = 0f;
            friend.stepOffset = 0.12f;
            friend.slopeLimit = 60f;
            friend.enabled = false;
        }

        void Update()
        {
            if (release > 0f) release = Mathf.Max(0f, release - Time.deltaTime / ReleaseTime);
            if (held) lift = Mathf.Min(1f, lift + Time.deltaTime / LiftTime);
            else if (ragdoll != null && ragdoll.Flying) UpdateRagdoll();
            else if (friend != null && friend.enabled && friend.gameObject.activeInHierarchy) MoveFriend();

            if (!player.isActiveAndEnabled || player.IsDriving || player.IsInWater)
            {
                if (held) Release(false, true);
                release = 0f;
                return;
            }
            if (!CanInteract()) { charging = false; return; }

            var keys = Keyboard.current;
            if (keys != null && keys.f6Key.wasPressedThisFrame)
                Spawn();
            else if (keys != null && keys.qKey.wasPressedThisFrame)
            {
                if (held) Release(false);
                else if (CanPickUp()) PickUp();
            }
            else if (held && Mouse.current != null)
            {
                var button = Mouse.current.leftButton;
                if (button.wasPressedThisFrame)
                {
                    charging = true;
                    chargeStart = Time.time;
                }
            }
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) charging = false;
        }

        void FixedUpdate()
        {
            if (ragdoll != null && ragdoll.Flying) ragdoll.FixedUpdate();
        }

        bool CanInteract() => player.isActiveAndEnabled && !player.IsDriving && !player.IsInWater &&
            !player.IsUiOpen && !player.IsInspecting && player.CursorLocked;

        bool CanPickUp()
        {
            if (!grounded || friend == null || !friend.enabled || !friend.gameObject.activeInHierarchy ||
                release > 0f || (ragdoll != null && ragdoll.Rising)) return false;
            Vector3 delta = friend.transform.position - transform.position;
            if (delta.sqrMagnitude > Reach * Reach) return false;
            return !Physics.Raycast(transform.position + Vector3.up * Pivot, delta, out var hit,
                delta.magnitude, Solid, QueryTriggerInteraction.Ignore) || hit.collider == friend;
        }

        void Spawn()
        {
            charging = false;
            if (player.characterVisual == null) return;
            bool wasEnabled = friend != null && friend.enabled;
            if (wasEnabled) friend.enabled = false;
            // Keep the point on the player's forward axis even when looking up or down.
            for (float distance = 1.45f; distance >= 0.74f; distance -= 0.23f)
            {
                Vector3 ahead = transform.position + transform.forward * distance;
                if (!Physics.Raycast(ahead + Vector3.up * 0.8f, Vector3.down, out var floor,
                    4f, Solid, QueryTriggerInteraction.Ignore) || floor.normal.y < 0.55f) continue;
                Vector3 feet = floor.point + Vector3.up * (Radius * (1f / floor.normal.y - 1f) + 0.02f);
                if (!HasRoom(feet) || (player.FeetOnGround && (feet - transform.position).sqrMagnitude > Reach * Reach)) continue;

                if (friend == null) CreateFriend();
                ragdoll?.Reset();
                friend.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(-transform.forward));
                friend.gameObject.SetActive(true);
                friend.enabled = true;
                held = throwing = false;
                release = blockedUntil = 0f;
                // Seat the capsule immediately so Q works on the very next frame.
                dropSpeed = -2f;
                grounded = (friend.Move(Vector3.down * 0.08f) & CollisionFlags.Below) != 0;
                model.SetLocalPositionAndRotation(Vector3.down * 0.02f, Quaternion.identity);
                if (animator != null)
                {
                    animator.Rebind();
                    animator.SetBool("IsSwimming", false);
                    animator.SetBool("IsGrounded", grounded);
                    animator.SetBool("Jumped", false);
                }
                return;
            }
            if (wasEnabled) friend.enabled = true;
            blockedUntil = Time.time + 1.2f;
        }

        bool HasRoom(Vector3 feet)
        {
            Vector3 start = transform.position + Vector3.up * Pivot;
            Vector3 end = feet + Vector3.up * Pivot;
            return !Physics.Linecast(start, end, Solid, QueryTriggerInteraction.Ignore) && CanStand(feet);
        }

        static bool CanStand(Vector3 feet) =>
            !Physics.CheckCapsule(feet + Vector3.up * (Radius + 0.02f), feet + Vector3.up * (Height - Radius),
                Radius, Solid, QueryTriggerInteraction.Ignore);

        void PickUp()
        {
            held = true;
            grounded = throwing = false;
            lift = blockedUntil = 0f;
            liftStart = transform.InverseTransformPoint(friend.transform.position);
            liftRotation = Quaternion.Inverse(transform.rotation) * friend.transform.rotation;
            if (animator != null) animator.SetBool("IsSwimming", false);
            friend.enabled = false;
        }

        // Called after the player's camera and foot adjustments. Both wrists follow this same support point.
        public Vector3 PositionInArms()
        {
            // Keep the head clear of the first-person sight line. Draw back slightly as power builds.
            Vector3 offset = player.isThirdPerson ? new Vector3(0f, 0.18f, 0.47f) : new Vector3(0.34f, 0.13f, 0.54f);
            offset += new Vector3(0f, 0.065f, -0.06f) * Power;
            Vector3 feet = transform.TransformPoint(offset);
            if (held)
            {
                float t = Mathf.SmoothStep(0f, 1f, lift);
                friend.transform.SetPositionAndRotation(Vector3.Lerp(transform.TransformPoint(liftStart), feet, t),
                    transform.rotation * Quaternion.Slerp(liftRotation, Quaternion.identity, t));
            }
            return feet + Vector3.up * 0.93f;
        }

        void Release(bool launch, bool forced = false)
        {
            float power = Power;
            charging = false;
            Vector3 feet = transform.position + transform.forward * 0.70f + Vector3.up * 0.24f;
            if (!HasRoom(feet))
            {
                if (!forced)
                {
                    blockedUntil = Time.time + 1.2f;
                    return;
                }
                feet = friend.transform.position;
            }
            held = false;
            throwing = launch;
            release = 1f;
            blockedUntil = 0f;
            Vector3 carryOffset = friend.transform.position - feet;
            friend.transform.SetPositionAndRotation(feet, transform.rotation);
            if (launch)
            {
                // Preserve the old launch speeds, but let the crosshair set the entire direction.
                float speed = Mathf.Lerp(6.4f, 16.8f, power);
                Vector3 velocity = player.AimRay.direction * speed;
                ragdoll ??= new FriendRagdoll(friend.transform, animator);
                ragdoll.Launch(velocity, player.GetComponent<CharacterController>(), carryOffset * lift);
                return;
            }
            friend.enabled = true;
            dropSpeed = 0f;
            if (animator != null)
            {
                animator.SetBool("Jumped", false);
                animator.SetBool("IsGrounded", false);
            }
        }

        void UpdateRagdoll()
        {
            Vector3 pelvis = ragdoll.Position;
            if (pelvis.y < -12f)
            {
                ragdoll.Reset();
                friend.gameObject.SetActive(false);
                return;
            }
            if (!ragdoll.CanRise()) return;

            // Look immediately beside the landing spot if a wall prevents the capsule from standing up.
            for (int i = 0; i <= 8; i++)
            {
                Vector3 point = pelvis;
                if (i > 0) point += Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 0.48f;
                if (!Physics.Raycast(point + Vector3.up * 0.45f, Vector3.down, out var floor, 1.55f,
                    Solid, QueryTriggerInteraction.Ignore) || floor.normal.y < 0.55f) continue;
                Vector3 feet = floor.point + Vector3.up * (Radius * (1f / floor.normal.y - 1f) + 0.02f);
                if (!CanStand(feet)) continue;
                ragdoll.StandAt(feet);
                friend.enabled = true;
                dropSpeed = -2f;
                return;
            }
        }

        void MoveFriend()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            dropSpeed += player.gravity * dt;
            CollisionFlags hit = friend.Move(Vector3.up * (dropSpeed * dt));
            grounded = (hit & CollisionFlags.Below) != 0;
            if (grounded) dropSpeed = -2f;
            if (animator != null)
            {
                bool swim = grounded && (ragdoll == null || !ragdoll.Rising) &&
                    FriendRagdoll.WaterDepth(friend.transform.position) > 0.48f;
                animator.SetBool("IsSwimming", swim);
                animator.SetBool("IsGrounded", grounded && !swim);
                if (grounded) animator.SetBool("Jumped", false);
            }
            if (friend.transform.position.y < -12f) friend.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            // FPSController applies this frame's mouse movement after our Update.
            if (held && charging && Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame)
                Release(true);

            ragdoll?.LateUpdate();
            bool blocked = Time.time < blockedUntil;
            bool show = CanInteract() && (blocked || held || (!PlayerToolController.IsTargetingBall && CanPickUp()));
            if (show)
            {
                string label = blocked ? "ÖNÜNDE YER YOK" :
                    charging ? "BIRAK   /   SOL TIK  FIRLAT" :
                    held ? "BIRAK   /   SOL TIK BASILI TUT" : "ARKADAŞINI TUT";
                GolfGameHUD.Instance?.SetBallPickupPrompt(true, blocked ? "!" : "Q", label, blocked);
            }
            else if (showingPrompt && !PlayerToolController.IsTargetingBall)
                GolfGameHUD.Instance?.SetBallPickupPrompt(false);
            showingPrompt = show;
        }

        void OnDestroy()
        {
            if (friend != null) Destroy(friend.gameObject);
        }
    }
}
