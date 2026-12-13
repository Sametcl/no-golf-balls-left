using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfPrototype
{
    public enum ShopItemId
    {
        SpeedShoes,
        JumpBoots,
        SwimFins,
        ProGolfClub,
        GoldenGolfBalls,
        ChampionOutfit
    }

    [Serializable]
    public class ShopItemDef
    {
        public ShopItemId Id;
        public string Title;
        public string Description;
        public int BasePrice;
        public int PriceStep;
        public int MaxLevel;
    }

    public class PlayerWallet : MonoBehaviour
    {
        public static PlayerWallet Instance { get; private set; }

        public int coins = 500;
        public FPSController playerController;
        public Renderer playerBodyRenderer;

        public readonly List<ShopItemDef> Catalog = new List<ShopItemDef>
        {
            new ShopItemDef { Id = ShopItemId.SpeedShoes,      Title = "Koşu Ayakkabısı",        Description = "Yürüme ve koşma hızını +%20 artırır.",            BasePrice = 100, PriceStep = 80, MaxLevel = 3 },
            new ShopItemDef { Id = ShopItemId.JumpBoots,       Title = "Esnek Zıplama Botu",     Description = "Zıplama yüksekliğini +%25 artırır.",              BasePrice = 120, PriceStep = 90, MaxLevel = 3 },
            new ShopItemDef { Id = ShopItemId.SwimFins,        Title = "Yüzücü Paleti",          Description = "Nehirde yüzme hızını +%35 artırır.",              BasePrice = 90,  PriceStep = 70, MaxLevel = 2 },
            new ShopItemDef { Id = ShopItemId.ProGolfClub,     Title = "Pro Golf Sopası",        Description = "Özel karbon pro golf sopası (Envantere eklenir).", BasePrice = 150, PriceStep = 0,  MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.GoldenGolfBalls, Title = "Altın Golf Topu Paketi", Description = "Parlak altın kaplama özel golf topları.",         BasePrice = 80,  PriceStep = 0,  MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.ChampionOutfit,  Title = "Şampiyon Kostümü",       Description = "Karakter kıyafetini Altın-Şampiyon görünümüne çevirir.", BasePrice = 140, PriceStep = 0, MaxLevel = 1 },
        };

        private readonly Dictionary<ShopItemId, int> levels = new Dictionary<ShopItemId, int>();

        public event Action OnWalletChanged;
        public event Action<string> OnShopMessage;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            foreach (var item in Catalog)
            {
                levels[item.Id] = 0;
            }
        }

        private void Start()
        {
            if (playerController == null) playerController = FindFirstObjectByType<FPSController>();
            if (playerBodyRenderer == null && playerController != null && playerController.characterVisual != null)
            {
                playerBodyRenderer = playerController.characterVisual.GetComponentInChildren<SkinnedMeshRenderer>();
                if (playerBodyRenderer == null)
                {
                    playerBodyRenderer = playerController.characterVisual.GetComponentInChildren<Renderer>();
                }
            }
            ApplyAllUpgrades();
            OnWalletChanged?.Invoke();
        }

        public int GetLevel(ShopItemId id)
        {
            return levels.TryGetValue(id, out int lvl) ? lvl : 0;
        }

        public int GetPrice(ShopItemDef def)
        {
            int lvl = GetLevel(def.Id);
            return def.BasePrice + lvl * def.PriceStep;
        }

        public bool TryBuy(ShopItemId id)
        {
            var def = Catalog.Find(x => x.Id == id);
            if (def == null) return false;

            int lvl = GetLevel(id);
            if (lvl >= def.MaxLevel)
            {
                OnShopMessage?.Invoke($"{def.Title} zaten maksimum seviyede!");
                return false;
            }

            int cost = GetPrice(def);
            if (coins < cost)
            {
                OnShopMessage?.Invoke($"Yetersiz altın! Gerekli: {cost} Altın");
                return false;
            }

            coins -= cost;
            levels[id] = lvl + 1;
            ApplyAllUpgrades();
            OnWalletChanged?.Invoke();

            string msg = def.MaxLevel > 1
                ? $"{def.Title} Lv.{levels[id]} satın alındı!"
                : $"{def.Title} envantere eklendi!";
            OnShopMessage?.Invoke(msg);
            return true;
        }

        public void AddBonusCoins(int amount)
        {
            coins += amount;
            OnWalletChanged?.Invoke();
            OnShopMessage?.Invoke($"+{amount} Altın eklendi!");
        }

        private void ApplyAllUpgrades()
        {
            if (playerController != null)
            {
                float speedMult = 1f + GetLevel(ShopItemId.SpeedShoes) * 0.20f;
                float jumpMult  = 1f + GetLevel(ShopItemId.JumpBoots)  * 0.25f;
                float swimMult  = 1f + GetLevel(ShopItemId.SwimFins)   * 0.35f;
                playerController.ApplyMovementUpgrades(speedMult, jumpMult, swimMult);
            }

            if (GetLevel(ShopItemId.ChampionOutfit) > 0 && playerBodyRenderer != null)
            {
                Color champGold = new Color(0.92f, 0.72f, 0.16f, 1f);
                var mats = playerBodyRenderer.materials;
                bool tintedNamed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string mn = mats[i].name;
                    if (mn.Contains("Char_Green") || mn.Contains("Char_Golf_Green"))
                    {
                        if (mats[i].HasProperty("_BaseColor")) mats[i].SetColor("_BaseColor", champGold);
                        else mats[i].color = champGold;
                        tintedNamed = true;
                    }
                }
                if (!tintedNamed && mats.Length > 0 && mats[0] != null)
                {
                    if (mats[0].HasProperty("_BaseColor")) mats[0].SetColor("_BaseColor", champGold);
                    else mats[0].color = champGold;
                }
            }
        }
    }
}
