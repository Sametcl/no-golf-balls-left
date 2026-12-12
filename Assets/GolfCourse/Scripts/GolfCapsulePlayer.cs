using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>Camera-relative capsule movement using the project's Input System.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(CharacterController))]
public sealed class GolfCapsulePlayer : MonoBehaviour
{
    public struct InputFrame
    {
        public Vector2 move;
        public Vector2 look;
        public bool sprint;
        public bool jump;
        public bool toggleView;
    }

    [Header("Movement")]
    [SerializeField] float walkSpeed = 4.8f;
    [SerializeField] float runSpeed = 9f;
    [SerializeField] float acceleration = 32f;
    [SerializeField] float jumpHeight = 1.33f;
    [SerializeField, Min(.15f)] float jumpDuration = .45f;
    [SerializeField] float gravity = 25f;
    [SerializeField] float coyoteTime = .10f;
    [SerializeField] float jumpBufferTime = .12f;

    [Header("Water")]
    [SerializeField] float swimSpeed = 3.1f;
    [SerializeField] float fastSwimSpeed = 4.4f;
    [SerializeField] float floatingDepth = 1.22f;
    [SerializeField] float buoyancy = 20f;
    [SerializeField] float waterDamping = 9f;

    [Header("View")]
    [SerializeField] Camera viewCamera;
    [SerializeField] SkinnedMeshRenderer characterBody;
    [SerializeField] Animator characterAnimator;
    [SerializeField] float eyeHeight = 1.62f;
    [SerializeField] float mouseSensitivity = .11f;
    [SerializeField] float startingPitch = -5f;
    [SerializeField] float thirdPersonDistance = 4.2f;
    [SerializeField] float cameraCollisionRadius = .20f;
    [SerializeField] LayerMask environmentMask = 1;
    [SerializeField] bool thirdPerson;

    CharacterController motor;
    Vector3 horizontalVelocity;
    Vector3 spawnPosition;
    float spawnYaw;
    float yaw;
    float pitch;
    float verticalVelocity;
    bool jumping;
    float groundedGrace;
    float jumpBuffer;
    bool inputCaptured;
    GolfWaterVolume water;
    MaterialPropertyBlock caveTint;
    float bodyDaylight = 1;
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int Speed = Animator.StringToHash("Speed");
    Color[] bodyColors;
    Transform leftFoot, rightFoot;
    Vector3 modelOrigin;
    float groundOffset;

    public bool IsThirdPerson => thirdPerson;
    public bool IsGrounded { get; private set; }
    public bool IsSwimming { get; private set; }
    public float CurrentSpeed => horizontalVelocity.magnitude;
    public Vector3 EyePosition => transform.position + Vector3.up * eyeHeight;
    public Camera ViewCamera => viewCamera;

    void Awake()
    {
        motor = GetComponent<CharacterController>();
        if (characterBody != null)
        {
            bodyColors = System.Array.ConvertAll(characterBody.sharedMaterials, m => m.GetColor(BaseColor));
            foreach (var bone in characterBody.bones)
            {
                if (bone.name == "Foot.L") leftFoot = bone;
                if (bone.name == "Foot.R") rightFoot = bone;
            }
            modelOrigin = characterAnimator.transform.localPosition;
        }
        if (viewCamera == null) viewCamera = Camera.main;
        spawnPosition = transform.position;
        spawnYaw = yaw = transform.eulerAngles.y;
        pitch = startingPitch;
        UpdateView();
    }

