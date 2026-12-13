using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace GolfPrototype
{
    public class GolfShopUI : MonoBehaviour
    {
        public static GolfShopUI Instance { get; private set; }

        public bool IsOpen { get; private set; }

        private Font uiFont;
        private Text hudCoinsText;
        private GameObject interactPromptRoot;
        private Text interactPromptText;
        private GameObject shopPanel;
        private Text shopCoinsText;
        private GameObject toastRoot;
        private Text toastText;
        private float toastTimer;

        private FPSController fpsController;

        private class CardUI
        {
            public ShopItemDef Def;
            public Text LevelText;
            public Text BtnLabel;
            public Button BuyBtn;
            public Image BtnBg;
        }

        private readonly List<CardUI> cards = new List<CardUI>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            fpsController = FindFirstObjectByType<FPSController>();

            BuildUI();

            if (PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnWalletChanged += RefreshUI;
                PlayerWallet.Instance.OnShopMessage += ShowToast;
            }

            RefreshUI();
        }

        private void OnDestroy()
        {
            if (PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnWalletChanged -= RefreshUI;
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

            if (fpsController == null) fpsController = FindFirstObjectByType<FPSController>();
            if (fpsController != null)
            {
                fpsController.SetUiOpen(IsOpen);
            }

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

            // 1. Minimal Top-Right Gold Badge
            var coinBadge = CreatePanel(canvasObj.transform, "CoinBadge",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(-24, -20), new Vector2(210, 52), new Color(0.08f, 0.13f, 0.12f, 0.84f));
            hudCoinsText = CreateText(coinBadge.transform, "HudCoins", "Altın: 500", 24, TextAnchor.MiddleCenter, new Color(1f, 0.88f, 0.35f));
            Stretch(hudCoinsText.rectTransform, Vector2.zero, Vector2.zero);

            // 2. Bottom-Center [E] Interaction Prompt
            interactPromptRoot = CreatePanel(canvasObj.transform, "InteractPrompt",
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                new Vector2(0, 75), new Vector2(460, 58), new Color(0.08f, 0.14f, 0.12f, 0.90f));
            interactPromptText = CreateText(interactPromptRoot.transform, "PromptText", "[E] Golf Satıcısı — Mağazayı Aç", 24, TextAnchor.MiddleCenter, Color.white);
            Stretch(interactPromptText.rectTransform, new Vector2(14, 0), new Vector2(-14, 0));
            interactPromptRoot.SetActive(false);

            // 3. Toast Feedback Banner
            toastRoot = CreatePanel(canvasObj.transform, "ToastBanner",
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -24), new Vector2(640, 52), new Color(0.10f, 0.22f, 0.16f, 0.94f));
            toastText = CreateText(toastRoot.transform, "ToastText", "", 22, TextAnchor.MiddleCenter, new Color(1f, 0.94f, 0.62f));
            Stretch(toastText.rectTransform, new Vector2(16, 0), new Vector2(-16, 0));
            toastRoot.SetActive(false);

            // 4. Golf Pro-Shop Modal Panel
            shopPanel = CreatePanel(canvasObj.transform, "GolfShopModal",
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(900, 680), new Color(0.08f, 0.12f, 0.13f, 0.96f));

            // Header bar
            var header = CreatePanel(shopPanel.transform, "Header",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                Vector2.zero, new Vector2(0, 82), new Color(0.11f, 0.28f, 0.19f, 1f));

            var title = CreateText(header.transform, "Title", "GOLF KULÜBÜ MAĞAZASI", 32, TextAnchor.MiddleLeft, new Color(1f, 0.90f, 0.45f));
            Stretch(title.rectTransform, new Vector2(30, 0), new Vector2(-380, 0));

            shopCoinsText = CreateText(header.transform, "ShopCoins", "Altın: 500", 26, TextAnchor.MiddleRight, new Color(0.75f, 1f, 0.78f));
            var cRt = shopCoinsText.rectTransform;
            cRt.anchorMin = new Vector2(1, 0.5f); cRt.anchorMax = new Vector2(1, 0.5f); cRt.pivot = new Vector2(1, 0.5f);
            cRt.anchoredPosition = new Vector2(-100, 0); cRt.sizeDelta = new Vector2(220, 44);

            var closeBtn = CreateButton(header.transform, "CloseBtn", "X", new Color(0.75f, 0.20f, 0.18f, 1f), () => SetShopOpen(false));
            var clRt = closeBtn.GetComponent<RectTransform>();
            clRt.anchorMin = new Vector2(1, 0.5f); clRt.anchorMax = new Vector2(1, 0.5f); clRt.pivot = new Vector2(1, 0.5f);
            clRt.anchoredPosition = new Vector2(-22, 0); clRt.sizeDelta = new Vector2(52, 46);

            // Item cards (6 items cleanly stacked)
            if (PlayerWallet.Instance != null)
            {
                float startY = -102f;
                float stepY = 82f;
                for (int i = 0; i < PlayerWallet.Instance.Catalog.Count; i++)
                {
                    CreateItemCard(shopPanel.transform, PlayerWallet.Instance.Catalog[i], startY - i * stepY);
                }
            }

            // Footer hint + Test coin button
            var footerHint = CreateText(shopPanel.transform, "FooterHint",
                "Kapatmak için [E], [ESC] veya X butonuna basın.",
                18, TextAnchor.MiddleLeft, new Color(0.74f, 0.80f, 0.82f));
            var fhRt = footerHint.rectTransform;
            fhRt.anchorMin = new Vector2(0, 0); fhRt.anchorMax = new Vector2(0.65f, 0); fhRt.pivot = new Vector2(0, 0);
            fhRt.anchoredPosition = new Vector2(28, 18); fhRt.sizeDelta = new Vector2(0, 38);

            var bonusBtn = CreateButton(shopPanel.transform, "BonusCoinsBtn", "+250 Test Altını",
                new Color(0.68f, 0.50f, 0.14f, 1f), () => PlayerWallet.Instance?.AddBonusCoins(250));
            var bRt = bonusBtn.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(1, 0); bRt.anchorMax = new Vector2(1, 0); bRt.pivot = new Vector2(1, 0);
            bRt.anchoredPosition = new Vector2(-28, 16); bRt.sizeDelta = new Vector2(210, 42);

            shopPanel.SetActive(false);
        }

        private void CreateItemCard(Transform parent, ShopItemDef def, float yPos)
        {
            var card = CreatePanel(parent, "Item_" + def.Id,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, yPos), new Vector2(844, 72), new Color(0.14f, 0.19f, 0.21f, 1f));

            var titleTxt = CreateText(card.transform, "Title", def.Title, 22, TextAnchor.UpperLeft, Color.white);
            var tRt = titleTxt.rectTransform;
            tRt.anchorMin = new Vector2(0, 1); tRt.anchorMax = new Vector2(0.66f, 1); tRt.pivot = new Vector2(0, 1);
            tRt.anchoredPosition = new Vector2(20, -10); tRt.sizeDelta = new Vector2(0, 28);

            var descTxt = CreateText(card.transform, "Desc", def.Description, 16, TextAnchor.LowerLeft, new Color(0.76f, 0.82f, 0.84f));
            var dRt = descTxt.rectTransform;
            dRt.anchorMin = new Vector2(0, 0); dRt.anchorMax = new Vector2(0.68f, 0.5f); dRt.pivot = new Vector2(0, 0);
            dRt.anchoredPosition = new Vector2(20, 10); dRt.sizeDelta = new Vector2(0, 0);

            var lvlTxt = CreateText(card.transform, "Level", "", 19, TextAnchor.MiddleCenter, new Color(1f, 0.88f, 0.42f));
            var lRt = lvlTxt.rectTransform;
            lRt.anchorMin = new Vector2(0.73f, 0.5f); lRt.anchorMax = new Vector2(0.73f, 0.5f); lRt.pivot = new Vector2(0.5f, 0.5f);
            lRt.anchoredPosition = Vector2.zero; lRt.sizeDelta = new Vector2(110, 36);

            var buyBtn = CreateButton(card.transform, "BuyBtn", $"{def.BasePrice} Altın",
                new Color(0.16f, 0.58f, 0.34f, 1f), () => PlayerWallet.Instance?.TryBuy(def.Id));
            var bRt = buyBtn.GetComponent<RectTransform>();
            bRt.anchorMin = new Vector2(1, 0.5f); bRt.anchorMax = new Vector2(1, 0.5f); bRt.pivot = new Vector2(1, 0.5f);
            bRt.anchoredPosition = new Vector2(-16, 0); bRt.sizeDelta = new Vector2(158, 46);

            cards.Add(new CardUI
            {
                Def = def,
                LevelText = lvlTxt,
                BtnLabel = buyBtn.GetComponentInChildren<Text>(),
                BuyBtn = buyBtn,
                BtnBg = buyBtn.GetComponent<Image>()
            });
        }

        private void RefreshUI()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            if (hudCoinsText != null) hudCoinsText.text = $"Altın: {wallet.coins}";
            if (shopCoinsText != null) shopCoinsText.text = $"Altın: {wallet.coins}";

            foreach (var c in cards)
            {
                int lvl = wallet.GetLevel(c.Def.Id);
                bool ownedMax = lvl >= c.Def.MaxLevel;
                int price = wallet.GetPrice(c.Def);

                c.LevelText.text = c.Def.MaxLevel > 1
                    ? $"Lv. {lvl}/{c.Def.MaxLevel}"
                    : (ownedMax ? "ALINDI" : "YOK");

                if (ownedMax)
                {
                    c.BtnLabel.text = "ALINDI";
                    c.BuyBtn.interactable = false;
                    c.BtnBg.color = new Color(0.28f, 0.34f, 0.36f, 1f);
                }
                else
                {
                    bool canAfford = wallet.coins >= price;
                    c.BtnLabel.text = $"{price} Altın";
                    c.BuyBtn.interactable = canAfford;
                    c.BtnBg.color = canAfford
                        ? new Color(0.16f, 0.58f, 0.34f, 1f)
                        : new Color(0.42f, 0.25f, 0.25f, 1f);
                }
            }
        }

        private void ShowToast(string msg)
        {
            if (toastRoot == null || toastText == null) return;
            toastText.text = msg;
            toastRoot.SetActive(true);
            toastTimer = 3.2f;
        }

        private GameObject CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta, Color color)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var img = obj.AddComponent<Image>();
            img.color = color;
            var rt = img.rectTransform;
            rt.anchorMin = anchorMin; rt.anchorMax = anchorMax; rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos; rt.sizeDelta = sizeDelta;
            return obj;
        }

        private Text CreateText(Transform parent, string name, string content, int fontSize, TextAnchor align, Color color)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var txt = obj.AddComponent<Text>();
            txt.font = uiFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = color;
            return txt;
        }

        private Button CreateButton(Transform parent, string name, string label, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            var img = obj.AddComponent<Image>();
            img.color = bgColor;
            var btn = obj.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);
            var txt = CreateText(obj.transform, "Label", label, 19, TextAnchor.MiddleCenter, Color.white);
            Stretch(txt.rectTransform, Vector2.zero, Vector2.zero);
            return btn;
        }

        private void Stretch(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        }
    }
}
