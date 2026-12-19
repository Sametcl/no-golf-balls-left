using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GolfPrototype
{
    public enum EmoteId
    {
        None = -1,
        Ok = 0,
        Wave = 1,
        Clap = 2,
        Cheer = 3,
        Point = 4
    }

    /// <summary>
    /// Press or hold [X] to open a clean translucent 5-slice radial Emote Wheel featuring 3D portraits of our golfer:
    /// 1) Okey (Thumbs-Up)  2) El Salla (Wave)  3) Alkış (Clap)  4) Zafer (Victory Cheer)  5) Göster (Point)
    /// Plays full procedural 3D animations (grounded hips/knees, torso, head, shoulders, 2-bone arm IK,
    /// wrist lag &amp; 30-bone finger articulation) cleanly in BOTH TPS &amp; FPS.
    /// </summary>
    [DefaultExecutionOrder(60)] // Runs cleanly after FPSController (0) and GolfClubPoseAnimator (40)
    public class PlayerEmoteController : MonoBehaviour
    {
        public static PlayerEmoteController Instance { get; private set; }
        public static bool IsAnyWheelOpen => Instance != null && Instance.wheelOpen;
        public static bool IsAnyEmoting => Instance != null && Instance.IsEmoting;

        public const int EmoteCount = 5;

        [Header("Wheel Settings")]
        public float wheelOuterRadius = 294f;
        public float wheelInnerRadius = 128f;
        public float centerDeadzonePx = 74f;
        public float hoverPopDistance = 12f;

        public bool IsWheelOpen => wheelOpen;
        public bool IsEmoting => activeEmote != EmoteId.None || emoteBlend > 0.005f;
        public EmoteId ActiveEmote => activeEmote;

        private struct EmoteDef
        {
            public EmoteId Id;
            public string Title;
            public string IconResource;
            public float Duration;
        }

        private static readonly EmoteDef[] Emotes =
        {
            new EmoteDef { Id = EmoteId.Ok,    Title = "OKEY",     IconResource = "UI/Icons/icon_emote_ok",    Duration = 2.65f },
            new EmoteDef { Id = EmoteId.Wave,  Title = "EL SALLA", IconResource = "UI/Icons/icon_emote_wave",  Duration = 2.80f },
            new EmoteDef { Id = EmoteId.Clap,  Title = "ALKIŞ",    IconResource = "UI/Icons/icon_emote_clap",  Duration = 2.85f },
            new EmoteDef { Id = EmoteId.Cheer, Title = "ZAFER",    IconResource = "UI/Icons/icon_emote_cheer", Duration = 2.80f },
            new EmoteDef { Id = EmoteId.Point, Title = "GÖSTER",   IconResource = "UI/Icons/icon_emote_point", Duration = 2.55f },
        };

        // Cached player & full skeleton references
        private FPSController fpsController;
        private GolfClubPoseAnimator poseAnimator;
        private Transform visual;
        private Transform hips, spine, chest, neck, head;
        private Transform upLegL, loLegL, footL, upLegR, loLegR, footR;
        private Transform shoulderL, upperArmL, lowerArmL, handL;
        private Transform shoulderR, upperArmR, lowerArmR, handR;
        private bool rigReady;

        // Rest local positions restored every frame before Animator evaluates (zero drift!)
        private Vector3 hipsRestLocalPos;
        private Vector3 upperLRestLocalPos;
        private Vector3 upperRRestLocalPos;
        private bool hipsOffsetApplied;
        private bool upperLOffsetApplied;
        private bool upperROffsetApplied;

        private class FingerChain
        {
            public readonly Transform[] Bones = new Transform[3];
            public readonly Quaternion[] Rest = new Quaternion[3];
        }

        private FingerChain[] fingersL;
        private FingerChain[] fingersR;

        // Wheel UI state
        private Canvas wheelCanvas;
        private RectTransform canvasRect;
        private GameObject wheelRootObj;
        private RectTransform wheelRootRt;
        private CanvasGroup wheelGroup;
        private Text centerLabelText;
        private Font uiFontBold;
        private Font uiFontRegular;

        private Sprite spWedgeBase;
        private Sprite spWedgeHighlight;
        private Sprite spCenterDot;
        private readonly Sprite[] portraitSprites = new Sprite[EmoteCount];
        private readonly bool[] ownsPortraitSprite = new bool[EmoteCount];

        private struct SliceUI
        {
            public RectTransform WedgeRt;
            public Image HighlightImg;
            public RectTransform PortraitRt;
            public RectTransform NumberRt;
            public Text NumberText;
            public Vector2 RadialDir;
            public float HoverBlend;
        }

        private readonly SliceUI[] slices = new SliceUI[EmoteCount];
        private bool wheelOpen;
        private float wheelAnim;
        private float wheelOpenTime;
        private bool wheelOpenedByHold;
        private int hoveredIndex = -1;

        // Active 3D emote playback state
        private EmoteId activeEmote = EmoteId.None;
        private EmoteId displayEmote = EmoteId.None;
        private float emoteTime;
        private float emoteDuration;
        private float emoteBlend;

        private static readonly string[] FingerNames = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
        private static readonly Color GoldAccent = new Color(0.97f, 0.80f, 0.20f, 1.00f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance != null) return;
            if (FindFirstObjectByType<PlayerEmoteController>() != null) return;

            var fps = FindFirstObjectByType<FPSController>();
            if (fps == null) return;

            var host = new GameObject("PlayerEmoteController");
            host.AddComponent<PlayerEmoteController>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            InitFonts();
            BuildWheelSprites();
            BuildEmoteWheelUI();
        }

        private void Start()
        {
            ResolvePlayerAndRig();
        }

        private void OnDisable()
        {
            RestoreBoneOffsets();
        }

        private void OnDestroy()
        {
            RestoreBoneOffsets();
            if (Instance == this) Instance = null;

            if (wheelCanvas != null) Destroy(wheelCanvas.gameObject);
            DestroySpriteAndTex(spWedgeBase);
            DestroySpriteAndTex(spWedgeHighlight);
            DestroySpriteAndTex(spCenterDot);
            for (int i = 0; i < EmoteCount; i++)
            {
                if (portraitSprites[i] != null && ownsPortraitSprite[i])
                {
                    Destroy(portraitSprites[i]);
                }
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && wheelOpen)
            {
                CloseWheel(false);
            }
        }

        private void RestoreBoneOffsets()
        {
            // When GolfClubPoseAnimator is present, its FootGrounding.Restore() (order 40) already resets hips.localPosition
            // to the clean pre-grounding value; only restore hips directly if no poseAnimator exists.
            if (hipsOffsetApplied && hips != null)
            {
                if (poseAnimator == null) hips.localPosition = hipsRestLocalPos;
                hipsOffsetApplied = false;
            }
            if (upperLOffsetApplied && upperArmL != null)
            {
                upperArmL.localPosition = upperLRestLocalPos;
                upperLOffsetApplied = false;
            }
            if (upperROffsetApplied && upperArmR != null)
            {
                upperArmR.localPosition = upperRRestLocalPos;
                upperROffsetApplied = false;
            }
        }

        // ---------------------------------------------------------------------
        // INPUT & WHEEL UPDATE
        // ---------------------------------------------------------------------
        private void Update()
        {
            // Restore any procedural position offsets (FPS shoulders / grounded hip bounce) before Animator evaluates
            RestoreBoneOffsets();
            ResolvePlayerAndRig();

            var kb = Keyboard.current;
            var mouse = Mouse.current;

            bool blocked = IsEmoteBlocked();
            if (blocked)
            {
                if (wheelOpen) CloseWheel(false);
                if (activeEmote != EmoteId.None) CancelEmote();
                UpdateWheelAnimation(Time.unscaledDeltaTime);
                return;
            }

            // Track whether this frame interacted with the wheel so a selection click/key NEVER immediately cancels the new emote!
            bool handledWheelInputThisFrame = false;

            if (kb != null)
            {
                if (!wheelOpen)
                {
                    if (kb.xKey.wasPressedThisFrame && Cursor.lockState == CursorLockMode.Locked)
                    {
                        OpenWheel();
                        handledWheelInputThisFrame = true;
                    }
                }
                else
                {
                    // Number shortcuts 1..5 trigger emote immediately
                    int quickSlot = -1;
                    if (kb.digit1Key.wasPressedThisFrame) quickSlot = 0;
                    else if (kb.digit2Key.wasPressedThisFrame) quickSlot = 1;
                    else if (kb.digit3Key.wasPressedThisFrame) quickSlot = 2;
                    else if (kb.digit4Key.wasPressedThisFrame) quickSlot = 3;
                    else if (kb.digit5Key.wasPressedThisFrame) quickSlot = 4;

                    if (quickSlot >= 0)
                    {
                        TriggerEmote((EmoteId)quickSlot);
                        CloseWheel(true);
                        handledWheelInputThisFrame = true;
                    }
                    else if (kb.escapeKey.wasPressedThisFrame)
                    {
                        CloseWheel(true);
                        handledWheelInputThisFrame = true;
                    }
                    else if (wheelOpenedByHold && kb.xKey.wasReleasedThisFrame)
                    {
                        float heldFor = Time.unscaledTime - wheelOpenTime;
                        if (hoveredIndex >= 0)
                        {
                            TriggerEmote((EmoteId)hoveredIndex);
                            CloseWheel(true);
                        }
                        else if (heldFor >= 0.22f)
                        {
                            CloseWheel(true);
                        }
                        else
                        {
                            // Quick tap on X -> stays open in toggle mode so user can click a slice cleanly
                            wheelOpenedByHold = false;
                        }
                        handledWheelInputThisFrame = true;
                    }
                    else if (!wheelOpenedByHold && kb.xKey.wasPressedThisFrame)
                    {
                        CloseWheel(true);
                        handledWheelInputThisFrame = true;
                    }
                }
            }

            if (wheelOpen && !handledWheelInputThisFrame && mouse != null)
            {
                UpdateHoveredSlice(mouse);

                if (mouse.rightButton.wasPressedThisFrame)
                {
                    CloseWheel(true);
                    handledWheelInputThisFrame = true;
                }
                else if (mouse.leftButton.wasPressedThisFrame)
                {
                    if (hoveredIndex >= 0)
                    {
                        TriggerEmote((EmoteId)hoveredIndex);
                    }
                    CloseWheel(true);
                    handledWheelInputThisFrame = true;
                }
            }

            // Cancel active emote smoothly ONLY on subsequent gameplay actions (never on the trigger frame!)
            if (activeEmote != EmoteId.None && !handledWheelInputThisFrame && !wheelOpen)
            {
                bool shouldCancel = false;
                if (fpsController != null)
                {
                    if (fpsController.IsSprinting || !fpsController.FeetOnGround) shouldCancel = true;
                    if (activeEmote == EmoteId.Cheer && fpsController.HorizontalSpeed > 1.35f) shouldCancel = true;
                }
                if (emoteTime > 0.15f)
                {
                    if (mouse != null && Cursor.lockState == CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame)
                    {
                        shouldCancel = true;
                    }
                    if (kb != null && (kb.digit1Key.wasPressedThisFrame || kb.digit2Key.wasPressedThisFrame || kb.digit3Key.wasPressedThisFrame))
                    {
                        shouldCancel = true;
                    }
                }

                if (shouldCancel)
                {
                    CancelEmote();
                }
            }

            UpdateWheelAnimation(Time.unscaledDeltaTime);
        }

        private void LateUpdate()
        {
            if (!rigReady || fpsController == null || !fpsController.enabled || IsDevNoclipActive())
            {
                emoteBlend = 0f;
                return;
            }

            if (fpsController.IsDriving || fpsController.IsInWater || fpsController.HandsBusy)
            {
                activeEmote = EmoteId.None;
                displayEmote = EmoteId.None;
                emoteBlend = 0f;
                return;
            }

            float dt = Time.deltaTime;
            if (activeEmote != EmoteId.None)
            {
                emoteTime += dt;
                if (emoteTime >= emoteDuration)
                {
                    activeEmote = EmoteId.None;
                }
                else
                {
                    float fadeIn = Mathf.Clamp01(emoteTime / 0.18f);
                    float fadeOut = Mathf.Clamp01((emoteDuration - emoteTime) / 0.30f);
                    float targetW = SmoothStep01(Mathf.Min(fadeIn, fadeOut));
                    emoteBlend = Mathf.MoveTowards(emoteBlend, targetW, dt * 10f);
                }
            }
            else
            {
                emoteBlend = Mathf.MoveTowards(emoteBlend, 0f, dt * 6.5f);
                if (emoteBlend <= 0.001f)
                {
                    emoteBlend = 0f;
                    displayEmote = EmoteId.None;
                    return;
                }
            }

            if (displayEmote != EmoteId.None && emoteBlend > 0.001f)
            {
                ApplyEmotePose(displayEmote, emoteTime, SmoothStep01(emoteBlend));
            }
        }

        // ---------------------------------------------------------------------
        // PUBLIC API
        // ---------------------------------------------------------------------
        public void TriggerEmote(EmoteId emote)
        {
            if (emote == EmoteId.None) return;
            int idx = (int)emote;
            if (idx < 0 || idx >= Emotes.Length) return;

            activeEmote = emote;
            displayEmote = emote;
            emoteTime = 0f;
            emoteDuration = Emotes[idx].Duration;
        }

        public void CancelEmote()
        {
            activeEmote = EmoteId.None;
        }

        private void OpenWheel()
        {
            wheelOpen = true;
            wheelOpenedByHold = true;
            wheelOpenTime = Time.unscaledTime;
            hoveredIndex = -1;
            UpdateCenterLabel(-1);

            if (wheelRootObj != null && !wheelRootObj.activeSelf)
                wheelRootObj.SetActive(true);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CloseWheel(bool relockCursor)
        {
            if (!wheelOpen) return;
            wheelOpen = false;
            wheelOpenedByHold = false;
            hoveredIndex = -1;

            if (relockCursor && !IsModalUiOpen())
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private void UpdateHoveredSlice(Mouse mouse)
        {
            if (canvasRect == null) return;

            Vector2 mousePos = mouse.position.ReadValue();
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, mousePos, null, out Vector2 localPt))
                return;

            int newHover = -1;
            if (localPt.magnitude >= centerDeadzonePx)
            {
                float angleDeg = Mathf.Atan2(localPt.x, localPt.y) * Mathf.Rad2Deg;
                if (angleDeg < 0f) angleDeg += 360f;
                newHover = Mathf.FloorToInt(((angleDeg + 36f) % 360f) / 72f);
                newHover = Mathf.Clamp(newHover, 0, EmoteCount - 1);
            }

            if (newHover != hoveredIndex)
            {
                hoveredIndex = newHover;
                UpdateCenterLabel(hoveredIndex);
            }
        }

        private void UpdateCenterLabel(int idx)
        {
            if (centerLabelText == null) return;
            if (idx >= 0 && idx < Emotes.Length)
            {
                centerLabelText.text = Emotes[idx].Title;
                centerLabelText.color = Color.white;
                centerLabelText.fontSize = 21;
            }
            else
            {
                centerLabelText.text = "EMOTE";
                centerLabelText.color = new Color(1f, 1f, 1f, 0.56f);
                centerLabelText.fontSize = 16;
            }
        }

        private void UpdateWheelAnimation(float dt)
        {
            if (wheelRootObj == null || wheelGroup == null || wheelRootRt == null) return;

            float target = wheelOpen ? 1f : 0f;
            float speed = wheelOpen ? 11.5f : 14f;
            wheelAnim = Mathf.MoveTowards(wheelAnim, target, dt * speed);

            if (wheelAnim <= 0.001f && !wheelOpen)
            {
                if (wheelRootObj.activeSelf) wheelRootObj.SetActive(false);
                return;
            }

            float eased = SmoothStep01(wheelAnim);
            wheelGroup.alpha = eased;
            float sc = Mathf.Lerp(0.86f, 1.0f, eased);
            wheelRootRt.localScale = new Vector3(sc, sc, 1f);

            float portraitBaseRadius = (wheelInnerRadius + wheelOuterRadius) * 0.5f + 2f;
            float numberBaseRadius = wheelInnerRadius + 18f;
            float k = 1f - Mathf.Exp(-18f * dt);

            for (int i = 0; i < EmoteCount; i++)
            {
                var s = slices[i];
                float want = (wheelOpen && hoveredIndex == i) ? 1f : 0f;
                s.HoverBlend = Mathf.Lerp(s.HoverBlend, want, k);
                slices[i] = s;

                float pop = s.HoverBlend * hoverPopDistance;
                Vector2 popVec = s.RadialDir * pop;

                if (s.WedgeRt != null)
                {
                    s.WedgeRt.anchoredPosition = popVec;
                }
                if (s.HighlightImg != null)
                {
                    Color c = s.HighlightImg.color;
                    c.a = s.HoverBlend;
                    s.HighlightImg.color = c;
                }
                if (s.PortraitRt != null)
                {
                    s.PortraitRt.anchoredPosition = s.RadialDir * (portraitBaseRadius + pop);
                    float pScale = Mathf.Lerp(1.0f, 1.12f, s.HoverBlend);
                    s.PortraitRt.localScale = new Vector3(pScale, pScale, 1f);
                }
                if (s.NumberRt != null)
                {
                    s.NumberRt.anchoredPosition = s.RadialDir * (numberBaseRadius + pop * 0.85f);
                }
                if (s.NumberText != null)
                {
                    s.NumberText.color = Color.Lerp(new Color(1f, 1f, 1f, 0.55f), GoldAccent, s.HoverBlend);
                }
            }
        }

        // ---------------------------------------------------------------------
        // 3D PROCEDURAL EMOTE CHOREOGRAPHY (Full Body + Grounded Knees + 30 Fingers)
        // ---------------------------------------------------------------------
        private void ApplyEmotePose(EmoteId emote, float t, float w)
        {
            if (visual == null || chest == null) return;

            bool isFps = !fpsController.isThirdPerson && !fpsController.IsInspecting;
            bool standing = fpsController.FeetOnGround && fpsController.HorizontalSpeed < 0.25f;
            Transform camT = fpsController.playerCamera != null ? fpsController.playerCamera.transform : null;

            Vector3 fwd = visual.forward;
            Vector3 right = visual.right;
            Vector3 up = visual.up;
            float sc = visual.lossyScale.y;

            switch (emote)
            {
                case EmoteId.Ok:
                    ApplyOkEmote(t, w, isFps, standing, camT, fwd, right, up, sc);
                    break;
                case EmoteId.Wave:
                    ApplyWaveEmote(t, w, isFps, standing, camT, fwd, right, up, sc);
                    break;
                case EmoteId.Clap:
                    ApplyClapEmote(t, w, isFps, standing, camT, fwd, right, up, sc);
                    break;
                case EmoteId.Cheer:
                    ApplyCheerEmote(t, w, isFps, standing, camT, fwd, right, up, sc);
                    break;
                case EmoteId.Point:
                    ApplyPointEmote(t, w, isFps, standing, camT, fwd, right, up, sc);
                    break;
            }
        }

        // ---------------------------------------------------------------------
        // 1. OKEY (Confident Golf-Pro Thumbs-Up: anticipation -> 2 approval pumps + head nods + hip stance)
        // ---------------------------------------------------------------------
        private void ApplyOkEmote(float t, float w, bool isFps, bool standing, Transform camT, Vector3 fwd, Vector3 right, Vector3 up, float sc)
        {
            // Anticipation dip (0..0.14s) -> snappy rise with overshoot (0.14..0.38s) -> 2 proud pumps (0.42..0.95s, 1.25..1.80s)
            float rise = EaseOutBack(Mathf.Clamp01((t - 0.05f) / 0.26f));
            float pump1 = BellPulse(t, 0.42f, 0.96f);
            float pump2 = BellPulse(t, 1.24f, 1.78f);
            float pump = pump1 + pump2;
            float microBreath = Mathf.Sin(t * 3.2f) * 0.008f;

            if (!isFps)
            {
                // Weight shifted subtly onto left hip + slight bounce on each approval pump
                float hipDrop = (-0.018f - 0.022f * pump) * sc;
                float hipShift = -0.030f * sc;
                ApplyGroundedBodyMotion(standing, w, fwd, right, up, sc,
                    hipOffset: right * hipShift + up * hipDrop,
                    hipYawDeg: 8f,
                    spinePitchDeg: -3f + 3.5f * pump,
                    chestYawDeg: 18f,
                    chestRollDeg: -4f,
                    headPitchDeg: 4f + 13f * pump,
                    headYawDeg: -14f,
                    headRollDeg: -6f);

                // Subtle shoulder lift on right arm
                RotateBone(shoulderR, fwd, -10f * rise * w);
            }

            Vector3 wristR, poleR, fingersR, thumbR;
            if (isFps && camT != null)
            {
                PositionFpsShoulders(camT, sc, w, moveLeft: false, moveRight: true, rightOffset: new Vector3(0.24f, -0.25f, 0.04f), leftOffset: Vector3.zero);

                Vector3 cf = camT.forward, cr = camT.right, cu = camT.up;
                float enterDrop = (1f - rise) * 0.18f;
                wristR = camT.position
                       + cf * ((0.33f + 0.045f * pump) * sc)
                       + cr * ((0.12f - 0.015f * pump) * sc)
                       + cu * ((-0.095f - enterDrop + 0.032f * pump + microBreath) * sc);
                poleR = camT.position + cr * (0.44f * sc) - cu * (0.42f * sc) + cf * (0.04f * sc);

                // Right hand thumbs-up: thumb straight UP, curled fingers pointing inward-left/forward
                fingersR = (-cr * 0.84f + cf * 0.50f + cu * (0.14f + 0.16f * pump)).normalized;
                thumbR   = ( cu * 0.94f + cf * (0.20f + 0.18f * pump) + cr * 0.14f).normalized;
            }
            else
            {
                Vector3 baseP = chest.position;
                float enterDrop = (1f - rise) * 0.22f;
                wristR = baseP
                       + right * ((0.31f + 0.025f * pump) * sc)
                       + fwd   * ((0.22f + 0.055f * pump) * sc)
                       + up    * ((0.20f - enterDrop + 0.040f * pump + microBreath) * sc);
                poleR = baseP + right * (0.46f * sc) - up * (0.12f * sc) - fwd * (0.04f * sc);

                fingersR = (-right * 0.80f + fwd * 0.56f + up * (0.10f + 0.14f * pump)).normalized;
                thumbR   = ( up * 0.96f + right * 0.16f + fwd * (0.12f + 0.16f * pump)).normalized;
            }

            PoseArm(false, wristR, poleR, fingersR, thumbR, w);
            ApplyFistFingers(left: false, thumbUp: true, w: w * Mathf.Clamp01(rise + 0.25f));

            // Left hand rests proudly on hip in TPS
            if (!isFps)
            {
                Vector3 hipP = hips != null ? hips.position : (chest.position - up * 0.24f);
                Vector3 wristL = hipP - right * (0.185f * sc) + up * (0.05f * sc) + fwd * (0.02f * sc);
                Vector3 poleL = chest.position - right * (0.44f * sc) - up * (0.10f * sc) - fwd * (0.08f * sc);
                PoseArm(true, wristL, poleL, (-up * 0.72f + right * 0.66f).normalized, fwd, w * 0.90f);
                ApplyRelaxedFingers(left: true, w: w * 0.85f);
            }
        }

        // ---------------------------------------------------------------------
        // 2. EL SALLA (Joyful High Wave with realistic forearm-to-wrist phase lag & warm torso tilt!)
        // ---------------------------------------------------------------------
        private void ApplyWaveEmote(float t, float w, bool isFps, bool standing, Transform camT, Vector3 fwd, Vector3 right, Vector3 up, float sc)
        {
            float lift = SmoothStep01(t / 0.28f);
            float waveFreq = 10.2f;
            float armWave = Mathf.Sin(Mathf.Max(0f, t - 0.16f) * waveFreq) * lift;
            // Wrist lags behind forearm by ~0.50 rad so the open hand flicks smoothly instead of looking stiff!
            float wristWave = Mathf.Sin(Mathf.Max(0f, t - 0.16f) * waveFreq - 0.50f) * lift;
            float bounce = Mathf.Abs(armWave) * 0.012f;

            if (!isFps)
            {
                ApplyGroundedBodyMotion(standing, w, fwd, right, up, sc,
                    hipOffset: right * (-0.022f - 0.014f * armWave) * sc + up * (-0.014f + bounce) * sc,
                    hipYawDeg: 5f,
                    spinePitchDeg: -2f,
                    chestYawDeg: 8f + 3f * armWave,
                    chestRollDeg: 7f + 3.5f * armWave,
                    headPitchDeg: -2f,
                    headYawDeg: -6f,
                    headRollDeg: -10f - 4f * wristWave);

                RotateBone(shoulderR, fwd, (-18f - 4f * armWave) * lift * w);
            }

            Vector3 wristR, poleR, fingersR, thumbR;
            if (isFps && camT != null)
            {
                PositionFpsShoulders(camT, sc, w, moveLeft: false, moveRight: true, rightOffset: new Vector3(0.24f, -0.22f, 0.03f), leftOffset: Vector3.zero);

                Vector3 cf = camT.forward, cr = camT.right, cu = camT.up;
                float enterDrop = (1f - lift) * 0.22f;
                wristR = camT.position
                       + cf * (0.33f * sc)
                       + cr * ((0.14f + 0.068f * armWave) * sc)
                       + cu * ((-0.03f - enterDrop + 0.018f * Mathf.Cos(t * waveFreq)) * sc);
                poleR = camT.position + cr * (0.46f * sc) - cu * (0.34f * sc);

                float ang = (16f + 26f * wristWave) * Mathf.Deg2Rad;
                fingersR = (cu * Mathf.Cos(ang) + cr * Mathf.Sin(ang) + cf * 0.08f).normalized;
                thumbR   = (-cr * Mathf.Cos(ang) + cu * Mathf.Sin(ang) - cf * 0.32f).normalized;
            }
            else
            {
                Vector3 baseP = chest.position;
                float enterDrop = (1f - lift) * 0.28f;
                wristR = baseP
                       + right * ((0.29f + 0.082f * armWave) * sc)
                       + up    * ((0.35f - enterDrop + 0.022f * Mathf.Cos(t * waveFreq)) * sc)
                       + fwd   * (0.14f * sc);
                poleR = baseP + right * (0.48f * sc) + up * (0.06f * sc) - fwd * (0.05f * sc);

                // Palm faces FORWARD (+fwd): fingers UP with graceful wrist lag, thumb pointing inward-left!
                float ang = (14f + 28f * wristWave) * Mathf.Deg2Rad;
                fingersR = (up * Mathf.Cos(ang) + right * Mathf.Sin(ang)).normalized;
                thumbR   = (-right * Mathf.Cos(ang) + up * Mathf.Sin(ang)).normalized;
            }

            PoseArm(false, wristR, poleR, fingersR, thumbR, w);
            ApplyOpenFingers(left: false, spread: 1.12f, w: w);

            // Friendly balanced left arm in TPS
            if (!isFps)
            {
                Vector3 baseP = chest.position;
                Vector3 wristL = baseP - right * (0.24f * sc) - up * (0.20f * sc) + fwd * (0.04f * sc);
                Vector3 poleL = baseP - right * (0.38f * sc) - up * (0.16f * sc) - fwd * (0.10f * sc);
                PoseArm(true, wristL, poleL, (-up * 0.92f + right * 0.20f).normalized, fwd, w * 0.55f);
            }
        }

        // ---------------------------------------------------------------------
        // 3. ALKIŞ (Snappy Asymmetric 6-Clap Applause + Wrist Recoil + Rhythmic Groove!)
        // ---------------------------------------------------------------------
        private void ApplyClapEmote(float t, float w, bool isFps, bool standing, Transform camT, Vector3 fwd, Vector3 right, Vector3 up, float sc)
        {
            float raise = SmoothStep01(t / 0.22f);

            // Asymmetric realistic clap cycle (~2.5 claps/sec): fast snap inward, crisp brief contact, elastic recoil open
            float cycle = Mathf.Max(0f, t - 0.14f) * 2.55f;
            float frac = cycle - Mathf.Floor(cycle);
            float open01;
            if (frac < 0.14f)
            {
                // Brief palm-to-palm impact hold
                open01 = 0f;
            }
            else if (frac < 0.62f)
            {
                // Elastic recoil opening
                float u = (frac - 0.14f) / 0.48f;
                open01 = Mathf.Sin(u * Mathf.PI * 0.5f);
            }
            else
            {
                // Accelerating snap back to clap!
                float u = (frac - 0.62f) / 0.38f;
                open01 = 1f - u * u;
            }

            float impact = 1f - open01;
            float halfGap = Mathf.Lerp(0.018f, 0.125f, open01);
            float wristFlare = open01 * 18f * Mathf.Deg2Rad;

            if (!isFps)
            {
                float groove = Mathf.Sin(cycle * Mathf.PI) * 0.016f;
                ApplyGroundedBodyMotion(standing, w, fwd, right, up, sc,
                    hipOffset: right * (groove * sc) + up * ((-0.014f - 0.016f * impact) * sc),
                    hipYawDeg: 0f,
                    spinePitchDeg: 5f + 3f * impact,
                    chestYawDeg: Mathf.Sin(cycle * Mathf.PI) * 4f,
                    chestRollDeg: Mathf.Sin(cycle * Mathf.PI) * 3f,
                    headPitchDeg: 2f + 7f * impact,
                    headYawDeg: 0f,
                    headRollDeg: -Mathf.Sin(cycle * Mathf.PI) * 4f);
            }

            if (isFps && camT != null)
            {
                PositionFpsShoulders(camT, sc, w, moveLeft: true, moveRight: true,
                    rightOffset: new Vector3(0.24f, -0.25f, 0.04f),
                    leftOffset:  new Vector3(-0.24f, -0.25f, 0.04f));

                Vector3 cf = camT.forward, cr = camT.right, cu = camT.up;
                float enterDrop = (1f - raise) * 0.16f;
                Vector3 mid = camT.position + cf * (0.33f * sc) - cu * ((0.105f + enterDrop - 0.014f * impact) * sc);
                Vector3 wristR = mid + cr * (halfGap * sc) + cu * (0.008f * sc);
                Vector3 wristL = mid - cr * (halfGap * sc) - cu * (0.008f * sc);
                Vector3 poleR = camT.position + cr * (0.48f * sc) - cu * (0.38f * sc) + cf * (0.04f * sc);
                Vector3 poleL = camT.position - cr * (0.48f * sc) - cu * (0.38f * sc) + cf * (0.04f * sc);

                // Palms facing straight at each other (thumb back toward chest, fingers angled up-forward)
                Vector3 fR = (cu * 0.84f + cf * 0.44f - cr * (0.14f - Mathf.Sin(wristFlare) * 0.45f)).normalized;
                Vector3 fL = (cu * 0.84f + cf * 0.44f + cr * (0.14f - Mathf.Sin(wristFlare) * 0.45f)).normalized;
                Vector3 tDir = (-cf * 0.86f + cu * 0.44f).normalized;

                PoseArm(false, wristR, poleR, fR, tDir, w);
                PoseArm(true,  wristL, poleL, fL, tDir, w);
            }
            else
            {
                Vector3 baseP = chest.position;
                float enterDrop = (1f - raise) * 0.22f;
                // Slightly higher chest/chin silhouette so clapping reads clearly from behind in TPS too!
                Vector3 mid = baseP + fwd * (0.28f * sc) + up * ((0.19f - enterDrop + 0.018f * impact) * sc);
                Vector3 wristR = mid + right * (halfGap * sc) + up * (0.008f * sc);
                Vector3 wristL = mid - right * (halfGap * sc) - up * (0.008f * sc);
                Vector3 poleR = baseP + right * (0.48f * sc) - up * (0.04f * sc) + fwd * (0.04f * sc);
                Vector3 poleL = baseP - right * (0.48f * sc) - up * (0.04f * sc) + fwd * (0.04f * sc);

                Vector3 fR = (up * 0.84f + fwd * 0.44f - right * (0.14f - Mathf.Sin(wristFlare) * 0.45f)).normalized;
                Vector3 fL = (up * 0.84f + fwd * 0.44f + right * (0.14f - Mathf.Sin(wristFlare) * 0.45f)).normalized;
                Vector3 tDir = (-fwd * 0.86f + up * 0.44f).normalized;

                PoseArm(false, wristR, poleR, fR, tDir, w);
                PoseArm(true,  wristL, poleL, fL, tDir, w);
            }

            ApplyOpenFingers(left: false, spread: 0.25f, w: w);
            ApplyOpenFingers(left: true,  spread: 0.25f, w: w);
        }

        // ---------------------------------------------------------------------
        // 4. ZAFER (Athletic Crouch Anticipation -> Explosive Overhead Victory V + Joyful Double Bounce!)
        // ---------------------------------------------------------------------
        private void ApplyCheerEmote(float t, float w, bool isFps, bool standing, Transform camT, Vector3 fwd, Vector3 right, Vector3 up, float sc)
        {
            // Phase 1 (0.00..0.22s): athletic mini-crouch wind-up
            // Phase 2 (0.22..0.52s): explosive spring up into wide Victory V
            // Phase 3 (0.52..2.45s): 2 energetic celebratory knee-bounces + joyful overhead arm pumps!
            float crouchAntic = BellPulse(t, 0.00f, 0.26f);
            float explode = EaseOutBack(Mathf.Clamp01((t - 0.16f) / 0.28f));
            float bounce1 = BellPulse(t, 0.65f, 1.25f);
            float bounce2 = BellPulse(t, 1.38f, 1.98f);
            float bounce = bounce1 + bounce2;
            float sway = Mathf.Sin(Mathf.Max(0f, t - 0.35f) * 7.5f) * explode;

            if (!isFps)
            {
                float hipY = (-0.088f * crouchAntic + 0.022f * explode - 0.052f * bounce) * sc;
                float spinePitch = 11f * crouchAntic - 10f * explode + 4f * bounce;
                float headPitch = 6f * crouchAntic - 14f * explode + 4f * bounce;

                ApplyGroundedBodyMotion(standing, w, fwd, right, up, sc,
                    hipOffset: up * hipY + right * (0.018f * sway * sc),
                    hipYawDeg: 0f,
                    spinePitchDeg: spinePitch,
                    chestYawDeg: 4f * sway,
                    chestRollDeg: 4.5f * sway,
                    headPitchDeg: headPitch,
                    headYawDeg: -5f * sway,
                    headRollDeg: -4f * sway);

                RotateBone(shoulderR, fwd, -20f * explode * w);
                RotateBone(shoulderL, fwd,  20f * explode * w);
            }

            if (isFps && camT != null)
            {
                PositionFpsShoulders(camT, sc, w, moveLeft: true, moveRight: true,
                    rightOffset: new Vector3(0.26f, -0.22f, 0.03f),
                    leftOffset:  new Vector3(-0.26f, -0.22f, 0.03f));

                Vector3 cf = camT.forward, cr = camT.right, cu = camT.up;
                float liftY = Mathf.Lerp(-0.22f, 0.01f, explode) + 0.045f * bounce;
                float spreadX = Mathf.Lerp(0.18f, 0.23f, explode);

                Vector3 wristR = camT.position + cf * (0.31f * sc) + cr * ((spreadX + 0.025f * sway) * sc) + cu * ((liftY + 0.015f * sway) * sc);
                Vector3 wristL = camT.position + cf * (0.31f * sc) - cr * ((spreadX - 0.025f * sway) * sc) + cu * ((liftY - 0.015f * sway) * sc);
                Vector3 poleR = camT.position + cr * (0.50f * sc) - cu * (0.32f * sc);
                Vector3 poleL = camT.position - cr * (0.50f * sc) - cu * (0.32f * sc);

                PoseArm(false, wristR, poleR, (cu * 0.94f + cr * (0.24f + 0.10f * sway)).normalized, (-cr * 0.92f - cf * 0.22f).normalized, w);
                PoseArm(true,  wristL, poleL, (cu * 0.94f - cr * (0.24f - 0.10f * sway)).normalized, ( cr * 0.92f - cf * 0.22f).normalized, w);
            }
            else
            {
                Vector3 baseP = chest.position;
                float armY = Mathf.Lerp(-0.08f, 0.36f, explode) + 0.048f * bounce;
                float armX = Mathf.Lerp(0.24f, 0.29f, explode);

                Vector3 wristR = baseP + right * ((armX + 0.028f * sway) * sc) + up * ((armY + 0.020f * sway) * sc) + fwd * (0.11f * sc);
                Vector3 wristL = baseP - right * ((armX - 0.028f * sway) * sc) + up * ((armY - 0.020f * sway) * sc) + fwd * (0.11f * sc);
                Vector3 poleR = baseP + right * (0.48f * sc) + up * (0.04f * sc) - fwd * (0.06f * sc);
                Vector3 poleL = baseP - right * (0.48f * sc) + up * (0.04f * sc) - fwd * (0.06f * sc);

                PoseArm(false, wristR, poleR, (up * 0.94f + right * (0.24f + 0.12f * sway) + fwd * 0.12f).normalized, (-right * 0.92f + up * 0.20f).normalized, w);
                PoseArm(true,  wristL, poleL, (up * 0.94f - right * (0.24f - 0.12f * sway) + fwd * 0.12f).normalized, ( right * 0.92f + up * 0.20f).normalized, w);
            }

            ApplyOpenFingers(left: false, spread: 1.05f, w: w);
            ApplyOpenFingers(left: true,  spread: 1.05f, w: w);
        }

        // ---------------------------------------------------------------------
        // 5. GÖSTER (Athletic Draw-Back -> Crisp Double Forward Index Point + Confident Stance!)
        // ---------------------------------------------------------------------
        private void ApplyPointEmote(float t, float w, bool isFps, bool standing, Transform camT, Vector3 fwd, Vector3 right, Vector3 up, float sc)
        {
            float drawBack = BellPulse(t, 0.00f, 0.22f);
            float extend = EaseOutBack(Mathf.Clamp01((t - 0.12f) / 0.24f));
            float jab1 = BellPulse(t, 0.34f, 0.78f);
            float jab2 = BellPulse(t, 1.12f, 1.56f);
            float jab = jab1 + jab2;

            if (!isFps)
            {
                ApplyGroundedBodyMotion(standing, w, fwd, right, up, sc,
                    hipOffset: fwd * ((0.022f * extend + 0.018f * jab) * sc) + up * ((-0.018f - 0.014f * jab) * sc),
                    hipYawDeg: -10f * extend,
                    spinePitchDeg: 6f * extend + 3f * jab,
                    chestYawDeg: -16f * extend,
                    chestRollDeg: 3f * extend,
                    headPitchDeg: -2f + 7f * jab,
                    headYawDeg: 22f * extend, // Head stays focused straight ahead where the player is pointing!
                    headRollDeg: 0f);

                RotateBone(shoulderR, up, -14f * extend * w);
            }

            Vector3 wristR, poleR, fingersR, thumbR;
            if (isFps && camT != null)
            {
                PositionFpsShoulders(camT, sc, w, moveLeft: false, moveRight: true, rightOffset: new Vector3(0.22f, -0.24f, 0.05f), leftOffset: Vector3.zero);

                Vector3 cf = camT.forward, cr = camT.right, cu = camT.up;
                float reachZ = Mathf.Lerp(0.18f, 0.36f, extend) - 0.06f * drawBack + 0.048f * jab;
                wristR = camT.position
                       + cf * (reachZ * sc)
                       + cr * ((0.11f - 0.015f * jab) * sc)
                       + cu * ((-0.095f - 0.018f * jab) * sc);
                poleR = camT.position + cr * (0.44f * sc) - cu * (0.38f * sc) + cf * (0.04f * sc);

                fingersR = (cf * 0.97f - cr * 0.12f - cu * (0.04f * jab)).normalized;
                thumbR   = (cu * 0.90f - cr * 0.42f).normalized;
            }
            else
            {
                Vector3 baseP = chest.position;
                float reachZ = Mathf.Lerp(0.10f, 0.40f, extend) - 0.08f * drawBack + 0.052f * jab;
                wristR = baseP
                       + right * (0.21f * sc)
                       + fwd   * (reachZ * sc)
                       + up    * ((0.15f - 0.025f * jab) * sc);
                poleR = baseP + right * (0.44f * sc) - up * (0.05f * sc) + fwd * (0.04f * sc);

                fingersR = (fwd * 0.97f + right * 0.10f + up * (0.05f - 0.08f * jab)).normalized;
                thumbR   = (up * 0.90f - right * 0.42f).normalized;
            }

            PoseArm(false, wristR, poleR, fingersR, thumbR, w);
            ApplyPointFingers(left: false, w: w);

            if (!isFps)
            {
                Vector3 hipP = hips != null ? hips.position : (chest.position - up * 0.24f);
                Vector3 wristL = hipP - right * (0.185f * sc) + up * (0.05f * sc) + fwd * (0.02f * sc);
                Vector3 poleL = chest.position - right * (0.44f * sc) - up * (0.10f * sc) - fwd * (0.08f * sc);
                PoseArm(true, wristL, poleL, (-up * 0.72f + right * 0.66f).normalized, fwd, w * 0.90f);
                ApplyRelaxedFingers(left: true, w: w * 0.85f);
            }
        }

        // ---------------------------------------------------------------------
        // BODY, SHOULDER, ARM IK & FINGER SOLVERS
        // ---------------------------------------------------------------------
        private void ApplyGroundedBodyMotion(
            bool standing, float w, Vector3 fwd, Vector3 right, Vector3 up, float sc,
            Vector3 hipOffset, float hipYawDeg, float spinePitchDeg, float chestYawDeg, float chestRollDeg,
            float headPitchDeg, float headYawDeg, float headRollDeg)
        {
            // Plant both feet via 2-bone leg IK whenever hips bounce/shift while standing still on ground!
            bool canPlantLegs = standing && hips != null && upLegL != null && loLegL != null && footL != null
                             && upLegR != null && loLegR != null && footR != null;

            Vector3 savedFootL = Vector3.zero, savedFootR = Vector3.zero;
            Quaternion savedRotL = Quaternion.identity, savedRotR = Quaternion.identity;

            if (canPlantLegs && (hipOffset.sqrMagnitude > 1e-6f || Mathf.Abs(hipYawDeg) > 0.1f))
            {
                savedFootL = footL.position;
                savedFootR = footR.position;
                savedRotL = footL.rotation;
                savedRotR = footR.rotation;

                hipsRestLocalPos = hips.localPosition;
                hipsOffsetApplied = true;
                hips.position += hipOffset * w;
                RotateBone(hips, up, hipYawDeg * w);

                GolfClubPoseAnimator.SolveTwoBone(upLegL, loLegL, footL, savedFootL, upLegL.position + (fwd - right * 0.14f) * sc, w);
                GolfClubPoseAnimator.SolveTwoBone(upLegR, loLegR, footR, savedFootR, upLegR.position + (fwd + right * 0.14f) * sc, w);
                footL.rotation = Quaternion.Slerp(footL.rotation, savedRotL, w);
                footR.rotation = Quaternion.Slerp(footR.rotation, savedRotR, w);
            }

            if (spine != null)
            {
                RotateBone(spine, right, spinePitchDeg * 0.50f * w);
                RotateBone(spine, up, chestYawDeg * 0.40f * w);
                RotateBone(spine, fwd, chestRollDeg * 0.45f * w);
            }
            if (chest != null)
            {
                RotateBone(chest, right, spinePitchDeg * 0.50f * w);
                RotateBone(chest, up, chestYawDeg * 0.60f * w);
                RotateBone(chest, fwd, chestRollDeg * 0.55f * w);
            }
            if (neck != null)
            {
                RotateBone(neck, up, headYawDeg * 0.35f * w);
                RotateBone(neck, right, headPitchDeg * 0.35f * w);
                RotateBone(neck, fwd, headRollDeg * 0.35f * w);
            }
            if (head != null)
            {
                RotateBone(head, up, headYawDeg * 0.65f * w);
                RotateBone(head, right, headPitchDeg * 0.65f * w);
                RotateBone(head, fwd, headRollDeg * 0.65f * w);
            }
        }

        private void PositionFpsShoulders(Transform camT, float sc, float w, bool moveLeft, bool moveRight, Vector3 rightOffset, Vector3 leftOffset)
        {
            // Bring stylized compact shoulders into camera-relative anchor space in FPS (matching GolfClubPoseAnimator!)
            // so the full forearm, white glove, and articulated fingers frame cleanly right in front of the player!
            Vector3 flatFwd = camT.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 1e-5f) flatFwd = visual.forward;
            flatFwd.Normalize();

            Quaternion yawRot = Quaternion.LookRotation(flatFwd, Vector3.up);
            float pitch = Vector3.SignedAngle(flatFwd, camT.forward, camT.right);
            Quaternion camFrame = yawRot * Quaternion.Euler(pitch * 0.85f, 0f, 0f);

            if (moveRight && upperArmR != null)
            {
                upperRRestLocalPos = upperArmR.localPosition;
                upperROffsetApplied = true;
                Vector3 targetPos = camT.position + camFrame * (rightOffset * sc);
                upperArmR.position = Vector3.Lerp(upperArmR.position, targetPos, w);
            }
            if (moveLeft && upperArmL != null)
            {
                upperLRestLocalPos = upperArmL.localPosition;
                upperLOffsetApplied = true;
                Vector3 targetPos = camT.position + camFrame * (leftOffset * sc);
                upperArmL.position = Vector3.Lerp(upperArmL.position, targetPos, w);
            }
        }

        private void PoseArm(bool left, Vector3 wristTarget, Vector3 elbowPole, Vector3 fingerDir, Vector3 thumbDir, float w)
        {
            Transform upper = left ? upperArmL : upperArmR;
            Transform lower = left ? lowerArmL : lowerArmR;
            Transform hand = left ? handL : handR;
            if (upper == null || lower == null || hand == null) return;

            Quaternion handBefore = hand.rotation;

            GolfClubPoseAnimator.SolveTwoBone(upper, lower, hand, wristTarget, elbowPole, w);

            // Twist forearm cleanly toward desired thumb axis so wrist never pinches
            Vector3 axis = (hand.position - lower.position).normalized;
            Vector3 now = Vector3.ProjectOnPlane(-hand.forward, axis);
            Vector3 want = Vector3.ProjectOnPlane(thumbDir, axis);
            if (now.sqrMagnitude > 0.001f && want.sqrMagnitude > 0.001f)
            {
                float twist = Vector3.SignedAngle(now, want, axis);
                lower.rotation = Quaternion.AngleAxis(twist * w, axis) * lower.rotation;
            }

            // Hand local +Y follows fingers, local -Z points toward thumb side (verified with HandGrip & GolfClubPoseAnimator)
            Vector3 fDir = fingerDir.normalized;
            Vector3 tDir = Vector3.ProjectOnPlane(thumbDir, fDir);
            if (tDir.sqrMagnitude < 0.001f) tDir = Vector3.Cross(fDir, Vector3.up);
            tDir.Normalize();
            Quaternion targetHandRot = Quaternion.LookRotation(-tDir, fDir);
            hand.rotation = Quaternion.Slerp(handBefore, targetHandRot, w);
        }

        private void ApplyFistFingers(bool left, bool thumbUp, float w)
        {
            FingerChain[] chains = left ? fingersL : fingersR;
            if (chains == null) return;
            float side = left ? 1f : -1f;

            float[] gather = { 7f, 2f, -4f, -9f };
            for (int f = 0; f < 4; f++)
            {
                ApplyFingerCurl(chains[f], 86f, 104f, 70f, gather[f], w);
            }

            if (thumbUp)
            {
                ApplyThumbPose(chains[4], side, pitch: 30f, yaw: -18f, roll: -14f, curl2: 6f, curl3: 4f, w: w);
            }
            else
            {
                ApplyThumbPose(chains[4], side, pitch: -30f, yaw: 26f, roll: 18f, curl2: -38f, curl3: -40f, w: w);
            }
        }

        private void ApplyOpenFingers(bool left, float spread, float w)
        {
            FingerChain[] chains = left ? fingersL : fingersR;
            if (chains == null) return;
            float side = left ? 1f : -1f;

            float[] spreads = { -11f * spread, -3f * spread, 4f * spread, 12f * spread };
            for (int f = 0; f < 4; f++)
            {
                ApplyFingerCurl(chains[f], 4f, 5f, 4f, spreads[f], w);
            }
            ApplyThumbPose(chains[4], side, pitch: 18f * spread, yaw: -12f * spread, roll: -6f * spread, curl2: -2f, curl3: -2f, w: w);
        }

        private void ApplyRelaxedFingers(bool left, float w)
        {
            FingerChain[] chains = left ? fingersL : fingersR;
            if (chains == null) return;
            float side = left ? 1f : -1f;

            for (int f = 0; f < 4; f++)
            {
                ApplyFingerCurl(chains[f], 28f, 34f, 22f, 0f, w);
            }
            ApplyThumbPose(chains[4], side, pitch: -8f, yaw: 8f, roll: 4f, curl2: -14f, curl3: -12f, w: w);
        }

        private void ApplyPointFingers(bool left, float w)
        {
            FingerChain[] chains = left ? fingersL : fingersR;
            if (chains == null) return;
            float side = left ? 1f : -1f;

            ApplyFingerCurl(chains[0], 2f, 2f, 2f, 0f, w);
            ApplyFingerCurl(chains[1], 88f, 104f, 72f, 2f, w);
            ApplyFingerCurl(chains[2], 90f, 106f, 74f, -3f, w);
            ApplyFingerCurl(chains[3], 92f, 106f, 74f, -8f, w);
            ApplyThumbPose(chains[4], side, pitch: -26f, yaw: 24f, roll: 16f, curl2: -36f, curl3: -36f, w: w);
        }

        private static void ApplyFingerCurl(FingerChain chain, float c0, float c1, float c2, float gatherDeg, float w)
        {
            if (chain == null) return;
            float[] curls = { c0, c1, c2 };
            for (int j = 0; j < 3; j++)
            {
                Transform b = chain.Bones[j];
                if (b == null) continue;
                Quaternion q = j == 0
                    ? Quaternion.AngleAxis(gatherDeg, Vector3.right) * chain.Rest[0] * Quaternion.Euler(-curls[0], 0f, 0f)
                    : chain.Rest[j] * Quaternion.Euler(-curls[j], 0f, 0f);
                b.localRotation = w >= 0.999f ? q : Quaternion.Slerp(b.localRotation, q, w);
            }
        }

        private static void ApplyThumbPose(FingerChain thumb, float side, float pitch, float yaw, float roll, float curl2, float curl3, float w)
        {
            if (thumb == null) return;
            Quaternion q0 = thumb.Rest[0] * Quaternion.Euler(0f, yaw * side, roll * side) * Quaternion.Euler(pitch, 0f, 0f);
            Quaternion q1 = thumb.Rest[1] * Quaternion.Euler(curl2, 0f, 0f);
            Quaternion q2 = thumb.Rest[2] * Quaternion.Euler(curl3, 0f, 0f);

            if (thumb.Bones[0] != null) thumb.Bones[0].localRotation = Quaternion.Slerp(thumb.Bones[0].localRotation, q0, w);
            if (thumb.Bones[1] != null) thumb.Bones[1].localRotation = Quaternion.Slerp(thumb.Bones[1].localRotation, q1, w);
            if (thumb.Bones[2] != null) thumb.Bones[2].localRotation = Quaternion.Slerp(thumb.Bones[2].localRotation, q2, w);
        }

        private static void RotateBone(Transform bone, Vector3 worldAxis, float deg)
        {
            if (bone == null || Mathf.Abs(deg) < 0.001f) return;
            bone.rotation = Quaternion.AngleAxis(deg, worldAxis) * bone.rotation;
        }

        /// <summary>Smooth 0->1->0 bell pulse between startTime and endTime.</summary>
        private static float BellPulse(float t, float startTime, float endTime)
        {
            if (t <= startTime || t >= endTime || endTime <= startTime) return 0f;
            float u = (t - startTime) / (endTime - startTime);
            float s = Mathf.Sin(u * Mathf.PI);
            return s * s;
        }

        /// <summary>Snappy overshoot curve (0 -> ~1.10 -> 1.0) for lively cartoon motion.</summary>
        private static float EaseOutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float x = t - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }

        // ---------------------------------------------------------------------
        // RIG & SCENE RESOLUTION
        // ---------------------------------------------------------------------
        private void ResolvePlayerAndRig()
        {
            if (fpsController == null) fpsController = FindFirstObjectByType<FPSController>();
            if (poseAnimator == null && fpsController != null) poseAnimator = fpsController.GetComponent<GolfClubPoseAnimator>();
            if (fpsController == null || fpsController.characterVisual == null) return;

            Transform curVis = fpsController.characterVisual.transform;
            if (rigReady && visual == curVis) return;

            visual = curVis;
            hips = spine = chest = neck = head = null;
            upLegL = loLegL = footL = upLegR = loLegR = footR = null;
            shoulderL = upperArmL = lowerArmL = handL = null;
            shoulderR = upperArmR = lowerArmR = handR = null;

            foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "Hips": hips = t; break;
                    case "Spine": spine = t; break;
                    case "Chest": chest = t; break;
                    case "Neck": neck = t; break;
                    case "Head": head = t; break;
                    case "UpperLeg.L": upLegL = t; break;
                    case "LowerLeg.L": loLegL = t; break;
                    case "Foot.L": footL = t; break;
                    case "UpperLeg.R": upLegR = t; break;
                    case "LowerLeg.R": loLegR = t; break;
                    case "Foot.R": footR = t; break;
                    case "Shoulder.L": shoulderL = t; break;
                    case "UpperArm.L": upperArmL = t; break;
                    case "LowerArm.L": lowerArmL = t; break;
                    case "Hand.L": handL = t; break;
                    case "Shoulder.R": shoulderR = t; break;
                    case "UpperArm.R": upperArmR = t; break;
                    case "LowerArm.R": lowerArmR = t; break;
                    case "Hand.R": handR = t; break;
                }
            }

            rigReady = chest != null && upperArmL != null && lowerArmL != null && handL != null
                    && upperArmR != null && lowerArmR != null && handR != null;
            if (!rigReady) return;

            fingersL = CacheFingerChains(visual, handL, true);
            fingersR = CacheFingerChains(visual, handR, false);

            // Prevent Unity frustum culling from ever hiding raised arms/hands in FPS mode
            foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
            }
        }

        private static FingerChain[] CacheFingerChains(Transform vis, Transform handBone, bool left)
        {
            string sfx = left ? ".L" : ".R";
            foreach (var smr in vis.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                var bones = new List<Transform>(smr.bones);
                int iHand = bones.IndexOf(handBone);
                if (iHand < 0) continue;

                Matrix4x4[] binds = smr.sharedMesh.bindposes;
                var chains = new FingerChain[5];
                bool ok = true;

                for (int f = 0; f < 5 && ok; f++)
                {
                    var chain = new FingerChain();
                    Matrix4x4 parent = binds[iHand];
                    for (int j = 0; j < 3; j++)
                    {
                        string boneName = FingerNames[f] + (j + 1) + sfx;
                        int idx = bones.FindIndex(t => t != null && t.name == boneName);
                        if (idx < 0) { ok = false; break; }

                        Matrix4x4 local = parent * binds[idx].inverse;
                        chain.Bones[j] = bones[idx];
                        chain.Rest[j] = local.rotation;
                        parent = binds[idx];
                    }
                    chains[f] = chain;
                }

                if (ok) return chains;
            }
            return null;
        }

        private bool IsModalUiOpen()
        {
            if (GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen) return true;
            if (GolfGameHUD.Instance != null && GolfGameHUD.Instance.IsQuestsOpen) return true;
            if (fpsController != null && fpsController.IsUiOpen) return true;
            return false;
        }

        private bool IsEmoteBlocked()
        {
            if (fpsController == null) return true;
            if (IsDevNoclipActive()) return true;
            if (IsModalUiOpen()) return true;
            if (fpsController.IsDriving || fpsController.IsInWater || fpsController.HandsBusy) return true;
            if (fpsController.IsInspecting && !IsEmoting) return true;
            return false;
        }

        private static bool IsDevNoclipActive()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return DevNoclipController.IsNoclipActive;
