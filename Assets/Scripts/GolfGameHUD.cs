using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GolfPrototype
{
    /// <summary>
    /// Renders the exact stylized GolfBall HUD matching the user's reference design:
    /// - Top-Left: Takım (4/6) scoreboard with avatars, leader crown, live scores & colored bars
    /// - Top-Center: Global Golf Ball counter pill (0 / 100,000) with 3D dimpled ball & green progress bar
    /// - Top-Right: Glossy Coin pill + [M] Mağaza + [Tab] Görevler shortcuts (+ live Quests modal)
    /// - Bottom-Left: Reactive Sprint indicator (Running icon + [Shift])
    /// - Bottom-Center: 3-Slot Hotbar ([1], [2], [3 🔒]) with golden active frame & Blender 3D tool icons
    /// - Bottom-Right: Toplama Kapasitesi card with 3-ball stack icon & live carry readout
    /// - Center: Crisp outlined crosshair (+)
    /// </summary>
    public class GolfGameHUD : MonoBehaviour
    {
        public static GolfGameHUD Instance { get; private set; }

        public bool IsQuestsOpen { get; private set; }

        private Font uiFontBold;
        private Font uiFontRegular;
        private readonly Dictionary<string, Sprite> iconCache = new Dictionary<string, Sprite>();

        // Generated crisp 9-slice & circle UI sprites
        private Sprite spCardDark;
        private Sprite spHeaderDark;
        private Sprite spPillDark;
        private Sprite spKeycap;
        private Sprite spKeycapWhite;
        private Sprite spCtrlKeyPill;
        private Sprite spSlotNormal;
        private Sprite spSlotSelected;
        private Sprite spSlotLocked;
        private Sprite spCircleDark;
        private Sprite spCircleActive;
        private Sprite spStaminaRing;
        private Sprite spCrosshairDot;
        private Sprite spBarTrack;
        private Sprite spBarFill;
        private Sprite spFuelFillL, spFuelFillM, spFuelFillR;
        private Sprite spFuelBorderL, spFuelBorderM, spFuelBorderR;

        // Live HUD elements
        private GameObject crosshairRoot;
        private RectTransform crosshairDotRt;
        private GameObject ballPromptRoot;
        private RectTransform ballPromptRt;
        private Text ballPromptKeyText;
        private Text ballPromptLabelText;
        private bool ballPromptActive;

        // Bottom-right (above Toplama Kapasitesi) "+1 [golfball]" rolling pickup feed (max 5 rows, newest stacks one step ABOVE!)
        private const int MaxPickupFeedRows = 5;
        private const float PickupFeedLifetime = 1.05f;
        private const float PickupFeedFadeStart = 0.68f;
        private const float PickupFeedBaseX = -185f;
        private const float PickupFeedBaseY = 132f;
        private const float PickupFeedRowSpacing = 38f;

        private class PickupFeedSlot
        {
            public GameObject Root;
            public RectTransform Rt;
            public CanvasGroup Group;
            public Text PlusText;
            public Image BallIcon;
            public float Age;
            public float CurrentY;
            public bool InUse;
        }

        private readonly PickupFeedSlot[] pickupFeedPool = new PickupFeedSlot[MaxPickupFeedRows];
        private readonly List<PickupFeedSlot> activePickupFeed = new List<PickupFeedSlot>(MaxPickupFeedRows);
        private Text globalBallsText;
        private Image globalProgressFill;
        private Text topCoinsText;
        private Text capacityValueText;

        // Team rows
        private struct TeamRowUI
        {
            public string Name;
            public int BaseScore;
            public Text ScoreText;
            public Image BarFill;
            public bool IsLocalPlayer;
        }
        private readonly List<TeamRowUI> teamRows = new List<TeamRowUI>();

        // Bottom-left stamina / fatigue indicator (hidden while driving Golf Cart!)
        private GameObject sprintWidgetRoot;
        private Image sprintCircleImg;
        private Image sprintGlyphImg;
        private Image staminaRingFill;
        private Text fatiguedLabelText;
        private bool lastSprintState;

        // Bottom-left Golf Cart Speed & 6-Segment Fuel HUD (visible ONLY while driving, no background box!)
        private const int FuelSegmentCount = 6;
        private GameObject cartHudRoot;
        private Text cartSpeedText;
        private Image cartFuelPumpImg;
        private readonly Image[] cartFuelSegFills = new Image[FuelSegmentCount];
        private readonly Image[] cartFuelSegBorders = new Image[FuelSegmentCount];
        private int lastDisplayedKmh = -1;

        // 3-Slot Hotbar UI
        private struct HotbarSlotUI
        {
            public RectTransform Root;
            public Image FrameBg;
            public Image ToolIcon;
            public Image LockIcon;
            public Text LockPriceText;
            public Vector2 BasePos;
        }
        private readonly HotbarSlotUI[] slotUis = new HotbarSlotUI[PlayerWallet.MaxSlots];
        private float slot3ShakeTimer;

        // Middle-right Floating Context-Sensitive Controls Guide (Walk / Swim / Cart, NO background box, toggled with [H]!)
        private enum ControlGuideMode { None = -1, Walk = 0, Swim = 1, Cart = 2 }
        private const int MaxControlGuideRows = 10;

        private struct ControlRowUI
        {
            public GameObject Root;
            public Text KeyText;
            public Text DescText;
        }

        private GameObject controlsGuidePanel;
        private RectTransform controlsGuideRt;
        private RectTransform controlsToggleRowRt;
        private Text controlsToggleLabelText;
        private readonly ControlRowUI[] controlRows = new ControlRowUI[MaxControlGuideRows];
        private bool controlsGuideExpanded = true;
        private ControlGuideMode lastControlGuideMode = ControlGuideMode.None;
        private int lastControlRowCount = 0;

        // Quests Modal ([Tab] Görevler)
        private GameObject questsModal;
        private struct QuestCardUI
        {
            public string QuestId;
            public Text ProgressText;
            public Image BarFill;
            public Button ClaimBtn;
            public Text ClaimLabel;
            public Image ClaimBg;
        }
        private readonly List<QuestCardUI> questCardUis = new List<QuestCardUI>();

        private FPSController fpsController;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            InitFonts();
            GenerateUISprites();
        }

        private void Start()
        {
            fpsController = FindFirstObjectByType<FPSController>();
            BuildHUD();

            if (WorldPingSystem.Instance == null && FindFirstObjectByType<WorldPingSystem>() == null)
            {
                gameObject.AddComponent<WorldPingSystem>();
            }
            if (PlayerEmoteController.Instance == null && FindFirstObjectByType<PlayerEmoteController>() == null)
            {
                gameObject.AddComponent<PlayerEmoteController>();
            }

            if (PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnWalletChanged += RefreshAllHUD;
                PlayerWallet.Instance.OnInventoryChanged += RefreshAllHUD;
            }

            RefreshAllHUD();
        }

        private void OnDestroy()
        {
            if (PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnWalletChanged -= RefreshAllHUD;
                PlayerWallet.Instance.OnInventoryChanged -= RefreshAllHUD;
            }
        }

        private void InitFonts()
        {
            try
            {
                uiFontBold = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Bold", "Segoe UI Semibold", "Arial Bold", "Tahoma Bold" }, 24);
                uiFontRegular = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Semibold", "Segoe UI", "Arial" }, 20);
            }
            catch
            {
                uiFontBold = null;
                uiFontRegular = null;
            }

            var fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFontBold == null) uiFontBold = fallback;
            if (uiFontRegular == null) uiFontRegular = fallback;
        }

        private Sprite LoadIcon(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath)) return null;
            if (iconCache.TryGetValue(resourcePath, out var cached)) return cached;

            Sprite sp = Resources.Load<Sprite>(resourcePath);
            if (sp == null)
            {
                Texture2D tex = Resources.Load<Texture2D>(resourcePath);
                if (tex != null)
                {
                    tex.filterMode = FilterMode.Trilinear;
                    tex.mipMapBias = -0.35f;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                }
            }
            iconCache[resourcePath] = sp;
            return sp;
        }

        private void GenerateUISprites()
        {
            Color slateFill     = new Color(0.11f, 0.14f, 0.19f, 0.86f);
            Color slateDeep     = new Color(0.08f, 0.10f, 0.14f, 0.90f);
            Color rimSubtle     = new Color(0.76f, 0.82f, 0.90f, 0.36f);
            Color rimSilver     = new Color(0.80f, 0.86f, 0.92f, 0.62f);
            Color rimGold       = new Color(0.97f, 0.80f, 0.18f, 1.00f);

            spCardDark      = CreateRoundedRectSprite(80, 18, 2.5f, slateFill, rimSubtle);
            spHeaderDark    = CreateRoundedRectSprite(80, 14, 0, slateDeep, Color.clear);
            spPillDark      = CreateRoundedRectSprite(80, 34, 2.5f, new Color(0.10f, 0.13f, 0.18f, 0.88f), rimSilver);
            spKeycap        = CreateRoundedRectSprite(56, 10, 2.5f, new Color(0.14f, 0.17f, 0.22f, 0.94f), new Color(0.72f, 0.78f, 0.85f, 0.65f));
            spKeycapWhite   = CreateRoundedRectSprite(56, 10, 1.5f, new Color(0.96f, 0.97f, 0.99f, 1.00f), new Color(0.10f, 0.12f, 0.16f, 0.75f));
            spCtrlKeyPill   = CreateRoundedRectSprite(48, 9,  2.0f, new Color(0.10f, 0.13f, 0.17f, 0.74f), new Color(0.84f, 0.88f, 0.93f, 0.76f));

            spSlotNormal    = CreateRoundedRectSprite(96, 18, 5, new Color(0.15f, 0.18f, 0.23f, 0.88f), new Color(0.68f, 0.73f, 0.80f, 0.72f));
            spSlotSelected  = CreateRoundedRectSprite(96, 18, 7, new Color(0.20f, 0.22f, 0.26f, 0.94f), rimGold);
            spSlotLocked    = CreateRoundedRectSprite(96, 18, 5, new Color(0.11f, 0.14f, 0.18f, 0.84f), new Color(0.50f, 0.54f, 0.60f, 0.58f));

            spCircleDark    = CreateCircleSprite(80, 3.5f, new Color(0.12f, 0.15f, 0.20f, 0.84f), rimSilver);
            spCircleActive  = CreateCircleSprite(80, 4.5f, new Color(0.24f, 0.20f, 0.08f, 0.94f), rimGold);
            spStaminaRing   = CreateCircleSprite(96, 8.5f, Color.clear, Color.white);
            // Crisp solid white filled circle dot with clean dark outline
            spCrosshairDot  = CreateCircleSprite(48, 6f, Color.white, new Color(0.05f, 0.07f, 0.10f, 0.92f));
            spBarTrack      = CreateRoundedRectSprite(32, 8,  0, new Color(0.06f, 0.08f, 0.11f, 0.78f), Color.clear);
            spBarFill       = CreateRoundedRectSprite(32, 8,  0, Color.white, Color.clear);

            // Ultra-crisp high-res Trilinear slanted parallelogram sprites for the 6-segment Golf Cart fuel bar
            spFuelFillL     = CreateSlantedSegmentSprite(128, 64, 16f, 12f, 5.2f, true,  false, true);
            spFuelFillM     = CreateSlantedSegmentSprite(128, 64, 16f, 12f, 5.2f, false, false, true);
            spFuelFillR     = CreateSlantedSegmentSprite(128, 64, 16f, 12f, 5.2f, false, true,  true);
            spFuelBorderL   = CreateSlantedSegmentSprite(128, 64, 16f, 12f, 5.2f, true,  false, false);
            spFuelBorderM   = CreateSlantedSegmentSprite(128, 64, 16f, 12f, 5.2f, false, false, false);
            spFuelBorderR   = CreateSlantedSegmentSprite(128, 64, 16f, 12f, 5.2f, false, true,  false);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (fpsController == null) fpsController = FindFirstObjectByType<FPSController>();

            bool shopOpen = GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen;
            bool driving = fpsController != null && fpsController.IsDriving;

            // [M] shortcut -> Open/Close Golf Shop (only works next to the shop attendant; see GolfShopUI.SetShopOpen)
            if (kb != null && !driving && kb.mKey.wasPressedThisFrame)
            {
                if (IsQuestsOpen) SetQuestsOpen(false);
                if (GolfShopUI.Instance != null) GolfShopUI.Instance.ToggleShop();
            }

            // [Tab] shortcut -> Open/Close Görevler (Quests) Panel!
            if (kb != null && !driving && kb.tabKey.wasPressedThisFrame)
            {
                if (shopOpen && GolfShopUI.Instance != null) GolfShopUI.Instance.SetShopOpen(false);
                SetQuestsOpen(!IsQuestsOpen);
            }

            // [H] shortcut -> Show / Hide Middle-Right Floating Controls Guide!
            if (kb != null && !shopOpen && !IsQuestsOpen && kb.hKey.wasPressedThisFrame)
            {
                ToggleControlsGuide();
            }

            // [ESC] closes Quests panel cleanly
            if (kb != null && IsQuestsOpen && kb.escapeKey.wasPressedThisFrame)
            {
                SetQuestsOpen(false);
            }

            // Trigger gentle feedback wobble on Slot 3 if player taps [3] while locked!
            if (kb != null && !shopOpen && !IsQuestsOpen && !driving && kb.digit3Key.wasPressedThisFrame)
            {
                if (PlayerWallet.Instance != null && !PlayerWallet.Instance.isSlot3Unlocked)
                {
                    slot3ShakeTimer = 0.35f;
                }
            }

            if (slot3ShakeTimer > 0f && slotUis[2].Root != null)
            {
                slot3ShakeTimer = Mathf.Max(0f, slot3ShakeTimer - Time.deltaTime);
                float wobbleX = Mathf.Sin(slot3ShakeTimer * 48f) * 6f * (slot3ShakeTimer / 0.35f);
                slotUis[2].Root.anchoredPosition = slotUis[2].BasePos + new Vector2(wobbleX, 0f);
            }

            // Hide crosshair & ball pickup prompt whenever any modal is open
            if (crosshairRoot != null)
            {
                bool showCrosshair = !shopOpen && !IsQuestsOpen && !(fpsController != null && fpsController.IsInspecting) && !PlayerEmoteController.IsAnyWheelOpen;
                if (crosshairRoot.activeSelf != showCrosshair) crosshairRoot.SetActive(showCrosshair);
                if (!showCrosshair && ballPromptRoot != null && ballPromptRoot.activeSelf)
                {
                    ballPromptRoot.SetActive(false);
                }
            }

            if (crosshairDotRt != null)
            {
                float targetScale = ballPromptActive ? 1.24f : 1.0f;
                Vector3 cur = crosshairDotRt.localScale;
                float ns = Mathf.Lerp(cur.x, targetScale, 1f - Mathf.Exp(-18f * Time.deltaTime));
                crosshairDotRt.localScale = new Vector3(ns, ns, 1f);
            }

            UpdatePickupFeed(Time.deltaTime, !shopOpen && !IsQuestsOpen && !driving);
            UpdateControlsGuide(shopOpen, IsQuestsOpen, driving);

            // Reactive Bottom-Left Stamina & Fatigue Ring (hidden while driving Golf Cart, restored on exit!)
            bool isDriving = fpsController != null && fpsController.IsDriving;
            if (sprintWidgetRoot != null)
            {
                bool showSprintWidget = !isDriving;
                if (sprintWidgetRoot.activeSelf != showSprintWidget)
                {
                    sprintWidgetRoot.SetActive(showSprintWidget);
                }
            }

            if (!isDriving)
            {
                bool sprinting = fpsController != null && fpsController.IsSprinting;
                bool exhausted = fpsController != null && fpsController.IsExhausted;
                float stamina01 = fpsController != null ? fpsController.StaminaNormalized : 1f;

                if (sprinting != lastSprintState)
                {
                    lastSprintState = sprinting;
                    if (sprintCircleImg != null) sprintCircleImg.sprite = sprinting ? spCircleActive : spCircleDark;
                }
                if (staminaRingFill != null)
                {
                    staminaRingFill.fillAmount = stamina01;
                    if (exhausted)
                    {
                        float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * 9f);
                        staminaRingFill.color = new Color(1.0f, 0.30f, 0.22f, pulse);
                    }
                    else if (sprinting)
                    {
                        staminaRingFill.color = Color.Lerp(new Color(1.0f, 0.45f, 0.20f, 1f), new Color(1.0f, 0.86f, 0.22f, 1f), Mathf.Clamp01((stamina01 - 0.15f) / 0.55f));
                    }
                    else
                    {
                        staminaRingFill.color = Color.Lerp(new Color(1.0f, 0.68f, 0.24f, 0.92f), new Color(0.38f, 0.92f, 0.42f, 0.90f), stamina01);
                    }
                }
                if (sprintGlyphImg != null)
                {
                    if (exhausted)
                    {
                        float pulse = 0.45f + 0.25f * Mathf.Sin(Time.time * 9f);
                        sprintGlyphImg.color = new Color(1.0f, 0.42f, 0.34f, pulse);
                    }
                    else if (sprinting)
                    {
                        sprintGlyphImg.color = new Color(1f, 0.86f, 0.24f, 1f);
                    }
                    else
                    {
                        sprintGlyphImg.color = Color.white;
                    }
                }
                if (fatiguedLabelText != null)
                {
                    if (fatiguedLabelText.gameObject.activeSelf != exhausted)
                    {
                        fatiguedLabelText.gameObject.SetActive(exhausted);
                    }
                }
            }

            // Bottom-Left Golf Cart Speedometer & 6-Segment Fuel Bar (visible ONLY while driving!)
            GolfCartController activeCart = isDriving ? GolfCartController.ActiveCart : null;
            bool showCartHud = activeCart != null && !shopOpen && !IsQuestsOpen;
            if (cartHudRoot != null)
            {
                if (cartHudRoot.activeSelf != showCartHud)
                {
                    cartHudRoot.SetActive(showCartHud);
                    if (showCartHud)
                    {
                        lastDisplayedKmh = -1;
                    }
                }
            }

            if (showCartHud)
            {
                int kmh = Mathf.RoundToInt(activeCart.CurrentSpeedKmh);
                if (kmh != lastDisplayedKmh && cartSpeedText != null)
                {
                    lastDisplayedKmh = kmh;
                    cartSpeedText.text = kmh.ToString();
                }

                float fuel01 = activeCart.FuelNormalized;
                int filledSegs = fuel01 <= 0.001f ? 0 : Mathf.Clamp(Mathf.CeilToInt(fuel01 * FuelSegmentCount), 1, FuelSegmentCount);

                // Smooth color state matching reference: Green (4-6) -> Orange (2-3) -> Red (0-1)
                Color activeFillCol;
                Color emptyFillCol;
                Color borderCol;

                if (filledSegs >= 4)
                {
                    activeFillCol = new Color(0.14f, 0.90f, 0.36f, 1.00f);
                    emptyFillCol  = new Color(0.04f, 0.14f, 0.06f, 0.18f);
                    borderCol     = new Color(0.08f, 0.36f, 0.13f, 0.92f);
                }
                else if (filledSegs >= 2)
                {
                    activeFillCol = new Color(1.00f, 0.62f, 0.08f, 1.00f);
                    emptyFillCol  = new Color(0.16f, 0.11f, 0.02f, 0.18f);
                    borderCol     = new Color(0.36f, 0.24f, 0.04f, 0.92f);
                }
                else
                {
                    float pulse = 0.78f + 0.22f * Mathf.Sin(Time.time * 8f);
                    activeFillCol = new Color(0.95f, 0.17f, 0.17f, pulse);
                    emptyFillCol  = new Color(0.18f, 0.04f, 0.04f, 0.20f);
                    borderCol     = new Color(0.48f, 0.08f, 0.06f, 0.95f);
                }

                for (int i = 0; i < FuelSegmentCount; i++)
                {
                    if (cartFuelSegFills[i] != null)
                        cartFuelSegFills[i].color = (i < filledSegs) ? activeFillCol : emptyFillCol;
                    if (cartFuelSegBorders[i] != null)
                        cartFuelSegBorders[i].color = borderCol;
                }
            }
        }

        public void SetQuestsOpen(bool open)
        {
            if (IsQuestsOpen == open) return;
            IsQuestsOpen = open;
            if (questsModal != null) questsModal.SetActive(IsQuestsOpen);

            if (fpsController == null) fpsController = FindFirstObjectByType<FPSController>();
            if (fpsController != null)
            {
                bool anyModal = IsQuestsOpen || (GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen);
                fpsController.SetUiOpen(anyModal);
            }

            RefreshAllHUD();
        }

        private void BuildHUD()
        {
            var canvasObj = new GameObject("GolfGameHUDCanvas");
            var canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10; // Below Shop modal (sortingOrder 20) so Shop sits cleanly on top!

            var scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObj.AddComponent<GraphicRaycaster>();

            Transform root = canvasObj.transform;

            BuildCenterCrosshair(root);
            BuildTopLeftTeamPanel(root);
            BuildTopCenterGoalPill(root);
            BuildTopRightCoinsAndActions(root);
            BuildBottomLeftSprintWidget(root);
            BuildBottomLeftCartWidget(root);
            BuildBottomCenterHotbar(root);
            BuildBottomRightCapacityCard(root);
            BuildMiddleRightControlsGuide(root);
            BuildQuestsModal(root);
        }

        // ---------------------------------------------------------------------
        // 0. CENTER THICK SOLID WHITE DOT CROSSHAIR + [E] TOPLA PICKUP PILL
        // ---------------------------------------------------------------------
        private void BuildCenterCrosshair(Transform root)
        {
            crosshairRoot = new GameObject("CenterCrosshair");
            crosshairRoot.transform.SetParent(root, false);
            var rt = crosshairRoot.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(24, 24);

            // Thick solid white filled dot with crisp dark outline!
            var dotObj = new GameObject("WhiteDot");
            dotObj.transform.SetParent(crosshairRoot.transform, false);
            var dotImg = dotObj.AddComponent<Image>();
            dotImg.sprite = spCrosshairDot;
            dotImg.color = Color.white;
            dotImg.raycastTarget = false;
            crosshairDotRt = dotImg.rectTransform;
            crosshairDotRt.anchorMin = crosshairDotRt.anchorMax = crosshairDotRt.pivot = new Vector2(0.5f, 0.5f);
            crosshairDotRt.anchoredPosition = Vector2.zero;
            crosshairDotRt.sizeDelta = new Vector2(9f, 9f);

            // Clean dark rounded [E] TOPLA pill right below the center dot with comfortable breathing height!
            ballPromptRoot = CreateSlicedPanel(root, "BallPickupPrompt", spCardDark,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -58f), new Vector2(154f, 52f));
            ballPromptRt = ballPromptRoot.GetComponent<RectTransform>();
            ballPromptRoot.GetComponent<Image>().raycastTarget = false;

            var keyCap = CreateSlicedPanel(ballPromptRoot.transform, "KeyCap", spKeycap,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(10f, 0f), new Vector2(34f, 34f));
            keyCap.GetComponent<Image>().raycastTarget = false;

            ballPromptKeyText = CreateStyledText(keyCap.transform, "Key", "E", 19, true, TextAnchor.MiddleCenter, Color.white, false);
            Stretch(ballPromptKeyText.rectTransform, Vector2.zero, Vector2.zero);

            ballPromptLabelText = CreateStyledText(ballPromptRoot.transform, "Label", "TOPLA", 20, true, TextAnchor.MiddleLeft, Color.white);
            SetRect(ballPromptLabelText.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ballPromptLabelText.rectTransform.offsetMin = new Vector2(54f, 0f);
            ballPromptLabelText.rectTransform.offsetMax = new Vector2(-12f, 0f);

            ballPromptRoot.SetActive(false);

            // Build 5 pooled rolling "+1 [golfball]" floating rows directly ABOVE Bottom-Right Toplama Kapasitesi!
            Sprite ballSp = LoadIcon("UI/Icons/icon_golfball");
            for (int i = 0; i < MaxPickupFeedRows; i++)
            {
                var rowObj = new GameObject("PickupFeedRow_" + i);
                rowObj.transform.SetParent(root, false);
                var rRt = rowObj.AddComponent<RectTransform>();
                rRt.anchorMin = rRt.anchorMax = new Vector2(1f, 0f);
                rRt.pivot = new Vector2(0.5f, 0.5f);
                rRt.anchoredPosition = new Vector2(PickupFeedBaseX, PickupFeedBaseY);
                rRt.sizeDelta = new Vector2(124f, 38f);

                var cg = rowObj.AddComponent<CanvasGroup>();
                cg.blocksRaycasts = false;
                cg.interactable = false;

                var plusTxt = CreateStyledText(rowObj.transform, "Plus", "+1", 31, true, TextAnchor.MiddleRight, Color.white, true);
                SetRect(plusTxt.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0f, 0f), new Vector2(64f, 38f));
                var ol = plusTxt.gameObject.AddComponent<Outline>();
                ol.effectColor = new Color(0.04f, 0.06f, 0.09f, 0.86f);
                ol.effectDistance = new Vector2(1.8f, -1.8f);

                var iconImg = CreateIconImage(rowObj.transform, "Ball", ballSp,
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                    new Vector2(70f, 0f), new Vector2(34f, 34f), Color.white);

                rowObj.SetActive(false);
                pickupFeedPool[i] = new PickupFeedSlot
                {
                    Root = rowObj,
                    Rt = rRt,
                    Group = cg,
                    PlusText = plusTxt,
                    BallIcon = iconImg,
                    InUse = false
                };
            }
        }

        public void ShowBallPickupFeed(int addedCount, bool hasBonus = false)
        {
            if (addedCount <= 0) return;

            // For 1..3 balls collected, push crisp individual "+1 ⚪" entries; for larger simultaneous sweeps push "+N ⚪"
            int pushCount = addedCount <= 3 ? addedCount : 1;
            int labelPerPush = addedCount <= 3 ? 1 : addedCount;

            for (int k = 0; k < pushCount; k++)
            {
                // Enforce strict maximum of 5 stacked rows: remove oldest at bottom immediately!
                if (activePickupFeed.Count >= MaxPickupFeedRows)
                {
                    var oldest = activePickupFeed[0];
                    activePickupFeed.RemoveAt(0);
                    oldest.InUse = false;
                    if (oldest.Root != null) oldest.Root.SetActive(false);
                }

                PickupFeedSlot slot = null;
                for (int i = 0; i < pickupFeedPool.Length; i++)
                {
                    if (pickupFeedPool[i] != null && !pickupFeedPool[i].InUse)
                    {
                        slot = pickupFeedPool[i];
                        break;
                    }
                }
                if (slot == null) return;

                // Newest item spawns one step ABOVE existing rows!
                float spawnY = PickupFeedBaseY + activePickupFeed.Count * PickupFeedRowSpacing;
                slot.InUse = true;
                slot.Age = 0f;
                slot.CurrentY = spawnY - 8f;
                slot.PlusText.text = $"+{labelPerPush}";
                slot.PlusText.color = (hasBonus && k == pushCount - 1) ? new Color(1.0f, 0.88f, 0.28f, 1f) : Color.white;
                slot.Group.alpha = 1f;
                slot.Rt.anchoredPosition = new Vector2(PickupFeedBaseX, slot.CurrentY);
                slot.Rt.localScale = new Vector3(0.70f, 0.70f, 1f);
                slot.Root.SetActive(true);
                activePickupFeed.Add(slot);
            }
        }

        private void UpdatePickupFeed(float dt, bool allowVisible)
        {
            if (activePickupFeed.Count == 0) return;

            // Remove expired rows first
            for (int i = activePickupFeed.Count - 1; i >= 0; i--)
            {
                var s = activePickupFeed[i];
                s.Age += dt;
                if (s.Age >= PickupFeedLifetime || !allowVisible)
                {
                    s.InUse = false;
                    if (s.Root != null) s.Root.SetActive(false);
                    activePickupFeed.RemoveAt(i);
                }
            }

            int count = activePickupFeed.Count;
            float smooth = 1f - Mathf.Exp(-18f * dt);

            // Stack upward above Toplama Kapasitesi: index 0 (oldest) at bottom, newest ALWAYS one step higher (+32px each)!
            for (int i = 0; i < count; i++)
            {
                var s = activePickupFeed[i];
                float targetY = PickupFeedBaseY + i * PickupFeedRowSpacing;

                // Smooth fade-out near end of short lifetime
                if (s.Age > PickupFeedFadeStart)
                {
                    float fadeT = Mathf.Clamp01((s.Age - PickupFeedFadeStart) / (PickupFeedLifetime - PickupFeedFadeStart));
                    s.Group.alpha = 1f - fadeT * fadeT;
                }
                else
                {
                    s.Group.alpha = 1f;
                }

                s.CurrentY = Mathf.Lerp(s.CurrentY, targetY, smooth);
                s.Rt.anchoredPosition = new Vector2(PickupFeedBaseX, s.CurrentY);

                // Snappy pop-in scale punch over first 0.13s
                float sc = 1f;
                if (s.Age < 0.06f)
                {
                    sc = Mathf.Lerp(0.70f, 1.15f, s.Age / 0.06f);
                }
                else if (s.Age < 0.13f)
                {
                    sc = Mathf.Lerp(1.15f, 1.00f, (s.Age - 0.06f) / 0.07f);
                }
                s.Rt.localScale = new Vector3(sc, sc, 1f);
            }
        }

        public void SetBallPickupPrompt(bool visible, string keyLabel = "E", string actionLabel = "TOPLA", bool warnTint = false)
        {
            bool shopOpen = GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen;
            bool show = visible && !shopOpen && !IsQuestsOpen;
            ballPromptActive = show && !warnTint;

            if (ballPromptRoot == null) return;
            if (ballPromptRoot.activeSelf != show) ballPromptRoot.SetActive(show);
            if (!show) return;

            if (ballPromptKeyText != null) ballPromptKeyText.text = keyLabel;
            if (ballPromptLabelText != null)
            {
                ballPromptLabelText.text = actionLabel;
                ballPromptLabelText.color = warnTint ? new Color(1f, 0.82f, 0.34f, 1f) : Color.white;
            }
            if (ballPromptRt != null)
            {
                float w = Mathf.Clamp(72f + actionLabel.Length * 14.5f, 150f, 380f);
                ballPromptRt.sizeDelta = new Vector2(w, 52f);
            }
        }

        // ---------------------------------------------------------------------
        // 1. TOP-LEFT: TAKIM (4/6) SCOREBOARD CARD
        // ---------------------------------------------------------------------
        private void BuildTopLeftTeamPanel(Transform root)
        {
            var panel = CreateSlicedPanel(root, "TeamPanel", spCardDark,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(22, -18), new Vector2(376, 296));

            // Header bar ("👥 Takım (4/6)")
            var header = CreateSlicedPanel(panel.transform, "Header", spHeaderDark,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -3), new Vector2(-6, 48));

            CreateIconImage(header.transform, "TeamIcon", LoadIcon("UI/Icons/icon_team"),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(16, 0), new Vector2(32, 32), Color.white);

            var hdrTxt = CreateStyledText(header.transform, "TeamTitle", "Takım (4/6)", 24, true, TextAnchor.MiddleLeft, Color.white);
            SetRect(hdrTxt.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            hdrTxt.rectTransform.offsetMin = new Vector2(58, 0);
            hdrTxt.rectTransform.offsetMax = new Vector2(-14, 0);

            // 4 Member Rows matching screenshot (Samet 👑, Burak, Mert, Zeynep)
            var defs = new (string name, string avatar, Color barColor, bool isLocal, int baseScore)[]
            {
                ("Samet",  "UI/Icons/icon_avatar_0", new Color(0.96f, 0.80f, 0.20f, 1f), true,  0),
                ("Burak",  "UI/Icons/icon_avatar_1", new Color(0.24f, 0.78f, 0.74f, 1f), false, 0),
                ("Mert",   "UI/Icons/icon_avatar_2", new Color(0.28f, 0.82f, 0.42f, 1f), false, 0),
                ("Zeynep", "UI/Icons/icon_avatar_3", new Color(0.84f, 0.30f, 0.58f, 1f), false, 0),
            };

            float startY = -62f;
            float rowStep = 56f;
            for (int i = 0; i < defs.Length; i++)
            {
                var d = defs[i];
                var row = new GameObject("Row_" + d.name);
                row.transform.SetParent(panel.transform, false);
                var rRt = row.AddComponent<RectTransform>();
                rRt.anchorMin = new Vector2(0, 1); rRt.anchorMax = new Vector2(1, 1); rRt.pivot = new Vector2(0.5f, 1);
                rRt.anchoredPosition = new Vector2(0, startY - i * rowStep);
                rRt.sizeDelta = new Vector2(-26, 50);

                // Circular avatar portrait
                CreateIconImage(row.transform, "Avatar", LoadIcon(d.avatar),
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                    new Vector2(2, 0), new Vector2(44, 44), Color.white);

                // Player Name
                var nameTxt = CreateStyledText(row.transform, "Name", d.name, 21, true, TextAnchor.UpperLeft, Color.white);
                SetRect(nameTxt.rectTransform, new Vector2(0, 1), new Vector2(0.65f, 1), new Vector2(0, 1), new Vector2(56, -2), new Vector2(0, 30));

                // Golden Leader Crown next to Samet
                if (d.isLocal)
                {
                    CreateIconImage(row.transform, "Crown", LoadIcon("UI/Icons/icon_crown"),
                        new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                        new Vector2(130, -3), new Vector2(24, 24), Color.white);
                }

                // Right-aligned Score
                var scoreTxt = CreateStyledText(row.transform, "Score", "0", 21, true, TextAnchor.UpperRight, new Color(0.95f, 0.97f, 1f, 1f));
                SetRect(scoreTxt.rectTransform, new Vector2(0.55f, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-2, -2), new Vector2(0, 30));

                // Colored Progress Bar beneath name & score
                var track = CreateSlicedPanel(row.transform, "BarTrack", spBarTrack,
                    new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0),
                    new Vector2(56, 5), new Vector2(-58, 8));
                track.GetComponent<RectTransform>().offsetMax = new Vector2(-2, 13);
                track.GetComponent<RectTransform>().offsetMin = new Vector2(56, 5);

                var fillObj = new GameObject("Fill");
                fillObj.transform.SetParent(track.transform, false);
                var fillImg = fillObj.AddComponent<Image>();
                fillImg.sprite = spBarFill;
                fillImg.type = Image.Type.Filled;
                fillImg.fillMethod = Image.FillMethod.Horizontal;
                fillImg.fillAmount = d.isLocal ? 0.14f : 0.08f;
                fillImg.color = d.barColor;
                fillImg.raycastTarget = false;
                Stretch(fillImg.rectTransform, Vector2.zero, Vector2.zero);

                teamRows.Add(new TeamRowUI
                {
                    Name = d.name,
                    BaseScore = d.baseScore,
                    ScoreText = scoreTxt,
                    BarFill = fillImg,
                    IsLocalPlayer = d.isLocal
                });
            }
        }

        // ---------------------------------------------------------------------
        // 2. TOP-CENTER: GLOBAL GOLF BALL COUNTER PILL (0 / 100,000)
        // ---------------------------------------------------------------------
        private void BuildTopCenterGoalPill(Transform root)
        {
            var pill = CreateSlicedPanel(root, "GlobalGoalPill", spPillDark,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -16), new Vector2(536, 84));

            // Overlapping Glossy 3D Dimpled Golf Ball on Left Edge
            CreateIconImage(pill.transform, "HeroGolfBall", LoadIcon("UI/Icons/icon_golfball"),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(32, 2), new Vector2(92, 92), Color.white);

            // Bold Golden + White Counter Text
            globalBallsText = CreateStyledText(pill.transform, "GoalText",
                "<color=#F6CA2E>0</color> <color=#FFFFFF>/ 10.000</color>",
                40, true, TextAnchor.MiddleCenter, Color.white);
            globalBallsText.supportRichText = true;
            SetRect(globalBallsText.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            globalBallsText.rectTransform.offsetMin = new Vector2(86, 10);
            globalBallsText.rectTransform.offsetMax = new Vector2(-22, -2);

            // Bottom Lip Green Progress Bar (matching screenshot's vibrant green bar!)
            var barTrack = CreateSlicedPanel(pill.transform, "GoalBarTrack", spBarTrack,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                Vector2.zero, Vector2.zero);
            var btRt = barTrack.GetComponent<RectTransform>();
            btRt.offsetMin = new Vector2(82, 6);
            btRt.offsetMax = new Vector2(-30, 15);

            var fillObj = new GameObject("GoalFill");
            fillObj.transform.SetParent(barTrack.transform, false);
            globalProgressFill = fillObj.AddComponent<Image>();
            globalProgressFill.sprite = spBarFill;
            globalProgressFill.type = Image.Type.Filled;
            globalProgressFill.fillMethod = Image.FillMethod.Horizontal;
            globalProgressFill.fillAmount = 0.04f;
            globalProgressFill.color = new Color(0.32f, 0.88f, 0.25f, 1f);
            globalProgressFill.raycastTarget = false;
            Stretch(globalProgressFill.rectTransform, Vector2.zero, Vector2.zero);
        }

        // ---------------------------------------------------------------------
        // 3. TOP-RIGHT: COINS PILL + [M] MAĞAZA + [Tab] GÖREVLER
        // ---------------------------------------------------------------------
        private void BuildTopRightCoinsAndActions(Transform root)
        {
            // Coin Pill
            var coinPill = CreateSlicedPanel(root, "TopRightCoins", spPillDark,
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(-22, -16), new Vector2(292, 70));

            CreateIconImage(coinPill.transform, "CoinIcon", LoadIcon("UI/Icons/icon_coin"),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(12, 0), new Vector2(56, 56), Color.white);

            topCoinsText = CreateStyledText(coinPill.transform, "CoinAmount", "1,500", 35, true, TextAnchor.MiddleRight, Color.white);
            SetRect(topCoinsText.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            topCoinsText.rectTransform.offsetMin = new Vector2(76, 0);
            topCoinsText.rectTransform.offsetMax = new Vector2(-24, 0);

            // [M] 🛒 Mağaza Shortcut Pill Button
            CreateActionShortcutPill(root, "ShortcutShop", new Vector2(-22, -98), "M", 44f,
                "UI/Icons/icon_cart", "Mağaza", () =>
                {
                    if (IsQuestsOpen) SetQuestsOpen(false);
                    GolfShopUI.Instance?.ToggleShop();
                });

            // [Tab] 📋 Görevler Shortcut Pill Button
            CreateActionShortcutPill(root, "ShortcutQuests", new Vector2(-22, -164), "Tab", 60f,
                "UI/Icons/icon_tasks", "Görevler", () =>
                {
                    if (GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen) GolfShopUI.Instance.SetShopOpen(false);
                    SetQuestsOpen(!IsQuestsOpen);
                });
        }

        private void CreateActionShortcutPill(Transform root, string name, Vector2 pos, string keyLabel, float keyWidth,
            string iconPath, string label, UnityEngine.Events.UnityAction onClick)
        {
            var pill = CreateSlicedPanel(root, name, spCardDark,
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1),
                pos, new Vector2(268, 56));

            var btn = pill.AddComponent<Button>();
            btn.targetGraphic = pill.GetComponent<Image>();
            btn.onClick.AddListener(onClick);

            // Keycap badge ([M] or [Tab])
            var cap = CreateSlicedPanel(pill.transform, "Keycap", spKeycap,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(12, 0), new Vector2(keyWidth, 36));
            var capTxt = CreateStyledText(cap.transform, "KeyTxt", keyLabel, 20, true, TextAnchor.MiddleCenter, Color.white);
            Stretch(capTxt.rectTransform, Vector2.zero, Vector2.zero);

            // Crisp icon
            CreateIconImage(pill.transform, "Glyph", LoadIcon(iconPath),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(22 + keyWidth, 0), new Vector2(30, 30), Color.white);

            // Label
            var lbl = CreateStyledText(pill.transform, "Label", label, 23, true, TextAnchor.MiddleLeft, Color.white);
            SetRect(lbl.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            lbl.rectTransform.offsetMin = new Vector2(60 + keyWidth, 0);
            lbl.rectTransform.offsetMax = new Vector2(-12, 0);
        }

        // ---------------------------------------------------------------------
        // 4. BOTTOM-LEFT: STAMINA / FATIGUE CIRCLE (Shift keycap removed!)
        // ---------------------------------------------------------------------
        private void BuildBottomLeftSprintWidget(Transform root)
        {
            var holder = new GameObject("BottomLeftSprint");
            sprintWidgetRoot = holder;
            holder.transform.SetParent(root, false);
            var hRt = holder.AddComponent<RectTransform>();
            hRt.anchorMin = hRt.anchorMax = hRt.pivot = new Vector2(0, 0);
            hRt.anchoredPosition = new Vector2(26, 24);
            hRt.sizeDelta = new Vector2(120, 108);

            // Circular dark running badge
            var circleObj = new GameObject("SprintCircle");
            circleObj.transform.SetParent(holder.transform, false);
            sprintCircleImg = circleObj.AddComponent<Image>();
            sprintCircleImg.sprite = spCircleDark;
            sprintCircleImg.raycastTarget = false;
            var cRt = sprintCircleImg.rectTransform;
            cRt.anchorMin = cRt.anchorMax = cRt.pivot = new Vector2(0, 0);
            cRt.anchoredPosition = new Vector2(0, 0);
            cRt.sizeDelta = new Vector2(82, 82);

            // Live 360-degree stamina ring around the circle border
            var ringObj = new GameObject("StaminaRing");
            ringObj.transform.SetParent(circleObj.transform, false);
            staminaRingFill = ringObj.AddComponent<Image>();
            staminaRingFill.sprite = spStaminaRing;
            staminaRingFill.type = Image.Type.Filled;
            staminaRingFill.fillMethod = Image.FillMethod.Radial360;
            staminaRingFill.fillOrigin = (int)Image.Origin360.Top;
            staminaRingFill.fillClockwise = true;
            staminaRingFill.fillAmount = 1f;
            staminaRingFill.color = new Color(0.38f, 0.92f, 0.42f, 0.90f);
            staminaRingFill.raycastTarget = false;
            Stretch(staminaRingFill.rectTransform, new Vector2(-4, -4), new Vector2(4, 4));

            sprintGlyphImg = CreateIconImage(circleObj.transform, "SprintGlyph", LoadIcon("UI/Icons/icon_sprint"),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(44, 44), Color.white);

            // Subtle "YORGUN" status tag shown ONLY while character is exhausted
            fatiguedLabelText = CreateStyledText(holder.transform, "FatiguedTag", "YORGUN", 17, true, TextAnchor.MiddleCenter, new Color(1.0f, 0.44f, 0.34f, 1f));
            var fRt = fatiguedLabelText.rectTransform;
            fRt.anchorMin = fRt.anchorMax = fRt.pivot = new Vector2(0, 0);
            fRt.anchoredPosition = new Vector2(0, 86);
            fRt.sizeDelta = new Vector2(82, 22);
            fatiguedLabelText.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------------
        // 4B. BOTTOM-LEFT: GOLF CART SPEED & 6-SEGMENT FUEL HUD (NO BACKGROUND BOX!)
        // ---------------------------------------------------------------------
        private void BuildBottomLeftCartWidget(Transform root)
        {
            cartHudRoot = new GameObject("BottomLeftCartHud");
            cartHudRoot.transform.SetParent(root, false);
            var hRt = cartHudRoot.AddComponent<RectTransform>();
            hRt.anchorMin = hRt.anchorMax = hRt.pivot = new Vector2(0, 0);
            hRt.anchoredPosition = new Vector2(30f, 24f);
            hRt.sizeDelta = new Vector2(254f, 122f);

            // Geometry constants: Pump icon at x=0..30, 6 slanted segments fuse seamlessly at x=38..247 -> centerX = 142.5
            const float barStartX = 38f;
            const float segW = 42f;
            const float segH = 22f;
            const float segStepX = 33.4f;
            const float barTotalW = segStepX * (FuelSegmentCount - 1) + segW;
            const float barCenterX = barStartX + barTotalW * 0.5f;

            // 1) Large shadowed Speed Number + small "km/h" with clean breathing space above the 6-segment fuel bar
            var speedRow = new GameObject("SpeedRow");
            speedRow.transform.SetParent(cartHudRoot.transform, false);
            var sRt = speedRow.AddComponent<RectTransform>();
            sRt.anchorMin = sRt.anchorMax = new Vector2(0, 0);
            sRt.pivot = new Vector2(0.5f, 0f);
            sRt.anchoredPosition = new Vector2(barCenterX, 44f);
            sRt.sizeDelta = new Vector2(barTotalW + 24f, 74f);

            var hlg = speedRow.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.LowerCenter;
            hlg.spacing = 6f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            cartSpeedText = CreateStyledText(speedRow.transform, "SpeedValue", "0", 64, true, TextAnchor.LowerCenter, Color.white, true);
            cartSpeedText.rectTransform.sizeDelta = new Vector2(0f, 74f);
            var spdOutline = cartSpeedText.gameObject.AddComponent<Outline>();
            spdOutline.effectColor = new Color(0.05f, 0.08f, 0.04f, 0.68f);
            spdOutline.effectDistance = new Vector2(1.8f, -1.8f);
            var spdShadow = cartSpeedText.GetComponent<Shadow>();
            if (spdShadow != null)
            {
                spdShadow.effectColor = new Color(0f, 0f, 0f, 0.55f);
                spdShadow.effectDistance = new Vector2(2.2f, -2.6f);
            }

            var unitText = CreateStyledText(speedRow.transform, "SpeedUnit", "km/h", 18, true, TextAnchor.MiddleLeft, new Color(0.96f, 0.98f, 0.96f, 0.96f), true);
            unitText.rectTransform.sizeDelta = new Vector2(0f, 34f);
            var unitOutline = unitText.gameObject.AddComponent<Outline>();
            unitOutline.effectColor = new Color(0.05f, 0.08f, 0.04f, 0.52f);
            unitOutline.effectDistance = new Vector2(1.0f, -1.0f);

            // 2) Red Fuel Pump Icon on the left of the 6-segment bar
            cartFuelPumpImg = CreateIconImage(cartHudRoot.transform, "FuelPumpIcon", LoadIcon("UI/Icons/icon_fuel"),
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(0f, 0f), new Vector2(30f, 30f), Color.white);
            var pumpShadow = cartFuelPumpImg.gameObject.AddComponent<Shadow>();
            pumpShadow.effectColor = new Color(0f, 0f, 0f, 0.42f);
            pumpShadow.effectDistance = new Vector2(1.2f, -1.5f);

            // 3) 6 Slanted Parallelogram Fuel Bar Segments
            for (int i = 0; i < FuelSegmentCount; i++)
            {
                Sprite fillSp   = (i == 0) ? spFuelFillL   : (i == FuelSegmentCount - 1 ? spFuelFillR   : spFuelFillM);
                Sprite borderSp = (i == 0) ? spFuelBorderL : (i == FuelSegmentCount - 1 ? spFuelBorderR : spFuelBorderM);
                Vector2 segPos  = new Vector2(barStartX + i * segStepX, 4f);
                Vector2 segSize = new Vector2(segW, segH);

                var segObj = new GameObject("FuelSeg_" + (i + 1));
                segObj.transform.SetParent(cartHudRoot.transform, false);
                var fillImg = segObj.AddComponent<Image>();
                fillImg.sprite = fillSp;
                fillImg.color = new Color(0.14f, 0.90f, 0.36f, 1f);
                fillImg.raycastTarget = false;
                SetRect(fillImg.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), segPos, segSize);
                cartFuelSegFills[i] = fillImg;

                var borderObj = new GameObject("Border");
                borderObj.transform.SetParent(segObj.transform, false);
                var borderImg = borderObj.AddComponent<Image>();
                borderImg.sprite = borderSp;
                borderImg.color = new Color(0.08f, 0.36f, 0.13f, 0.92f);
                borderImg.raycastTarget = false;
                Stretch(borderImg.rectTransform, Vector2.zero, Vector2.zero);
                cartFuelSegBorders[i] = borderImg;
            }

            // Hidden by default; enabled ONLY while driving the Golf Cart!
            cartHudRoot.SetActive(false);
        }

        // ---------------------------------------------------------------------
        // 5. BOTTOM-CENTER: 3-SLOT HOTBAR ([1], [2], [3 🔒]) — Compact Sleek Sizing
        // ---------------------------------------------------------------------
        private void BuildBottomCenterHotbar(Transform root)
        {
            var bar = new GameObject("BottomHotbar");
            bar.transform.SetParent(root, false);
            var bRt = bar.AddComponent<RectTransform>();
            bRt.anchorMin = bRt.anchorMax = bRt.pivot = new Vector2(0.5f, 0);
            bRt.anchoredPosition = new Vector2(0, 18);
            bRt.sizeDelta = new Vector2(360, 118);

            float slotSize = 106f;
            float spacing = 14f;
            float totalW = slotSize * 3f + spacing * 2f;
            float startX = -totalW * 0.5f + slotSize * 0.5f;

            for (int i = 0; i < PlayerWallet.MaxSlots; i++)
            {
                int slotIdx = i;
                Vector2 basePos = new Vector2(startX + i * (slotSize + spacing), 0f);

                var slotObj = CreateSlicedPanel(bar.transform, "HotbarSlot_" + (i + 1), spSlotNormal,
                    new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                    basePos, new Vector2(slotSize, slotSize));

                var btn = slotObj.AddComponent<Button>();
                btn.targetGraphic = slotObj.GetComponent<Image>();
                btn.onClick.AddListener(() => OnSlotClicked(slotIdx));

                // Center Tool Icon
                var toolIcon = CreateIconImage(slotObj.transform, "ToolIcon", null,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(2, -2), new Vector2(84, 84), Color.white);
                toolIcon.preserveAspect = true;

                // Center Padlock Icon (for locked Slot 3!)
                var lockIcon = CreateIconImage(slotObj.transform, "LockIcon", LoadIcon("UI/Icons/icon_lock"),
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0, 5), new Vector2(42, 42), new Color(0.56f, 0.60f, 0.66f, 0.85f));

                // Subtle small gold price tag underneath lock so player knows Slot 3 unlocks with in-game coins!
                var lockPriceTxt = CreateStyledText(slotObj.transform, "LockPrice",
                    $"{PlayerWallet.Slot3UnlockPrice}", 14, true, TextAnchor.LowerCenter, new Color(0.96f, 0.80f, 0.28f, 0.90f));
                SetRect(lockPriceTxt.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                    new Vector2(0, 7), new Vector2(0, 20));

                // Crisp White Corner Number Badge ([1], [2], [3])
                var numBadge = CreateSlicedPanel(slotObj.transform, "NumBadge", spKeycapWhite,
                    new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                    new Vector2(6, -6), new Vector2(26, 26));
                var numTxt = CreateStyledText(numBadge.transform, "Num", (i + 1).ToString(), 16, true, TextAnchor.MiddleCenter, new Color(0.10f, 0.13f, 0.18f, 1f), false);
                Stretch(numTxt.rectTransform, Vector2.zero, Vector2.zero);

                slotUis[i] = new HotbarSlotUI
                {
                    Root = slotObj.GetComponent<RectTransform>(),
                    FrameBg = slotObj.GetComponent<Image>(),
                    ToolIcon = toolIcon,
                    LockIcon = lockIcon,
                    LockPriceText = lockPriceTxt,
                    BasePos = basePos
                };
            }
        }

        private void OnSlotClicked(int slotIdx)
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            if (!wallet.IsSlotUnlocked(slotIdx))
            {
                slot3ShakeTimer = 0.35f;
                // Open shop directly to unlock Slot 3!
                GolfShopUI.Instance?.SetShopOpen(true);
                return;
            }
            wallet.SelectSlot(slotIdx);
        }

        // ---------------------------------------------------------------------
        // 6. BOTTOM-RIGHT: TOPLAMA KAPASİTESİ CARD — Compact Balanced Sizing
        // ---------------------------------------------------------------------
        private void BuildBottomRightCapacityCard(Transform root)
        {
            var card = CreateSlicedPanel(root, "BottomRightCapacity", spCardDark,
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-22, 18), new Vector2(326, 92));

            // 3-Ball Pyramid Icon on Left
            CreateIconImage(card.transform, "BallsStackIcon", LoadIcon("UI/Icons/icon_balls_stack"),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(16, 0), new Vector2(68, 68), Color.white);

            // Title "Toplama Kapasitesi"
            var lbl = CreateStyledText(card.transform, "CapLabel", "Toplama Kapasitesi", 18, true, TextAnchor.UpperLeft, new Color(0.90f, 0.94f, 0.98f, 1f));
            SetRect(lbl.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(96, -11), new Vector2(-108, 25));

            // Bold Golden Capacity Value ("10 / Sefer" or live "4 / 10")
            capacityValueText = CreateStyledText(card.transform, "CapValue",
                "<color=#F6CA2E>5</color> <size=22><color=#E8EEF5>/ Sefer</color></size>",
                34, true, TextAnchor.LowerLeft, Color.white);
            capacityValueText.supportRichText = true;
            SetRect(capacityValueText.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(96, 10), new Vector2(-108, 44));
        }

        // ---------------------------------------------------------------------
        // 6B. MIDDLE-RIGHT: FLOATING CONTEXT-SENSITIVE CONTROLS GUIDE (NO BOX, [H] TOGGLE!)
        // ---------------------------------------------------------------------
        private void BuildMiddleRightControlsGuide(Transform root)
        {
            // Transparent floating container anchored right-middle (ZERO outer background box!)
            controlsGuidePanel = new GameObject("ControlsGuideFloating");
            controlsGuidePanel.transform.SetParent(root, false);
            controlsGuideRt = controlsGuidePanel.AddComponent<RectTransform>();
            controlsGuideRt.anchorMin = controlsGuideRt.anchorMax = new Vector2(1f, 0.5f);
            controlsGuideRt.pivot = new Vector2(1f, 0.5f);
            controlsGuideRt.anchoredPosition = new Vector2(-24f, 14f);
            controlsGuideRt.sizeDelta = new Vector2(280f, 340f);

            const float rowStep = 42f;
            Color goldKeyCol = new Color(0.97f, 0.84f, 0.27f, 1f);

            for (int i = 0; i < MaxControlGuideRows; i++)
            {
                var rowObj = new GameObject("CtrlRow_" + i);
                rowObj.transform.SetParent(controlsGuidePanel.transform, false);
                var rRt = rowObj.AddComponent<RectTransform>();
                rRt.anchorMin = rRt.anchorMax = new Vector2(1f, 1f);
                rRt.pivot = new Vector2(1f, 1f);
                rRt.anchoredPosition = new Vector2(0f, -i * rowStep);
                rRt.sizeDelta = new Vector2(280f, 38f);

                // Right-aligned dark translucent keycap pill with crisp light border & golden key text
                var keyBox = CreateSlicedPanel(rowObj.transform, "KeyBox", spCtrlKeyPill,
                    new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    Vector2.zero, new Vector2(92f, 38f));
                keyBox.GetComponent<Image>().raycastTarget = false;

                var kTxt = CreateStyledText(keyBox.transform, "Key", "W / S", 18, true, TextAnchor.MiddleCenter, goldKeyCol, false);
                Stretch(kTxt.rectTransform, new Vector2(4f, 0f), new Vector2(-4f, 0f));

                // Left-side crisp shadowed white action label (right-aligned hugging the keycap!)
                var dTxt = CreateStyledText(rowObj.transform, "Desc", "Gaz / Geri", 19, true, TextAnchor.MiddleRight, Color.white, true);
                SetRect(dTxt.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                    new Vector2(-106f, 0f), new Vector2(190f, 38f));
                var ol = dTxt.gameObject.AddComponent<Outline>();
                ol.effectColor = new Color(0.04f, 0.06f, 0.04f, 0.72f);
                ol.effectDistance = new Vector2(1.3f, -1.3f);

                controlRows[i] = new ControlRowUI
                {
                    Root = rowObj,
                    KeyText = kTxt,
                    DescText = dTxt
                };
            }

            // Bottom subtle "Gizle [ H ]" / "Tuşlar [ H ]" row flush with the right edge!
            var toggleRow = new GameObject("CtrlToggleRow");
            toggleRow.transform.SetParent(controlsGuidePanel.transform, false);
            controlsToggleRowRt = toggleRow.AddComponent<RectTransform>();
            controlsToggleRowRt.anchorMin = controlsToggleRowRt.anchorMax = new Vector2(1f, 1f);
            controlsToggleRowRt.pivot = new Vector2(1f, 1f);
            controlsToggleRowRt.anchoredPosition = new Vector2(0f, -6 * rowStep - 2f);
            controlsToggleRowRt.sizeDelta = new Vector2(160f, 34f);

            var hBox = CreateSlicedPanel(toggleRow.transform, "KeyH", spCtrlKeyPill,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                Vector2.zero, new Vector2(36f, 34f));
            var hBtn = hBox.AddComponent<Button>();
            hBtn.targetGraphic = hBox.GetComponent<Image>();
            hBtn.onClick.AddListener(ToggleControlsGuide);

            var hTxt = CreateStyledText(hBox.transform, "K", "H", 16, true, TextAnchor.MiddleCenter, goldKeyCol, false);
            Stretch(hTxt.rectTransform, Vector2.zero, Vector2.zero);

            controlsToggleLabelText = CreateStyledText(toggleRow.transform, "ToggleLbl", "Gizle", 16, true, TextAnchor.MiddleRight, new Color(0.92f, 0.95f, 0.98f, 0.88f), true);
            SetRect(controlsToggleLabelText.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-46f, 0f), new Vector2(110f, 34f));
            var tOl = controlsToggleLabelText.gameObject.AddComponent<Outline>();
            tOl.effectColor = new Color(0.04f, 0.06f, 0.04f, 0.65f);
            tOl.effectDistance = new Vector2(1.1f, -1.1f);

            ApplyControlsGuideMode(ControlGuideMode.Walk);
        }

        private void ToggleControlsGuide()
        {
            controlsGuideExpanded = !controlsGuideExpanded;
            RefreshControlsGuideLayout();
        }

        private void UpdateControlsGuide(bool shopOpen, bool questsOpen, bool isDriving)
        {
            bool show = !shopOpen && !questsOpen && controlsGuideExpanded;
            if (controlsGuidePanel != null && controlsGuidePanel.activeSelf != show)
            {
                controlsGuidePanel.SetActive(show);
            }
            if (!show) return;

            bool isSwimming = !isDriving && fpsController != null && fpsController.IsInWater;
            ControlGuideMode desired = isDriving
                ? ControlGuideMode.Cart
                : (isSwimming ? ControlGuideMode.Swim : ControlGuideMode.Walk);

            if (desired != lastControlGuideMode)
            {
                ApplyControlsGuideMode(desired);
            }
        }

        private void ApplyControlsGuideMode(ControlGuideMode mode)
        {
            lastControlGuideMode = mode;

            (string key, string desc)[] entries;
            if (mode == ControlGuideMode.Cart)
            {
                entries = new (string, string)[]
                {
                    ("W / S",    "Gaz / Geri"),
                    ("A / D",    "Direksiyon"),
                    ("Shift",    "Sport Modu"),
                    ("Space",    "El Freni"),
                    ("Orta Tık", "İşaretle"),
                    ("V",        "Kamera"),
                    ("F",        "Araçtan İn"),
                };
            }
            else if (mode == ControlGuideMode.Swim)
            {
                entries = new (string, string)[]
                {
                    ("WASD",     "Yüz"),
                    ("Shift",    "Hızlı Yüz"),
                    ("Space",    "Yukarı Çık"),
                    ("Ctrl / C", "Suya Dal"),
                    ("E",        "Topla"),
                    ("Orta Tık", "İşaretle"),
                    ("V",        "Kamera"),
                };
            }
            else
            {
                entries = new (string, string)[]
                {
                    ("WASD",     "Hareket"),
                    ("Shift",    "Koş"),
                    ("Space",    "Zıpla"),
                    ("E",        "Top Topla"),
                    ("F",        "Etkileşim"),
                    ("Sol Tık",  "Vuruş"),
                    ("Orta Tık", "İşaretle"),
                    ("X",        "Emote"),
                    ("1-3 / Z",  "Alet / Boş El"),
                    ("V",        "Kamera"),
                };
            }

            lastControlRowCount = entries.Length;
            for (int i = 0; i < MaxControlGuideRows; i++)
            {
                if (i < entries.Length)
                {
                    if (controlRows[i].KeyText != null) controlRows[i].KeyText.text = entries[i].key;
                    if (controlRows[i].DescText != null) controlRows[i].DescText.text = entries[i].desc;
                }
            }

            RefreshControlsGuideLayout();
        }

        private void RefreshControlsGuideLayout()
        {
            const float rowStep = 42f;
            for (int i = 0; i < MaxControlGuideRows; i++)
            {
                bool active = i < lastControlRowCount;
                if (controlRows[i].Root != null) controlRows[i].Root.SetActive(active);
            }

            if (controlsToggleLabelText != null)
            {
                controlsToggleLabelText.text = "Gizle";
            }

            if (controlsToggleRowRt != null)
            {
                controlsToggleRowRt.anchoredPosition = new Vector2(0f, -(lastControlRowCount * rowStep + 2f));
            }

            if (controlsGuideRt != null)
            {
                controlsGuideRt.sizeDelta = new Vector2(280f, lastControlRowCount * rowStep + 36f);
            }
        }

        // ---------------------------------------------------------------------
        // 7. [Tab] GÖREVLER MODAL
        // ---------------------------------------------------------------------
        private void BuildQuestsModal(Transform root)
        {
            questsModal = CreateSlicedPanel(root, "QuestsModal", spCardDark,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(680, 480));

            var hdr = CreateSlicedPanel(questsModal.transform, "Header", spHeaderDark,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -4), new Vector2(-8, 66));

            CreateIconImage(hdr.transform, "Icon", LoadIcon("UI/Icons/icon_tasks"),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(22, 0), new Vector2(32, 32), new Color(0.96f, 0.80f, 0.20f, 1f));

            var title = CreateStyledText(hdr.transform, "Title", "SAHA GÖREVLERİ", 26, true, TextAnchor.MiddleLeft, new Color(1f, 0.90f, 0.42f, 1f));
            SetRect(title.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            title.rectTransform.offsetMin = new Vector2(66, 0);
            title.rectTransform.offsetMax = new Vector2(-80, 0);

            var closeBtnObj = CreateSlicedPanel(hdr.transform, "CloseBtn", spKeycap,
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f),
                new Vector2(-16, 0), new Vector2(44, 40));
            closeBtnObj.GetComponent<Image>().color = new Color(0.76f, 0.22f, 0.20f, 1f);
            var closeBtn = closeBtnObj.AddComponent<Button>();
            closeBtn.targetGraphic = closeBtnObj.GetComponent<Image>();
            closeBtn.onClick.AddListener(() => SetQuestsOpen(false));
            var xTxt = CreateStyledText(closeBtnObj.transform, "X", "X", 20, true, TextAnchor.MiddleCenter, Color.white);
            Stretch(xTxt.rectTransform, Vector2.zero, Vector2.zero);

            if (PlayerWallet.Instance != null)
            {
                float startY = -88f;
                float stepY = 86f;
                for (int i = 0; i < PlayerWallet.Instance.Quests.Count; i++)
                {
                    var q = PlayerWallet.Instance.Quests[i];
                    var row = CreateSlicedPanel(questsModal.transform, "Quest_" + q.Id, spHeaderDark,
                        new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                        new Vector2(0, startY - i * stepY), new Vector2(624, 74));

                    var qTitle = CreateStyledText(row.transform, "Title", q.Title, 19, true, TextAnchor.UpperLeft, Color.white);
                    SetRect(qTitle.rectTransform, new Vector2(0, 1), new Vector2(0.68f, 1), new Vector2(0, 1), new Vector2(18, -10), new Vector2(0, 26));

                    var progTxt = CreateStyledText(row.transform, "Prog", $"0 / {q.Target}", 15, true, TextAnchor.LowerLeft, new Color(0.78f, 0.84f, 0.90f, 1f));
                    SetRect(progTxt.rectTransform, new Vector2(0, 0), new Vector2(0.28f, 0), new Vector2(0, 0), new Vector2(18, 12), new Vector2(0, 22));

                    var barTrack = CreateSlicedPanel(row.transform, "Track", spBarTrack,
                        new Vector2(0, 0), new Vector2(0.66f, 0), new Vector2(0, 0),
                        new Vector2(115, 17), new Vector2(-115, 10));
                    var fillObj = new GameObject("Fill");
                    fillObj.transform.SetParent(barTrack.transform, false);
                    var fillImg = fillObj.AddComponent<Image>();
                    fillImg.sprite = spBarFill;
                    fillImg.type = Image.Type.Filled;
                    fillImg.fillMethod = Image.FillMethod.Horizontal;
                    fillImg.color = new Color(0.32f, 0.86f, 0.36f, 1f);
                    Stretch(fillImg.rectTransform, Vector2.zero, Vector2.zero);

                    string capturedId = q.Id;
                    var claimObj = CreateSlicedPanel(row.transform, "ClaimBtn", spKeycap,
                        new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f),
                        new Vector2(-14, 0), new Vector2(168, 44));
                    var claimBtn = claimObj.AddComponent<Button>();
                    claimBtn.targetGraphic = claimObj.GetComponent<Image>();
                    claimBtn.onClick.AddListener(() => PlayerWallet.Instance?.TryClaimQuest(capturedId));
                    var claimLbl = CreateStyledText(claimObj.transform, "Lbl", $"+{q.RewardCoins} Altın", 16, true, TextAnchor.MiddleCenter, Color.white);
                    Stretch(claimLbl.rectTransform, Vector2.zero, Vector2.zero);

                    questCardUis.Add(new QuestCardUI
                    {
                        QuestId = q.Id,
                        ProgressText = progTxt,
                        BarFill = fillImg,
                        ClaimBtn = claimBtn,
                        ClaimLabel = claimLbl,
                        ClaimBg = claimObj.GetComponent<Image>()
                    });
                }
            }

            var hint = CreateStyledText(questsModal.transform, "Hint", "Kapatmak için [Tab] veya [ESC] tuşuna basın.", 16, false, TextAnchor.MiddleCenter, new Color(0.74f, 0.80f, 0.86f, 1f));
            SetRect(hint.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 14), new Vector2(0, 26));

            questsModal.SetActive(false);
        }

        // ---------------------------------------------------------------------
        // LIVE HUD DATA REFRESH
        // ---------------------------------------------------------------------
        public void RefreshAllHUD()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            // 1) Top-Right Coins
            if (topCoinsText != null)
            {
                topCoinsText.text = wallet.coins.ToString("N0");
            }

            // 2) Top-Center Global Progress Pill
            int totalGlobal = wallet.totalPlayerCollectedBalls;
            if (globalBallsText != null)
            {
                globalBallsText.text = $"<color=#F6CA2E>{totalGlobal:N0}</color> <color=#FFFFFF>/ {wallet.globalGoalBalls:N0}</color>";
            }
            if (globalProgressFill != null)
            {
                float ratio = totalGlobal / (float)Mathf.Max(1, wallet.globalGoalBalls);
                globalProgressFill.fillAmount = totalGlobal <= 0 ? 0.03f : Mathf.Clamp(ratio, 0.05f, 1f);
            }

            // 3) Top-Left Team Scoreboard
            int maxScore = Mathf.Max(10, wallet.totalPlayerCollectedBalls);
            for (int i = 0; i < teamRows.Count; i++)
            {
                var r = teamRows[i];
                int score = r.IsLocalPlayer ? wallet.totalPlayerCollectedBalls : r.BaseScore;
                if (r.ScoreText != null) r.ScoreText.text = score.ToString("N0");
                if (r.BarFill != null)
                {
                    r.BarFill.fillAmount = score <= 0
                        ? (r.IsLocalPlayer ? 0.12f : 0.06f)
                        : Mathf.Clamp(score / (float)maxScore, 0.14f, 1f);
                }
            }

            // 4) Bottom-Center 3-Slot Hotbar
            for (int i = 0; i < PlayerWallet.MaxSlots; i++)
            {
                var ui = slotUis[i];
                if (ui.Root == null) continue;

                bool unlocked = wallet.IsSlotUnlocked(i);
                bool selected = unlocked && wallet.activeSlotIndex == i;

                ui.FrameBg.sprite = !unlocked ? spSlotLocked : (selected ? spSlotSelected : spSlotNormal);
                ui.Root.anchoredPosition = ui.BasePos + (selected ? new Vector2(0f, 5f) : Vector2.zero);

                if (ui.LockIcon != null) ui.LockIcon.gameObject.SetActive(!unlocked);
                if (ui.LockPriceText != null) ui.LockPriceText.gameObject.SetActive(!unlocked);

                if (!unlocked)
                {
                    ui.ToolIcon.gameObject.SetActive(false);
                }
                else
                {
                    ToolId tid = wallet.slots[i];
                    ToolDef def = wallet.GetToolDef(tid);
                    if (def != null)
                    {
                        ui.ToolIcon.sprite = LoadIcon(def.IconResource);
                        ui.ToolIcon.gameObject.SetActive(ui.ToolIcon.sprite != null);
                        ui.ToolIcon.rectTransform.localEulerAngles = Vector3.zero;
                    }
                    else
                    {
                        ui.ToolIcon.gameObject.SetActive(false);
                    }
                }
            }

            // 5) Bottom-Right Toplama Kapasitesi Card
            if (capacityValueText != null)
            {
                int cap = wallet.GetCurrentMaxCapacity();
                int carried = wallet.carriedBalls;
                if (carried <= 0)
                {
                    capacityValueText.text = $"<color=#F6CA2E>{cap}</color> <size=22><color=#E8EEF5>/ Sefer</color></size>";
                }
                else if (carried >= cap)
                {
                    capacityValueText.text = $"<color=#52F068>{carried} / {cap}</color> <size=16><color=#FFE566>Deliğe Bırak</color></size>";
                }
                else
                {
                    capacityValueText.text = $"<color=#F6CA2E>{carried}</color> <size=23><color=#FFFFFF>/ {cap}</color></size>";
                }
            }

            // 6) Quests Modal Cards
            for (int i = 0; i < questCardUis.Count; i++)
            {
                var qUi = questCardUis[i];
                var q = wallet.Quests.Find(x => x.Id == qUi.QuestId);
                if (q == null) continue;

                qUi.ProgressText.text = $"{q.Current} / {q.Target}";
                qUi.BarFill.fillAmount = Mathf.Clamp01(q.Current / (float)Mathf.Max(1, q.Target));

                if (q.Claimed)
                {
                    qUi.ClaimLabel.text = "TAMAMLANDI";
                    qUi.ClaimBtn.interactable = false;
                    qUi.ClaimBg.color = new Color(0.24f, 0.30f, 0.34f, 1f);
                }
                else if (q.IsComplete)
                {
                    qUi.ClaimLabel.text = $"ÖDÜL AL (+{q.RewardCoins})";
                    qUi.ClaimBtn.interactable = true;
                    qUi.ClaimBg.color = new Color(0.18f, 0.66f, 0.32f, 1f);
                }
                else
                {
                    qUi.ClaimLabel.text = $"Ödül: {q.RewardCoins} Altın";
                    qUi.ClaimBtn.interactable = false;
                    qUi.ClaimBg.color = new Color(0.24f, 0.28f, 0.34f, 0.85f);
                }
            }
        }

        // ---------------------------------------------------------------------
        // PROCEDURAL ANTI-ALIASED 9-SLICE & CIRCLE SPRITE GENERATORS
        // ---------------------------------------------------------------------
        public static Sprite CreateRoundedRectSprite(int size, float radius, float borderWidth, Color fillColor, Color borderColor)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                mipMapBias = -0.35f,
                anisoLevel = 4
            };

            Color[] pixels = new Color[size * size];
            float half = size * 0.5f;
            float r = Mathf.Clamp(radius, 1f, half - 2f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) - half;
                    float py = (y + 0.5f) - half;

                    float qx = Mathf.Abs(px) - (half - r - 1f);
                    float qy = Mathf.Abs(py) - (half - r - 1f);
                    float dist = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                                 + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;

                    float outerAlpha = Mathf.Clamp01(0.5f - dist);
                    if (outerAlpha <= 0.001f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    // Subtle glossy top-to-bottom sheen inside card
                    float grad = 0.94f + 0.12f * (y / (float)(size - 1));
                    Color inner = new Color(fillColor.r * grad, fillColor.g * grad, fillColor.b * grad, fillColor.a);

                    if (borderWidth > 0.1f && borderColor.a > 0.01f)
                    {
                        float innerAlpha = Mathf.Clamp01(0.5f - (dist + borderWidth));
                        Color col = Color.Lerp(borderColor, inner, innerAlpha);
                        col.a *= outerAlpha;
                        pixels[y * size + x] = col;
                    }
                    else
                    {
                        inner.a *= outerAlpha;
                        pixels[y * size + x] = inner;
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(true, false);

            int b = Mathf.CeilToInt(radius + borderWidth + 2f);
            b = Mathf.Min(b, size / 2 - 1);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        public static Sprite CreateCircleSprite(int size, float borderWidth, Color fillColor, Color borderColor)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                mipMapBias = -0.35f,
                anisoLevel = 4
            };

            Color[] pixels = new Color[size * size];
            float half = size * 0.5f;
            float r = half - 1.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Mathf.Sqrt((x + 0.5f - half) * (x + 0.5f - half) + (y + 0.5f - half) * (y + 0.5f - half)) - r;
                    float outerA = Mathf.Clamp01(0.5f - dist);
                    if (outerA <= 0.001f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }

                    float innerA = Mathf.Clamp01(0.5f - (dist + borderWidth));
                    Color col = Color.Lerp(borderColor, fillColor, innerA);
                    col.a *= outerA;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(true, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CreateSlantedSegmentSprite(
            int width, int height, float skewPx, float cornerRadius, float borderWidth,
            bool roundLeft, bool roundRight, bool isFillOnly)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                mipMapBias = -0.35f,
                anisoLevel = 4
            };

            Color[] pixels = new Color[width * height];
            float halfW = width * 0.5f;
            float halfH = height * 0.5f;
            float hx = (width - skewPx) * 0.5f - 2.5f;
            float hy = halfH - 2.5f;
            float slantScale = Mathf.Cos(Mathf.Atan2(skewPx, height));

            for (int y = 0; y < height; y++)
            {
                float py = (y + 0.5f) - halfH;
                float ny = py / halfH; // -1 (bottom) -> +1 (top)
                float shiftX = ny * (skewPx * 0.5f);
                float vGrad = 0.88f + 0.12f * (y / (float)(height - 1));

                for (int x = 0; x < width; x++)
                {
                    float px = (x + 0.5f) - halfW;
                    float ux = px - shiftX;

                    float r = (ux < 0f) ? (roundLeft ? cornerRadius : 1.2f) : (roundRight ? cornerRadius : 1.2f);
                    float qx = Mathf.Abs(ux) - (hx - r);
                    float qy = Mathf.Abs(py) - (hy - r);
                    float dist = (Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f))
                                  + Mathf.Min(Mathf.Max(qx, qy), 0f) - r) * slantScale;

                    float outerA = Mathf.Clamp01(0.5f - dist);
                    if (outerA <= 0.001f)
                    {
                        pixels[y * width + x] = Color.clear;
                        continue;
                    }

                    float innerA = Mathf.Clamp01(0.5f - (dist + borderWidth));
                    if (isFillOnly)
                    {
                        // Subtle crisp glossy interior fill (tucks cleanly under the border ring!)
                        float fillA = Mathf.Clamp01(0.5f - (dist + borderWidth * 0.45f));
                        pixels[y * width + x] = fillA > 0.001f ? new Color(vGrad, vGrad, vGrad, fillA) : Color.clear;
                    }
                    else
                    {
                        // Crisp anti-aliased slanted frame ring only (interior stays transparent for tintable fill!)
                        float ringA = Mathf.Clamp01(outerA - innerA);
                        pixels[y * width + x] = ringA > 0.001f ? new Color(1f, 1f, 1f, ringA) : Color.clear;
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(true, false);
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        // ---------------------------------------------------------------------
        // UI BUILDER HELPERS
        // ---------------------------------------------------------------------
        private GameObject CreateSlicedPanel(Transform parent, string name, Sprite sp,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var img = obj.AddComponent<Image>();
            img.sprite = sp;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            SetRect(img.rectTransform, anchorMin, anchorMax, pivot, pos, size);
            return obj;
        }

        private Image CreateIconImage(Transform parent, string name, Sprite sp,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color tint)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var img = obj.AddComponent<Image>();
            img.sprite = sp;
            img.color = tint;
            img.preserveAspect = true;
            img.raycastTarget = false;
            SetRect(img.rectTransform, anchorMin, anchorMax, pivot, pos, size);
            return img;
        }

        private Text CreateStyledText(Transform parent, string name, string content, int fontSize, bool bold, TextAnchor align, Color color, bool withShadow = true)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var txt = obj.AddComponent<Text>();
            txt.font = bold ? uiFontBold : uiFontRegular;
            txt.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = color;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (withShadow)
            {
                var sh = obj.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.72f);
                sh.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return txt;
        }

        private static void SetRect(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = aMin;
            rt.anchorMax = aMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        private static void Stretch(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }
    }
}
