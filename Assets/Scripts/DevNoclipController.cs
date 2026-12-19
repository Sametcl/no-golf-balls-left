using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

namespace GolfPrototype
{
    /// <summary>
    /// Editor / Development-Build ONLY free-flight Noclip camera/player controller (Toggle: F5).
    /// Completely compiled out in Release builds (#if UNITY_EDITOR || DEVELOPMENT_BUILD) for zero production risk.
    /// Automatically attaches to the active FPSController at runtime in Unity Editor so you can fly straight
    /// through walls, terrain, water &amp; fences to test caves, lighting, and props in seconds.
    /// </summary>
    public class DevNoclipController : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static bool IsNoclipActive { get; private set; }

        [Header("Dev Noclip Flight Settings")]
        public float flySpeed = 18f;
        public float turboMultiplier = 3.0f;
        public float minFlySpeed = 4f;
        public float maxFlySpeed = 80f;

        private FPSController fps;
        private CharacterController cc;
        private float yaw;
        private float pitch;
        private bool savedVisualActive = true;
        private Vector3 savedCamLocalPos;
        private Quaternion savedCamLocalRot;
        private bool noclipCursorLocked = true;
        private GUIStyle badgeStyle;
        private Texture2D badgeBgTex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoAttachInEditor()
        {
            var existing = FindFirstObjectByType<DevNoclipController>();
            if (existing != null) return;

            var playerFps = FindFirstObjectByType<FPSController>();
            if (playerFps != null)
            {
                playerFps.gameObject.AddComponent<DevNoclipController>();
            }
        }

        private void Awake()
        {
            fps = GetComponent<FPSController>();
            cc = GetComponent<CharacterController>();
        }

        private void OnDisable()
        {
            if (IsNoclipActive)
            {
                SetNoclip(false);
            }
        }

        private void OnDestroy()
        {
            if (IsNoclipActive)
            {
                IsNoclipActive = false;
            }
            if (badgeBgTex != null)
            {
                Destroy(badgeBgTex);
                badgeBgTex = null;
            }
        }

        private void Update()
        {
            if (fps == null)
            {
                fps = GetComponent<FPSController>();
                if (fps == null) return;
            }
            if (cc == null) cc = GetComponent<CharacterController>();

            var kb = Keyboard.current;
            if (kb == null) return;

            // Toggle Noclip cleanly with F5 (only when not inside a UI menu or driving the golf cart)
            if (kb.f5Key.wasPressedThisFrame)
            {
                if (!IsNoclipActive && (fps.IsDriving || fps.IsUiOpen))
                {
                    return;
                }
                SetNoclip(!IsNoclipActive);
                return;
            }

            if (!IsNoclipActive) return;

            HandleNoclipLookAndFlight(kb);
        }

        private void SetNoclip(bool enable)
        {
            if (IsNoclipActive == enable) return;
            IsNoclipActive = enable;

            Transform camT = fps != null && fps.playerCamera != null ? fps.playerCamera.transform : null;
            Transform pivotT = fps != null ? fps.cameraPivot : null;

            if (enable)
            {
                // Capture exact current camera aim so there is ZERO jump when entering Noclip!
                Vector3 fwd = camT != null ? camT.forward : transform.forward;
                yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(fwd.y, -0.999f, 0.999f)) * Mathf.Rad2Deg, -88f, 88f);

                if (fps != null) fps.enabled = false;
                if (cc != null) cc.enabled = false;

                if (fps != null && fps.characterVisual != null)
                {
                    savedVisualActive = fps.characterVisual.activeSelf;
                    fps.characterVisual.SetActive(false);
                }

                if (camT != null)
                {
                    savedCamLocalPos = camT.localPosition;
                    savedCamLocalRot = camT.localRotation;
                    // Position camera directly at eye level on player pivot for unobstructed 360° noclip flight
                    if (pivotT != null)
                    {
                        pivotT.localPosition = new Vector3(0f, 1.55f, 0f);
                        pivotT.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                    }
                    camT.localPosition = Vector3.zero;
                    camT.localRotation = Quaternion.identity;
                }

                transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                LockCursor(true);
                Debug.Log("[DevNoclip] Noclip AÇIK (F5 kapat | WASD uç | Space/Ctrl yükseklik | Shift 3x hız | Scroll hız ayarı)");
            }
            else
            {
                if (fps != null && fps.characterVisual != null)
                {
                    fps.characterVisual.SetActive(true);
                }

                if (camT != null)
                {
                    camT.localPosition = savedCamLocalPos;
                    camT.localRotation = savedCamLocalRot;
                }

                if (fps != null)
                {
                    fps.enabled = true;
                    // Cleanly snap CharacterController & reset swim/fall velocities right at current noclip position!
                    fps.TeleportToSafePosition(transform.position, Quaternion.Euler(0f, yaw, 0f));
                    // Re-sync Animator, head visibility, and TPS/FPS camera cleanly after re-activating PlayerVisual!
                    fps.EnsureVisualsAndHeadSynced();
                }
                else if (cc != null)
                {
                    cc.enabled = true;
                }

                LockCursor(true);
                Debug.Log("[DevNoclip] Noclip KAPALI (normal yürüyüşe dönüldü).");
            }
        }

        private void HandleNoclipLookAndFlight(Keyboard kb)
        {
            var mouse = Mouse.current;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                LockCursor(false);
            }
            else if (!noclipCursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                LockCursor(true);
            }

            // Mouse look + scroll-wheel flight speed control
            if (mouse != null)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scrollY) > 0.01f)
                {
                    float factor = scrollY > 0f ? 1.18f : 0.85f;
                    flySpeed = Mathf.Clamp(flySpeed * factor, minFlySpeed, maxFlySpeed);
                }

                if (noclipCursorLocked)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    float sens = fps != null ? fps.mouseSensitivity : 0.14f;
                    yaw += delta.x * sens;
                    pitch = Mathf.Clamp(pitch - delta.y * sens, -88f, 88f);
                }
            }

            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (fps != null && fps.cameraPivot != null)
            {
                fps.cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }

            // 3D Free Flight along camera look axis + vertical Space/Ctrl (matches swim up/down keys!)
            float moveForward = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            float moveRight   = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float moveUp      = (kb.spaceKey.isPressed ? 1f : 0f)
                              - (kb.leftCtrlKey.isPressed || kb.cKey.isPressed ? 1f : 0f);

            Transform basis = (fps != null && fps.playerCamera != null) ? fps.playerCamera.transform : transform;
            Vector3 moveDir = basis.forward * moveForward + basis.right * moveRight + Vector3.up * moveUp;
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

            float speed = flySpeed * (kb.leftShiftKey.isPressed ? turboMultiplier : 1f);
            transform.position += moveDir * (speed * Time.unscaledDeltaTime);
        }

        private void LockCursor(bool locked)
        {
            noclipCursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void OnGUI()
        {
            if (!IsNoclipActive) return;

            if (badgeStyle == null)
            {
                badgeBgTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                badgeBgTex.SetPixel(0, 0, new Color(0.05f, 0.10f, 0.16f, 0.80f));
                badgeBgTex.Apply();

                badgeStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    padding = new RectOffset(14, 14, 6, 6)
                };
                badgeStyle.normal.textColor = new Color(0.55f, 0.94f, 1.00f, 1f);
                badgeStyle.normal.background = badgeBgTex;
            }

            string text = $"DEV NOCLIP AKTIF  |  F5: Kapat  |  WASD: Uç  |  Space/Ctrl: Yukarı/Aşağı  |  Shift: 3x Hız  |  Scroll: {flySpeed:0} m/s";
            float width = Mathf.Min(Screen.width - 40f, 700f);
            Rect rect = new Rect((Screen.width - width) * 0.5f, 74f, width, 30f);
            GUI.Box(rect, text, badgeStyle);
        }
#else
        public static bool IsNoclipActive => false;

        private void Awake()
        {
            Destroy(this);
        }
#endif
    }
}
