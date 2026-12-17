using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace GolfPrototype
{
    /// <summary>
    /// Kulüp Mağazası (Konsept A): golf çantası gibi dikişli yeşil panel.
    /// - ALETLER & SLOTLAR: solda 6 ürün kartı + 3. slot şeridi, sağda skor kartı gibi ürün detayı.
    /// - KARAKTER YÜKSELTMELERİ: solda 3 dal x 4 kademe yetenek ağacı, sağda yetenek detayı.
    /// Alışveriş kuralları PlayerWallet'tadır; burası yalnızca gösterir ve tıklamaları iletir.
    /// </summary>
    public class GolfShopUI : MonoBehaviour
    {
        public static GolfShopUI Instance { get; private set; }

        public bool IsOpen { get; private set; }

        // --- Renkler ---
        private static readonly Color ColPanel     = ShopArt.Hex("#173d2c");
        private static readonly Color ColPanelDark = ShopArt.Hex("#12321f");
        private static readonly Color ColPanelDeep = ShopArt.Hex("#0f2a1e");
        private static readonly Color ColFelt      = ShopArt.Hex("#24543d");
        private static readonly Color ColFeltLine  = ShopArt.Hex("#5e9476");
        private static readonly Color ColPiping    = ShopArt.Hex("#e9d9a8");
        private static readonly Color ColPaper     = ShopArt.Hex("#fbf4e2");
        private static readonly Color ColPaperLine = ShopArt.Hex("#d8c99c");
        private static readonly Color ColPaperOff  = ShopArt.Hex("#e6dcc0");
        private static readonly Color ColGold      = ShopArt.Hex("#e2b23c");
        private static readonly Color ColGoldText  = ShopArt.Hex("#f2c14e");
        private static readonly Color ColCreamText = ShopArt.Hex("#fff6dc");
        private static readonly Color ColMintText  = ShopArt.Hex("#b9d8c2");
        private static readonly Color ColInk       = ShopArt.Hex("#1e2b22");
        private static readonly Color ColInkSoft   = ShopArt.Hex("#3a4a3f");
        private static readonly Color ColInkGold   = ShopArt.Hex("#6a5a2e");
        private static readonly Color ColGreen     = ShopArt.Hex("#2b6b47");
        private static readonly Color ColGreenDark = ShopArt.Hex("#17452c");
        private static readonly Color ColBuy       = ShopArt.Hex("#c2461a");
        private static readonly Color ColBuyDark   = ShopArt.Hex("#7d2a0c");
        private static readonly Color ColOrange    = ShopArt.Hex("#e07a2e");
        private static readonly Color ColOff       = ShopArt.Hex("#716b5c");
        private static readonly Color ColOffDark   = ShopArt.Hex("#4a463b");

        private const string IdleLine = "Mağaza Görevlisi: “Ne lazımsa buradan veriyorum, içeri girmek yok!”";
        private const float BodyW = 1124f;
        private const float BodyH = 566f;

        private static readonly NumberFormatInfo TrNumbers = new NumberFormatInfo { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };
        private static string Num(int n) => n.ToString("N0", TrNumbers);

        private Font titleFont; // başlıklar ve fiyatlar
        private Font bodyFont;
        private FontStyle titleStyle;
        private readonly Dictionary<string, Sprite> iconCache = new Dictionary<string, Sprite>();

        private FPSController fpsController;

        // --- Ekran yazıları ---
        private RectTransform interactPrompt;
        private Text interactPromptText;
        private RectTransform toast;
        private Text toastText;
        private float toastTimer;

        // --- Pencere ---
        private GameObject modalDimmer;
        private GameObject shopPanel;
        private Text attendantLine;
        private Image coinPillRing;
        private Image coinPillFill;
        private Image coinPillIcon;
        private Text coinPillText;
        private Text coinPillUnit;
        private Text capacityText;
        private TabUI toolsTab;
        private TabUI upgradesTab;
        private GameObject toolsRoot;
        private GameObject upgradesRoot;
        private ShopCategory activeTab = ShopCategory.ToolsAndSlots;

        private class TabUI
        {
            public Image Bg;
            public Image Icon;
            public Text Label;
            public float X;
            public float Width;
        }

        /// <summary>Altında koyu kenarı olan, kabartma gibi duran düğme: yazı + isteğe bağlı fiyat.</summary>
        private class SlabButton
        {
            public Button Button;
            public Image Face;
            public Image Edge;
            public Text Label;
            public Image Divider;
            public Image Coin;
            public Text Price;

            public void Show(bool visible)
            {
                Button.gameObject.SetActive(visible);
                Edge.gameObject.SetActive(visible);
            }
        }

        // --- Aletler sekmesi ---
        private class ProductUI
        {
            public ShopItemId? ShopId;   // satın alınıyorsa
            public ToolId Tool;          // elde tutulan aletse
            public Image Border;
            public Image Fill;
            public Image Edge;
            public GameObject Ribbon;
            public GameObject OwnedBadge;
            public Text OwnedText;
            public Image Coin;
            public Text Price;
        }

        private readonly List<ProductUI> products = new List<ProductUI>(); // son eleman 3. slot şeridi
        private int selectedProduct = 2; // Su Kepçesi

        private SlabButton unlockButton;
        private GameObject unlockedBadge;
        private StitchBorder lockStripStitch;
        private Image lockStripIcon;

        private Image detailIcon;
        private RectTransform detailIconRt;
        private Vector2 detailIconPos;
        private Text detailTag;
        private Text detailTitle;
        private Text detailSub;
        private Text detailDesc;
        private readonly Text[] statLabels = new Text[4];
        private readonly Text[] statValues = new Text[4];
        private readonly Image[,] statBars = new Image[4, 8];
        private SlabButton buyButton;
        private readonly SlabButton[] slotButtons = new SlabButton[PlayerWallet.MaxSlots];

        // --- Yükseltmeler sekmesi ---
        private class SkillNodeUI
        {
            public SkillDef Def;
            public Image Border;
            public Image Fill;
            public Image Icon;
            public Image Lock;
            public Text Name;
            public Text Status;
            public Image Connector;
        }

        private readonly List<SkillNodeUI> skillNodes = new List<SkillNodeUI>();
        private SkillId selectedSkill = SkillId.FatigueReduction;
        private Text athleteLevel;
        private Image skillIcon;
        private Text skillTitle;
        private Text skillLevel;
        private readonly Image[] skillPips = new Image[5];
        private Text skillCurrent;
        private Text skillNext;
        private Text skillPrereq;
        private SlabButton upgradeButton;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            InitFonts();
        }

        private void InitFonts()
        {
            var installed = new HashSet<string>(Font.GetOSInstalledFontNames());
            titleFont = PickFont("UI/Fonts/LilitaOne-Regular", installed, "Arial Rounded MT Bold", "Segoe UI Black", "Arial Black");
            titleStyle = titleFont.name.StartsWith("Lilita") ? FontStyle.Normal : FontStyle.Bold; // yedek yazı tipi ince kalıyor
            bodyFont = PickFont("UI/Fonts/Nunito-ExtraBold", installed, "Avenir Next", "Segoe UI", "Arial");
        }

        /// <summary>Önce projedeki yazı tipi, yoksa bilgisayarda kurulu olanlardan ilki.</summary>
        private static Font PickFont(string resource, HashSet<string> installed, params string[] names)
        {
            var font = Resources.Load<Font>(resource);
            if (font != null) return font;
            foreach (string n in names)
            {
                if (installed.Contains(n)) return Font.CreateDynamicFontFromOSFont(n, 24);
            }
            return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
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
                if (toastTimer <= 0f) ClearMessage();
            }

            // Seçili ürün manzaranın önünde hafifçe süzülür
            if (IsOpen && activeTab == ShopCategory.ToolsAndSlots && detailIconRt != null)
            {
                detailIconRt.anchoredPosition = detailIconPos + new Vector2(0f, Mathf.Sin(Time.unscaledTime * 2.5f) * 4f);
            }
        }

        // =====================================================================
        // DIŞARIYA AÇIK KISIM
        // =====================================================================
        public void SetInteractPrompt(bool visible, string message)
        {
            if (interactPrompt == null) return;
            interactPrompt.gameObject.SetActive(visible && !IsOpen);
            if (string.IsNullOrEmpty(message)) return;

            // "[F] Görevliyle konuş" → tuş altın renkli
            int end = message.StartsWith("[") ? message.IndexOf(']') : -1;
            interactPromptText.text = end > 0
                ? $"<color=#F2C14E>{message.Substring(0, end + 1)}</color>{message.Substring(end + 1)}"
                : message;
            interactPrompt.sizeDelta = new Vector2(interactPromptText.preferredWidth + 64f, 54f);
        }

        public void ToggleShop() => SetShopOpen(!IsOpen);

        public void SetShopOpen(bool open)
        {
            if (IsOpen == open) return;

            // Mağazaya girilmez: alışveriş yalnızca kapıdaki görevliyle konuşarak yapılır
            // ([M] / HUD butonu da sadece görevlinin yanındayken çalışır).
            if (open && !ShopkeeperInteractable.IsPlayerInRange && FindFirstObjectByType<ShopkeeperInteractable>() != null)
            {
                ShowToast("Alışveriş için mağaza kapısındaki görevliyle konuş!");
                return;
            }

            IsOpen = open;
            ClearMessage();

            if (modalDimmer != null) modalDimmer.SetActive(IsOpen);
            if (shopPanel != null) shopPanel.SetActive(IsOpen);
            if (interactPrompt != null && IsOpen) interactPrompt.gameObject.SetActive(false);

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

        /// <summary>Mağaza açıkken mesaj başlığın altındaki satırda, kapalıyken ekranın üstünde çıkar.</summary>
        public void ShowToast(string msg)
        {
            if (toast == null) return;
            toastTimer = 3.4f;
            if (IsOpen)
            {
                attendantLine.text = msg;
                attendantLine.color = ColGoldText;
                return;
            }
            toastText.text = msg;
            toast.sizeDelta = new Vector2(Mathf.Min(toastText.preferredWidth + 64f, 1100f), 50f);
            toast.gameObject.SetActive(true);
        }

        private void ClearMessage()
        {
            toastTimer = 0f;
            if (toast != null) toast.gameObject.SetActive(false);
            if (attendantLine != null)
            {
                attendantLine.text = IdleLine;
                attendantLine.color = ColMintText;
            }
        }

        // =====================================================================
        // PENCERE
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

            interactPrompt = CreateBanner(canvasObj.transform, "InteractPrompt", new Vector2(0.5f, 0f), new Vector2(0f, 152f), 54f, 20, Color.white, out interactPromptText);
            toast = CreateBanner(canvasObj.transform, "ToastBanner", new Vector2(0.5f, 1f), new Vector2(0f, -108f), 50f, 18, ColCreamText, out toastText);

            // Arka plan karartması; pencerenin dışına tıklamak mağazayı kapatır
            modalDimmer = new GameObject("ShopBackdropDimmer");
            modalDimmer.transform.SetParent(canvasObj.transform, false);
            var dim = modalDimmer.AddComponent<Image>();
            dim.color = new Color(0.03f, 0.07f, 0.055f, 0.62f);
            Stretch(dim.rectTransform, 0f);
            var dimBtn = modalDimmer.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(() => SetShopOpen(false));
            modalDimmer.SetActive(false);

            shopPanel = new GameObject("GolfShopModal");
            shopPanel.transform.SetParent(canvasObj.transform, false);
            var rt = shopPanel.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(1200f, 820f);

            var shadow = Box(shopPanel.transform, "Shadow", ShopArt.SoftShadow(), new Color(0f, 0f, 0f, 0.55f), -70f, -40f, 1340f, 960f);
            shadow.raycastTarget = false;
            Box(shopPanel.transform, "Rim", ShopArt.Round(36), ColPanelDeep, -8f, -8f, 1216f, 836f).raycastTarget = true;
            Box(shopPanel.transform, "Piping", ShopArt.Round(28), ColPiping, 0f, 0f, 1200f, 820f);
            var face = Box(shopPanel.transform, "Face", ShopArt.Round(24), ColPanel, 4f, 4f, 1192f, 812f).transform;
            Stitches(face, 10f, 10f, 1172f, 792f, 18f, 2f, new Color(ColPiping.r, ColPiping.g, ColPiping.b, 0.28f));

            BuildHeader(face);
            BuildTabs(face);

            toolsRoot = Group(face, "TabToolsContent", 34f, 173f, BodyW, BodyH);
            upgradesRoot = Group(face, "TabUpgradesContent", 34f, 173f, BodyW, BodyH);
            BuildToolsTab(toolsRoot.transform);
            BuildUpgradesTab(upgradesRoot.transform);
            BuildFooter(face);

            SwitchTab(ShopCategory.ToolsAndSlots);
            shopPanel.SetActive(false);
        }

        private void BuildHeader(Transform p)
        {
            Box(p, "EmblemRing", ShopArt.Round(31), ColGold, 34f, 22f, 62f, 62f);
            Box(p, "EmblemFace", ShopArt.Round(27), ColPaper, 38f, 26f, 54f, 54f);
            Picture(p, "EmblemFlag", ShopArt.Flag(), 48f, 35f, 34f, 34f);

            var title = Label(p, "Title", "Kulüp Mağazası", 44, TextAnchor.MiddleLeft, ColCreamText, 114f, 13f, 640f, 50f, true);
            var sh = title.gameObject.AddComponent<Shadow>();
            sh.effectColor = ShopArt.Hex("#0b2218");
            sh.effectDistance = new Vector2(0f, -3f);

            attendantLine = Label(p, "AttendantLine", IdleLine, 17, TextAnchor.MiddleLeft, ColMintText, 114f, 66f, 740f, 24f);
            Fit(attendantLine, 12);

            // Genişliği altın sayısına göre ayarlanır (bkz. LayoutCoinPill)
            coinPillRing = Box(p, "CoinPillRing", ShopArt.Round(26), ShopArt.Hex("#2f6a4c"), 0f, 27f, 100f, 52f);
            coinPillFill = Box(p, "CoinPill", ShopArt.Round(24), ColPanelDeep, 0f, 29f, 96f, 48f);
            coinPillIcon = Picture(p, "CoinIcon", LoadIcon("UI/Icons/icon_coin"), 0f, 33f, 40f, 40f);
            coinPillText = Label(p, "CoinText", "0", 28, TextAnchor.MiddleLeft, Color.white, 0f, 29f, 120f, 48f, true);
            coinPillUnit = Label(p, "CoinUnit", "ALTIN", 15, TextAnchor.MiddleLeft, ColGoldText, 0f, 30f, 70f, 48f);

            Box(p, "CloseRing", ShopArt.Round(26), ColPiping, 1106f, 27f, 52f, 52f);
            var close = Box(p, "CloseBtn", ShopArt.Round(23), ColPaper, 1109f, 30f, 46f, 46f);
            MakeButton(close, () => SetShopOpen(false));
            var x = Picture(close.transform, "Cross", ShopArt.Cross(), 13f, 13f, 20f, 20f);
            x.color = ColPanel;
        }

        private void LayoutCoinPill()
        {
            const float right = 1088f;
            float textW = Mathf.Ceil(coinPillText.preferredWidth), unitW = Mathf.Ceil(coinPillUnit.preferredWidth);
            float w = 8f + 40f + 10f + textW + 8f + unitW + 20f;
            float x = right - w;
            Place(coinPillRing.rectTransform, x, 27f, w, 52f);
            Place(coinPillFill.rectTransform, x + 2f, 29f, w - 4f, 48f);
            Place(coinPillIcon.rectTransform, x + 8f, 33f, 40f, 40f);
            Place(coinPillText.rectTransform, x + 58f, 29f, textW + 4f, 48f);
            Place(coinPillUnit.rectTransform, x + 66f + textW, 30f, unitW + 4f, 48f);
        }

        private void BuildTabs(Transform p)
        {
            toolsTab = CreateTab(p, "TabTools", "ALETLER & SLOTLAR", "UI/Icons/icon_tab_gear", 34f, ShopCategory.ToolsAndSlots);
            upgradesTab = CreateTab(p, "TabUpgrades", "KARAKTER YÜKSELTMELERİ", "UI/Icons/icon_tab_person", 34f + toolsTab.Width + 10f, ShopCategory.Upgrades);
            Box(p, "TabLine", null, ColGold, 0f, 148f, 1192f, 3f);

            capacityText = Label(p, "Capacity", "", 16, TextAnchor.MiddleRight, ColMintText, 858f, 104f, 300f, 36f);
        }

        private TabUI CreateTab(Transform p, string name, string label, string icon, float x, ShopCategory tab)
        {
            var ui = new TabUI { X = x };
            ui.Bg = Box(p, name, ShopArt.RoundTop(14), ColFelt, x, 104f, 100f, 44f);
            MakeButton(ui.Bg, () => SwitchTab(tab));
            ui.Icon = Picture(ui.Bg.transform, "Glyph", LoadIcon(icon), 24f, 12f, 20f, 20f);
            ui.Label = Label(ui.Bg.transform, "Label", label, 17, TextAnchor.MiddleLeft, Color.white, 54f, 0f, 340f, 44f);
            ui.Width = Mathf.Ceil(ui.Label.preferredWidth) + 54f + 24f;
            return ui;
        }

        private static void StyleTab(TabUI t, bool active)
        {
            // Seçili sekme altın renkli ve biraz daha yüksek
            float h = active ? 50f : 44f;
            Place(t.Bg.rectTransform, t.X, 148f - h, t.Width, h);
            Place(t.Icon.rectTransform, 24f, h * 0.5f - 10f, 20f, 20f);
            Place(t.Label.rectTransform, 54f, 0f, t.Width - 54f, h);
            t.Bg.color = active ? ColGold : ColFelt;
            t.Icon.color = t.Label.color = active ? ShopArt.Hex("#1b1405") : ShopArt.Hex("#e6f2ea");
        }

        private void SwitchTab(ShopCategory tab)
        {
            activeTab = tab;
            bool tools = tab == ShopCategory.ToolsAndSlots;
            toolsRoot.SetActive(tools);
            upgradesRoot.SetActive(!tools);
            StyleTab(toolsTab, tools);
            StyleTab(upgradesTab, !tools);
            RefreshUI();
        }

        private void BuildFooter(Transform p)
        {
            const float y = 760f;
            float x = 34f;
            x = Key(p, x, y, "1");
            x = Key(p, x, y, "2");
            x = Key(p, x, y, "3");
            x = Caption(p, x, y, "Alet seç");

            x = Key(p, x + 14f, y, "Tab");
            x = Caption(p, x, y, "Görevler");

            x = Key(p, x + 14f, y, "F");
            x = Key(p, x, y, "Esc");
            Caption(p, x, y, "Mağazayı kapat");

            var bonus = Box(p, "BonusCoinsBtn", ShopArt.Round(8), ColFelt, 988f, y - 3f, 170f, 32f);
            MakeButton(bonus, () => PlayerWallet.Instance?.AddBonusCoins(500));
            Label(bonus.transform, "Label", "+500 test altını", 15, TextAnchor.MiddleCenter, ShopArt.Hex("#e6f2ea"), 0f, 0f, 170f, 32f);
        }

        private float Key(Transform p, float x, float y, string key)
        {
            float w = key.Length > 1 ? 44f : 28f;
            Box(p, "Key_" + key, ShopArt.Round(7), ShopArt.Hex("#4b7d63"), x, y - 1f, w, 28f);
            Box(p, "KeyFace_" + key, ShopArt.Round(5), ColPanelDeep, x + 2f, y + 1f, w - 4f, 24f);
            Label(p, "KeyText_" + key, key, 14, TextAnchor.MiddleCenter, Color.white, x, y - 1f, w, 28f);
            return x + w + 6f;
        }

        private float Caption(Transform p, float x, float y, string text)
        {
            var t = Label(p, "Cap_" + text, text, 16, TextAnchor.MiddleLeft, ShopArt.Hex("#cfe3d6"), x + 2f, y - 1f, 200f, 28f);
            return x + 2f + Mathf.Ceil(t.preferredWidth) + 8f;
        }

        // =====================================================================
        // SEKME 1: ALETLER & SLOTLAR
        // =====================================================================
        private void BuildToolsTab(Transform p)
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            const float cardW = 209f, cardH = 216f, gap = 16f;
            var entries = new (ShopItemId? shop, ToolId tool)[]
            {
                (ShopItemId.BeltPouch, ToolId.None),
                (ShopItemId.Tool_MiniRoller, ToolId.MiniRoller),
                (ShopItemId.Tool_WaterScoopNet, ToolId.WaterScoopNet),
                (ShopItemId.Tool_MedRoller, ToolId.MedRoller),
                (null, ToolId.Grabber),
                (null, ToolId.GolfClub),
            };
            for (int i = 0; i < entries.Length; i++)
            {
                BuildCard(p, i, entries[i].shop, entries[i].tool, (i % 3) * (cardW + gap), (i / 3) * (cardH + gap), cardW, cardH);
            }
            BuildLockStrip(p, 464f);
            BuildProductDetail(p, 684f, 440f);
        }

        private void BuildCard(Transform p, int index, ShopItemId? shop, ToolId tool, float x, float y, float w, float h)
        {
            var ui = new ProductUI { ShopId = shop, Tool = tool };
            Describe(ui, out string title, out _, out _, out string icon);

            ui.Edge = Box(p, "CardEdge_" + index, ShopArt.Round(18), ColPanelDeep, x, y + 5f, w, h);
            ui.Border = Box(p, "Card_" + index, ShopArt.Round(18), ColPaper, x, y, w, h);
            MakeButton(ui.Border, () => SelectProduct(index));
            var c = ui.Border.transform;
            ui.Fill = Box(c, "Fill", ShopArt.Round(15), ColPaper, 3f, 3f, w - 6f, h - 6f);

            var pic = Picture(c, "Icon", LoadIcon(icon), (w - 122f) * 0.5f, 12f, 122f, 122f);
            ui.Border.gameObject.AddComponent<ShopCardHover>().icon = pic.rectTransform;

            var name = Label(c, "Title", title, 18, TextAnchor.MiddleCenter, ColInk, 8f, 138f, w - 16f, 26f);
            Fit(name, 13);

            ui.Coin = Picture(c, "Coin", LoadIcon("UI/Icons/icon_coin"), 0f, 170f, 28f, 28f);
            ui.Price = Label(c, "Price", "0", 23, TextAnchor.MiddleLeft, ColInk, 0f, 168f, 120f, 32f, true);

            var badge = Box(c, "OwnedBadge", ShopArt.Round(8), ColGreen, (w - 125f) * 0.5f, 169f, 125f, 30f);
            Box(badge.transform, "BadgeFill", ShopArt.Round(6), ShopArt.Hex("#eef7ef"), 2f, 2f, 121f, 26f);
            ui.OwnedText = Label(badge.transform, "BadgeText", "", 15, TextAnchor.MiddleCenter, ShopArt.Hex("#1f5a3a"), 0f, 0f, 125f, 30f);
            ui.OwnedBadge = badge.gameObject;

            ui.Ribbon = Picture(c, "Ribbon", ShopArt.Ribbon(), w - 44f, -3f, 30f, 38f).gameObject;
            products.Add(ui);
        }

        private void BuildLockStrip(Transform p, float y)
        {
            int index = products.Count;
            var ui = new ProductUI { ShopId = ShopItemId.Slot3Unlock, Tool = ToolId.None };
            const float w = 659f, h = 102f;

            ui.Fill = Box(p, "Slot3Strip", ShopArt.Round(18), ColPanelDark, 0f, y, w, h);
            MakeButton(ui.Fill, () => SelectProduct(index));
            var c = ui.Fill.transform;
            lockStripStitch = Stitches(c, 0f, 0f, w, h, 18f, 2f, ColFeltLine);

            Box(c, "SlotTile", ShopArt.Round(14), ColFelt, 18f, 20f, 62f, 62f);
            lockStripIcon = Picture(c, "SlotLock", null, 24f, 26f, 50f, 50f);
            Box(c, "SlotNumber", ShopArt.Round(6), ColPaper, 10f, 12f, 24f, 24f);
            Label(c, "SlotNumberText", "3", 15, TextAnchor.MiddleCenter, ColPanel, 10f, 12f, 24f, 24f);

            Label(c, "Title", "3. Ekipman Slotu", 20, TextAnchor.MiddleLeft, Color.white, 98f, 23f, 330f, 28f);
            Fit(Label(c, "Sub", "Aynı anda üç alet taşı: 1, 2 ve 3 ile değiştir.", 15, TextAnchor.MiddleLeft, ColMintText, 98f, 51f, 330f, 24f), 12);

            unlockButton = CreateSlab(c, "UnlockBtn", 438f, 25f, 203f, 48f, 12, 4f, 18, 20, () => { SelectProduct(index); PlayerWallet.Instance?.TryBuy(ShopItemId.Slot3Unlock); });
            StyleSlab(unlockButton, ColPaper, ShopArt.Hex("#b9a979"), ColInk);

            var badge = Box(c, "UnlockedBadge", ShopArt.Round(10), ColGreen, 521f, 31f, 120f, 40f);
            Label(badge.transform, "Text", "✓ AÇIK", 17, TextAnchor.MiddleCenter, Color.white, 0f, 0f, 120f, 40f);
            unlockedBadge = badge.gameObject;

            products.Add(ui);
        }

        private void BuildProductDetail(Transform p, float x, float w)
        {
            const float artH = 170f;
            Box(p, "DetailEdge", ShopArt.Round(20), ShopArt.Hex("#0d2519"), x, 6f, w, BodyH);
            var c = Box(p, "DetailCard", ShopArt.Round(20), ColPaper, x, 0f, w, BodyH).transform;

            var art = Picture(c, "Diorama", ShopArt.Diorama((int)w, (int)artH, 20), 0f, 0f, w, artH);
            art.preserveAspect = false;
            var blob = Picture(c, "IconShadow", ShopArt.SoftShadow(), w * 0.5f - 64f, 140f, 128f, 26f);
            blob.preserveAspect = false;
            blob.color = new Color(0f, 0f, 0f, 0.38f);
            detailIcon = Picture(c, "HeroIcon", null, w * 0.5f - 75f, 5f, 150f, 150f);
            detailIconRt = detailIcon.rectTransform;
            detailIconPos = detailIconRt.anchoredPosition;

            Box(c, "TagBg", ShopArt.Round(6), ColPanel, 14f, 12f, 104f, 26f);
            detailTag = Label(c, "Tag", "ALET", 14, TextAnchor.MiddleCenter, ColCreamText, 14f, 12f, 104f, 26f);

            const float pad = 22f;
            float inner = w - pad * 2f;
            detailTitle = Label(c, "Title", "", 30, TextAnchor.MiddleLeft, ColPanel, pad, 182f, inner, 38f, true);
            Fit(detailTitle, 20);
            detailSub = Label(c, "Sub", "", 16, TextAnchor.MiddleLeft, ColInkGold, pad, 219f, inner, 22f);
            detailDesc = Label(c, "Desc", "", 15, TextAnchor.UpperLeft, ColInkSoft, pad, 246f, inner, 66f);
            detailDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
            Fit(detailDesc, 12);

            // Skor kartı satırları
            const float top = 320f, rowH = 36f;
            Box(c, "ScoreTop", null, ColPaperLine, pad, top, inner, 2f);
            for (int r = 0; r < 4; r++)
            {
                float ry = top + 2f + r * rowH;
                statLabels[r] = Label(c, "StatLabel_" + r, "", 15, TextAnchor.MiddleLeft, ColInk, pad, ry, 112f, rowH);
                statValues[r] = Label(c, "StatValue_" + r, "", 15, TextAnchor.MiddleRight, ColInk, pad + 112f, ry, 98f, rowH);
                Fit(statLabels[r], 12);
                Fit(statValues[r], 12);
                const float barsX = 224f;
                float barW = (inner - barsX - 7f * 4f) / 8f;
                for (int b = 0; b < 8; b++)
                {
                    statBars[r, b] = Box(c, $"Bar_{r}_{b}", ShopArt.Round(3), ColPaperOff, pad + barsX + b * (barW + 4f), ry + rowH * 0.5f - 6f, barW, 12f);
                }
                DashedLine(c, pad, ry + rowH - 1f, inner);
            }

            const float btnY = BodyH - 64f - 23f;
            buyButton = CreateSlab(c, "BuyBtn", pad, btnY, inner, 64f, 16, 5f, 23, 25, BuySelected);
            float sw = (inner - 20f) / PlayerWallet.MaxSlots;
            for (int s = 0; s < PlayerWallet.MaxSlots; s++)
            {
                int slot = s;
                slotButtons[s] = CreateSlab(c, "SlotBtn_" + (s + 1), pad + s * (sw + 10f), btnY, sw, 64f, 14, 5f, 17, 17, () => AssignSelectedToSlot(slot));
            }
        }

        private void SelectProduct(int index)
        {
            selectedProduct = index;
            RefreshUI();
        }

        private void BuySelected()
        {
            var ui = products[selectedProduct];
            if (ui.ShopId.HasValue) PlayerWallet.Instance?.TryBuy(ui.ShopId.Value);
        }

        private void AssignSelectedToSlot(int slot)
        {
            var ui = products[selectedProduct];
            if (ui.Tool != ToolId.None) PlayerWallet.Instance?.AssignToolToSlot(ui.Tool, slot);
        }

        /// <summary>Ürünün adı, alt başlığı, açıklaması ve resmi. "Su Kepçesi (Nehir Filesi)" ikiye ayrılır.</summary>
        private static void Describe(ProductUI ui, out string title, out string sub, out string desc, out string icon)
        {
            title = sub = desc = icon = "";
            var wallet = PlayerWallet.Instance;
            var tool = wallet.GetToolDef(ui.Tool);
            var item = ui.ShopId.HasValue ? wallet.Catalog.Find(d => d.Id == ui.ShopId.Value) : null;
            if (tool != null)
            {
                title = tool.Title; sub = tool.ShortDesc; desc = tool.LongDesc; icon = tool.IconResource;
            }
            else if (item != null)
            {
                title = item.Title; sub = item.Subtitle; desc = item.Description; icon = item.IconResource;
            }

            int open = title.IndexOf('(');
            if (open > 0)
            {
                sub = title.Substring(open + 1).TrimEnd(')', ' ') + " • " + sub;
                title = title.Substring(0, open).TrimEnd();
            }
        }

        // =====================================================================
        // SEKME 2: KARAKTER YÜKSELTMELERİ
        // =====================================================================
        private void BuildUpgradesTab(Transform p)
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            const float boardW = 712f;
            var board = Box(p, "SkillBoard", ShopArt.Round(18), ColPanelDark, 0f, 0f, boardW, BodyH + 6f).transform;
            Stitches(board, 0f, 0f, boardW, BodyH + 6f, 18f, 2f, ColFeltLine);

            const float node = 68f, rootX = 66f, trunkX = 126f;
            float[] rowY = { 84f, 268f, 452f };
            float[] colX = { 204f, 344f, 484f, 624f };
            string[] branches = { "DAYANIKLILIK & KONDİSYON", "TOPLAMA HIZI & VERİMLİLİK", "MOBİLİTE & KAPASİTE" };

            Box(board, "TrunkStub", null, ColGold, rootX, rowY[1] - 1.5f, trunkX - rootX, 3f);
            Box(board, "TrunkSpine", null, ColGold, trunkX - 1.5f, rowY[0] - 1.5f, 3f, rowY[2] - rowY[0] + 3f);
            for (int b = 0; b < 3; b++)
            {
                Box(board, "BranchFeed_" + b, null, ColGold, trunkX, rowY[b] - 1.5f, colX[0] - trunkX, 3f);
                Label(board, "BranchTitle_" + b, branches[b], 14, TextAnchor.MiddleCenter, ColGoldText, 170f, rowY[b] - 66f, 488f, 24f);
            }

            Box(board, "AthleteRing", ShopArt.Round(36), ColGold, rootX - 36f, rowY[1] - 36f, 72f, 72f);
            Box(board, "AthleteFace", ShopArt.Round(32), ColFelt, rootX - 32f, rowY[1] - 32f, 64f, 64f);
            Picture(board, "AthleteIcon", LoadIcon("UI/Icons/icon_skill_golfer"), rootX - 23f, rowY[1] - 23f, 46f, 46f);
            Label(board, "AthleteName", "Kulüp\nSporcusu", 14, TextAnchor.UpperCenter, Color.white, rootX - 56f, rowY[1] + 40f, 112f, 38f);
            athleteLevel = Label(board, "AthleteLevel", "", 14, TextAnchor.UpperCenter, ColGoldText, rootX - 56f, rowY[1] + 77f, 112f, 20f);

            foreach (var def in wallet.SkillCatalog)
            {
                float cx = colX[def.TierIndex], cy = rowY[(int)def.Branch];
                var ui = new SkillNodeUI { Def = def };
                if (def.TierIndex > 0)
                {
                    float from = colX[def.TierIndex - 1] + node * 0.5f;
                    ui.Connector = Box(board, "Link_" + def.Id, null, ColFeltLine, from, cy - 1.5f, cx - node * 0.5f - from, 3f);
                }

                ui.Border = Box(board, "Skill_" + def.Id, ShopArt.Round(15), ColFelt, cx - node * 0.5f, cy - node * 0.5f, node, node);
                SkillId id = def.Id;
                MakeButton(ui.Border, () => { selectedSkill = id; RefreshUI(); });
                ui.Fill = Box(ui.Border.transform, "Fill", ShopArt.Round(12), ColFelt, 3f, 3f, node - 6f, node - 6f);
                ui.Icon = Picture(ui.Border.transform, "Icon", LoadIcon(def.IconResource), 11f, 11f, 46f, 46f);
                ui.Lock = Picture(ui.Border.transform, "Lock", LoadIcon("UI/Icons/icon_lock"), 21f, 21f, 26f, 26f);

                ui.Name = Label(board, "Name_" + def.Id, def.ShortTitle, 14, TextAnchor.UpperCenter, Color.white, cx - 68f, cy + 38f, 136f, 38f);
                ui.Status = Label(board, "Status_" + def.Id, "", 14, TextAnchor.UpperCenter, ColGoldText, cx - 68f, cy + 75f, 136f, 20f);
                skillNodes.Add(ui);
            }

            BuildSkillDetail(p, 736f, 388f);
        }

        private void BuildSkillDetail(Transform p, float x, float w)
        {
            Box(p, "SkillEdge", ShopArt.Round(20), ShopArt.Hex("#0d2519"), x, 6f, w, BodyH);
            var c = Box(p, "SkillCard", ShopArt.Round(20), ColPaper, x, 0f, w, BodyH).transform;

            Box(c, "SkillBand", ShopArt.RoundTop(20), ColFelt, 0f, 0f, w, 150f);
            Box(c, "SkillRing", ShopArt.Round(58), ColGold, w * 0.5f - 58f, 17f, 116f, 116f);
            Box(c, "SkillDisc", ShopArt.Round(54), ColPanel, w * 0.5f - 54f, 21f, 108f, 108f);
            skillIcon = Picture(c, "SkillIcon", null, w * 0.5f - 38f, 37f, 76f, 76f);

            const float pad = 22f;
            float inner = w - pad * 2f;
            skillTitle = Label(c, "Title", "", 28, TextAnchor.MiddleLeft, ColPanel, pad, 164f, inner, 38f, true);
            Fit(skillTitle, 18);
            skillLevel = Label(c, "Level", "", 16, TextAnchor.MiddleLeft, ColInkGold, pad, 203f, 120f, 24f);
            for (int i = 0; i < skillPips.Length; i++)
            {
                skillPips[i] = Box(c, "Pip_" + i, ShopArt.Round(3), ColPaperOff, pad + 126f + i * 44f, 209f, 38f, 12f);
            }

            Box(c, "ScoreTop", null, ColPaperLine, pad, 238f, inner, 2f);
            Label(c, "NowLabel", "Şu an", 15, TextAnchor.UpperLeft, ColInkGold, pad, 250f, inner, 22f);
            skillCurrent = Paragraph(c, "Now", ColInk, pad, 271f, inner, 44f);
            DashedLine(c, pad, 322f, inner);
            Label(c, "NextLabel", "Sonraki seviye", 15, TextAnchor.UpperLeft, ColInkGold, pad, 332f, inner, 22f);
            skillNext = Paragraph(c, "Next", ColGreen, pad, 353f, inner, 44f);
            DashedLine(c, pad, 404f, inner);
            skillPrereq = Paragraph(c, "Prereq", ColInk, pad, 413f, inner, 44f);

            upgradeButton = CreateSlab(c, "UpgradeBtn", pad, BodyH - 87f, inner, 64f, 16, 5f, 23, 25, () => PlayerWallet.Instance?.TryUpgradeSkill(selectedSkill));
        }

        // =====================================================================
        // EKRANI GÜNCELLEME
        // =====================================================================
        private void RefreshUI()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null || coinPillText == null) return;

            coinPillText.text = Num(wallet.coins);
            LayoutCoinPill();
            capacityText.text = $"Kapasite <color=#FFFFFF>{wallet.carriedBalls} / {wallet.GetCurrentMaxCapacity()}</color> top";

            if (products.Count > 0) RefreshToolsTab(wallet);
            if (skillNodes.Count > 0) RefreshUpgradesTab(wallet);
        }

        private static bool IsOwned(PlayerWallet wallet, ProductUI ui, out int price)
        {
            price = 0;
            if (!ui.ShopId.HasValue) return true; // başlangıç aletleri
            var def = wallet.Catalog.Find(d => d.Id == ui.ShopId.Value);
            if (def == null) return false;
            price = wallet.GetPrice(def);
            return wallet.GetLevel(def.Id) >= def.MaxLevel;
        }

        private void RefreshToolsTab(PlayerWallet wallet)
        {
            for (int i = 0; i < products.Count - 1; i++)
            {
                var ui = products[i];
                bool selected = i == selectedProduct;
                bool owned = IsOwned(wallet, ui, out int price);

                Color fill = owned ? ShopArt.Hex("#e4efd9") : ColPaper;
                ui.Fill.color = fill;
                ui.Border.color = selected ? ColOrange : (owned ? ShopArt.Hex("#9cc29a") : ShopArt.Hex("#efe2bd"));
                ui.Edge.color = selected ? ShopArt.Hex("#a14d12") : ShopArt.Hex("#0d2519");
                float inset = selected ? 4f : 3f;
                var size = ui.Border.rectTransform.sizeDelta;
                Place(ui.Fill.rectTransform, inset, inset, size.x - inset * 2f, size.y - inset * 2f);
                ui.Ribbon.SetActive(selected);

                ui.OwnedBadge.SetActive(owned);
                ui.Coin.gameObject.SetActive(!owned);
                ui.Price.gameObject.SetActive(!owned);
                if (owned)
                {
                    int slot = wallet.FindToolSlot(ui.Tool);
                    ui.OwnedText.text = ui.Tool == ToolId.None ? "✓ TAKILI" : (slot >= 0 ? $"✓ SLOT {slot + 1}" : "✓ SENİN");
                }
                else
                {
                    ui.Price.text = Num(price);
                    ui.Price.color = wallet.coins >= price ? ColInk : ShopArt.Hex("#b0381a");
                    float tw = Mathf.Ceil(ui.Price.preferredWidth);
                    float x = (size.x - (28f + 6f + tw)) * 0.5f;
                    Place(ui.Coin.rectTransform, x, 170f, 28f, 28f);
                    Place(ui.Price.rectTransform, x + 34f, 168f, tw + 4f, 32f);
                }
            }

            // 3. slot şeridi
            int last = products.Count - 1;
            bool slotOpen = IsOwned(wallet, products[last], out int slotPrice);
            bool canOpen = wallet.coins >= slotPrice;
            lockStripStitch.color = selectedProduct == last ? ColOrange : ColFeltLine;
            unlockButton.Show(!slotOpen);
            unlockedBadge.SetActive(slotOpen);

            // Kutuda açılana kadar kilit, sonra 3. slottaki alet görünür
            var third = slotOpen ? wallet.GetToolDef(wallet.slots[2]) : null;
            lockStripIcon.sprite = LoadIcon(third != null ? third.IconResource : "UI/Icons/icon_lock");
            lockStripIcon.enabled = !slotOpen || third != null;
            float iconSize = slotOpen ? 52f : 34f;
            Place(lockStripIcon.rectTransform, 49f - iconSize * 0.5f, 51f - iconSize * 0.5f, iconSize, iconSize);
            if (!slotOpen)
            {
                SetSlabText(unlockButton, "Kilidi aç", Num(slotPrice));
                unlockButton.Price.color = canOpen ? ColInk : ShopArt.Hex("#b0381a");
            }

            RefreshProductDetail(wallet, products[selectedProduct], selectedProduct == last);
        }

        private void RefreshProductDetail(PlayerWallet wallet, ProductUI ui, bool isSlot)
        {
            Describe(ui, out string title, out string sub, out string desc, out string icon);
            detailTitle.text = title;
            detailSub.text = sub;
            detailDesc.text = desc;
            detailTag.text = isSlot ? "SLOT" : (ui.Tool == ToolId.None ? "AKSESUAR" : "ALET");
            detailIcon.sprite = LoadIcon(icon);
            detailIcon.color = isSlot ? ColPanel : Color.white; // kilit resmi beyaz, gökyüzünde kaybolmasın

            var tool = wallet.GetToolDef(ui.Tool);
            if (tool != null)
            {
                SetStat(0, "Kapasite", tool.CapStatText, tool.CapBars);
                SetStat(1, "Menzil", tool.RangeStatText, tool.RangeBars);
                SetStat(2, "Toplama hızı", tool.SpeedStatText, tool.SpeedBars);
                SetStat(3, "Ağırlık", tool.WeightStatText, tool.WeightBars);
            }
            else if (isSlot)
            {
                SetStat(0, "Ekstra slot", "+1 Kalıcı", 8);
                SetStat(1, "Kısayol", "3 tuşu", 8);
                SetStat(2, "Geçiş", "Anında", 7);
                SetStat(3, "Süre", "Süresiz", 8);
            }
            else
            {
                SetStat(0, "Kapasite", "+10 Top", 6);
                SetStat(1, "Uyumluluk", "Tüm aletler", 8);
                SetStat(2, "Kullanım", "Hep takılı", 8);
                SetStat(3, "Ağırlık", "Çok Hafif", 2);
            }

            bool owned = IsOwned(wallet, ui, out int price);
            bool assignable = owned && ui.Tool != ToolId.None;
            buyButton.Show(!assignable);
            for (int s = 0; s < slotButtons.Length; s++)
            {
                slotButtons[s].Show(assignable);
                if (!assignable) continue;

                bool unlocked = wallet.IsSlotUnlocked(s);
                bool here = unlocked && wallet.slots[s] == ui.Tool;
                slotButtons[s].Button.interactable = unlocked;
                if (here)           StyleSlab(slotButtons[s], ColGreen, ColGreenDark, Color.white);
                else if (unlocked)  StyleSlab(slotButtons[s], Color.white, ShopArt.Hex("#b9a979"), ColInk);
                else                StyleSlab(slotButtons[s], ColPaperOff, ColPaperLine, ColInkGold);
                string state = here ? "✓ Takılı" : (unlocked ? "Buraya tak" : "Kilitli");
                SetSlabText(slotButtons[s], $"Slot {s + 1}\n<size=14>{state}</size>", null);
            }
            if (assignable) return;

            if (owned)
            {
                buyButton.Button.interactable = false;
                StyleSlab(buyButton, ColGreen, ColGreenDark, Color.white);
                SetSlabText(buyButton, isSlot ? "✓ 3. slot açık" : "✓ Belinde takılı", null);
            }
            else if (wallet.coins >= price)
            {
                buyButton.Button.interactable = true;
                StyleSlab(buyButton, ColBuy, ColBuyDark, Color.white);
                SetSlabText(buyButton, isSlot ? "Kilidi aç" : "Satın al", Num(price));
            }
            else
            {
                buyButton.Button.interactable = false;
                StyleSlab(buyButton, ColOff, ColOffDark, Color.white);
                SetSlabText(buyButton, "Altının yetmiyor", Num(price));
            }
        }

        private void SetStat(int row, string label, string value, int bars)
        {
            statLabels[row].text = label;
            statValues[row].text = value;
            for (int b = 0; b < 8; b++) statBars[row, b].color = b < bars ? ColGreen : ColPaperOff;
        }

        private void RefreshUpgradesTab(PlayerWallet wallet)
        {
            athleteLevel.text = $"Seviye {wallet.TotalCharacterLevel}";

            foreach (var n in skillNodes)
            {
                int lvl = wallet.GetSkillLevel(n.Def.Id);
                int price = wallet.GetSkillPrice(n.Def);
                bool unlocked = wallet.IsSkillUnlocked(n.Def);
                bool maxed = lvl >= n.Def.MaxLevel;
                bool selected = n.Def.Id == selectedSkill;

                if (n.Connector != null) n.Connector.color = unlocked ? ColGold : ShopArt.Hex("#3a6650");
                n.Border.color = selected ? ColOrange : (maxed ? ShopArt.Hex("#8fd6a5") : (unlocked ? ColGold : ShopArt.Hex("#3a6650")));
                n.Fill.color = selected ? ColPaper : (maxed ? ColGreen : (unlocked ? ColFelt : ColPanel));
                n.Icon.color = unlocked ? Color.white : new Color(1f, 1f, 1f, selected ? 0.4f : 0.22f);
                n.Lock.gameObject.SetActive(!unlocked);
                n.Lock.color = selected ? ColPanel : ShopArt.Hex("#cfe3d6");
                n.Name.color = unlocked ? Color.white : ShopArt.Hex("#a9c6b5");

                if (!unlocked)      { n.Status.text = "Kilitli"; n.Status.color = ShopArt.Hex("#a9c6b5"); }
                else if (maxed)     { n.Status.text = "✓ Tamam"; n.Status.color = ShopArt.Hex("#8fd6a5"); }
                else if (lvl > 0)   { n.Status.text = $"Seviye {lvl}/{n.Def.MaxLevel}"; n.Status.color = ColGoldText; }
                else                { n.Status.text = $"{Num(price)} altın"; n.Status.color = wallet.coins >= price ? ColGoldText : ShopArt.Hex("#ffb199"); }
            }

            var sel = wallet.GetSkillDef(selectedSkill);
            if (sel == null) return;

            int cur = wallet.GetSkillLevel(sel.Id);
            int cost = wallet.GetSkillPrice(sel);
            bool open = wallet.IsSkillUnlocked(sel);
            bool full = cur >= sel.MaxLevel;

            skillIcon.sprite = LoadIcon(sel.IconResource);
            skillIcon.color = open ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            skillTitle.text = sel.Title;
            skillLevel.text = $"Seviye {cur} / {sel.MaxLevel}";
            for (int i = 0; i < skillPips.Length; i++)
            {
                skillPips[i].gameObject.SetActive(i < sel.MaxLevel);
                skillPips[i].color = i < cur ? ColGreen : ColPaperOff;
            }

            skillCurrent.text = cur <= 0
                ? "Henüz geliştirilmedi."
                : FormatSkillDesc(sel.CurrentDescFormat, sel.StepValue * cur, sel.SecondaryStepValue * cur);
            skillNext.text = full
                ? "Bu yetenek en üst seviyede."
                : FormatSkillDesc(sel.NextDescFormat, sel.StepValue * (cur + 1), sel.SecondaryStepValue * (cur + 1));

            if (sel.PrereqSkill == SkillId.None)
            {
                skillPrereq.text = "✓ Başlangıç yeteneği, herkese açık";
                skillPrereq.color = ColGreen;
            }
            else
            {
                var pre = wallet.GetSkillDef(sel.PrereqSkill);
                string need = $"{(pre != null ? pre.Title : "Önceki yetenek")} seviye {sel.PrereqLevel}";
                skillPrereq.text = open ? $"✓ {need} tamam" : $"Önce {need} olmalı (şu an {wallet.GetSkillLevel(sel.PrereqSkill)})";
                skillPrereq.color = open ? ColGreen : ShopArt.Hex("#b0381a");
            }

            bool affordable = wallet.coins >= cost;
            upgradeButton.Button.interactable = open && !full && affordable;
            if (full)
            {
                StyleSlab(upgradeButton, ColGreen, ColGreenDark, Color.white);
                SetSlabText(upgradeButton, "✓ En üst seviye", null);
            }
            else if (!open)
            {
                StyleSlab(upgradeButton, ColOff, ColOffDark, Color.white);
                SetSlabText(upgradeButton, "Kilitli", null);
            }
            else if (affordable)
            {
                StyleSlab(upgradeButton, ColBuy, ColBuyDark, Color.white);
                SetSlabText(upgradeButton, "Geliştir", Num(cost));
            }
            else
            {
                StyleSlab(upgradeButton, ColOff, ColOffDark, Color.white);
                SetSlabText(upgradeButton, "Altının yetmiyor", Num(cost));
            }
        }

        private static string FormatSkillDesc(string fmt, float v1, float v2)
        {
            try { return string.Format(fmt, v1, v2); }
            catch (FormatException) { return fmt; }
        }

        // =====================================================================
        // YAPI TAŞLARI (konumlar sol üst köşeden, tasarım birimiyle)
        // =====================================================================
        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void Stretch(RectTransform rt, float inset)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
        }

        private static GameObject Group(Transform p, string name, float x, float y, float w, float h)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(p, false);
            Place(obj.AddComponent<RectTransform>(), x, y, w, h);
            return obj;
        }

        private static Image Box(Transform p, string name, Sprite sp, Color color, float x, float y, float w, float h)
        {
            var obj = Group(p, name, x, y, w, h);
            var img = obj.AddComponent<Image>();
            img.sprite = sp;
            img.type = sp != null ? Image.Type.Sliced : Image.Type.Simple;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Image Picture(Transform p, string name, Sprite sp, float x, float y, float w, float h)
        {
            var img = Box(p, name, sp, Color.white, x, y, w, h);
            img.type = Image.Type.Simple;
            img.preserveAspect = true;
            return img;
        }

        private static StitchBorder Stitches(Transform p, float x, float y, float w, float h, float radius, float thickness, Color color)
        {
            var s = Group(p, "Stitches", x, y, w, h).AddComponent<StitchBorder>();
            s.radius = radius;
            s.thickness = thickness;
            s.color = color;
            s.raycastTarget = false;
            return s;
        }

        private static void DashedLine(Transform p, float x, float y, float w)
        {
            for (float dx = 0f; dx < w - 1f; dx += 8f)
            {
                Box(p, "Dash", null, ColPaperLine, x + dx, y, Mathf.Min(5f, w - dx), 1.5f);
            }
        }

        private Text Label(Transform p, string name, string content, int size, TextAnchor align, Color color, float x, float y, float w, float h, bool title = false)
        {
            var txt = Group(p, name, x, y, w, h).AddComponent<Text>();
            txt.font = title ? titleFont : bodyFont;
            txt.fontStyle = title ? titleStyle : FontStyle.Bold;
            txt.text = content;
            txt.fontSize = size;
            txt.alignment = align;
            txt.color = color;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        private Text Paragraph(Transform p, string name, Color color, float x, float y, float w, float h)
        {
            var txt = Label(p, name, "", 16, TextAnchor.UpperLeft, color, x, y, w, h);
            Fit(txt, 12);
            return txt;
        }

        /// <summary>Yazı kutusuna sığmazsa en az minSize'a kadar küçülür.</summary>
        private static void Fit(Text t, int minSize)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = minSize;
            t.resizeTextMaxSize = t.fontSize;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
        }

        private static Button MakeButton(Image img, UnityEngine.Events.UnityAction onClick)
        {
            img.raycastTarget = true;
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var colors = btn.colors;
            colors.disabledColor = Color.white; // kapalı düğmenin rengini StyleSlab verir
            btn.colors = colors;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(onClick);
            return btn;
        }

        private SlabButton CreateSlab(Transform p, string name, float x, float y, float w, float h, int radius, float depth, int labelSize, int priceSize, UnityEngine.Events.UnityAction onClick)
        {
            var s = new SlabButton();
            s.Edge = Box(p, name + "Edge", ShopArt.Round(radius), Color.black, x, y + depth, w, h);
            s.Face = Box(p, name, ShopArt.Round(radius), Color.white, x, y, w, h);
            s.Button = MakeButton(s.Face, onClick);
            s.Label = Label(s.Face.transform, "Label", "", labelSize, TextAnchor.MiddleCenter, Color.white, 0f, 0f, w, h);
            s.Divider = Box(s.Face.transform, "Divider", null, Color.white, 0f, 0f, 2f, h * 0.45f);
            s.Coin = Picture(s.Face.transform, "Coin", LoadIcon("UI/Icons/icon_coin"), 0f, 0f, priceSize + 4f, priceSize + 4f);
            s.Price = Label(s.Face.transform, "Price", "", priceSize, TextAnchor.MiddleLeft, Color.white, 0f, 0f, 100f, h, true);
            return s;
        }

        private static void StyleSlab(SlabButton s, Color face, Color edge, Color text)
        {
            s.Face.color = face;
            s.Edge.color = edge;
            s.Label.color = s.Price.color = text;
            s.Divider.color = new Color(text.r, text.g, text.b, 0.4f);
        }

        /// <summary>Yazıyı ve varsa fiyatı düğmenin ortasına dizer.</summary>
        private static void SetSlabText(SlabButton s, string label, string price)
        {
            bool priced = price != null;
            s.Label.text = label;
            s.Divider.gameObject.SetActive(priced);
            s.Coin.gameObject.SetActive(priced);
            s.Price.gameObject.SetActive(priced);

            Vector2 size = s.Face.rectTransform.sizeDelta;
            if (!priced)
            {
                Place(s.Label.rectTransform, 0f, 0f, size.x, size.y);
                return;
            }

            s.Price.text = price;
            const float gap = 12f;
            float lw = Mathf.Ceil(s.Label.preferredWidth), pw = Mathf.Ceil(s.Price.preferredWidth);
            float coin = s.Coin.rectTransform.sizeDelta.x, div = s.Divider.rectTransform.sizeDelta.y;
            float x = (size.x - (lw + gap + 2f + gap + coin + 6f + pw)) * 0.5f;
            Place(s.Label.rectTransform, x, 0f, lw, size.y);
            x += lw + gap;
            Place(s.Divider.rectTransform, x, (size.y - div) * 0.5f, 2f, div);
            x += 2f + gap;
            Place(s.Coin.rectTransform, x, (size.y - coin) * 0.5f, coin, coin);
            x += coin + 6f;
            Place(s.Price.rectTransform, x, 0f, pw + 4f, size.y);
        }

        private RectTransform CreateBanner(Transform p, string name, Vector2 anchor, Vector2 pos, float height, int fontSize, Color textColor, out Text text)
        {
            var ring = Box(p, name, ShopArt.Round(18), ColPiping, 0f, 0f, 540f, height);
            var rt = ring.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;

            var fill = Box(ring.transform, "Fill", ShopArt.Round(16), ColPanel, 0f, 0f, 0f, 0f);
            Stretch(fill.rectTransform, 2f);
            text = Label(ring.transform, "Text", "", fontSize, TextAnchor.MiddleCenter, textColor, 0f, 0f, 0f, 0f);
            Stretch(text.rectTransform, 0f);
            ring.gameObject.SetActive(false);
            return rt;
        }
    }
}
