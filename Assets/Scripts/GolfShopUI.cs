using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GolfPrototype
{
    /// <summary>
    /// Konsept 2: Golf Kulübü Mağazası & Karakter Gelişim Ağacı (2-Tab Interactive Shop & Skill Tree).
    /// - Tab 1 (ALETLER & SLOTLAR): Left interactive list + Right Isometric Turf Diorama Preview, 8-segment stat bars, Buy & Slot Assign!
    /// - Tab 2 (KARAKTER YÜKSELTMELERİ): 3-Branch x 4-Tier Interactive Skill Tree + Right Skill Detail & Upgrade panel!
    /// </summary>
    public class GolfShopUI : MonoBehaviour
    {
        public static GolfShopUI Instance { get; private set; }

        public bool IsOpen { get; private set; }

        private Font uiFontBold;
        private Font uiFontRegular;
        private readonly Dictionary<string, Sprite> iconCache = new Dictionary<string, Sprite>();

        // Crisp Trilinear UI sprites matching GolfGameHUD dark-slate & golden-amber theme
        private Sprite spModalBg;
        private Sprite spHeaderBg;
        private Sprite spSubPanelBg;
        private Sprite spShowcaseBg;
        private Sprite spRowNormal;
        private Sprite spRowSelected;
        private Sprite spRowGold;
        private Sprite spNodeUnlocked;
        private Sprite spNodeSelected;
        private Sprite spNodeLocked;
        private Sprite spNodeMaxed;
        private Sprite spBtnBg;
        private Sprite spKeycapBg;
        private Sprite spPromptBg;
        private Sprite spStatBlock;
        private Sprite spRadialGlow;

        // Global prompts & notifications
        private GameObject interactPromptRoot;
        private Text interactPromptText;
        private GameObject toastRoot;
        private Text toastText;
        private float toastTimer;

        // Shop Modal root & header
        private GameObject modalDimmer;
        private GameObject shopPanel;
        private Text shopCoinsText;

        // Tabs
        private GameObject tabToolsRoot;
        private GameObject tabUpgradesRoot;
        private Image tabToolsBtnBg;
        private Image tabUpgradesBtnBg;
        private Text tabToolsBtnText;
        private Text tabUpgradesBtnText;
        private Image tabToolsBtnIcon;
        private Image tabUpgradesBtnIcon;
        private ShopCategory activeTab = ShopCategory.ToolsAndSlots;

        private FPSController fpsController;

        // --- TAB 1: WORKSHOP & DETAIL STORE ---
        private enum WorkshopEntryKind { ShopItem, StarterTool }

        private class WorkshopRowUI
        {
            public WorkshopEntryKind Kind;
            public ShopItemId ShopId;
            public ToolId ToolId;
            public Image RowBg;
            public Image IconImg;
            public Text TitleText;
            public Text SubText;
            public Button ActionPillBtn;
            public Image ActionPillBg;
            public Text ActionPillText;
        }

        private readonly List<WorkshopRowUI> workshopRows = new List<WorkshopRowUI>();
        private int selectedWorkshopIndex = 2; // Defaults to Su Kepçesi (exact match to Konsept 2 showcase!)

        // Tab 1 Right Detail Panel refs
        private Image detailPreviewIcon;
        private RectTransform detailPreviewIconRt;
        private Vector2 detailPreviewBasePos;
        private Text detailTitleText;
        private Text detailDescText;
        private readonly Text[] statLabelTexts = new Text[4];
        private readonly Image[,] statBlocks = new Image[4, 8];
        private Button detailBuyBtn;
        private Image detailBuyBtnBg;
        private Text detailBuyBtnText;
        private GameObject detailSlotRow;
        private readonly Button[] detailSlotBtns = new Button[PlayerWallet.MaxSlots];
        private readonly Image[] detailSlotBgs = new Image[PlayerWallet.MaxSlots];
        private readonly Text[] detailSlotLbls = new Text[PlayerWallet.MaxSlots];
        private GameObject detailOwnedBadge;
        private Text detailOwnedBadgeText;

        // --- TAB 2: CHARACTER SKILL TREE ---
        private class SkillNodeUI
        {
            public SkillDef Def;
            public Image FrameBg;
            public Image IconImg;
            public Image LockOverlay;
            public Text NameText;
            public Text StatusText;
            public Image ConnectorIn;
        }

        private readonly List<SkillNodeUI> skillNodes = new List<SkillNodeUI>();
        private SkillId selectedSkillId = SkillId.FatigueReduction; // Defaults to Yorulma Hızı Azaltma (exact match to Konsept 2!)
        private Text rootAthleteLevelText;

        // Tab 2 Right Skill Detail Panel refs
        private Image skillDetailIcon;
        private Text skillDetailTitle;
        private Text skillDetailLevel;
        private Text skillDetailCurrent;
        private Text skillDetailNext;
        private Text skillDetailPrereq;
        private Button skillUpgradeBtn;
        private Image skillUpgradeBtnBg;
        private Text skillUpgradeBtnText;

        // Palette constants harmonized with GolfGameHUD
        private static readonly Color ColGold         = new Color(0.96f, 0.72f, 0.14f, 1.00f);
        private static readonly Color ColGoldBright   = new Color(1.00f, 0.86f, 0.34f, 1.00f);
        private static readonly Color ColGreenBtn     = new Color(0.18f, 0.64f, 0.36f, 1.00f);
        private static readonly Color ColGreenBright  = new Color(0.36f, 0.88f, 0.52f, 1.00f);
        private static readonly Color ColSlateTab     = new Color(0.16f, 0.21f, 0.29f, 1.00f);
        private static readonly Color ColSlateMuted   = new Color(0.62f, 0.70f, 0.80f, 1.00f);
        private static readonly Color ColDarkInk      = new Color(0.08f, 0.11f, 0.16f, 1.00f);
        private static readonly Color ColStatEmpty    = new Color(0.17f, 0.22f, 0.31f, 0.95f);
        private static readonly Color ColLineLocked   = new Color(0.26f, 0.32f, 0.42f, 0.75f);
        private static readonly Color ColLineActive   = new Color(0.92f, 0.68f, 0.16f, 0.95f);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            InitFonts();
            BuildProceduralSprites();
        }

        private void BuildProceduralSprites()
        {
            spModalBg      = GolfGameHUD.CreateRoundedRectSprite(80, 18, 2.5f, new Color(0.09f, 0.12f, 0.17f, 0.97f), new Color(0.46f, 0.56f, 0.70f, 0.48f));
            spHeaderBg     = GolfGameHUD.CreateRoundedRectSprite(64, 14, 0f,   new Color(0.11f, 0.15f, 0.22f, 1.00f), Color.clear);
            spSubPanelBg   = GolfGameHUD.CreateRoundedRectSprite(64, 14, 1.5f, new Color(0.10f, 0.14f, 0.20f, 0.96f), new Color(0.34f, 0.43f, 0.56f, 0.40f));
            spShowcaseBg   = GolfGameHUD.CreateRoundedRectSprite(64, 12, 1.5f, new Color(0.13f, 0.17f, 0.25f, 0.98f), new Color(0.38f, 0.48f, 0.62f, 0.35f));

            spRowNormal    = GolfGameHUD.CreateRoundedRectSprite(64, 12, 1.5f, new Color(0.13f, 0.17f, 0.24f, 0.96f), new Color(0.36f, 0.44f, 0.56f, 0.35f));
            spRowSelected  = GolfGameHUD.CreateRoundedRectSprite(64, 12, 2.5f, new Color(0.22f, 0.19f, 0.11f, 0.98f), new Color(0.96f, 0.76f, 0.18f, 0.96f));
            spRowGold      = GolfGameHUD.CreateRoundedRectSprite(64, 12, 2.0f, new Color(0.17f, 0.15f, 0.11f, 0.96f), new Color(0.86f, 0.66f, 0.18f, 0.68f));

            spNodeUnlocked = GolfGameHUD.CreateRoundedRectSprite(64, 12, 2.2f, new Color(0.17f, 0.17f, 0.15f, 0.98f), new Color(0.88f, 0.68f, 0.18f, 0.85f));
            spNodeSelected = GolfGameHUD.CreateRoundedRectSprite(64, 12, 3.2f, new Color(0.28f, 0.22f, 0.10f, 1.00f), new Color(1.00f, 0.84f, 0.24f, 1.00f));
            spNodeLocked   = GolfGameHUD.CreateRoundedRectSprite(64, 12, 1.8f, new Color(0.12f, 0.15f, 0.21f, 0.94f), new Color(0.32f, 0.38f, 0.48f, 0.55f));
            spNodeMaxed    = GolfGameHUD.CreateRoundedRectSprite(64, 12, 2.5f, new Color(0.14f, 0.22f, 0.16f, 0.98f), new Color(0.36f, 0.88f, 0.50f, 0.95f));

            spBtnBg        = GolfGameHUD.CreateRoundedRectSprite(48, 10, 0f,   Color.white, Color.clear);
            spKeycapBg     = GolfGameHUD.CreateRoundedRectSprite(40, 7,  1.5f, new Color(0.15f, 0.19f, 0.26f, 0.96f), new Color(0.54f, 0.62f, 0.74f, 0.58f));
            spPromptBg     = GolfGameHUD.CreateRoundedRectSprite(64, 14, 2f,   new Color(0.08f, 0.13f, 0.14f, 0.92f), new Color(0.96f, 0.80f, 0.22f, 0.65f));
            spStatBlock    = GolfGameHUD.CreateRoundedRectSprite(24, 4,  0f,   Color.white, Color.clear);
            spRadialGlow   = CreateRadialGlowSprite(96);
        }

        private static Sprite CreateRadialGlowSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            Color[] px = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * 0.34f;
                    px[y * size + x] = new Color(1f, 0.82f, 0.28f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply(true, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private void InitFonts()
        {
            try
            {
                uiFontBold = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Bold", "Segoe UI Semibold", "Arial Bold" }, 24);
                uiFontRegular = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI Semibold", "Segoe UI", "Arial" }, 18);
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

        private Sprite LoadIcon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (iconCache.TryGetValue(path, out var sp)) return sp;

            sp = Resources.Load<Sprite>(path);
            if (sp == null)
            {
                var tex = Resources.Load<Texture2D>(path);
                if (tex != null)
                {
                    tex.filterMode = FilterMode.Trilinear;
                    tex.mipMapBias = -0.35f;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                }
            }
            iconCache[path] = sp;
            return sp;
        }

        private void Start()
        {
            fpsController = FindFirstObjectByType<FPSController>();
            BuildUI();

            if (PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnWalletChanged += RefreshUI;
                PlayerWallet.Instance.OnInventoryChanged += RefreshUI;
                PlayerWallet.Instance.OnShopMessage += ShowToast;
            }

            RefreshUI();
        }

        private void OnDestroy()
        {
            if (PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnWalletChanged -= RefreshUI;
                PlayerWallet.Instance.OnInventoryChanged -= RefreshUI;
                PlayerWallet.Instance.OnShopMessage -= ShowToast;
            }
        }

        private void Update()
        {
            if (toastTimer > 0f)
            {
                toastTimer -= Time.deltaTime;
                if (toastTimer <= 0f && toastRoot != null)
                {
                    toastRoot.SetActive(false);
                }
            }

            // Gentle floating levitation on the Diorama Showcase tool icon while Tab 1 is open!
            if (IsOpen && activeTab == ShopCategory.ToolsAndSlots && detailPreviewIconRt != null)
            {
                float bob = Mathf.Sin(Time.unscaledTime * 2.5f) * 5.0f;
                detailPreviewIconRt.anchoredPosition = detailPreviewBasePos + new Vector2(0f, bob);
            }
        }

        public void SetInteractPrompt(bool visible, string message)
        {
            if (interactPromptRoot == null) return;
            interactPromptRoot.SetActive(visible && !IsOpen);
            if (interactPromptText != null && !string.IsNullOrEmpty(message))
            {
                interactPromptText.text = message;
            }
        }

        public void ToggleShop() => SetShopOpen(!IsOpen);

        public void SetShopOpen(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;

            if (modalDimmer != null) modalDimmer.SetActive(IsOpen);
            if (shopPanel != null) shopPanel.SetActive(IsOpen);
            if (interactPromptRoot != null && IsOpen) interactPromptRoot.SetActive(false);

            if (IsOpen && GolfGameHUD.Instance != null && GolfGameHUD.Instance.IsQuestsOpen)
            {
                GolfGameHUD.Instance.SetQuestsOpen(false);
            }

            if (fpsController == null) fpsController = FindFirstObjectByType<FPSController>();
            if (fpsController != null)
            {
                bool anyModal = IsOpen || (GolfGameHUD.Instance != null && GolfGameHUD.Instance.IsQuestsOpen);
                fpsController.SetUiOpen(anyModal);
            }

            RefreshUI();
        }

        private void SwitchTab(ShopCategory tab)
        {
            activeTab = tab;
            if (tabToolsRoot != null) tabToolsRoot.SetActive(tab == ShopCategory.ToolsAndSlots);
            if (tabUpgradesRoot != null) tabUpgradesRoot.SetActive(tab == ShopCategory.Upgrades);

            bool isTools = tab == ShopCategory.ToolsAndSlots;
            if (tabToolsBtnBg != null)   tabToolsBtnBg.color   = isTools ? ColGold : ColSlateTab;
            if (tabToolsBtnText != null) tabToolsBtnText.color = isTools ? ColDarkInk : Color.white;
            if (tabToolsBtnIcon != null) tabToolsBtnIcon.color = isTools ? ColDarkInk : ColSlateMuted;

            if (tabUpgradesBtnBg != null)   tabUpgradesBtnBg.color   = !isTools ? ColGold : ColSlateTab;
            if (tabUpgradesBtnText != null) tabUpgradesBtnText.color = !isTools ? ColDarkInk : Color.white;
            if (tabUpgradesBtnIcon != null) tabUpgradesBtnIcon.color = !isTools ? ColDarkInk : ColSlateMuted;

            RefreshUI();
        }

        // =====================================================================
        // MASTER UI CONSTRUCTION
        // =====================================================================
        private void BuildUI()
        {
            var canvasObj = new GameObject("GolfShopCanvas");
            var canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;

            var scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObj.AddComponent<GraphicRaycaster>();

            // 1. Bottom-Center Interaction Prompt (cleanly ABOVE compact hotbar)
            interactPromptRoot = CreateSlicedPanel(canvasObj.transform, "InteractPrompt", spPromptBg,
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                new Vector2(0, 152), new Vector2(540, 52));
            interactPromptText = CreateText(interactPromptRoot.transform, "PromptText", "[F] Golf Mağazası — Mağazayı Aç", 20, true, TextAnchor.MiddleCenter, Color.white);
            Stretch(interactPromptText.rectTransform, new Vector2(14, 0), new Vector2(-14, 0));
            interactPromptRoot.SetActive(false);

            // 2. Top Toast Notification Banner
            toastRoot = CreateSlicedPanel(canvasObj.transform, "ToastBanner", spPromptBg,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -108), new Vector2(720, 48));
            toastText = CreateText(toastRoot.transform, "ToastText", "", 18, true, TextAnchor.MiddleCenter, new Color(1f, 0.94f, 0.62f));
            Stretch(toastText.rectTransform, new Vector2(16, 0), new Vector2(-16, 0));
            toastRoot.SetActive(false);

            // 3. Soft Full-Screen Backdrop Dimmer when Shop is open (clicking outside closes shop!)
            modalDimmer = new GameObject("ShopBackdropDimmer");
            modalDimmer.transform.SetParent(canvasObj.transform, false);
            var dimImg = modalDimmer.AddComponent<Image>();
            dimImg.color = new Color(0.03f, 0.05f, 0.08f, 0.52f);
            Stretch(dimImg.rectTransform, Vector2.zero, Vector2.zero);
            var dimBtn = modalDimmer.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(() => SetShopOpen(false));
            modalDimmer.SetActive(false);

            // 4. Konsept 2 Main Modal Window (1160 x 746)
            shopPanel = CreateSlicedPanel(canvasObj.transform, "GolfShopModal", spModalBg,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1160, 746));

            BuildHeader(shopPanel.transform);
            BuildTabsRow(shopPanel.transform);

            // Workspace containers (1112 x 544 interior!)
            tabToolsRoot = new GameObject("TabToolsContent");
            tabToolsRoot.transform.SetParent(shopPanel.transform, false);
            var ttRt = tabToolsRoot.AddComponent<RectTransform>();
            ttRt.anchorMin = Vector2.zero; ttRt.anchorMax = Vector2.one;
            ttRt.offsetMin = new Vector2(24, 58); ttRt.offsetMax = new Vector2(-24, -142);

            tabUpgradesRoot = new GameObject("TabUpgradesContent");
            tabUpgradesRoot.transform.SetParent(shopPanel.transform, false);
            var tuRt = tabUpgradesRoot.AddComponent<RectTransform>();
            tuRt.anchorMin = Vector2.zero; tuRt.anchorMax = Vector2.one;
            tuRt.offsetMin = new Vector2(24, 58); tuRt.offsetMax = new Vector2(-24, -142);

            BuildToolsWorkshopTab();
            BuildSkillTreeTab();
            BuildFooter(shopPanel.transform);

            SwitchTab(ShopCategory.ToolsAndSlots);
            shopPanel.SetActive(false);
        }

        private void BuildHeader(Transform parent)
        {
            var header = CreateSlicedPanel(parent, "Header", spHeaderBg,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -3), new Vector2(-6, 72));

            // Subtle hairline bottom separator
            var sep = new GameObject("HeaderSep");
            sep.transform.SetParent(header.transform, false);
            var sepImg = sep.AddComponent<Image>();
            sepImg.color = new Color(0.42f, 0.52f, 0.66f, 0.25f);
            sepImg.raycastTarget = false;
            SetRect(sepImg.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), Vector2.zero, new Vector2(0, 1.5f));

            var title = CreateText(header.transform, "Title", "GOLF KULÜBÜ MAĞAZASI", 27, true, TextAnchor.MiddleLeft, ColGoldBright);
            Stretch(title.rectTransform, new Vector2(26, 0), new Vector2(-420, 0));

            // Coin Icon + Rich Coin Readout ("1.500 Altın")
            var coinIcon = CreateIcon(header.transform, "ShopCoinIcon", LoadIcon("UI/Icons/icon_coin"),
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f),
                new Vector2(-264, 0), new Vector2(36, 36));
            coinIcon.raycastTarget = false;

            shopCoinsText = CreateText(header.transform, "ShopCoins", "1.500 <color=#E2C15A><size=21>Altın</size></color>", 26, true, TextAnchor.MiddleRight, Color.white);
            shopCoinsText.supportRichText = true;
            SetRect(shopCoinsText.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-84, 0), new Vector2(180, 42));

            var closeBtn = CreateButton(header.transform, "CloseBtn", "X", new Color(0.78f, 0.22f, 0.22f, 1f), Color.white, 20, () => SetShopOpen(false));
            SetRect(closeBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(46, 40));
        }

        private void BuildTabsRow(Transform parent)
        {
            // Tab 1: ALET & SLOTLAR
            var tab1 = CreateTabPill(parent, "TabTools", "ALETLER & SLOTLAR", "UI/Icons/icon_tab_gear",
                new Vector2(24, -86), new Vector2(262, 42), () => SwitchTab(ShopCategory.ToolsAndSlots),
                out tabToolsBtnBg, out tabToolsBtnText, out tabToolsBtnIcon);

            // Tab 2: KARAKTER YÜKSELTMELERİ
            var tab2 = CreateTabPill(parent, "TabUpgrades", "KARAKTER YÜKSELTMELERİ", "UI/Icons/icon_tab_person",
                new Vector2(298, -86), new Vector2(314, 42), () => SwitchTab(ShopCategory.Upgrades),
                out tabUpgradesBtnBg, out tabUpgradesBtnText, out tabUpgradesBtnIcon);
        }

        private Button CreateTabPill(Transform parent, string name, string label, string iconPath, Vector2 pos, Vector2 size,
            UnityEngine.Events.UnityAction onClick, out Image bg, out Text txt, out Image glyph)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            bg = obj.AddComponent<Image>();
            bg.sprite = spBtnBg;
            bg.type = Image.Type.Sliced;
            bg.color = ColSlateTab;
            SetRect(bg.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), pos, size);

            var btn = obj.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(onClick);

            glyph = CreateIcon(obj.transform, "Glyph", LoadIcon(iconPath),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(16, 0), new Vector2(20, 20));

            txt = CreateText(obj.transform, "Label", label, 16, true, TextAnchor.MiddleLeft, Color.white);
            Stretch(txt.rectTransform, new Vector2(44, 0), new Vector2(-12, 0));
            return btn;
        }

        private void BuildFooter(Transform parent)
        {
            float x = 24f;
            x = AddFooterKeycap(parent, x, "1");
            x = AddFooterKeycap(parent, x, "2");
            x = AddFooterKeycap(parent, x, "3");
            x = AddFooterCaption(parent, x + 2f, "Alet Seç", 84f);

            x = AddFooterKeycap(parent, x + 12f, "M");
            x = AddFooterCaption(parent, x + 2f, "Mağaza", 76f);

            x = AddFooterKeycap(parent, x + 12f, "Tab", 42f);
            x = AddFooterCaption(parent, x + 2f, "Görevler", 82f);

            x = AddFooterKeycap(parent, x + 12f, "F");
            AddFooterCaption(parent, x + 2f, "Etkileşim", 88f);

            var bonusBtn = CreateButton(parent, "BonusCoinsBtn", "+500 Test Altını",
                new Color(0.68f, 0.50f, 0.12f, 0.92f), Color.white, 15, () => PlayerWallet.Instance?.AddBonusCoins(500));
            SetRect(bonusBtn.GetComponent<RectTransform>(), new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-24, 13), new Vector2(178, 34));
        }

        private float AddFooterKeycap(Transform parent, float x, string key, float width = 28f)
        {
            var cap = CreateSlicedPanel(parent, "Key_" + key, spKeycapBg,
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(x, 16), new Vector2(width, 28));
            cap.GetComponent<Image>().raycastTarget = false;
            var t = CreateText(cap.transform, "K", key, 13, true, TextAnchor.MiddleCenter, Color.white);
            Stretch(t.rectTransform, Vector2.zero, Vector2.zero);
            return x + width + 5f;
        }

        private float AddFooterCaption(Transform parent, float x, string text, float width)
        {
            var t = CreateText(parent, "Cap_" + text, text, 14, false, TextAnchor.MiddleLeft, ColSlateMuted);
            SetRect(t.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0), new Vector2(x, 16), new Vector2(width, 28));
            return x + width;
        }

        // =====================================================================
        // TAB 1: ALET & SLOTLAR (LEFT LIST + RIGHT DIORAMA DETAIL PANEL)
        // =====================================================================
        private void BuildToolsWorkshopTab()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            // Left List Container (636px wide)
            var leftPanel = CreateSlicedPanel(tabToolsRoot.transform, "LeftItemsPanel", spSubPanelBg,
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0.5f),
                Vector2.zero, new Vector2(636, 0));
            var lpRt = leftPanel.GetComponent<RectTransform>();
            lpRt.offsetMin = Vector2.zero;
            lpRt.offsetMax = new Vector2(636, 0);

            // Build exact 7 rows matching Konsept 2 order
            var entries = new List<(WorkshopEntryKind kind, ShopItemId shopId, ToolId toolId)>
            {
                (WorkshopEntryKind.ShopItem,    ShopItemId.BeltPouch,          ToolId.None),
                (WorkshopEntryKind.ShopItem,    ShopItemId.Tool_MiniRoller,    ToolId.MiniRoller),
                (WorkshopEntryKind.ShopItem,    ShopItemId.Tool_WaterScoopNet, ToolId.WaterScoopNet),
                (WorkshopEntryKind.ShopItem,    ShopItemId.Tool_MedRoller,     ToolId.MedRoller),
                (WorkshopEntryKind.StarterTool, ShopItemId.BeltPouch,          ToolId.Grabber),
                (WorkshopEntryKind.StarterTool, ShopItemId.BeltPouch,          ToolId.GolfClub),
                (WorkshopEntryKind.ShopItem,    ShopItemId.Slot3Unlock,        ToolId.None),
            };

            float rowH = 66f;
            float gap = 8f;
            float y = -14f;

            for (int i = 0; i < entries.Count; i++)
            {
                int rowIndex = i;
                var e = entries[i];

                string title = "";
                string sub = "";
                string iconPath = "";
                bool isLockRow = (e.kind == WorkshopEntryKind.ShopItem && e.shopId == ShopItemId.Slot3Unlock);

                if (e.kind == WorkshopEntryKind.ShopItem)
                {
                    var def = wallet.Catalog.Find(x => x.Id == e.shopId);
                    if (def != null)
                    {
                        title = def.Title;
                        sub = string.IsNullOrEmpty(def.Subtitle) ? def.Description : def.Subtitle;
                        iconPath = def.IconResource;
                    }
                }
                else
                {
                    var td = wallet.GetToolDef(e.toolId);
                    if (td != null)
                    {
                        title = td.Title;
                        sub = td.ShortDesc;
                        iconPath = td.IconResource;
                    }
                }

                var rowObj = CreateSlicedPanel(leftPanel.transform, "Row_" + i, isLockRow ? spRowGold : spRowNormal,
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                    new Vector2(0, y), new Vector2(-28, rowH));
                var rowBg = rowObj.GetComponent<Image>();

                var rowBtn = rowObj.AddComponent<Button>();
                rowBtn.targetGraphic = rowBg;
                rowBtn.onClick.AddListener(() => SelectWorkshopRow(rowIndex));

                // Left crisp Nano Banana Icon
                var ic = CreateIcon(rowObj.transform, "Icon", LoadIcon(iconPath),
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                    new Vector2(14, 0), new Vector2(48, 48));
                if (isLockRow) ic.color = ColGoldBright;

                // Title & compact subtitle
                var tTitle = CreateText(rowObj.transform, "Title", title, 18, true, TextAnchor.UpperLeft, Color.white);
                SetRect(tTitle.rectTransform, new Vector2(0, 1), new Vector2(0.68f, 1), new Vector2(0, 1), new Vector2(74, -9), new Vector2(0, 26));

                var tSub = CreateText(rowObj.transform, "Sub", sub, 14, false, TextAnchor.LowerLeft, ColSlateMuted);
                SetRect(tSub.rectTransform, new Vector2(0, 0), new Vector2(0.68f, 0), new Vector2(0, 0), new Vector2(74, 9), new Vector2(0, 22));

                // Right status/buy pill button
                var pillBtn = CreateButton(rowObj.transform, "ActionPill", "0 Altın", ColGreenBtn, Color.white, 16, () => OnWorkshopRowPillClicked(rowIndex));
                SetRect(pillBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-12, 0), new Vector2(158, 40));

                workshopRows.Add(new WorkshopRowUI
                {
                    Kind = e.kind,
                    ShopId = e.shopId,
                    ToolId = e.toolId,
                    RowBg = rowBg,
                    IconImg = ic,
                    TitleText = tTitle,
                    SubText = tSub,
                    ActionPillBtn = pillBtn,
                    ActionPillBg = pillBtn.GetComponent<Image>(),
                    ActionPillText = pillBtn.GetComponentInChildren<Text>()
                });

                y -= (rowH + gap);
            }

            // Right Detail & Isometric Diorama Preview Panel (456px wide)
            var rightPanel = CreateSlicedPanel(tabToolsRoot.transform, "RightDetailPanel", spSubPanelBg,
                new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, 0.5f),
                Vector2.zero, new Vector2(456, 0));
            var rpRt = rightPanel.GetComponent<RectTransform>();
            rpRt.offsetMin = new Vector2(-456, 0);
            rpRt.offsetMax = Vector2.zero;

            var hdr = CreateText(rightPanel.transform, "DetailHdr", "ALET DETAY & ÖNİZLEME", 15, true, TextAnchor.MiddleLeft, new Color(0.70f, 0.78f, 0.88f));
            SetRect(hdr.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(-36, 24));

            // Isometric Turf-Island Diorama Showcase Box
            var showcase = CreateSlicedPanel(rightPanel.transform, "DioramaShowcase", spShowcaseBg,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -44), new Vector2(-36, 186));

            // Subtle warm radial spotlight
            var glow = CreateIcon(showcase.transform, "SpotGlow", spRadialGlow,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0, 12), new Vector2(210, 210));
            glow.color = new Color(1f, 0.88f, 0.45f, 0.55f);

            // Nano Banana Floating Isometric Golf Turf Island Pedestal!
            CreateIcon(showcase.transform, "TurfPedestal", LoadIcon("UI/Icons/shop_pedestal_turf"),
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                new Vector2(0, 6), new Vector2(198, 124));

            // Floating Hero Tool Icon above the turf island!
            detailPreviewBasePos = new Vector2(0f, 52f);
            detailPreviewIcon = CreateIcon(showcase.transform, "ToolHeroPreview", null,
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                detailPreviewBasePos, new Vector2(124, 124));
            detailPreviewIconRt = detailPreviewIcon.rectTransform;

            // Selected Tool Title (bold uppercase)
            detailTitleText = CreateText(rightPanel.transform, "DetailTitle", "SU KEPÇESİ (NEHİR FİLESİ)", 20, true, TextAnchor.MiddleLeft, Color.white);
            SetRect(detailTitleText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -242), new Vector2(-36, 28));

            // 4 Segmented 8-Block Golden Stat Bars (matching Konsept 2!)
            float statStartY = -278f;
            float statRowH = 26f;
            for (int r = 0; r < 4; r++)
            {
                float ry = statStartY - r * statRowH;
                var stTxt = CreateText(rightPanel.transform, "StatLbl_" + r, "Kapasite: +15 Top", 14, true, TextAnchor.MiddleLeft, ColSlateMuted);
                stTxt.supportRichText = true;
                SetRect(stTxt.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, ry), new Vector2(246, 22));
                statLabelTexts[r] = stTxt;

                // 8 segmented mini squares on right edge
                float blockW = 14f;
                float blockH = 12f;
                float blockGap = 3.5f;
                float totalBlocksW = 8 * blockW + 7 * blockGap;
                float startBX = -18f - totalBlocksW;

                for (int b = 0; b < 8; b++)
                {
                    var bObj = new GameObject($"Bar_{r}_{b}");
                    bObj.transform.SetParent(rightPanel.transform, false);
                    var bImg = bObj.AddComponent<Image>();
                    bImg.sprite = spStatBlock;
                    bImg.type = Image.Type.Sliced;
                    bImg.color = ColStatEmpty;
                    bImg.raycastTarget = false;
                    SetRect(bImg.rectTransform, new Vector2(1, 1), new Vector2(1, 1), new Vector2(0, 1),
                        new Vector2(startBX + b * (blockW + blockGap), ry - 5f), new Vector2(blockW, blockH));
                    statBlocks[r, b] = bImg;
                }
            }

            // Rich multi-line Description
            detailDescText = CreateText(rightPanel.transform, "DetailDesc", "", 14, false, TextAnchor.UpperLeft, new Color(0.76f, 0.83f, 0.90f));
            detailDescText.horizontalOverflow = HorizontalWrapMode.Wrap;
            detailDescText.verticalOverflow = VerticalWrapMode.Overflow;
            SetRect(detailDescText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -392), new Vector2(-36, 70));

            // Bottom Action Area 1: Primary BUY / UNLOCK Button
            detailBuyBtn = CreateButton(rightPanel.transform, "DetailBuyBtn", "SATIN AL — 550 Altın", ColGreenBtn, Color.white, 19, OnDetailPrimaryActionClicked);
            SetRect(detailBuyBtn.GetComponent<RectTransform>(), new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(-36, 50));
            detailBuyBtnBg = detailBuyBtn.GetComponent<Image>();
            detailBuyBtnText = detailBuyBtn.GetComponentInChildren<Text>();

            // Bottom Action Area 2: Slot Assignment Row (for owned hand tools)
            detailSlotRow = new GameObject("DetailSlotRow");
            detailSlotRow.transform.SetParent(rightPanel.transform, false);
            SetRect(detailSlotRow.AddComponent<RectTransform>(), new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(-36, 50));

            var assignLbl = CreateText(detailSlotRow.transform, "AssignLbl", "SLOT:", 15, true, TextAnchor.MiddleLeft, ColSlateMuted);
            SetRect(assignLbl.rectTransform, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0), new Vector2(62, 40));

            float slotBtnW = 108f;
            float slotBtnGap = 8f;
            for (int s = 0; s < PlayerWallet.MaxSlots; s++)
            {
                int slotIdx = s;
                var sb = CreateButton(detailSlotRow.transform, "DetailSlot_" + (s + 1), $"Slot {s + 1}", ColSlateTab, Color.white, 16, () => AssignSelectedToolToSlot(slotIdx));
                SetRect(sb.GetComponent<RectTransform>(), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                    new Vector2(68f + s * (slotBtnW + slotBtnGap), 0), new Vector2(slotBtnW, 44));
                detailSlotBtns[s] = sb;
                detailSlotBgs[s] = sb.GetComponent<Image>();
                detailSlotLbls[s] = sb.GetComponentInChildren<Text>();
            }
            detailSlotRow.SetActive(false);

            // Bottom Action Area 3: Owned Passive Badge (Belt Pouch / Slot 3 unlocked)
            detailOwnedBadge = CreateSlicedPanel(rightPanel.transform, "DetailOwnedBadge", spBtnBg,
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(-36, 50));
            detailOwnedBadge.GetComponent<Image>().color = new Color(0.14f, 0.34f, 0.22f, 0.96f);
            detailOwnedBadgeText = CreateText(detailOwnedBadge.transform, "BadgeTxt", "AKTİF & KUŞANILDI", 18, true, TextAnchor.MiddleCenter, ColGreenBright);
            Stretch(detailOwnedBadgeText.rectTransform, Vector2.zero, Vector2.zero);
            detailOwnedBadge.SetActive(false);
        }

        private void SelectWorkshopRow(int index)
        {
            if (index < 0 || index >= workshopRows.Count) return;
            selectedWorkshopIndex = index;
            RefreshUI();
        }

        private void OnWorkshopRowPillClicked(int index)
        {
            selectedWorkshopIndex = index;
            var row = workshopRows[index];
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            if (row.Kind == WorkshopEntryKind.ShopItem)
            {
                var def = wallet.Catalog.Find(x => x.Id == row.ShopId);
                if (def != null && wallet.GetLevel(def.Id) < def.MaxLevel)
                {
                    wallet.TryBuy(def.Id);
                    return;
                }
            }
            RefreshUI();
        }

        private void OnDetailPrimaryActionClicked()
        {
            if (selectedWorkshopIndex < 0 || selectedWorkshopIndex >= workshopRows.Count) return;
            var row = workshopRows[selectedWorkshopIndex];
            if (row.Kind == WorkshopEntryKind.ShopItem)
            {
                PlayerWallet.Instance?.TryBuy(row.ShopId);
            }
        }

        private void AssignSelectedToolToSlot(int slotIdx)
        {
            if (selectedWorkshopIndex < 0 || selectedWorkshopIndex >= workshopRows.Count) return;
            var row = workshopRows[selectedWorkshopIndex];
            if (row.ToolId != ToolId.None)
            {
                PlayerWallet.Instance?.AssignToolToSlot(row.ToolId, slotIdx);
            }
        }

        // =====================================================================
        // TAB 2: KARAKTER YÜKSELTMELERİ (3-BRANCH SKILL TREE + DETAIL PANEL)
        // =====================================================================
        private void BuildSkillTreeTab()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            // Left Interactive Skill Tree Board (704px wide)
            var treePanel = CreateSlicedPanel(tabUpgradesRoot.transform, "SkillTreeBoard", spSubPanelBg,
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0.5f),
                Vector2.zero, new Vector2(704, 0));
            var tpRt = treePanel.GetComponent<RectTransform>();
            tpRt.offsetMin = Vector2.zero;
            tpRt.offsetMax = new Vector2(704, 0);

            var hdr = CreateText(treePanel.transform, "TreeHdr", "KARAKTER GELİŞİM AĞACI", 15, true, TextAnchor.MiddleLeft, new Color(0.70f, 0.78f, 0.88f));
            SetRect(hdr.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(-36, 24));

            // Layout coordinates (top-left origin inside 704 x 544 board)
            float rootX = 62f;
            float trunkX = 120f;
            float[] rowY = { -118f, -278f, -438f };
            float[] tierX = { 188f, 324f, 460f, 596f };
            float nodeSz = 62f;

            // 1) Root Connector Trunk (Golden orthogonal lines from Kulüp Sporcusu -> all 3 branches!)
            // Root stub to trunk
            CreateTreeLine(treePanel.transform, "TrunkStub", new Vector2(rootX + 32f, rowY[1]), new Vector2(trunkX - (rootX + 32f) + 2f, 3f), ColLineActive);
            // Vertical trunk spine spanning Branch 0..Branch 2
            CreateTreeLine(treePanel.transform, "TrunkSpine", new Vector2(trunkX, rowY[0]), new Vector2(3f, Mathf.Abs(rowY[2] - rowY[0]) + 3f), ColLineActive);
            // 3 Horizontal feeds into Tier-0 nodes
            for (int b = 0; b < 3; b++)
            {
                float feedW = (tierX[0] - nodeSz * 0.5f) - trunkX;
                CreateTreeLine(treePanel.transform, "BranchFeed_" + b, new Vector2(trunkX, rowY[b]), new Vector2(feedW, 3f), ColLineActive);
            }

            // 2) Branch Category Headers
            string[] branchTitles = { "DAYANIKLILIK & KONDİSYON", "TOPLAMA HIZI & VERİMLİLİK", "MOBİLİTE & KAPASİTE" };
            for (int b = 0; b < 3; b++)
            {
                var bt = CreateText(treePanel.transform, "BranchHdr_" + b, branchTitles[b], 13, true, TextAnchor.MiddleCenter, new Color(0.92f, 0.76f, 0.34f, 0.92f));
                SetRect(bt.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 0.5f),
                    new Vector2((tierX[0] + tierX[3]) * 0.5f, rowY[b] + 50f), new Vector2(360, 20));
            }

            // 3) Root Athlete Emblem Node ("KULÜP SPORCUSU")
            var rootTile = CreateSlicedPanel(treePanel.transform, "RootAthleteNode", spNodeUnlocked,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 0.5f),
                new Vector2(rootX, rowY[1]), new Vector2(66, 66));
            CreateIcon(rootTile.transform, "GolferGlyph", LoadIcon("UI/Icons/icon_skill_golfer"),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(46, 46));

            var rootName = CreateText(treePanel.transform, "RootName", "KULÜP\nSPORCUSU", 12, true, TextAnchor.UpperCenter, Color.white);
            SetRect(rootName.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 1f),
                new Vector2(rootX, rowY[1] - 38f), new Vector2(104, 32));

            rootAthleteLevelText = CreateText(treePanel.transform, "RootLvl", "Seviye 1", 12, true, TextAnchor.UpperCenter, ColGoldBright);
            SetRect(rootAthleteLevelText.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 1f),
                new Vector2(rootX, rowY[1] - 70f), new Vector2(104, 20));

            // 4) Build all 12 Skill Nodes + Horizontal Tier Connectors
            foreach (var def in wallet.SkillCatalog)
            {
                int bIdx = (int)def.Branch;
                int tIdx = def.TierIndex;
                float nx = tierX[tIdx];
                float ny = rowY[bIdx];

                Image connLine = null;
                if (tIdx > 0)
                {
                    float prevRight = tierX[tIdx - 1] + nodeSz * 0.5f;
                    float curLeft = nx - nodeSz * 0.5f;
                    connLine = CreateTreeLine(treePanel.transform, "Conn_" + def.Id,
                        new Vector2(prevRight, ny), new Vector2(curLeft - prevRight, 3f), ColLineLocked);
                }

                var nodeObj = CreateSlicedPanel(treePanel.transform, "Skill_" + def.Id, spNodeLocked,
                    new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 0.5f),
                    new Vector2(nx, ny), new Vector2(nodeSz, nodeSz));
                var frameBg = nodeObj.GetComponent<Image>();

                SkillId capturedId = def.Id;
                var btn = nodeObj.AddComponent<Button>();
                btn.targetGraphic = frameBg;
                btn.onClick.AddListener(() => SelectSkillNode(capturedId));

                var iconImg = CreateIcon(nodeObj.transform, "Icon", LoadIcon(def.IconResource),
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(44, 44));

                var lockImg = CreateIcon(nodeObj.transform, "LockBadge", LoadIcon("UI/Icons/icon_lock"),
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(26, 26));
                lockImg.color = new Color(0.72f, 0.78f, 0.86f, 0.88f);

                var nameTxt = CreateText(treePanel.transform, "Name_" + def.Id, def.ShortTitle, 12, true, TextAnchor.UpperCenter, Color.white);
                SetRect(nameTxt.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 1f),
                    new Vector2(nx, ny - 36f), new Vector2(124, 32));

                var statTxt = CreateText(treePanel.transform, "Stat_" + def.Id, "Lvl 0/3", 11, true, TextAnchor.UpperCenter, ColGoldBright);
                SetRect(statTxt.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 1f),
                    new Vector2(nx, ny - 67f), new Vector2(124, 18));

                skillNodes.Add(new SkillNodeUI
                {
                    Def = def,
                    FrameBg = frameBg,
                    IconImg = iconImg,
                    LockOverlay = lockImg,
                    NameText = nameTxt,
                    StatusText = statTxt,
                    ConnectorIn = connLine
                });
            }

            // Right Skill Detail Card (388px wide)
            var detailPanel = CreateSlicedPanel(tabUpgradesRoot.transform, "SkillDetailPanel", spSubPanelBg,
                new Vector2(1, 0), new Vector2(1, 1), new Vector2(1, 0.5f),
                Vector2.zero, new Vector2(388, 0));
            var dpRt = detailPanel.GetComponent<RectTransform>();
            dpRt.offsetMin = new Vector2(-388, 0);
            dpRt.offsetMax = Vector2.zero;

            var dHdr = CreateText(detailPanel.transform, "SkillDetailHdr", "YETENEK DETAYI", 15, true, TextAnchor.MiddleLeft, new Color(0.70f, 0.78f, 0.88f));
            SetRect(dHdr.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(-36, 24));

            // Glowing Hero Skill Icon
            var halo = CreateIcon(detailPanel.transform, "SkillHalo", spRadialGlow,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f),
                new Vector2(0, -96), new Vector2(150, 150));
            halo.color = new Color(1f, 0.84f, 0.30f, 0.65f);

            skillDetailIcon = CreateIcon(detailPanel.transform, "SkillHeroIcon", null,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f),
                new Vector2(0, -96), new Vector2(88, 88));

            skillDetailTitle = CreateText(detailPanel.transform, "SkillTitle", "YORULMA HIZI AZALTMA", 20, true, TextAnchor.MiddleCenter, Color.white);
            SetRect(skillDetailTitle.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -156), new Vector2(-32, 28));

            skillDetailLevel = CreateText(detailPanel.transform, "SkillLvl", "Seviye 0/5", 15, true, TextAnchor.MiddleCenter, ColGoldBright);
            SetRect(skillDetailLevel.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -184), new Vector2(-32, 22));

            // Mevcut & Sonraki descriptions
            skillDetailCurrent = CreateText(detailPanel.transform, "SkillCur", "", 14, false, TextAnchor.UpperLeft, new Color(0.84f, 0.89f, 0.94f));
            skillDetailCurrent.supportRichText = true;
            skillDetailCurrent.horizontalOverflow = HorizontalWrapMode.Wrap;
            SetRect(skillDetailCurrent.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -222), new Vector2(-36, 58));

            skillDetailNext = CreateText(detailPanel.transform, "SkillNext", "", 14, false, TextAnchor.UpperLeft, new Color(0.84f, 0.89f, 0.94f));
            skillDetailNext.supportRichText = true;
            skillDetailNext.horizontalOverflow = HorizontalWrapMode.Wrap;
            SetRect(skillDetailNext.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -286), new Vector2(-36, 58));

            // Prerequisite status line
            skillDetailPrereq = CreateText(detailPanel.transform, "SkillPrereq", "", 14, true, TextAnchor.MiddleLeft, ColGreenBright);
            skillDetailPrereq.horizontalOverflow = HorizontalWrapMode.Wrap;
            SetRect(skillDetailPrereq.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -354), new Vector2(-36, 38));

            // Big Emerald Upgrade Button
            skillUpgradeBtn = CreateButton(detailPanel.transform, "SkillUpgradeBtn", "GELİŞTİR — 200 Altın", ColGreenBtn, Color.white, 19, () => PlayerWallet.Instance?.TryUpgradeSkill(selectedSkillId));
            SetRect(skillUpgradeBtn.GetComponent<RectTransform>(), new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 82), new Vector2(-36, 50));
            skillUpgradeBtnBg = skillUpgradeBtn.GetComponent<Image>();
            skillUpgradeBtnText = skillUpgradeBtn.GetComponentInChildren<Text>();

            var footerNote = CreateText(detailPanel.transform, "SkillFooterNote",
                "Karakterinizin yorulma hızını, toplama hızını ve hareket kabiliyetini altınla kalıcı olarak geliştirin.",
                13, false, TextAnchor.UpperLeft, ColSlateMuted);
            footerNote.horizontalOverflow = HorizontalWrapMode.Wrap;
            SetRect(footerNote.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(-36, 52));
        }

        private Image CreateTreeLine(Transform parent, string name, Vector2 topLeftPos, Vector2 size, Color col)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var img = obj.AddComponent<Image>();
            img.color = col;
            img.raycastTarget = false;
            SetRect(img.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), topLeftPos, size);
            return img;
        }

        private void SelectSkillNode(SkillId id)
        {
            selectedSkillId = id;
            RefreshUI();
        }

        // =====================================================================
        // LIVE REFRESH FOR BOTH TABS
        // =====================================================================
        private void RefreshUI()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            if (shopCoinsText != null)
            {
                shopCoinsText.text = $"{wallet.coins:N0} <color=#E2C15A><size=21>Altın</size></color>";
            }

            RefreshWorkshopTab(wallet);
            RefreshSkillTreeTab(wallet);
        }

        private void RefreshWorkshopTab(PlayerWallet wallet)
        {
            for (int i = 0; i < workshopRows.Count; i++)
            {
                var row = workshopRows[i];
                bool isSelected = (i == selectedWorkshopIndex);
                bool isLockRow = (row.Kind == WorkshopEntryKind.ShopItem && row.ShopId == ShopItemId.Slot3Unlock);

                row.RowBg.sprite = isSelected ? spRowSelected : (isLockRow ? spRowGold : spRowNormal);

                if (row.Kind == WorkshopEntryKind.StarterTool)
                {
                    int slotIdx = wallet.FindToolSlot(row.ToolId);
                    row.ActionPillBg.color = slotIdx >= 0 ? new Color(0.24f, 0.22f, 0.12f, 0.96f) : new Color(0.18f, 0.24f, 0.32f, 0.95f);
                    row.ActionPillText.text = slotIdx >= 0 ? $"SLOT {slotIdx + 1}" : "SAHİP";
                    row.ActionPillText.color = slotIdx >= 0 ? ColGoldBright : ColGreenBright;
                    row.ActionPillBtn.interactable = true;
                }
                else
                {
                    var def = wallet.Catalog.Find(x => x.Id == row.ShopId);
                    if (def == null) continue;
                    bool owned = wallet.GetLevel(def.Id) >= def.MaxLevel;
                    int price = wallet.GetPrice(def);

                    if (owned)
                    {
                        if (def.GrantsTool != ToolId.None)
                        {
                            int s = wallet.FindToolSlot(def.GrantsTool);
                            row.ActionPillBg.color = s >= 0 ? new Color(0.24f, 0.22f, 0.12f, 0.96f) : new Color(0.16f, 0.28f, 0.22f, 0.96f);
                            row.ActionPillText.text = s >= 0 ? $"SLOT {s + 1}" : "SAHİP";
                            row.ActionPillText.color = s >= 0 ? ColGoldBright : ColGreenBright;
                        }
                        else
                        {
                            row.ActionPillBg.color = new Color(0.15f, 0.30f, 0.20f, 0.96f);
                            row.ActionPillText.text = isLockRow ? "AÇILDI" : "AKTİF";
                            row.ActionPillText.color = ColGreenBright;
                        }
                        row.ActionPillBtn.interactable = true;
                    }
                    else
                    {
                        bool canAfford = wallet.coins >= price;
                        if (isLockRow)
                        {
                            row.ActionPillBg.color = canAfford ? ColGold : new Color(0.36f, 0.26f, 0.14f, 0.90f);
                            row.ActionPillText.text = $"{price:N0} Altın - AÇ";
                            row.ActionPillText.color = canAfford ? ColDarkInk : new Color(0.86f, 0.78f, 0.64f);
                        }
                        else
                        {
                            row.ActionPillBg.color = canAfford ? ColGreenBtn : new Color(0.36f, 0.20f, 0.22f, 0.92f);
                            row.ActionPillText.text = $"{price:N0} Altın";
                            row.ActionPillText.color = Color.white;
                        }
                        row.ActionPillBtn.interactable = true;
                    }
                }
            }

            // Refresh Right Detail & Diorama Panel
            if (selectedWorkshopIndex < 0 || selectedWorkshopIndex >= workshopRows.Count) return;
            var sel = workshopRows[selectedWorkshopIndex];

            string previewIconPath = "";
            string title = "";
            string desc = "";
            string[] statTexts = new string[4];
            int[] statVals = new int[4];
            bool ownedSel = false;
            bool isHandTool = sel.ToolId != ToolId.None;
            bool isSlot3 = sel.Kind == WorkshopEntryKind.ShopItem && sel.ShopId == ShopItemId.Slot3Unlock;
            int buyPrice = 0;

            if (isHandTool)
            {
                var td = wallet.GetToolDef(sel.ToolId);
                if (td != null)
                {
                    previewIconPath = td.IconResource;
                    title = ToTurkishUpper(td.Title);
                    desc = td.LongDesc;
                    statTexts[0] = $"Kapasite: <color=#F6CA2E>{td.CapStatText}</color>";    statVals[0] = td.CapBars;
                    statTexts[1] = $"Menzil: <color=#F6CA2E>{td.RangeStatText}</color>";    statVals[1] = td.RangeBars;
                    statTexts[2] = $"Toplama Hızı: <color=#F6CA2E>{td.SpeedStatText}</color>"; statVals[2] = td.SpeedBars;
                    statTexts[3] = $"Ağırlık: <color=#F6CA2E>{td.WeightStatText}</color>";  statVals[3] = td.WeightBars;
                }
                ownedSel = wallet.OwnsTool(sel.ToolId);
                if (!ownedSel && sel.Kind == WorkshopEntryKind.ShopItem)
                {
                    var sdef = wallet.Catalog.Find(x => x.Id == sel.ShopId);
                    if (sdef != null) buyPrice = wallet.GetPrice(sdef);
                }
            }
            else
            {
                var sdef = wallet.Catalog.Find(x => x.Id == sel.ShopId);
                if (sdef != null)
                {
                    previewIconPath = sdef.IconResource;
                    title = ToTurkishUpper(sdef.Title);
                    desc = sdef.Description;
                    ownedSel = wallet.GetLevel(sdef.Id) >= sdef.MaxLevel;
                    buyPrice = wallet.GetPrice(sdef);

                    if (sdef.Id == ShopItemId.BeltPouch)
                    {
                        statTexts[0] = "Kapasite Bonusu: <color=#F6CA2E>+10 Top</color>"; statVals[0] = 6;
                        statTexts[1] = "Uyumluluk: <color=#F6CA2E>Tüm Aletler</color>";  statVals[1] = 8;
                        statTexts[2] = "Kullanım: <color=#F6CA2E>Pasif (Bel)</color>";   statVals[2] = 8;
                        statTexts[3] = "Ağırlık: <color=#F6CA2E>Çok Hafif</color>";      statVals[3] = 2;
                    }
                    else
                    {
                        statTexts[0] = "Ekstra Slot: <color=#F6CA2E>+1 Kalıcı</color>";   statVals[0] = 8;
                        statTexts[1] = "Kısayol Tuşu: <color=#F6CA2E>[3] Tuşu</color>";   statVals[1] = 8;
                        statTexts[2] = "Hızlı Geçiş: <color=#F6CA2E>Anında</color>";      statVals[2] = 7;
                        statTexts[3] = "Kalıcılık: <color=#F6CA2E>Süresiz</color>";       statVals[3] = 8;
                    }
                }
            }

            if (detailPreviewIcon != null)
            {
                detailPreviewIcon.sprite = LoadIcon(previewIconPath);
                detailPreviewIcon.color = isSlot3 ? ColGoldBright : Color.white;
            }
            if (detailTitleText != null) detailTitleText.text = title;
            if (detailDescText != null) detailDescText.text = desc;

            for (int r = 0; r < 4; r++)
            {
                if (statLabelTexts[r] != null) statLabelTexts[r].text = statTexts[r];
                for (int b = 0; b < 8; b++)
                {
                    if (statBlocks[r, b] != null)
                        statBlocks[r, b].color = (b < statVals[r]) ? ColGold : ColStatEmpty;
                }
            }

            // Toggle bottom action area: Buy vs Slot Assign vs Active Passive Badge
            if (!ownedSel)
            {
                detailBuyBtn.gameObject.SetActive(true);
                detailSlotRow.SetActive(false);
                detailOwnedBadge.SetActive(false);

                bool canAfford = wallet.coins >= buyPrice;
                detailBuyBtn.interactable = canAfford;
                detailBuyBtnBg.color = canAfford
                    ? (isSlot3 ? ColGold : ColGreenBtn)
                    : new Color(0.40f, 0.22f, 0.22f, 0.92f);
                detailBuyBtnText.color = (canAfford && isSlot3) ? ColDarkInk : Color.white;
                detailBuyBtnText.text = isSlot3
                    ? $"SLOTU AÇ — {buyPrice:N0} Altın"
                    : $"SATIN AL — {buyPrice:N0} Altın";
            }
            else if (isHandTool)
            {
                detailBuyBtn.gameObject.SetActive(false);
                detailSlotRow.SetActive(true);
                detailOwnedBadge.SetActive(false);

                for (int s = 0; s < PlayerWallet.MaxSlots; s++)
                {
                    bool unlocked = wallet.IsSlotUnlocked(s);
                    bool equipped = unlocked && wallet.slots[s] == sel.ToolId;
                    detailSlotBtns[s].interactable = unlocked;

                    if (!unlocked)
                    {
                        detailSlotLbls[s].text = "Kilitli";
                        detailSlotLbls[s].color = ColSlateMuted;
                        detailSlotBgs[s].color = new Color(0.14f, 0.17f, 0.23f, 0.90f);
                    }
                    else if (equipped)
                    {
                        detailSlotLbls[s].text = $"Slot {s + 1} ✓";
                        detailSlotLbls[s].color = ColDarkInk;
                        detailSlotBgs[s].color = ColGold;
                    }
                    else
                    {
                        detailSlotLbls[s].text = $"Slot {s + 1}";
                        detailSlotLbls[s].color = Color.white;
                        detailSlotBgs[s].color = new Color(0.20f, 0.28f, 0.38f, 1f);
                    }
                }
            }
            else
            {
                detailBuyBtn.gameObject.SetActive(false);
                detailSlotRow.SetActive(false);
                detailOwnedBadge.SetActive(true);
                detailOwnedBadgeText.text = isSlot3 ? "✓ 3. EKİPMAN SLOTU AÇIK" : "✓ BELDE KUŞANILI (+10 KAPASİTE)";
            }
        }

        private void RefreshSkillTreeTab(PlayerWallet wallet)
        {
            if (rootAthleteLevelText != null)
            {
                rootAthleteLevelText.text = $"Seviye {wallet.TotalCharacterLevel}";
            }

            // Refresh all 12 tree nodes
            for (int i = 0; i < skillNodes.Count; i++)
            {
                var n = skillNodes[i];
                int lvl = wallet.GetSkillLevel(n.Def.Id);
                bool unlocked = wallet.IsSkillUnlocked(n.Def);
                bool maxed = lvl >= n.Def.MaxLevel;
                bool isSel = n.Def.Id == selectedSkillId;
                int price = wallet.GetSkillPrice(n.Def);

                if (n.ConnectorIn != null)
                {
                    n.ConnectorIn.color = unlocked ? ColLineActive : ColLineLocked;
                }

                if (isSel)          n.FrameBg.sprite = spNodeSelected;
                else if (maxed)     n.FrameBg.sprite = spNodeMaxed;
                else if (unlocked)  n.FrameBg.sprite = spNodeUnlocked;
                else                n.FrameBg.sprite = spNodeLocked;

                n.LockOverlay.gameObject.SetActive(!unlocked);
                n.IconImg.color = unlocked ? Color.white : new Color(0.40f, 0.45f, 0.54f, 0.30f);
                n.NameText.color = unlocked ? Color.white : new Color(0.55f, 0.62f, 0.72f, 0.80f);

                if (!unlocked)
                {
                    n.StatusText.text = "Kilitli";
                    n.StatusText.color = new Color(0.54f, 0.60f, 0.70f, 0.85f);
                }
                else if (maxed)
                {
                    n.StatusText.text = "MAX";
                    n.StatusText.color = ColGreenBright;
                }
                else if (lvl > 0)
                {
                    n.StatusText.text = $"Lvl {lvl}/{n.Def.MaxLevel}";
                    n.StatusText.color = ColGoldBright;
                }
                else
                {
                    n.StatusText.text = $"{price:N0} Altın";
                    n.StatusText.color = wallet.coins >= price ? ColGoldBright : new Color(0.86f, 0.52f, 0.48f);
                }
            }

            // Refresh Right Skill Detail Panel
            var sel = wallet.GetSkillDef(selectedSkillId);
            if (sel == null) return;

            int curLvl = wallet.GetSkillLevel(sel.Id);
            bool selUnlocked = wallet.IsSkillUnlocked(sel);
            bool selMaxed = curLvl >= sel.MaxLevel;
            int selPrice = wallet.GetSkillPrice(sel);

            if (skillDetailIcon != null)
            {
                skillDetailIcon.sprite = LoadIcon(sel.IconResource);
                skillDetailIcon.color = selUnlocked ? Color.white : new Color(0.55f, 0.60f, 0.68f, 0.72f);
            }
            if (skillDetailTitle != null) skillDetailTitle.text = ToTurkishUpper(sel.Title);
            if (skillDetailLevel != null) skillDetailLevel.text = $"Seviye {curLvl}/{sel.MaxLevel}";

            // Current & Next bonus text
            string curDesc = curLvl <= 0
                ? "Henüz geliştirilmedi (Seviye 0)."
                : FormatSkillDesc(sel.CurrentDescFormat, sel.StepValue * curLvl, sel.SecondaryStepValue * curLvl);
            if (skillDetailCurrent != null)
            {
                skillDetailCurrent.text = $"<b><color=#DCE6F2>Mevcut:</color></b>\n{curDesc}";
            }

            if (skillDetailNext != null)
            {
                if (selMaxed)
                {
                    skillDetailNext.text = "<b><color=#56E878>Durum:</color></b>\nBu yetenek maksimum seviyeye ulaştı!";
                }
                else
                {
                    string nxt = FormatSkillDesc(sel.NextDescFormat, sel.StepValue * (curLvl + 1), sel.SecondaryStepValue * (curLvl + 1));
                    skillDetailNext.text = $"<b><color=#DCE6F2>Sonraki:</color></b>\n<color=#8AE6A4>{nxt}</color>";
                }
            }

            // Prerequisite indicator
            if (skillDetailPrereq != null)
            {
                if (sel.PrereqSkill == SkillId.None)
                {
                    skillDetailPrereq.text = "✓ Başlangıç Yeteneği (Açık)";
                    skillDetailPrereq.color = ColGreenBright;
                }
                else
                {
                    var pre = wallet.GetSkillDef(sel.PrereqSkill);
                    string preTitle = pre != null ? pre.Title : "Önceki Yetenek";
                    int preCur = wallet.GetSkillLevel(sel.PrereqSkill);
                    if (selUnlocked)
                    {
                        skillDetailPrereq.text = $"✓ {preTitle} Lvl {sel.PrereqLevel} Gerekli (Tamamlandı)";
                        skillDetailPrereq.color = ColGreenBright;
                    }
                    else
                    {
                        skillDetailPrereq.text = $"• {preTitle} Lvl {sel.PrereqLevel} Gerekli (Şu an: Lvl {preCur})";
                        skillDetailPrereq.color = new Color(0.98f, 0.68f, 0.28f);
                    }
                }
            }

            // Upgrade button state
            if (selMaxed)
            {
                skillUpgradeBtn.interactable = false;
                skillUpgradeBtnBg.color = new Color(0.16f, 0.32f, 0.22f, 0.95f);
                skillUpgradeBtnText.text = "✓ MAKSİMUM SEVİYE";
                skillUpgradeBtnText.color = ColGreenBright;
            }
            else if (!selUnlocked)
            {
                skillUpgradeBtn.interactable = false;
                skillUpgradeBtnBg.color = new Color(0.22f, 0.26f, 0.34f, 0.92f);
                skillUpgradeBtnText.text = "KİLİTLİ";
                skillUpgradeBtnText.color = ColSlateMuted;
            }
            else
            {
                bool canAfford = wallet.coins >= selPrice;
                skillUpgradeBtn.interactable = canAfford;
                skillUpgradeBtnBg.color = canAfford ? ColGreenBtn : new Color(0.40f, 0.22f, 0.22f, 0.92f);
                skillUpgradeBtnText.text = $"GELİŞTİR — {selPrice:N0} Altın";
                skillUpgradeBtnText.color = Color.white;
            }
        }

        private static string ToTurkishUpper(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace('i', 'İ').Replace('ı', 'I').ToUpperInvariant();
        }

        private static string FormatSkillDesc(string fmt, float v1, float v2)
        {
            try { return string.Format(fmt, v1, v2); }
            catch { return fmt; }
        }

        public void ShowToast(string msg)
        {
            if (toastRoot == null || toastText == null) return;
            toastText.text = msg;
            toastRoot.SetActive(true);
            toastTimer = 3.4f;
        }

        // =====================================================================
        // UI ELEMENT HELPERS
        // =====================================================================
        private GameObject CreateSlicedPanel(Transform parent, string name, Sprite sp, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var img = obj.AddComponent<Image>();
            img.sprite = sp;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            SetRect(img.rectTransform, aMin, aMax, pivot, pos, size);
            return obj;
        }

        private Image CreateIcon(Transform parent, string name, Sprite sp, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var img = obj.AddComponent<Image>();
            img.sprite = sp;
            img.preserveAspect = true;
            img.raycastTarget = false;
            SetRect(img.rectTransform, aMin, aMax, pivot, pos, size);
            return img;
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize, bool bold, TextAnchor align, Color color)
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
            return txt;
        }

        private Button CreateButton(Transform parent, string name, string label, Color bgColor, Color txtColor, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var img = obj.AddComponent<Image>();
            img.sprite = spBtnBg;
            img.type = Image.Type.Sliced;
            img.color = bgColor;
            var btn = obj.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            var txt = CreateText(obj.transform, "Label", label, fontSize, true, TextAnchor.MiddleCenter, txtColor);
            Stretch(txt.rectTransform, Vector2.zero, Vector2.zero);
            return btn;
        }

        private static void SetRect(RectTransform rt, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }

        private static void Stretch(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        }
    }
}
