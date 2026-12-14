using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GolfPrototype
{
    public class GolfShopUI : MonoBehaviour
    {
        public static GolfShopUI Instance { get; private set; }

        public bool IsOpen { get; private set; }

        private Font uiFontBold;
        private Font uiFontRegular;
        private readonly Dictionary<string, Sprite> iconCache = new Dictionary<string, Sprite>();

        private Sprite spModalBg;
        private Sprite spHeaderBg;
        private Sprite spCardBg;
        private Sprite spCardGoldBg;
        private Sprite spBtnBg;
        private Sprite spPromptBg;

        private GameObject interactPromptRoot;
        private Text interactPromptText;
        private GameObject shopPanel;
        private Text shopCoinsText;
        private GameObject toastRoot;
        private Text toastText;
        private float toastTimer;

        private GameObject tabToolsRoot;
        private GameObject tabUpgradesRoot;
        private Image tabToolsBtnBg;
        private Image tabUpgradesBtnBg;
        private ShopCategory activeTab = ShopCategory.ToolsAndSlots;

        private FPSController fpsController;

        private class BuyCardUI
        {
            public ShopItemDef Def;
            public Text LevelText;
            public Text BtnLabel;
            public Button BuyBtn;
            public Image BtnBg;
            public GameObject SlotAssignRow;
            public Button[] SlotBtns;
            public Image[] SlotBgs;
            public Text[] SlotLabels;
        }

        private class StarterToolCardUI
        {
            public ToolId Tool;
            public Button[] SlotBtns;
            public Image[] SlotBgs;
            public Text[] SlotLabels;
        }

        private readonly List<BuyCardUI> buyCards = new List<BuyCardUI>();
        private readonly List<StarterToolCardUI> starterCards = new List<StarterToolCardUI>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            InitFonts();
            spModalBg    = GolfGameHUD.CreateRoundedRectSprite(64, 16, 2, new Color(0.08f, 0.11f, 0.15f, 0.96f), new Color(0.76f, 0.84f, 0.92f, 0.42f));
            spHeaderBg   = GolfGameHUD.CreateRoundedRectSprite(64, 14, 0, new Color(0.10f, 0.25f, 0.18f, 1.00f), Color.clear);
            spCardBg     = GolfGameHUD.CreateRoundedRectSprite(64, 12, 1, new Color(0.13f, 0.17f, 0.22f, 0.96f), new Color(0.60f, 0.68f, 0.78f, 0.28f));
            spCardGoldBg = GolfGameHUD.CreateRoundedRectSprite(64, 12, 2, new Color(0.18f, 0.16f, 0.10f, 0.98f), new Color(0.96f, 0.80f, 0.20f, 0.90f));
            spBtnBg      = GolfGameHUD.CreateRoundedRectSprite(48, 9,  0, Color.white, Color.clear);
            spPromptBg   = GolfGameHUD.CreateRoundedRectSprite(64, 14, 2, new Color(0.08f, 0.13f, 0.14f, 0.92f), new Color(0.96f, 0.80f, 0.22f, 0.65f));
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
                    tex.filterMode = FilterMode.Bilinear;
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

        public void ToggleShop()
        {
            SetShopOpen(!IsOpen);
        }

        public void SetShopOpen(bool open)
        {
            if (IsOpen == open) return;
            IsOpen = open;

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

            if (tabToolsBtnBg != null)
                tabToolsBtnBg.color = tab == ShopCategory.ToolsAndSlots ? new Color(0.95f, 0.76f, 0.16f, 1f) : new Color(0.18f, 0.23f, 0.28f, 1f);
            if (tabUpgradesBtnBg != null)
                tabUpgradesBtnBg.color = tab == ShopCategory.Upgrades ? new Color(0.95f, 0.76f, 0.16f, 1f) : new Color(0.18f, 0.23f, 0.28f, 1f);

            RefreshUI();
        }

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

            // 1. Bottom-Center [E] / [R] Interaction Prompt (cleanly ABOVE the enlarged 3-slot hotbar!)
            interactPromptRoot = CreateSlicedPanel(canvasObj.transform, "InteractPrompt", spPromptBg,
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                new Vector2(0, 186), new Vector2(540, 54));
            interactPromptText = CreateText(interactPromptRoot.transform, "PromptText", "[E] Mağazayı Aç", 21, true, TextAnchor.MiddleCenter, Color.white);
            Stretch(interactPromptText.rectTransform, new Vector2(14, 0), new Vector2(-14, 0));
            interactPromptRoot.SetActive(false);

            // 2. Toast Feedback Banner (cleanly BELOW the enlarged Top-Center 0 / 100,000 pill!)
            toastRoot = CreateSlicedPanel(canvasObj.transform, "ToastBanner", spPromptBg,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -114), new Vector2(720, 50));
            toastText = CreateText(toastRoot.transform, "ToastText", "", 19, true, TextAnchor.MiddleCenter, new Color(1f, 0.94f, 0.62f));
            Stretch(toastText.rectTransform, new Vector2(16, 0), new Vector2(-16, 0));
            toastRoot.SetActive(false);

            // 3. Golf Pro-Shop Modal Panel
            shopPanel = CreateSlicedPanel(canvasObj.transform, "GolfShopModal", spModalBg,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(980, 770));

            // Header bar
            var header = CreateSlicedPanel(shopPanel.transform, "Header", spHeaderBg,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -4), new Vector2(-8, 76));

            var title = CreateText(header.transform, "Title", "GOLF KULÜBÜ MAĞAZASI", 28, true, TextAnchor.MiddleLeft, new Color(1f, 0.90f, 0.42f));
            Stretch(title.rectTransform, new Vector2(28, 0), new Vector2(-380, 0));

            // Coin display inside shop header
            var coinIcon = CreateIcon(header.transform, "ShopCoinIcon", LoadIcon("UI/Icons/icon_coin"),
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f),
                new Vector2(-245, 0), new Vector2(36, 36));
            coinIcon.raycastTarget = false;

            shopCoinsText = CreateText(header.transform, "ShopCoins", "1,500", 26, true, TextAnchor.MiddleRight, Color.white);
            SetRect(shopCoinsText.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-94, 0), new Vector2(150, 42));

            var closeBtn = CreateButton(header.transform, "CloseBtn", "X", new Color(0.76f, 0.22f, 0.20f, 1f), Color.white, 20, () => SetShopOpen(false));
            SetRect(closeBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-20, 0), new Vector2(48, 44));

            // Category Tabs Row
            var tabToolsBtn = CreateButton(shopPanel.transform, "TabTools", "ALETLER & SLOTLAR",
                new Color(0.95f, 0.76f, 0.16f, 1f), new Color(0.08f, 0.10f, 0.13f, 1f), 17, () => SwitchTab(ShopCategory.ToolsAndSlots));
            SetRect(tabToolsBtn.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -92), new Vector2(260, 42));
            tabToolsBtnBg = tabToolsBtn.GetComponent<Image>();

            var tabUpBtn = CreateButton(shopPanel.transform, "TabUpgrades", "KARAKTER YÜKSELTMELERİ",
                new Color(0.18f, 0.23f, 0.28f, 1f), Color.white, 17, () => SwitchTab(ShopCategory.Upgrades));
            SetRect(tabUpBtn.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(298, -92), new Vector2(280, 42));
            tabUpgradesBtnBg = tabUpBtn.GetComponent<Image>();

            // Content Containers
            tabToolsRoot = new GameObject("TabToolsContent");
            tabToolsRoot.transform.SetParent(shopPanel.transform, false);
            var ttRt = tabToolsRoot.AddComponent<RectTransform>();
            ttRt.anchorMin = Vector2.zero; ttRt.anchorMax = Vector2.one;
            ttRt.offsetMin = new Vector2(24, 72); ttRt.offsetMax = new Vector2(-24, -144);

            tabUpgradesRoot = new GameObject("TabUpgradesContent");
            tabUpgradesRoot.transform.SetParent(shopPanel.transform, false);
            var tuRt = tabUpgradesRoot.AddComponent<RectTransform>();
            tuRt.anchorMin = Vector2.zero; tuRt.anchorMax = Vector2.one;
            tuRt.offsetMin = new Vector2(24, 72); tuRt.offsetMax = new Vector2(-24, -144);

            BuildToolsTabContent();
            BuildUpgradesTabContent();

            // Footer hint + Test coin button
            var footerHint = CreateText(shopPanel.transform, "FooterHint",
                "Tuşlar: [1][2][3] Alet Seç  |  [M] / [E] Mağaza  |  [Tab] Görevler  |  [R] Topları Teslim Et",
                16, false, TextAnchor.MiddleLeft, new Color(0.74f, 0.80f, 0.86f));
            SetRect(footerHint.rectTransform, new Vector2(0, 0), new Vector2(0.72f, 0), new Vector2(0, 0), new Vector2(26, 18), new Vector2(0, 36));

            var bonusBtn = CreateButton(shopPanel.transform, "BonusCoinsBtn", "+500 Test Altını",
                new Color(0.72f, 0.54f, 0.14f, 1f), Color.white, 16, () => PlayerWallet.Instance?.AddBonusCoins(500));
            SetRect(bonusBtn.GetComponent<RectTransform>(), new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-26, 16), new Vector2(204, 42));

            SwitchTab(ShopCategory.ToolsAndSlots);
            shopPanel.SetActive(false);
        }

        private void BuildToolsTabContent()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            float y = 0f;
            float rowH = 74f;
            float gap = 8f;

            // 1) All buyable Tools & Slot 3 Unlock from Catalog
            foreach (var def in wallet.Catalog)
            {
                if (def.Category != ShopCategory.ToolsAndSlots) continue;
                CreateCatalogCard(tabToolsRoot.transform, def, y, rowH, def.Id == ShopItemId.Slot3Unlock);
                y -= (rowH + gap);
            }

            // 2) Compact Starter Tools Strip (Golf Sopası & Teleskopik Tutucu — always owned, re-assignable to any unlocked slot!)
            var starterRow = new GameObject("StarterToolsStrip");
            starterRow.transform.SetParent(tabToolsRoot.transform, false);
            var srRt = starterRow.AddComponent<RectTransform>();
            srRt.anchorMin = new Vector2(0, 1); srRt.anchorMax = new Vector2(1, 1); srRt.pivot = new Vector2(0.5f, 1);
            srRt.anchoredPosition = new Vector2(0, y - 4f);
            srRt.sizeDelta = new Vector2(0, 74f);

            CreateStarterCard(starterRow.transform, ToolId.GolfClub, new Vector2(0f, 0f), new Vector2(0.492f, 1f));
            CreateStarterCard(starterRow.transform, ToolId.Grabber,  new Vector2(0.508f, 0f), new Vector2(1f, 1f));
        }

        private void BuildUpgradesTabContent()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            float y = 0f;
            float rowH = 82f;
            float gap = 10f;

            foreach (var def in wallet.Catalog)
            {
                if (def.Category != ShopCategory.Upgrades) continue;
                CreateCatalogCard(tabUpgradesRoot.transform, def, y, rowH, false);
                y -= (rowH + gap);
            }
        }

        private void CreateStarterCard(Transform parent, ToolId tool, Vector2 aMin, Vector2 aMax)
        {
            var def = PlayerWallet.Instance?.GetToolDef(tool);
            if (def == null) return;

            var card = CreateSlicedPanel(parent, "Starter_" + tool, spCardBg, aMin, aMax, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            card.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            card.GetComponent<RectTransform>().offsetMax = Vector2.zero;

            var icon = CreateIcon(card.transform, "Icon", LoadIcon(def.IconResource),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(10, 0), new Vector2(54, 54));
            if (tool == ToolId.GolfClub) icon.rectTransform.localEulerAngles = new Vector3(0, 0, 180f);

            var title = CreateText(card.transform, "Title", def.Title, 16, true, TextAnchor.UpperLeft, Color.white);
            SetRect(title.rectTransform, new Vector2(0, 1), new Vector2(0.55f, 1), new Vector2(0, 1), new Vector2(70, -10), new Vector2(0, 24));

            var badge = CreateText(card.transform, "Sub", "BAŞLANGIÇ ALETİ", 13, true, TextAnchor.LowerLeft, new Color(0.56f, 0.88f, 0.66f));
            SetRect(badge.rectTransform, new Vector2(0, 0), new Vector2(0.55f, 0), new Vector2(0, 0), new Vector2(70, 12), new Vector2(0, 20));

            BuildSlotAssignButtons(card.transform, tool, out var btns, out var bgs, out var lbls, -10f);
            starterCards.Add(new StarterToolCardUI { Tool = tool, SlotBtns = btns, SlotBgs = bgs, SlotLabels = lbls });
        }

        private void CreateCatalogCard(Transform parent, ShopItemDef def, float yPos, float height, bool highlightGold)
        {
            var card = CreateSlicedPanel(parent, "Item_" + def.Id, highlightGold ? spCardGoldBg : spCardBg,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, yPos), new Vector2(0, height));

            // Left Icon Box
            var icon = CreateIcon(card.transform, "Icon", LoadIcon(def.IconResource),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(14, 0), new Vector2(56, 56));
            if (def.Id == ShopItemId.Slot3Unlock) icon.color = new Color(0.98f, 0.82f, 0.22f, 1f);

            // Title & Description
            var titleTxt = CreateText(card.transform, "Title", def.Title, 19, true, TextAnchor.UpperLeft,
                highlightGold ? new Color(1f, 0.90f, 0.36f) : Color.white);
            SetRect(titleTxt.rectTransform, new Vector2(0, 1), new Vector2(0.62f, 1), new Vector2(0, 1), new Vector2(82, -10), new Vector2(0, 26));

            var descTxt = CreateText(card.transform, "Desc", def.Description, 14, false, TextAnchor.LowerLeft, new Color(0.78f, 0.84f, 0.89f));
            SetRect(descTxt.rectTransform, new Vector2(0, 0), new Vector2(0.64f, 0), new Vector2(0, 0), new Vector2(82, 10), new Vector2(0, 24));

            // Status / Level Label
            var lvlTxt = CreateText(card.transform, "Level", "", 16, true, TextAnchor.MiddleCenter, new Color(1f, 0.88f, 0.42f));
            SetRect(lvlTxt.rectTransform, new Vector2(0.70f, 0.5f), new Vector2(0.70f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(115, 32));

            // Buy Button
            var buyBtn = CreateButton(card.transform, "BuyBtn", $"{def.BasePrice:N0} Altın",
                new Color(0.16f, 0.58f, 0.34f, 1f), Color.white, 17, () => PlayerWallet.Instance?.TryBuy(def.Id));
            SetRect(buyBtn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(168, 44));

            // Optional [Slot 1] [Slot 2] [Slot 3] assign row (shown once a tool is owned!)
            GameObject assignRow = null;
            Button[] sBtns = null;
            Image[] sBgs = null;
            Text[] sLbls = null;
            if (def.GrantsTool != ToolId.None)
            {
                assignRow = new GameObject("SlotAssignRow");
                assignRow.transform.SetParent(card.transform, false);
                var arRt = assignRow.AddComponent<RectTransform>();
                arRt.anchorMin = Vector2.zero; arRt.anchorMax = Vector2.one;
                arRt.offsetMin = Vector2.zero; arRt.offsetMax = Vector2.zero;
                BuildSlotAssignButtons(assignRow.transform, def.GrantsTool, out sBtns, out sBgs, out sLbls, -14f);
                assignRow.SetActive(false);
            }

            buyCards.Add(new BuyCardUI
            {
                Def = def,
                LevelText = lvlTxt,
                BtnLabel = buyBtn.GetComponentInChildren<Text>(),
                BuyBtn = buyBtn,
                BtnBg = buyBtn.GetComponent<Image>(),
                SlotAssignRow = assignRow,
                SlotBtns = sBtns,
                SlotBgs = sBgs,
                SlotLabels = sLbls
            });
        }

        private void BuildSlotAssignButtons(Transform parent, ToolId tool, out Button[] btns, out Image[] bgs, out Text[] lbls, float rightEdge)
        {
            btns = new Button[PlayerWallet.MaxSlots];
            bgs  = new Image[PlayerWallet.MaxSlots];
            lbls = new Text[PlayerWallet.MaxSlots];

            float w = 54f;
            float gap = 6f;
            for (int i = 0; i < PlayerWallet.MaxSlots; i++)
            {
                int slotIdx = i;
                float xOff = rightEdge - (PlayerWallet.MaxSlots - 1 - i) * (w + gap);
                var btn = CreateButton(parent, "AssignSlot_" + (i + 1), $"S{i + 1}",
                    new Color(0.20f, 0.25f, 0.32f, 1f), Color.white, 15, () => PlayerWallet.Instance?.AssignToolToSlot(tool, slotIdx));
                SetRect(btn.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(xOff, 0), new Vector2(w, 38));
                btns[i] = btn;
                bgs[i]  = btn.GetComponent<Image>();
                lbls[i] = btn.GetComponentInChildren<Text>();
            }
        }

        private void RefreshUI()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            if (shopCoinsText != null) shopCoinsText.text = wallet.coins.ToString("N0");

            // Refresh tab text colors cleanly
            if (tabToolsBtnBg != null)
            {
                var t = tabToolsBtnBg.GetComponentInChildren<Text>();
                if (t != null) t.color = activeTab == ShopCategory.ToolsAndSlots ? new Color(0.08f, 0.10f, 0.13f) : Color.white;
            }
            if (tabUpgradesBtnBg != null)
            {
                var t = tabUpgradesBtnBg.GetComponentInChildren<Text>();
                if (t != null) t.color = activeTab == ShopCategory.Upgrades ? new Color(0.08f, 0.10f, 0.13f) : Color.white;
            }

            // Refresh Buyable Catalog Cards
            foreach (var c in buyCards)
            {
                int lvl = wallet.GetLevel(c.Def.Id);
                bool ownedMax = lvl >= c.Def.MaxLevel;
                int price = wallet.GetPrice(c.Def);

                bool isToolCard = c.Def.GrantsTool != ToolId.None;

                if (isToolCard && ownedMax)
                {
                    c.LevelText.text = "SAHİP";
                    c.LevelText.color = new Color(0.45f, 0.92f, 0.58f);
                    c.BuyBtn.gameObject.SetActive(false);
                    if (c.SlotAssignRow != null)
                    {
                        c.SlotAssignRow.SetActive(true);
                        RefreshSlotButtons(wallet, c.Def.GrantsTool, c.SlotBtns, c.SlotBgs, c.SlotLabels);
                    }
                }
                else
                {
                    if (c.SlotAssignRow != null) c.SlotAssignRow.SetActive(false);
                    c.BuyBtn.gameObject.SetActive(true);

                    if (c.Def.Id == ShopItemId.Slot3Unlock)
                    {
                        c.LevelText.text = ownedMax ? "AÇILDI" : "KİLİTLİ";
                        c.LevelText.color = ownedMax ? new Color(0.45f, 0.92f, 0.58f) : new Color(0.98f, 0.78f, 0.24f);
                    }
                    else
                    {
                        c.LevelText.text = c.Def.MaxLevel > 1
                            ? $"Lv. {lvl}/{c.Def.MaxLevel}"
                            : (ownedMax ? "AKTİF" : "YOK");
                        c.LevelText.color = ownedMax ? new Color(0.45f, 0.92f, 0.58f) : new Color(1f, 0.88f, 0.42f);
                    }

                    if (ownedMax)
                    {
                        c.BtnLabel.text = c.Def.Id == ShopItemId.Slot3Unlock ? "AÇIK" : "ALINDI";
                        c.BuyBtn.interactable = false;
                        c.BtnBg.color = new Color(0.24f, 0.30f, 0.34f, 1f);
                    }
                    else
                    {
                        bool canAfford = wallet.coins >= price;
                        c.BtnLabel.text = c.Def.Id == ShopItemId.Slot3Unlock
                            ? $"{price:N0} Altın — AÇ"
                            : $"{price:N0} Altın";
                        c.BuyBtn.interactable = canAfford;
                        c.BtnBg.color = canAfford
                            ? (c.Def.Id == ShopItemId.Slot3Unlock ? new Color(0.86f, 0.64f, 0.12f, 1f) : new Color(0.16f, 0.58f, 0.34f, 1f))
                            : new Color(0.42f, 0.24f, 0.24f, 1f);
                    }
                }
            }

            // Refresh Starter Tools Strip
            foreach (var sc in starterCards)
            {
                RefreshSlotButtons(wallet, sc.Tool, sc.SlotBtns, sc.SlotBgs, sc.SlotLabels);
            }
        }

        private void RefreshSlotButtons(PlayerWallet wallet, ToolId tool, Button[] btns, Image[] bgs, Text[] lbls)
        {
            if (btns == null) return;
            for (int i = 0; i < PlayerWallet.MaxSlots; i++)
            {
                bool unlocked = wallet.IsSlotUnlocked(i);
                bool equippedHere = unlocked && wallet.slots[i] == tool;

                btns[i].interactable = unlocked;
                if (!unlocked)
                {
                    lbls[i].text = "Kilit";
                    lbls[i].color = new Color(0.60f, 0.64f, 0.70f);
                    bgs[i].color = new Color(0.16f, 0.18f, 0.22f, 0.9f);
                }
                else if (equippedHere)
                {
                    lbls[i].text = $"Slot {i + 1}";
                    lbls[i].color = new Color(0.08f, 0.10f, 0.14f);
                    bgs[i].color = new Color(0.96f, 0.80f, 0.20f, 1f);
                }
                else
                {
                    lbls[i].text = $"S{i + 1}";
                    lbls[i].color = Color.white;
                    bgs[i].color = new Color(0.22f, 0.29f, 0.38f, 1f);
                }
            }
        }

        public void ShowToast(string msg)
        {
            if (toastRoot == null || toastText == null) return;
            toastText.text = msg;
            toastRoot.SetActive(true);
            toastTimer = 3.4f;
        }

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
