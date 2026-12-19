using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GolfPrototype
{
    /// <summary>
    /// Interactive Parking Lot Café (Büfe Karavanı):
    /// - When the player approaches the serving counter and looks toward it, displays "[F] Büfeyi Aç".
    /// - Pressing [F] opens the stylized Kulüp Büfesi Menüsü (matching the game's club-green &amp; cream-paper UI).
    /// - Players spend collected gold coins on instant stamina refills, temporary speed/recovery/endurance buffs,
    ///   and Golf Cart fuel refills.
    /// </summary>
    [DefaultExecutionOrder(35)]
    public class ParkingCafeInteractable : MonoBehaviour
    {
        public static ParkingCafeInteractable Instance { get; private set; }
        public static bool IsMenuOpen => Instance != null && Instance.isOpen;

        [Header("Interaction")]
        public float interactDistance = 4.8f;
        public Vector3 counterLocalOffset = new Vector3(0f, 1.45f, 0.2f);
        public Collider counterTargetCollider;

        private struct CafeMenuItem
        {
            public string Id;
            public string Title;
            public string Badge;
            public string Description;
            public int Price;
            public Color AccentColor;
        }

        private static readonly CafeMenuItem[] MenuItems =
        {
            new CafeMenuItem
            {
                Id = "espresso",
                Title = "Taze Espresso",
                Badge = "ENERJİ + HIZLI DOLUM",
                Description = "Enerjiyi anında %100 doldurur. 60 sn boyunca +%60 daha hızlı enerji yenilenmesi sağlar.",
                Price = 35,
                AccentColor = new Color(0.68f, 0.40f, 0.18f, 1f)
            },
            new CafeMenuItem
            {
                Id = "energy_drink",
                Title = "Soğuk Enerji İçeceği",
                Badge = "+%25 KOŞU & YÜZME HIZI",
                Description = "Enerjiyi %100 yeniler ve 60 sn boyunca koşma ile yüzme hızını %25 artırır.",
                Price = 65,
                AccentColor = new Color(0.16f, 0.62f, 0.72f, 1f)
            },
            new CafeMenuItem
            {
                Id = "club_sandwich",
                Title = "Kulüp Sandviçi",
                Badge = "%45 DAHA AZ YORULMA",
                Description = "Enerjiyi %100 doldurur ve 90 sn boyunca koşarken harcanan enerjiyi %45 azaltır.",
                Price = 50,
                AccentColor = new Color(0.32f, 0.64f, 0.28f, 1f)
            },
            new CafeMenuItem
            {
                Id = "fuel_can",
                Title = "Golf Arabası Yakıt Bidonu",
                Badge = "%100 DEPO DOLUMU",
                Description = "Golf arabasının yakıt deposunu anında %100 doldurur. Uzun saha turları için ideal!",
                Price = 45,
                AccentColor = new Color(0.84f, 0.30f, 0.18f, 1f)
            }
        };

        private static readonly NumberFormatInfo TrNumbers = new NumberFormatInfo { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };

        // Club-green & cream-paper palette matching GolfShopUI
        private static readonly Color ColPanel      = new Color(0.090f, 0.239f, 0.173f, 0.98f);
        private static readonly Color ColPanelDark  = new Color(0.068f, 0.185f, 0.125f, 1.00f);
        private static readonly Color ColPiping     = new Color(0.914f, 0.851f, 0.659f, 1.00f);
        private static readonly Color ColPaper      = new Color(0.984f, 0.957f, 0.886f, 1.00f);
        private static readonly Color ColPaperLine  = new Color(0.847f, 0.788f, 0.612f, 1.00f);
        private static readonly Color ColGold       = new Color(0.949f, 0.757f, 0.306f, 1.00f);
        private static readonly Color ColCreamText  = new Color(1.000f, 0.965f, 0.863f, 1.00f);
        private static readonly Color ColMintText   = new Color(0.725f, 0.847f, 0.761f, 1.00f);
        private static readonly Color ColInk        = new Color(0.118f, 0.169f, 0.133f, 1.00f);
        private static readonly Color ColInkSoft    = new Color(0.240f, 0.305f, 0.260f, 1.00f);
        private static readonly Color ColBuy        = new Color(0.761f, 0.275f, 0.102f, 1.00f);
        private static readonly Color ColBuyOff     = new Color(0.450f, 0.425f, 0.370f, 1.00f);

        private FPSController fps;
        private Camera cam;
        private bool isOpen;
        private bool drivingPrompt;

        // UI references
        private Canvas uiCanvas;
        private GameObject modalRoot;
        private Text coinBalanceText;
        private Text statusLineText;
        private Text activeBuffModalText;
        private GameObject hudBuffPill;
        private Text hudBuffPillText;
        private readonly List<(Button btn, Image bg, Text label, int price)> buyButtons = new List<(Button, Image, Text, int)>();
        private Font uiFont;

        private void Awake()
        {
            Instance = this;
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFont == null) uiFont = Font.CreateDynamicFontFromOSFont("Segoe UI", 18);
            BuildCafeUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (drivingPrompt && GolfShopUI.Instance != null)
            {
                GolfShopUI.Instance.SetInteractPrompt(false, string.Empty);
                drivingPrompt = false;
            }
            if (uiCanvas != null) Destroy(uiCanvas.gameObject);
        }

        private void Update()
        {
            if (fps == null) fps = FindFirstObjectByType<FPSController>();
            if (cam == null) cam = Camera.main;

            UpdateHudBuffBadge();

            var kb = Keyboard.current;
            if (isOpen)
            {
                RefreshMenuState();
                if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.fKey.wasPressedThisFrame))
                {
                    SetMenuOpen(false);
                }
                return;
            }

            // Do not prompt while driving, in another modal UI, or inspecting
            bool busy = fps == null || cam == null || fps.IsDriving || fps.IsUiOpen || fps.IsInspecting ||
                        (GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen) ||
                        (GolfGameHUD.Instance != null && GolfGameHUD.Instance.IsQuestsOpen);

            bool canInteract = !busy && IsPlayerLookingAtCounter();

            if (canInteract)
            {
                if (GolfShopUI.Instance != null)
                {
                    GolfShopUI.Instance.SetInteractPrompt(true, "[F] Büfeyi Aç");
                    drivingPrompt = true;
                }
                if (kb != null && kb.fKey.wasPressedThisFrame)
                {
                    SetMenuOpen(true);
                }
            }
            else if (drivingPrompt)
            {
                if (GolfShopUI.Instance != null)
                {
                    GolfShopUI.Instance.SetInteractPrompt(false, string.Empty);
                }
                drivingPrompt = false;
            }
        }

        private bool IsPlayerLookingAtCounter()
        {
            Vector3 counterWorld = transform.TransformPoint(counterLocalOffset);
            Vector3 playerPos = fps.transform.position + Vector3.up * 1.1f;
            float dist = Vector3.Distance(playerPos, counterWorld);
            if (dist > interactDistance) return false;

            Ray ray = fps.AimRay;
            if (counterTargetCollider != null && counterTargetCollider.Raycast(ray, out RaycastHit hit, interactDistance + 2.2f))
            {
                return true;
            }

            Vector3 toCounter = (counterWorld - ray.origin).normalized;
            float dot = Vector3.Dot(ray.direction, toCounter);
            return dot >= 0.72f; // ~44 deg forward view cone toward serving window
        }

        public void SetMenuOpen(bool open)
        {
            if (isOpen == open) return;
            isOpen = open;

            if (modalRoot != null) modalRoot.SetActive(isOpen);

            if (drivingPrompt && GolfShopUI.Instance != null)
            {
                GolfShopUI.Instance.SetInteractPrompt(false, string.Empty);
                drivingPrompt = false;
            }

            if (fps == null) fps = FindFirstObjectByType<FPSController>();
            if (fps != null)
            {
                bool anyOtherModal = (GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen) ||
                                     (GolfGameHUD.Instance != null && GolfGameHUD.Instance.IsQuestsOpen);
                fps.SetUiOpen(isOpen || anyOtherModal);
            }

            if (isOpen)
            {
                if (statusLineText != null)
                {
                    statusLineText.text = "Hoş geldin! Taze kahve, enerji içeceği, sandviç ve yakıt burada.";
                    statusLineText.color = ColMintText;
                }
                RefreshMenuState();
            }
        }

        private void BuyItem(int index)
        {
            if (index < 0 || index >= MenuItems.Length) return;
            var item = MenuItems[index];
            var wallet = PlayerWallet.Instance;
            if (wallet == null) return;

            if (item.Id == "fuel_can")
            {
                var cart = FindFirstObjectByType<GolfCartController>();
                if (cart != null && cart.FuelPercent >= 99)
                {
                    ShowStatus("Golf arabasının yakıt deposu zaten %100 dolu!", ColGold);
                    return;
                }
            }

            if (!wallet.TrySpendCoins(item.Price))
            {
                ShowStatus($"Yetersiz altın! {item.Title} için {item.Price} Altın gerekiyor.", new Color(1f, 0.56f, 0.44f, 1f));
                return;
            }

            if (fps == null) fps = FindFirstObjectByType<FPSController>();
            string toastMsg = $"{item.Title} alındı!";

            switch (item.Id)
            {
                case "espresso":
                    if (fps != null) fps.ApplyCafeBuff(1.0f, 1.0f, 1.60f, 60f);
                    toastMsg = "Taze Espresso içildi! Enerji %100 + 60 sn hızlı yenilenme!";
                    break;
                case "energy_drink":
                    if (fps != null) fps.ApplyCafeBuff(1.25f, 1.0f, 1.0f, 60f);
                    toastMsg = "Enerji İçeceği içildi! 60 sn +%25 koşu ve yüzme hızı!";
                    break;
                case "club_sandwich":
                    if (fps != null) fps.ApplyCafeBuff(1.0f, 0.55f, 1.0f, 90f);
                    toastMsg = "Kulüp Sandviçi yendi! 90 sn %45 daha az yorulma!";
                    break;
                case "fuel_can":
                    var carts = FindObjectsByType<GolfCartController>(FindObjectsSortMode.None);
                    foreach (var c in carts)
                    {
                        if (c != null) c.RefillFuel(100f);
                    }
                    toastMsg = "Golf Arabası yakıtı %100 dolduruldu!";
                    break;
            }

            ShowStatus(toastMsg, ColGold);
            if (GolfShopUI.Instance != null) GolfShopUI.Instance.ShowToast(toastMsg);
            RefreshMenuState();
        }

        private void ShowStatus(string msg, Color col)
        {
            if (statusLineText != null)
            {
                statusLineText.text = msg;
                statusLineText.color = col;
            }
        }

        private void RefreshMenuState()
        {
            int coins = PlayerWallet.Instance != null ? PlayerWallet.Instance.coins : 0;
            if (coinBalanceText != null)
            {
                coinBalanceText.text = $"{coins.ToString("N0", TrNumbers)} Altın";
            }

            for (int i = 0; i < buyButtons.Count; i++)
            {
                var entry = buyButtons[i];
                bool canAfford = coins >= entry.price;
                entry.bg.color = canAfford ? ColBuy : ColBuyOff;
                entry.label.text = canAfford ? $"SATIN AL  ({entry.price} Altın)" : $"YETERSİZ ({entry.price})";
            }

            if (activeBuffModalText != null && fps != null)
            {
                string buffTxt = fps.GetActiveCafeBuffText();
                var cart = FindFirstObjectByType<GolfCartController>();
                string fuelTxt = cart != null ? $"Golf Arabası Yakıtı: %{cart.FuelPercent}" : "";
                if (!string.IsNullOrEmpty(buffTxt))
                {
                    activeBuffModalText.text = $"Aktif Büfe Etkisi: {buffTxt}" + (string.IsNullOrEmpty(fuelTxt) ? "" : $"   •   {fuelTxt}");
                    activeBuffModalText.color = ColGold;
                }
                else
                {
                    activeBuffModalText.text = string.IsNullOrEmpty(fuelTxt) ? "Aktif büfe etkisi yok." : fuelTxt;
                    activeBuffModalText.color = ColMintText;
                }
            }
        }

        private void UpdateHudBuffBadge()
        {
            if (hudBuffPill == null || hudBuffPillText == null) return;
            if (fps == null || !fps.HasActiveCafeBuff || isOpen)
            {
                if (hudBuffPill.activeSelf) hudBuffPill.SetActive(false);
                return;
            }
            if (!hudBuffPill.activeSelf) hudBuffPill.SetActive(true);
            hudBuffPillText.text = "Büfe: " + fps.GetActiveCafeBuffText();
        }

        // =====================================================================
        // STYLIZED CLUB-GREEN & CREAM-PAPER CAFE MENU UI BUILDER
        // =====================================================================
        private void BuildCafeUI()
        {
            var canvasObj = new GameObject("ParkingCafe_Canvas");
            uiCanvas = canvasObj.AddComponent<Canvas>();
            uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            uiCanvas.sortingOrder = 160;
            var scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObj.AddComponent<GraphicRaycaster>();

            // --- HUD Active Buff Pill (Top-Center beneath ball counter) ---
            hudBuffPill = new GameObject("CafeBuffPill");
            hudBuffPill.transform.SetParent(canvasObj.transform, false);
            var pillRt = hudBuffPill.AddComponent<RectTransform>();
            pillRt.anchorMin = new Vector2(0.5f, 1f);
            pillRt.anchorMax = new Vector2(0.5f, 1f);
            pillRt.pivot = new Vector2(0.5f, 1f);
            pillRt.anchoredPosition = new Vector2(0f, -92f);
            pillRt.sizeDelta = new Vector2(420f, 34f);
            var pillImg = hudBuffPill.AddComponent<Image>();
            pillImg.color = new Color(0.09f, 0.24f, 0.17f, 0.88f);
            var pillOutline = hudBuffPill.AddComponent<Outline>();
            pillOutline.effectColor = ColGold;
            pillOutline.effectDistance = new Vector2(1.5f, -1.5f);
            hudBuffPillText = CreateText(hudBuffPill.transform, "BuffText", "", 15, FontStyle.Bold, ColGold, TextAnchor.MiddleCenter);
            Stretch(hudBuffPillText.rectTransform, 10f, 4f);
            hudBuffPill.SetActive(false);

            // --- Modal Backdrop Dimmer ---
            modalRoot = new GameObject("CafeMenuModal");
            modalRoot.transform.SetParent(canvasObj.transform, false);
            var modalRt = modalRoot.AddComponent<RectTransform>();
            Stretch(modalRt, 0f, 0f);
            var dimImg = modalRoot.AddComponent<Image>();
            dimImg.color = new Color(0.03f, 0.06f, 0.05f, 0.64f);

            // Main Club-Green Card Panel
            var panel = new GameObject("CafePanel");
            panel.transform.SetParent(modalRoot.transform, false);
            var panelRt = panel.AddComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(880f, 580f);
            var panelImg = panel.AddComponent<Image>();
            panelImg.color = ColPanel;
            var border = panel.AddComponent<Outline>();
            border.effectColor = ColPiping;
            border.effectDistance = new Vector2(3f, -3f);

            // Header bar
            var header = new GameObject("HeaderBar");
            header.transform.SetParent(panel.transform, false);
            var hRt = header.AddComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.sizeDelta = new Vector2(0f, 88f);
            var hImg = header.AddComponent<Image>();
            hImg.color = ColPanelDark;

            var titleTxt = CreateText(header.transform, "Title", "OTOPARK BÜFESİ  •  KAFE KARAVANI", 28, FontStyle.Bold, ColCreamText, TextAnchor.MiddleLeft);
            titleTxt.rectTransform.anchorMin = new Vector2(0f, 0.45f);
            titleTxt.rectTransform.anchorMax = new Vector2(0.72f, 1f);
            titleTxt.rectTransform.offsetMin = new Vector2(28f, 0f);
            titleTxt.rectTransform.offsetMax = new Vector2(0f, -6f);

            statusLineText = CreateText(header.transform, "Subtitle", "Hoş geldin! Taze kahve, enerji içeceği, sandviç ve yakıt burada.", 15, FontStyle.Normal, ColMintText, TextAnchor.MiddleLeft);
            statusLineText.rectTransform.anchorMin = new Vector2(0f, 0f);
            statusLineText.rectTransform.anchorMax = new Vector2(0.76f, 0.48f);
            statusLineText.rectTransform.offsetMin = new Vector2(28f, 6f);
            statusLineText.rectTransform.offsetMax = new Vector2(0f, 0f);

            // Coin pill in header
            var coinObj = new GameObject("CoinBadge");
            coinObj.transform.SetParent(header.transform, false);
            var cRt = coinObj.AddComponent<RectTransform>();
            cRt.anchorMin = new Vector2(1f, 0.5f);
            cRt.anchorMax = new Vector2(1f, 0.5f);
            cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = new Vector2(-78f, 0f);
            cRt.sizeDelta = new Vector2(168f, 40f);
            var cImg = coinObj.AddComponent<Image>();
            cImg.color = new Color(0.14f, 0.34f, 0.24f, 1f);
            var cOut = coinObj.AddComponent<Outline>();
            cOut.effectColor = ColGold;
            cOut.effectDistance = new Vector2(1.5f, -1.5f);
            coinBalanceText = CreateText(coinObj.transform, "Coins", "0 Altın", 18, FontStyle.Bold, ColGold, TextAnchor.MiddleCenter);
            Stretch(coinBalanceText.rectTransform, 6f, 2f);

            // Close [X] button
            var closeObj = new GameObject("CloseBtn");
            closeObj.transform.SetParent(header.transform, false);
            var clRt = closeObj.AddComponent<RectTransform>();
            clRt.anchorMin = new Vector2(1f, 0.5f);
            clRt.anchorMax = new Vector2(1f, 0.5f);
            clRt.pivot = new Vector2(1f, 0.5f);
            clRt.anchoredPosition = new Vector2(-22f, 0f);
            clRt.sizeDelta = new Vector2(40f, 40f);
            var clImg = closeObj.AddComponent<Image>();
            clImg.color = new Color(0.65f, 0.22f, 0.16f, 1f);
            var clBtn = closeObj.AddComponent<Button>();
            clBtn.onClick.AddListener(() => SetMenuOpen(false));
            var clTxt = CreateText(closeObj.transform, "X", "X", 20, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            Stretch(clTxt.rectTransform, 0f, 0f);

            // 2x2 Grid of Cream-Paper Menu Cards
            float cardW = 398f;
            float cardH = 192f;
            float startX = -210f;
            float startY = 82f;
            float gapX = 420f;
            float gapY = 208f;

            buyButtons.Clear();
            for (int i = 0; i < MenuItems.Length; i++)
            {
                var item = MenuItems[i];
                int col = i % 2;
                int row = i / 2;

                var card = new GameObject("Card_" + item.Id);
                card.transform.SetParent(panel.transform, false);
                var rt = card.AddComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.5f);
                rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2(startX + col * gapX, startY - row * gapY);
                rt.sizeDelta = new Vector2(cardW, cardH);

                var cardImg = card.AddComponent<Image>();
                cardImg.color = ColPaper;
                var cardOut = card.AddComponent<Outline>();
                cardOut.effectColor = ColPaperLine;
                cardOut.effectDistance = new Vector2(2f, -2f);

                // Top color accent strip
                var accent = new GameObject("Accent");
                accent.transform.SetParent(card.transform, false);
                var aRt = accent.AddComponent<RectTransform>();
                aRt.anchorMin = new Vector2(0f, 1f);
                aRt.anchorMax = new Vector2(1f, 1f);
                aRt.pivot = new Vector2(0.5f, 1f);
                aRt.sizeDelta = new Vector2(0f, 10f);
                accent.AddComponent<Image>().color = item.AccentColor;

                // Badge tag
                var badge = CreateText(card.transform, "Badge", item.Badge, 12, FontStyle.Bold, item.AccentColor, TextAnchor.UpperLeft);
                badge.rectTransform.anchorMin = new Vector2(0f, 1f);
                badge.rectTransform.anchorMax = new Vector2(1f, 1f);
                badge.rectTransform.pivot = new Vector2(0f, 1f);
                badge.rectTransform.anchoredPosition = new Vector2(18f, -20f);
                badge.rectTransform.sizeDelta = new Vector2(-36f, 22f);

                // Title
                var tName = CreateText(card.transform, "Name", item.Title, 21, FontStyle.Bold, ColInk, TextAnchor.UpperLeft);
                tName.rectTransform.anchorMin = new Vector2(0f, 1f);
                tName.rectTransform.anchorMax = new Vector2(1f, 1f);
                tName.rectTransform.pivot = new Vector2(0f, 1f);
                tName.rectTransform.anchoredPosition = new Vector2(18f, -40f);
                tName.rectTransform.sizeDelta = new Vector2(-36f, 30f);

                // Description
                var tDesc = CreateText(card.transform, "Desc", item.Description, 14, FontStyle.Normal, ColInkSoft, TextAnchor.UpperLeft);
                tDesc.rectTransform.anchorMin = new Vector2(0f, 1f);
                tDesc.rectTransform.anchorMax = new Vector2(1f, 1f);
                tDesc.rectTransform.pivot = new Vector2(0f, 1f);
                tDesc.rectTransform.anchoredPosition = new Vector2(18f, -72f);
                tDesc.rectTransform.sizeDelta = new Vector2(-36f, 54f);

                // Buy Button
                var btnObj = new GameObject("BuyBtn");
                btnObj.transform.SetParent(card.transform, false);
                var bRt = btnObj.AddComponent<RectTransform>();
                bRt.anchorMin = new Vector2(0f, 0f);
                bRt.anchorMax = new Vector2(1f, 0f);
                bRt.pivot = new Vector2(0.5f, 0f);
                bRt.anchoredPosition = new Vector2(0f, 14f);
                bRt.sizeDelta = new Vector2(-36f, 40f);
                var bImg = btnObj.AddComponent<Image>();
                bImg.color = ColBuy;
                var btn = btnObj.AddComponent<Button>();
                int capturedIdx = i;
                btn.onClick.AddListener(() => BuyItem(capturedIdx));
                var bTxt = CreateText(btnObj.transform, "Label", $"SATIN AL  ({item.Price} Altın)", 16, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
                Stretch(bTxt.rectTransform, 4f, 2f);

                buyButtons.Add((btn, bImg, bTxt, item.Price));
            }

            // Footer bar with active buff status & close hint
            var footer = new GameObject("Footer");
            footer.transform.SetParent(panel.transform, false);
            var fRt = footer.AddComponent<RectTransform>();
            fRt.anchorMin = new Vector2(0f, 0f);
            fRt.anchorMax = new Vector2(1f, 0f);
            fRt.pivot = new Vector2(0.5f, 0f);
            fRt.sizeDelta = new Vector2(0f, 48f);
            footer.AddComponent<Image>().color = ColPanelDark;

            activeBuffModalText = CreateText(footer.transform, "ActiveBuff", "", 14, FontStyle.Bold, ColMintText, TextAnchor.MiddleLeft);
            activeBuffModalText.rectTransform.anchorMin = new Vector2(0f, 0f);
            activeBuffModalText.rectTransform.anchorMax = new Vector2(0.76f, 1f);
            activeBuffModalText.rectTransform.offsetMin = new Vector2(24f, 0f);
            activeBuffModalText.rectTransform.offsetMax = new Vector2(0f, 0f);

            var hintTxt = CreateText(footer.transform, "CloseHint", "[F] veya [ESC] Kapat", 14, FontStyle.Normal, ColPiping, TextAnchor.MiddleRight);
            hintTxt.rectTransform.anchorMin = new Vector2(0.72f, 0f);
            hintTxt.rectTransform.anchorMax = new Vector2(1f, 1f);
            hintTxt.rectTransform.offsetMin = new Vector2(0f, 0f);
            hintTxt.rectTransform.offsetMax = new Vector2(-24f, 0f);

            modalRoot.SetActive(false);
        }

        private Text CreateText(Transform parent, string name, string content, int size, FontStyle style, Color col, TextAnchor align)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = uiFont;
            t.text = content;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = col;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private static void Stretch(RectTransform rt, float padX, float padY)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }
    }
}
