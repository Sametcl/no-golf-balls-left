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
        private Sprite spSlotNormal;
        private Sprite spSlotSelected;
        private Sprite spSlotLocked;
        private Sprite spCircleDark;
        private Sprite spCircleActive;
        private Sprite spCrosshairDot;
        private Sprite spBarTrack;
        private Sprite spBarFill;

        // Live HUD elements
        private GameObject crosshairRoot;
        private RectTransform crosshairDotRt;
        private GameObject ballPromptRoot;
        private RectTransform ballPromptRt;
        private Text ballPromptKeyText;
        private Text ballPromptLabelText;
        private bool ballPromptActive;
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

        // Sprint indicator
        private Image sprintCircleImg;
        private Image sprintGlyphImg;
        private Image shiftCapBg;
        private bool lastSprintState;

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
                    tex.filterMode = FilterMode.Bilinear;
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

            spSlotNormal    = CreateRoundedRectSprite(96, 18, 5, new Color(0.15f, 0.18f, 0.23f, 0.88f), new Color(0.68f, 0.73f, 0.80f, 0.72f));
            spSlotSelected  = CreateRoundedRectSprite(96, 18, 7, new Color(0.20f, 0.22f, 0.26f, 0.94f), rimGold);
            spSlotLocked    = CreateRoundedRectSprite(96, 18, 5, new Color(0.11f, 0.14f, 0.18f, 0.84f), new Color(0.50f, 0.54f, 0.60f, 0.58f));

            spCircleDark    = CreateCircleSprite(80, 3.5f, new Color(0.12f, 0.15f, 0.20f, 0.84f), rimSilver);
            spCircleActive  = CreateCircleSprite(80, 4.5f, new Color(0.24f, 0.20f, 0.08f, 0.94f), rimGold);
            // Thick solid white filled circle dot with crisp dark outline (exact match to reference crosshair!)
            spCrosshairDot  = CreateCircleSprite(48, 7f, Color.white, new Color(0.05f, 0.07f, 0.10f, 0.92f));
            spBarTrack      = CreateRoundedRectSprite(32, 8,  0, new Color(0.06f, 0.08f, 0.11f, 0.78f), Color.clear);
            spBarFill       = CreateRoundedRectSprite(32, 8,  0, Color.white, Color.clear);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (fpsController == null) fpsController = FindFirstObjectByType<FPSController>();

            bool shopOpen = GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen;
            bool driving = fpsController != null && fpsController.IsDriving;

            // [M] shortcut -> Open/Close Golf Shop (from anywhere while on foot!)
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
                bool showCrosshair = !shopOpen && !IsQuestsOpen;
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

            // Reactive Bottom-Left Sprint Indicator glow!
            bool sprinting = fpsController != null && fpsController.IsSprinting;
            if (sprinting != lastSprintState)
            {
                lastSprintState = sprinting;
                if (sprintCircleImg != null) sprintCircleImg.sprite = sprinting ? spCircleActive : spCircleDark;
                if (sprintGlyphImg != null) sprintGlyphImg.color = sprinting ? new Color(1f, 0.86f, 0.24f, 1f) : Color.white;
                if (shiftCapBg != null) shiftCapBg.color = sprinting ? new Color(1f, 0.88f, 0.42f, 1f) : Color.white;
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
            BuildBottomCenterHotbar(root);
            BuildBottomRightCapacityCard(root);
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
            crosshairDotRt.sizeDelta = new Vector2(13f, 13f);

            // Compact dark rounded [E] TOPLA pill right below the center dot (1-to-1 match to reference!)
            ballPromptRoot = CreateSlicedPanel(root, "BallPickupPrompt", spCardDark,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -54f), new Vector2(142f, 40f));
            ballPromptRt = ballPromptRoot.GetComponent<RectTransform>();
            ballPromptRoot.GetComponent<Image>().raycastTarget = false;

            var keyCap = CreateSlicedPanel(ballPromptRoot.transform, "KeyCap", spKeycap,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(10f, 0f), new Vector2(28f, 26f));
            keyCap.GetComponent<Image>().raycastTarget = false;

            ballPromptKeyText = CreateStyledText(keyCap.transform, "Key", "E", 16, true, TextAnchor.MiddleCenter, Color.white, false);
            Stretch(ballPromptKeyText.rectTransform, Vector2.zero, Vector2.zero);

            ballPromptLabelText = CreateStyledText(ballPromptRoot.transform, "Label", "TOPLA", 18, true, TextAnchor.MiddleLeft, Color.white);
            SetRect(ballPromptLabelText.rectTransform, new Vector2(0, 0), new Vector2(1, 1), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ballPromptLabelText.rectTransform.offsetMin = new Vector2(48f, 0f);
            ballPromptLabelText.rectTransform.offsetMax = new Vector2(-10f, 0f);

            ballPromptRoot.SetActive(false);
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
                float w = Mathf.Clamp(64f + actionLabel.Length * 13.5f, 136f, 270f);
                ballPromptRt.sizeDelta = new Vector2(w, 40f);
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
                "<color=#F6CA2E>0</color> <color=#FFFFFF>/ 100,000</color>",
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
        // 4. BOTTOM-LEFT: SPRINT INDICATOR (🏃 [Shift])
        // ---------------------------------------------------------------------
        private void BuildBottomLeftSprintWidget(Transform root)
        {
            var holder = new GameObject("BottomLeftSprint");
            holder.transform.SetParent(root, false);
            var hRt = holder.AddComponent<RectTransform>();
            hRt.anchorMin = hRt.anchorMax = hRt.pivot = new Vector2(0, 0);
            hRt.anchoredPosition = new Vector2(26, 24);
            hRt.sizeDelta = new Vector2(196, 82);

            // Circular dark running badge
            var circleObj = new GameObject("SprintCircle");
            circleObj.transform.SetParent(holder.transform, false);
            sprintCircleImg = circleObj.AddComponent<Image>();
            sprintCircleImg.sprite = spCircleDark;
            sprintCircleImg.raycastTarget = false;
            var cRt = sprintCircleImg.rectTransform;
            cRt.anchorMin = cRt.anchorMax = cRt.pivot = new Vector2(0, 0.5f);
            cRt.anchoredPosition = new Vector2(0, 0);
            cRt.sizeDelta = new Vector2(80, 80);

            sprintGlyphImg = CreateIconImage(circleObj.transform, "SprintGlyph", LoadIcon("UI/Icons/icon_sprint"),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(46, 46), Color.white);

            // [Shift] Keycap next to circle
            var cap = CreateSlicedPanel(holder.transform, "ShiftKeycap", spKeycap,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(92, 0), new Vector2(94, 44));
            shiftCapBg = cap.GetComponent<Image>();

            var capTxt = CreateStyledText(cap.transform, "ShiftTxt", "Shift", 22, true, TextAnchor.MiddleCenter, Color.white);
            Stretch(capTxt.rectTransform, Vector2.zero, Vector2.zero);
        }

        // ---------------------------------------------------------------------
        // 5. BOTTOM-CENTER: 3-SLOT HOTBAR ([1], [2], [3 🔒])
        // ---------------------------------------------------------------------
        private void BuildBottomCenterHotbar(Transform root)
        {
            var bar = new GameObject("BottomHotbar");
            bar.transform.SetParent(root, false);
            var bRt = bar.AddComponent<RectTransform>();
            bRt.anchorMin = bRt.anchorMax = bRt.pivot = new Vector2(0.5f, 0);
            bRt.anchoredPosition = new Vector2(0, 22);
            bRt.sizeDelta = new Vector2(460, 148);

            float slotSize = 136f;
            float spacing = 20f;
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
                    new Vector2(3, -3), new Vector2(114, 114), Color.white);
                toolIcon.preserveAspect = true;

                // Center Padlock Icon (for locked Slot 3!)
                var lockIcon = CreateIconImage(slotObj.transform, "LockIcon", LoadIcon("UI/Icons/icon_lock"),
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    new Vector2(0, 4), new Vector2(58, 58), new Color(0.56f, 0.60f, 0.66f, 0.85f));

                // Subtle small gold price tag underneath lock so player knows Slot 3 unlocks with in-game coins!
                var lockPriceTxt = CreateStyledText(slotObj.transform, "LockPrice",
                    $"{PlayerWallet.Slot3UnlockPrice}", 16, true, TextAnchor.LowerCenter, new Color(0.96f, 0.80f, 0.28f, 0.90f));
                SetRect(lockPriceTxt.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                    new Vector2(0, 9), new Vector2(0, 22));

                // Crisp White Corner Number Badge ([1], [2], [3]) — EXACT match to screenshot!
                var numBadge = CreateSlicedPanel(slotObj.transform, "NumBadge", spKeycapWhite,
                    new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                    new Vector2(8, -8), new Vector2(34, 34));
                var numTxt = CreateStyledText(numBadge.transform, "Num", (i + 1).ToString(), 21, true, TextAnchor.MiddleCenter, new Color(0.10f, 0.13f, 0.18f, 1f), false);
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
        // 6. BOTTOM-RIGHT: TOPLAMA KAPASİTESİ CARD
        // ---------------------------------------------------------------------
        private void BuildBottomRightCapacityCard(Transform root)
        {
            var card = CreateSlicedPanel(root, "BottomRightCapacity", spCardDark,
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-26, 22), new Vector2(396, 114));

            // 3-Ball Pyramid Icon on Left
            CreateIconImage(card.transform, "BallsStackIcon", LoadIcon("UI/Icons/icon_balls_stack"),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(20, 0), new Vector2(88, 88), Color.white);

            // Title "Toplama Kapasitesi"
            var lbl = CreateStyledText(card.transform, "CapLabel", "Toplama Kapasitesi", 21, true, TextAnchor.UpperLeft, new Color(0.90f, 0.94f, 0.98f, 1f));
            SetRect(lbl.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1), new Vector2(120, -14), new Vector2(-134, 30));

            // Bold Golden Capacity Value ("10 / Sefer" or live "4 / 10")
            capacityValueText = CreateStyledText(card.transform, "CapValue",
                "<color=#F6CA2E>5</color> <size=27><color=#E8EEF5>/ Sefer</color></size>",
                42, true, TextAnchor.LowerLeft, Color.white);
            capacityValueText.supportRichText = true;
            SetRect(capacityValueText.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(120, 12), new Vector2(-134, 56));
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
                ui.Root.anchoredPosition = ui.BasePos + (selected ? new Vector2(0f, 6f) : Vector2.zero);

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
                        // Orient Golf Club diagonally head-bottom-left (matching Slot [1] in screenshot!)
                        ui.ToolIcon.rectTransform.localEulerAngles = tid == ToolId.GolfClub
                            ? new Vector3(0f, 0f, 180f)
                            : Vector3.zero;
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
                    capacityValueText.text = $"<color=#F6CA2E>{cap}</color> <size=27><color=#E8EEF5>/ Sefer</color></size>";
                }
                else if (carried >= cap)
                {
                    capacityValueText.text = $"<color=#52F068>{carried} / {cap}</color> <size=21><color=#FFE566>[R] Teslim</color></size>";
                }
                else
                {
                    capacityValueText.text = $"<color=#F6CA2E>{carried}</color> <size=28><color=#FFFFFF>/ {cap}</color></size>";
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
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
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
            tex.Apply(false, false);

            int b = Mathf.CeilToInt(radius + borderWidth + 2f);
            b = Mathf.Min(b, size / 2 - 1);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        public static Sprite CreateCircleSprite(int size, float borderWidth, Color fillColor, Color borderColor)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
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
            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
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