#else
            return false;
#endif
        }

        // ---------------------------------------------------------------------
        // BUILD PEAK-STYLE TRANSLUCENT 5-SLICE RADIAL EMOTE WHEEL UI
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

        private void BuildWheelSprites()
        {
            float innerNorm = wheelInnerRadius / (wheelOuterRadius + 6f);
            float outerNorm = wheelOuterRadius / (wheelOuterRadius + 6f);
            float halfSectorDeg = 360f / (EmoteCount * 2f); // 36 deg for 5 slices

            spWedgeBase = CreateDonutWedgeSprite(512, innerNorm, outerNorm, halfSectorDeg, false);
            spWedgeHighlight = CreateDonutWedgeSprite(512, innerNorm, outerNorm, halfSectorDeg, true);
            spCenterDot = GolfGameHUD.CreateCircleSprite(48, 5.5f, Color.white, new Color(0.05f, 0.07f, 0.11f, 0.88f));

            for (int i = 0; i < EmoteCount; i++)
            {
                Sprite sp = Resources.Load<Sprite>(Emotes[i].IconResource);
                if (sp != null)
                {
                    portraitSprites[i] = sp;
                    ownsPortraitSprite[i] = false;
                }
                else
                {
                    Texture2D tex = Resources.Load<Texture2D>(Emotes[i].IconResource);
                    if (tex != null)
                    {
                        tex.filterMode = FilterMode.Trilinear;
                        tex.mipMapBias = -0.35f;
                        tex.wrapMode = TextureWrapMode.Clamp;
                        portraitSprites[i] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                        ownsPortraitSprite[i] = true;
                    }
                }
            }
        }

        private void BuildEmoteWheelUI()
        {
            var canvasObj = new GameObject("EmoteWheelCanvas");
            wheelCanvas = canvasObj.AddComponent<Canvas>();
            wheelCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            wheelCanvas.sortingOrder = 15; // Above gameplay HUD (10), below Shop modal (20)

            var scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasRect = canvasObj.GetComponent<RectTransform>();

            float wheelSize = (wheelOuterRadius + 6f) * 2f;

            wheelRootObj = new GameObject("EmoteWheelRoot");
            wheelRootObj.transform.SetParent(canvasObj.transform, false);
            wheelRootRt = wheelRootObj.AddComponent<RectTransform>();
            wheelRootRt.anchorMin = wheelRootRt.anchorMax = wheelRootRt.pivot = new Vector2(0.5f, 0.5f);
            wheelRootRt.anchoredPosition = Vector2.zero;
            wheelRootRt.sizeDelta = new Vector2(wheelSize, wheelSize);

            wheelGroup = wheelRootObj.AddComponent<CanvasGroup>();
            wheelGroup.blocksRaycasts = false;
            wheelGroup.interactable = false;
            wheelGroup.alpha = 0f;

            var wedgesLayer = new GameObject("WedgesLayer");
            wedgesLayer.transform.SetParent(wheelRootObj.transform, false);
            var wlRt = wedgesLayer.AddComponent<RectTransform>();
            wlRt.anchorMin = wlRt.anchorMax = wlRt.pivot = new Vector2(0.5f, 0.5f);
            wlRt.sizeDelta = new Vector2(wheelSize, wheelSize);

            var contentLayer = new GameObject("PortraitsLayer");
            contentLayer.transform.SetParent(wheelRootObj.transform, false);
            var clRt = contentLayer.AddComponent<RectTransform>();
            clRt.anchorMin = clRt.anchorMax = clRt.pivot = new Vector2(0.5f, 0.5f);
            clRt.sizeDelta = new Vector2(wheelSize, wheelSize);

            float portraitRadius = (wheelInnerRadius + wheelOuterRadius) * 0.5f + 2f;
            float numberRadius = wheelInnerRadius + 18f;

            for (int i = 0; i < EmoteCount; i++)
            {
                float angleDeg = i * (360f / EmoteCount);
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));

                var wedgeObj = new GameObject("Wedge_" + i);
                wedgeObj.transform.SetParent(wedgesLayer.transform, false);
                var baseImg = wedgeObj.AddComponent<Image>();
                baseImg.sprite = spWedgeBase;
                baseImg.color = Color.white;
                baseImg.raycastTarget = false;
                var wRt = baseImg.rectTransform;
                wRt.anchorMin = wRt.anchorMax = wRt.pivot = new Vector2(0.5f, 0.5f);
                wRt.anchoredPosition = Vector2.zero;
                wRt.sizeDelta = new Vector2(wheelSize, wheelSize);
                wRt.localRotation = Quaternion.Euler(0f, 0f, -angleDeg);

                var hlObj = new GameObject("Highlight");
                hlObj.transform.SetParent(wedgeObj.transform, false);
                var hlImg = hlObj.AddComponent<Image>();
                hlImg.sprite = spWedgeHighlight;
                hlImg.color = new Color(1f, 1f, 1f, 0f);
                hlImg.raycastTarget = false;
                var hlRt = hlImg.rectTransform;
                hlRt.anchorMin = Vector2.zero;
                hlRt.anchorMax = Vector2.one;
                hlRt.offsetMin = Vector2.zero;
                hlRt.offsetMax = Vector2.zero;

                var pObj = new GameObject("Portrait_" + Emotes[i].Id);
                pObj.transform.SetParent(contentLayer.transform, false);
                var pImg = pObj.AddComponent<Image>();
                pImg.sprite = portraitSprites[i];
                pImg.color = Color.white;
                pImg.preserveAspect = true;
                pImg.raycastTarget = false;
                var pRt = pImg.rectTransform;
                pRt.anchorMin = pRt.anchorMax = pRt.pivot = new Vector2(0.5f, 0.5f);
                pRt.anchoredPosition = dir * portraitRadius;
                pRt.sizeDelta = new Vector2(130f, 130f);

                var pShadow = pObj.AddComponent<Shadow>();
                pShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
                pShadow.effectDistance = new Vector2(0f, -3f);

                var nObj = new GameObject("Num_" + (i + 1));
                nObj.transform.SetParent(contentLayer.transform, false);
                var nTxt = nObj.AddComponent<Text>();
                nTxt.font = uiFontBold;
                nTxt.fontStyle = FontStyle.Bold;
                nTxt.fontSize = 15;
                nTxt.alignment = TextAnchor.MiddleCenter;
                nTxt.color = new Color(1f, 1f, 1f, 0.55f);
                nTxt.text = (i + 1).ToString();
                nTxt.raycastTarget = false;
                var nRt = nTxt.rectTransform;
                nRt.anchorMin = nRt.anchorMax = nRt.pivot = new Vector2(0.5f, 0.5f);
                nRt.anchoredPosition = dir * numberRadius;
                nRt.sizeDelta = new Vector2(26f, 22f);
                var nSh = nObj.AddComponent<Shadow>();
                nSh.effectColor = new Color(0f, 0f, 0f, 0.80f);
                nSh.effectDistance = new Vector2(1f, -1f);

                slices[i] = new SliceUI
                {
                    WedgeRt = wRt,
                    HighlightImg = hlImg,
                    PortraitRt = pRt,
                    NumberRt = nRt,
                    NumberText = nTxt,
                    RadialDir = dir,
                    HoverBlend = 0f
                };
            }

            var dotObj = new GameObject("CenterDot");
            dotObj.transform.SetParent(wheelRootObj.transform, false);
            var dotImg = dotObj.AddComponent<Image>();
            dotImg.sprite = spCenterDot;
            dotImg.color = Color.white;
            dotImg.raycastTarget = false;
            var dotRt = dotImg.rectTransform;
            dotRt.anchorMin = dotRt.anchorMax = dotRt.pivot = new Vector2(0.5f, 0.5f);
            dotRt.anchoredPosition = Vector2.zero;
            dotRt.sizeDelta = new Vector2(10f, 10f);

            var lblObj = new GameObject("CenterEmoteLabel");
            lblObj.transform.SetParent(wheelRootObj.transform, false);
            centerLabelText = lblObj.AddComponent<Text>();
            centerLabelText.font = uiFontBold;
            centerLabelText.fontStyle = FontStyle.Bold;
            centerLabelText.fontSize = 16;
            centerLabelText.alignment = TextAnchor.MiddleCenter;
            centerLabelText.color = new Color(1f, 1f, 1f, 0.56f);
            centerLabelText.text = "EMOTE";
            centerLabelText.raycastTarget = false;
            centerLabelText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var lblRt = centerLabelText.rectTransform;
            lblRt.anchorMin = lblRt.anchorMax = lblRt.pivot = new Vector2(0.5f, 0.5f);
            lblRt.anchoredPosition = new Vector2(0f, -34f);
            lblRt.sizeDelta = new Vector2(180f, 32f);
            var lblOl = lblObj.AddComponent<Outline>();
            lblOl.effectColor = new Color(0.03f, 0.05f, 0.08f, 0.85f);
            lblOl.effectDistance = new Vector2(1.4f, -1.4f);

            wheelRootObj.SetActive(false);
        }

        private static Sprite CreateDonutWedgeSprite(int size, float innerNorm, float outerNorm, float halfSectorDeg, bool isHighlight)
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
            float rIn = innerNorm * half;
            float rOut = outerNorm * half;
            float halfRad = halfSectorDeg * Mathf.Deg2Rad;

            float sinH = Mathf.Sin(halfRad);
            float cosH = Mathf.Cos(halfRad);

            Color glassDark = new Color(0.06f, 0.08f, 0.11f, 0.56f);
            Color outerRimDark = new Color(0.03f, 0.04f, 0.06f, 0.82f);
            Color innerLineCol = new Color(0.92f, 0.95f, 1.00f, 0.18f);
            Color dividerCol = new Color(0.92f, 0.96f, 1.00f, 0.24f);

            Color hoverFill = new Color(1.00f, 0.98f, 0.92f, 0.17f);
            Color hoverArcGlow = new Color(1.00f, 0.95f, 0.76f, 0.98f);

            const float outerRimPx = 3.2f;
            const float hoverArcPx = 5.4f;
            const float dividerPx = 1.15f;
            const float innerLinePx = 1.25f;

            for (int y = 0; y < size; y++)
            {
                float py = (y + 0.5f) - half;
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) - half;
                    float r = Mathf.Sqrt(px * px + py * py);

                    float dOuter = r - rOut;
                    float dInner = rIn - r;
                    float dRing = Mathf.Max(dOuter, dInner);

                    if (dRing > 2.0f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    float ax = Mathf.Abs(px);
                    float dAng = ax * cosH - py * sinH;
                    if (py < 0f && ax * sinH + py * cosH < 0f)
                    {
                        dAng = Mathf.Max(dAng, r);
                    }

                    float dWedge = Mathf.Max(dRing, dAng);
                    float mask = Mathf.Clamp01(0.5f - dWedge);
                    if (mask <= 0.001f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    if (!isHighlight)
                    {
                        float radT = Mathf.Clamp01((r - rIn) / Mathf.Max(1f, rOut - rIn));
                        Color col = new Color(glassDark.r, glassDark.g, glassDark.b, Mathf.Lerp(0.48f, 0.62f, radT));

                        float divA = Mathf.Clamp01(1f - (-dAng) / dividerPx);
                        col = AlphaOver(col, new Color(dividerCol.r, dividerCol.g, dividerCol.b, dividerCol.a * divA));

                        float inLineA = Mathf.Clamp01(1f - (-dInner) / innerLinePx);
                        col = AlphaOver(col, new Color(innerLineCol.r, innerLineCol.g, innerLineCol.b, innerLineCol.a * inLineA));

                        float rimA = Mathf.Clamp01(1f - (-dOuter) / outerRimPx);
                        col = Color.Lerp(col, outerRimDark, rimA);

                        col.a *= mask;
                        pixels[y * size + x] = col;
                    }
                    else
                    {
                        float radT = Mathf.Clamp01((r - rIn) / Mathf.Max(1f, rOut - rIn));
                        Color col = new Color(hoverFill.r, hoverFill.g, hoverFill.b, hoverFill.a * Mathf.Lerp(0.70f, 1.15f, radT));

                        float arcA = Mathf.Clamp01(0.5f - ((-dOuter) - hoverArcPx));
                        if (arcA > 0.001f)
                        {
                            Color arcCol = Color.Lerp(hoverArcGlow, GoldAccent, 0.22f);
                            col = Color.Lerp(col, arcCol, arcA);
                        }

                        col.a *= mask;
                        pixels[y * size + x] = col;
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(true, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Color AlphaOver(Color dst, Color src)
        {
            float outA = src.a + dst.a * (1f - src.a);
            if (outA < 0.0001f) return Color.clear;
            return new Color(
                (src.r * src.a + dst.r * dst.a * (1f - src.a)) / outA,
                (src.g * src.a + dst.g * dst.a * (1f - src.a)) / outA,
                (src.b * src.a + dst.b * dst.a * (1f - src.a)) / outA,
                outA);
        }

        private static void DestroySpriteAndTex(Sprite sp)
        {
            if (sp == null) return;
            Texture2D tex = sp.texture;
            Destroy(sp);
            if (tex != null) Destroy(tex);
        }

        private static float SmoothStep01(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }
    }
}