    void OnEnable() => CaptureMouse(true);
    void OnDisable() => CaptureMouse(false);
    void OnApplicationFocus(bool focused)
    {
        if (!focused) CaptureMouse(false);
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CaptureMouse(false);
            horizontalVelocity = Vector3.zero;
        }
        if (!inputCaptured && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            CaptureMouse(true);
            return; // Discard the click's look delta when recapturing the cursor.
        }
        // Keep gravity active while the cursor is free, without moving from keys.
        Simulate(inputCaptured ? ReadInput() : default, Time.deltaTime);
    }

    public static InputFrame ReadInput()
    {
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        var input = new InputFrame { look = mouse != null ? mouse.delta.ReadValue() : Vector2.zero };
        if (keyboard == null) return input;
        input.move = new Vector2((keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
            (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
        input.sprint = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
        input.jump = keyboard.spaceKey.wasPressedThisFrame;
        input.toggleView = keyboard.cKey.wasPressedThisFrame;
        return input;
    }

    /// <summary>Advance the same movement used by live input with a supplied frame.</summary>
    public void Simulate(InputFrame input, float deltaTime)
    {
        if (motor == null) motor = GetComponent<CharacterController>();
        if (!motor.enabled || deltaTime <= 0) return;
        float dt = Mathf.Min(deltaTime, .05f);
        yaw += input.look.x * mouseSensitivity;
        pitch -= input.look.y * mouseSensitivity;
        if (input.toggleView) thirdPerson = !thirdPerson;
        pitch = Mathf.Clamp(pitch, thirdPerson ? -55 : -82, 82);
        transform.rotation = Quaternion.Euler(0, yaw, 0);

        if (water == null) water = GolfWaterVolume.Active;
        float surfaceHeight = 0;
        bool overWater = water != null && water.TryGetSurfaceHeight(transform.position, out surfaceHeight);
        float immersion = surfaceHeight - transform.position.y;
        IsSwimming = overWater && immersion > (IsSwimming ? .25f : .55f);

        bool grounded = !jumping && !IsSwimming && (motor.isGrounded || Physics.CheckSphere(transform.position + Vector3.up * .18f,
            .23f, environmentMask, QueryTriggerInteraction.Ignore));
        groundedGrace = grounded && verticalVelocity <= 0 ? coyoteTime : Mathf.Max(0, groundedGrace - dt);
        jumpBuffer = input.jump ? jumpBufferTime : Mathf.Max(0, jumpBuffer - dt);
        float verticalTravel;
        if (IsSwimming)
        {
            jumping = false;
            float floatingTarget = surfaceHeight - floatingDepth;
            if (input.move.sqrMagnitude > .01f)
            {
                var bankDirection = (transform.right * input.move.x + transform.forward * input.move.y).normalized;
                var bankProbe = transform.position + bankDirection * .85f;
                bankProbe.y = surfaceHeight + .4f;
                if (Physics.Raycast(bankProbe, Vector3.down, out var bank, floatingDepth + 1.9f, environmentMask, QueryTriggerInteraction.Ignore)
                    && bank.point.y > surfaceHeight - floatingDepth - .15f && bank.point.y < surfaceHeight + .55f)
                    floatingTarget = Mathf.Max(floatingTarget, bank.point.y + .12f);
            }
            float offset = floatingTarget - transform.position.y;
            float lift = Mathf.Clamp(offset * buoyancy - verticalVelocity * waterDamping, -18, 24);
            verticalVelocity = Mathf.Clamp(verticalVelocity + lift * dt, -2.5f, 3.5f);
            if (input.jump) verticalVelocity = Mathf.Max(verticalVelocity, 2.3f);
            jumpBuffer = groundedGrace = 0;
            verticalTravel = verticalVelocity * dt;
        }
        else
        {
            if (grounded && verticalVelocity < 0 && !jumping) verticalVelocity = -2f;
            if (jumpBuffer > 0 && groundedGrace > 0)
            {
                jumping = true;
                verticalVelocity = 4f * jumpHeight / jumpDuration;
                jumpBuffer = groundedGrace = 0;
            }
            // Integrate the jump arc independently of normal falls and swimming.
            float accelerationY = jumping ? 8f * jumpHeight / (jumpDuration * jumpDuration) : gravity;
            float nextVelocity = Mathf.Max(verticalVelocity - accelerationY * dt, -45f);
            verticalTravel = (verticalVelocity + nextVelocity) * (.5f * dt);
            verticalVelocity = nextVelocity;
        }
        var move = Vector2.ClampMagnitude(input.move, 1);
        float speed = IsSwimming ? (input.sprint ? fastSwimSpeed : swimSpeed) : (input.sprint ? runSpeed : walkSpeed);
        var desired = (transform.right * move.x + transform.forward * move.y) * speed;
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, desired, (IsSwimming ? 12 : acceleration) * dt);
        var before = transform.position;
        var flags = motor.Move(horizontalVelocity * dt + Vector3.up * verticalTravel);
        if ((flags & CollisionFlags.Below) != 0 && verticalVelocity <= 0) jumping = false;
        if (characterAnimator != null)
        {
            var displacement = transform.position - before;
            displacement.y = 0;
            float actual = displacement.magnitude / dt;
            // The controller switches at 3.5. Normal walking here is already 4.8 m/s.
            float gait = IsSwimming || actual < .1f ? 0 : Mathf.Min(actual / walkSpeed * 2.5f, 5);
            characterAnimator.SetFloat(Speed, gait);
            if (actual > .15f)
            {
                var model = characterAnimator.transform;
                model.rotation = Quaternion.RotateTowards(model.rotation, Quaternion.LookRotation(displacement), 720 * dt);
            }
        }
        if ((flags & CollisionFlags.Above) != 0 && verticalVelocity > 0) verticalVelocity = 0;
        IsGrounded = !jumping && !IsSwimming && (motor.isGrounded || grounded) && verticalVelocity <= 0;
        if (transform.position.y < -25) Respawn();
        UpdateView();
    }

    // Heel and toe samples in the imported golf shoes' bone space.
    static readonly Vector3[] Sole = {
        new Vector3(0, .0152f, .1969f), new Vector3(0, .2415f, .0217f),
        new Vector3(-.068f, .032f, .184f), new Vector3(.068f, .032f, .184f),
        new Vector3(-.074f, .225f, .034f), new Vector3(.074f, .225f, .034f)
    };

    float SoleGap(Transform foot, float plant)
    {
        var matrix = foot.localToWorldMatrix;
        Vector3 probe = matrix.MultiplyPoint3x4(new Vector3(0, .13f, .11f));
        probe.y = transform.position.y + .28f;
        if (!Physics.Raycast(probe, Vector3.down, out var hit, .58f, environmentMask,
            QueryTriggerInteraction.Ignore) || hit.normal.y < .6f) return float.PositiveInfinity;
        if (plant > 0)
        {
            // In the standing pose follow the slope with both heel and toe.
            var up = matrix.MultiplyVector(new Vector3(0, -.612f, -.791f));
            var tilt = Quaternion.FromToRotation(up, hit.normal);
            foot.rotation = Quaternion.RotateTowards(Quaternion.identity, tilt, 32 * plant) * foot.rotation;
            matrix = foot.localToWorldMatrix;
        }
        float gap = float.PositiveInfinity;
        foreach (var sample in Sole)
            gap = Mathf.Min(gap, Vector3.Dot(matrix.MultiplyPoint3x4(sample) - hit.point, hit.normal));
        return gap / hit.normal.y - groundOffset;
    }

    // Apply only to the visual child after the Generic animator has posed it.
    // Keep the controller, camera and swimming height independent of footsteps.
    void LateUpdate() => AlignShoes(Time.deltaTime);

    public void AlignShoes(float dt)
    {
        if (!leftFoot || !rightFoot) return;
        float target = 0;
        if (IsGrounded && !IsSwimming && motor.isGrounded)
        {
            float plant = 1 - Mathf.Clamp01(CurrentSpeed / 1.5f);
            float left = SoleGap(leftFoot, plant), right = SoleGap(rightFoot, plant);
            float gap = Mathf.Min(left, right);
            if (plant > 0 && !float.IsInfinity(left) && !float.IsInfinity(right))
            {
                var uphill = left > right ? leftFoot : rightFoot;
                uphill.position -= Vector3.up * Mathf.Min(.055f, Mathf.Abs(left - right)) * plant;
            }
            // Preserve the airborne part of a running stride.
            float drop = Mathf.Lerp(.12f, .065f, Mathf.InverseLerp(walkSpeed, runSpeed, CurrentSpeed));
            if (!float.IsInfinity(gap)) target = Mathf.Clamp(-gap - .004f, -drop, .06f);
        }
        groundOffset = Mathf.MoveTowards(groundOffset, target, dt * 2.25f);
        characterAnimator.transform.localPosition = modelOrigin + Vector3.up * groundOffset;
    }

    public void CaptureMouse(bool captured)
    {
        inputCaptured = captured;
        Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !captured;
    }

    public void Configure(Camera camera, SkinnedMeshRenderer body, LayerMask collisionMask)
    {
        viewCamera = camera;
        characterBody = body;
        characterAnimator = body.GetComponentInParent<Animator>();
        eyeHeight = 1.39f;
        floatingDepth = 1.10f;
        environmentMask = collisionMask;
        yaw = transform.eulerAngles.y;
        pitch = startingPitch;
        UpdateView();
    }

    public void Teleport(Vector3 position, float yawDegrees)
    {
        if (motor == null) motor = GetComponent<CharacterController>();
        bool wasEnabled = motor.enabled;
        motor.enabled = false;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0, yawDegrees, 0));
        motor.enabled = wasEnabled;
        yaw = yawDegrees;
        pitch = startingPitch;
        horizontalVelocity = Vector3.zero;
        verticalVelocity = groundedGrace = jumpBuffer = 0;
        jumping = false;
        if (characterAnimator != null)
        {
            characterAnimator.transform.localRotation = Quaternion.identity;
            characterAnimator.transform.localPosition = modelOrigin;
            groundOffset = 0;
            characterAnimator.SetFloat(Speed, 0);
        }
        IsGrounded = false;
        IsSwimming = false;
        Physics.SyncTransforms();
        UpdateView();
    }

    public void Respawn() => Teleport(spawnPosition, spawnYaw);

    void UpdateView()
    {
        if (viewCamera == null) return;
        var rotation = Quaternion.Euler(pitch, yaw, 0);
        var target = EyePosition;
        var position = target;
        if (thirdPerson)
        {
            var boom = rotation * new Vector3(.35f, .6f, -thirdPersonDistance);
            float distance = boom.magnitude;
            var direction = boom / distance;
            if (Physics.SphereCast(target, cameraCollisionRadius, direction, out var hit, distance,
                environmentMask, QueryTriggerInteraction.Ignore))
                distance = Mathf.Max(.05f, hit.distance - .04f);
            position += direction * distance;
        }
        viewCamera.transform.SetPositionAndRotation(position, rotation);
        float fov = thirdPerson ? 65 : 75;
        if (viewCamera.fieldOfView != fov) viewCamera.fieldOfView = fov;
        if (characterBody != null)
        {
            float light = thirdPerson && IsSwimming ? GolfWaterVolume.RiverDaylight(target.x) : 1;
            if (light != bodyDaylight)
            {
                caveTint ??= new MaterialPropertyBlock();
                for (int i = 0; i < bodyColors.Length; i++)
                {
                    caveTint.SetColor(BaseColor, Color.Lerp(Color.black, bodyColors[i], light));
                    characterBody.SetPropertyBlock(light >= 1 ? null : caveTint, i);
                }
                bodyDaylight = light;
            }
            var mode = thirdPerson && light > 0 && (position - target).sqrMagnitude > .75f * .75f
                ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            if (characterBody.shadowCastingMode != mode) characterBody.shadowCastingMode = mode;
        }
    }
}
