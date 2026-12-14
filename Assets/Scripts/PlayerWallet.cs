using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfPrototype
{
    public enum ToolId
    {
        None = 0,
        GolfClub = 1,
        Grabber = 2,
        MiniRoller = 3,
        WaterScoopNet = 4,
        MedRoller = 5
    }

    public enum ShopCategory
    {
        ToolsAndSlots,
        Upgrades
    }

    public enum ShopItemId
    {
        // Upgrades (kept compatible with existing setup)
        SpeedShoes,
        JumpBoots,
        SwimFins,
        ProGolfClub,
        GoldenGolfBalls,
        ChampionOutfit,

        // Tools & 3rd Slot Unlock
        Slot3Unlock,
        BeltPouch,
        Tool_MiniRoller,
        Tool_WaterScoopNet,
        Tool_MedRoller
    }

    [Serializable]
    public class ToolDef
    {
        public ToolId Id;
        public string Title;
        public string ShortDesc;
        public string IconResource;
        public int BaseCapacity;
        public float CollectRadius;
        public bool CanCollectInWater;
        public bool IsRoller;
        public bool IsClub;
    }

    [Serializable]
    public class ShopItemDef
    {
        public ShopItemId Id;
        public ShopCategory Category;
        public ToolId GrantsTool = ToolId.None;
        public string Title;
        public string Description;
        public string IconResource;
        public int BasePrice;
        public int PriceStep;
        public int MaxLevel;
    }

    [Serializable]
    public class QuestState
    {
        public string Id;
        public string Title;
        public int Target;
        public int Current;
        public int RewardCoins;
        public bool Claimed;
        public bool IsComplete => Current >= Target;
    }

    public class PlayerWallet : MonoBehaviour
    {
        public static PlayerWallet Instance { get; private set; }

        public const int MaxSlots = 3;
        public const int Slot3UnlockPrice = 600;

        [Header("Economy & Goal")]
        public int coins = 1500;
        public int globalGoalBalls = 100000;
        public int carriedBalls = 0;
        public int totalPlayerCollectedBalls = 0;
        public int coinValuePerBall = 15;

        [Header("Hotbar 3-Slot State (Starts with 2 Unlocked, Slot 3 Locked!)")]
        public bool isSlot3Unlocked = false;
        public ToolId[] slots = new ToolId[MaxSlots] { ToolId.GolfClub, ToolId.Grabber, ToolId.None };
        public int activeSlotIndex = 0;

        [Header("References")]
        public FPSController playerController;
        public Renderer playerBodyRenderer;

        public readonly Dictionary<ToolId, ToolDef> ToolCatalog = new Dictionary<ToolId, ToolDef>
        {
            { ToolId.GolfClub,      new ToolDef { Id = ToolId.GolfClub,      Title = "Golf Sopası (Iron)",      ShortDesc = "Toplara sert vuruş yap veya elle 3 top taşı.",  IconResource = "UI/Icons/icon_tool_00_golfclub",  BaseCapacity = 3,  CollectRadius = 1.15f, CanCollectInWater = false, IsRoller = false, IsClub = true  } },
            { ToolId.Grabber,       new ToolDef { Id = ToolId.Grabber,       Title = "Teleskopik Tutucu",       ShortDesc = "Başlangıç aleti — uzaktan hassas top toplar.",   IconResource = "UI/Icons/icon_tool_01_grabber",   BaseCapacity = 5,  CollectRadius = 1.65f, CanCollectInWater = false, IsRoller = false, IsClub = false } },
            { ToolId.MiniRoller,    new ToolDef { Id = ToolId.MiniRoller,    Title = "3'lü Mini Tambur",        ShortDesc = "Dönen tel kafesle yürürken otomatik toplar.",    IconResource = "UI/Icons/icon_tool_02_miniroller",BaseCapacity = 10, CollectRadius = 1.45f, CanCollectInWater = false, IsRoller = true,  IsClub = false } },
            { ToolId.WaterScoopNet, new ToolDef { Id = ToolId.WaterScoopNet, Title = "Su Kepçesi (Nehir Filesi)",ShortDesc = "Nehir ve gölet içindeki topları kolayca toplar!",IconResource = "UI/Icons/icon_tool_03_waterscoop",BaseCapacity = 15, CollectRadius = 1.85f, CanCollectInWater = true,  IsRoller = false, IsClub = false } },
            { ToolId.MedRoller,     new ToolDef { Id = ToolId.MedRoller,     Title = "Orta Boy Döner Kafes",    ShortDesc = "Geniş döner tamburla tek seferde 25 top toplar!",IconResource = "UI/Icons/icon_tool_04_medroller", BaseCapacity = 25, CollectRadius = 1.90f, CanCollectInWater = false, IsRoller = true,  IsClub = false } },
        };

        public readonly List<ShopItemDef> Catalog = new List<ShopItemDef>
        {
            // --- TOOLS & SLOTS TAB ---
            new ShopItemDef { Id = ShopItemId.Slot3Unlock,        Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.None,          Title = "3. Ekipman Slotu Kilidi",   Description = "Alt bar'daki 3. kilitli slotu kalıcı olarak açar (1-2-3 tuşları).", IconResource = "UI/Icons/icon_lock",            BasePrice = Slot3UnlockPrice, PriceStep = 0, MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.BeltPouch,          Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.None,          Title = "Kemer Top Kesesi (+10)",    Description = "Karakterin beline takılır; tüm aletlerin kapasitesine +10 ekler.",  IconResource = "UI/Icons/icon_tool_01_pouch",   BasePrice = 200, PriceStep = 0, MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.Tool_MiniRoller,    Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.MiniRoller,    Title = "3'lü Mini Tambur",          Description = "Yürürken dönen tel kafes ile 10/Sefer otomatik top toplar.",        IconResource = "UI/Icons/icon_tool_02_miniroller",BasePrice = 350, PriceStep = 0, MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.Tool_WaterScoopNet, Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.WaterScoopNet, Title = "Su Kepçesi (Nehir Filesi)", Description = "Nehir ve göldeki topları toplar — 15/Sefer kapasite.",              IconResource = "UI/Icons/icon_tool_03_waterscoop",BasePrice = 550, PriceStep = 0, MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.Tool_MedRoller,     Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.MedRoller,     Title = "Orta Boy Döner Kafes",      Description = "Geniş tamburlu profesyonel toplayıcı — 25/Sefer kapasite.",         IconResource = "UI/Icons/icon_tool_04_medroller", BasePrice = 950, PriceStep = 0, MaxLevel = 1 },

            // --- CHARACTER UPGRADES TAB ---
            new ShopItemDef { Id = ShopItemId.SpeedShoes,         Category = ShopCategory.Upgrades,      GrantsTool = ToolId.None,          Title = "Koşu Ayakkabısı",           Description = "Yürüme ve koşma hızını +%20 artırır.",                              IconResource = "UI/Icons/icon_sprint",          BasePrice = 100, PriceStep = 80, MaxLevel = 3 },
            new ShopItemDef { Id = ShopItemId.JumpBoots,          Category = ShopCategory.Upgrades,      GrantsTool = ToolId.None,          Title = "Esnek Zıplama Botu",        Description = "Zıplama yüksekliğini +%25 artırır.",                                IconResource = "UI/Icons/icon_sprint",          BasePrice = 120, PriceStep = 90, MaxLevel = 3 },
            new ShopItemDef { Id = ShopItemId.SwimFins,           Category = ShopCategory.Upgrades,      GrantsTool = ToolId.None,          Title = "Yüzücü Paleti",             Description = "Nehirde yüzme hızını +%35 artırır.",                                IconResource = "UI/Icons/icon_tool_03_waterscoop",BasePrice = 90,  PriceStep = 70, MaxLevel = 2 },
            new ShopItemDef { Id = ShopItemId.GoldenGolfBalls,    Category = ShopCategory.Upgrades,      GrantsTool = ToolId.None,          Title = "Altın Top Bonusu (+10 Altın)",Description = "Teslim edilen her golf topundan +10 ekstra altın kazan.",         IconResource = "UI/Icons/icon_coin",            BasePrice = 240, PriceStep = 0,  MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.ChampionOutfit,     Category = ShopCategory.Upgrades,      GrantsTool = ToolId.None,          Title = "Şampiyon Kostümü",          Description = "Karakter kıyafetini Altın-Şampiyon görünümüne çevirir.",            IconResource = "UI/Icons/icon_crown",           BasePrice = 280, PriceStep = 0,  MaxLevel = 1 },
        };

        public readonly List<QuestState> Quests = new List<QuestState>
        {
            new QuestState { Id = "collect_10",  Title = "İlk 10 Golf Topunu Topla",       Target = 10, RewardCoins = 200 },
            new QuestState { Id = "buy_tool",    Title = "Mağazadan Yeni Bir Alet Al",     Target = 1,  RewardCoins = 250 },
            new QuestState { Id = "unlock_slot3",Title = "3. Ekipman Slotunun Kilidini Aç",Target = 1,  RewardCoins = 400 },
            new QuestState { Id = "collect_50",  Title = "Toplam 50 Golf Topu Teslim Et",  Target = 50, RewardCoins = 650 },
        };

        private readonly Dictionary<ShopItemId, int> levels = new Dictionary<ShopItemId, int>();
        private readonly HashSet<ToolId> ownedTools = new HashSet<ToolId>();

        public event Action OnWalletChanged;
        public event Action OnInventoryChanged;
        public event Action<string> OnShopMessage;

        public bool HasBeltPouch => GetLevel(ShopItemId.BeltPouch) > 0;
        public ToolId ActiveTool => (activeSlotIndex >= 0 && activeSlotIndex < MaxSlots) ? slots[activeSlotIndex] : ToolId.None;

        public int UnlockedSlotCount => isSlot3Unlocked ? 3 : 2;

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

            // Default starter kit: Slot 1 = Golf Club, Slot 2 = Grabber, Slot 3 = LOCKED!
            ownedTools.Add(ToolId.GolfClub);
            ownedTools.Add(ToolId.Grabber);
            slots[0] = ToolId.GolfClub;
            slots[1] = ToolId.Grabber;
            slots[2] = ToolId.None;
            isSlot3Unlocked = false;
            activeSlotIndex = 0;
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
            OnInventoryChanged?.Invoke();
            OnWalletChanged?.Invoke();
        }

        public bool OwnsTool(ToolId tool)
        {
            return tool != ToolId.None && ownedTools.Contains(tool);
        }

        public ToolDef GetToolDef(ToolId tool)
        {
            return ToolCatalog.TryGetValue(tool, out var def) ? def : null;
        }

        public int GetCurrentMaxCapacity()
        {
            int baseCap = 3;
            var def = GetToolDef(ActiveTool);
            if (def != null) baseCap = Mathf.Max(3, def.BaseCapacity);
            if (HasBeltPouch) baseCap += 10;
            return baseCap;
        }

        public bool IsSlotUnlocked(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaxSlots) return false;
            if (slotIndex == 2) return isSlot3Unlocked;
            return true;
        }

        public int FindToolSlot(ToolId tool)
        {
            if (tool == ToolId.None) return -1;
            for (int i = 0; i < MaxSlots; i++)
            {
                if (slots[i] == tool) return i;
            }
            return -1;
        }

        public bool SelectSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaxSlots) return false;
            if (!IsSlotUnlocked(slotIndex))
            {
                OnShopMessage?.Invoke($"3. Ekipman Slotu kilitli! Mağazadan [M] {Slot3UnlockPrice} Altın ile açabilirsin.");
                return false;
            }

            if (activeSlotIndex == slotIndex) return true;
            activeSlotIndex = slotIndex;
            OnInventoryChanged?.Invoke();
            return true;
        }

        public void CycleSlot(int direction)
        {
            int count = UnlockedSlotCount;
            if (count <= 1) return;
            int next = (activeSlotIndex + (direction >= 0 ? 1 : -1) + count) % count;
            SelectSlot(next);
        }

        public bool AssignToolToSlot(ToolId tool, int slotIndex)
        {
            if (!OwnsTool(tool)) return false;
            if (!IsSlotUnlocked(slotIndex))
            {
                OnShopMessage?.Invoke($"3. Slot kilitli! Önce Mağazadan {Slot3UnlockPrice} Altın ile açmalısın.");
                return false;
            }

            // Prevent duplicate of same tool in two slots: swap if already in another slot!
            int existing = FindToolSlot(tool);
            if (existing >= 0 && existing != slotIndex)
            {
                ToolId prev = slots[slotIndex];
                slots[existing] = prev;
            }

            slots[slotIndex] = tool;
            activeSlotIndex = slotIndex;
            OnInventoryChanged?.Invoke();
            OnWalletChanged?.Invoke();

            var def = GetToolDef(tool);
            if (def != null)
            {
                OnShopMessage?.Invoke($"{def.Title} → Slot {slotIndex + 1}'e yerleştirildi!");
            }
            return true;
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

        public bool TryUnlockSlot3()
        {
            return TryBuy(ShopItemId.Slot3Unlock);
        }

        public bool TryBuy(ShopItemId id)
        {
            var def = Catalog.Find(x => x.Id == id);
            if (def == null) return false;

            int lvl = GetLevel(id);
            if (lvl >= def.MaxLevel)
            {
                OnShopMessage?.Invoke($"{def.Title} zaten satın alındı!");
                return false;
            }

            int cost = GetPrice(def);
            if (coins < cost)
            {
                OnShopMessage?.Invoke($"Yetersiz altın! Gerekli: {cost:N0} Altın");
                return false;
            }

            coins -= cost;
            levels[id] = lvl + 1;

            if (id == ShopItemId.Slot3Unlock)
            {
                isSlot3Unlocked = true;
                UpdateQuestProgress("unlock_slot3", 1);

                // If player owns any unequipped collector tool, place it into Slot 3 automatically!
                foreach (ToolId owned in ownedTools)
                {
                    if (FindToolSlot(owned) < 0)
                    {
                        slots[2] = owned;
                        break;
                    }
                }
                OnShopMessage?.Invoke("3. Ekipman Slotu kalıcı olarak açıldı! Artık [3] tuşunu kullanabilirsin.");
            }
            else if (def.GrantsTool != ToolId.None)
            {
                ownedTools.Add(def.GrantsTool);
                UpdateQuestProgress("buy_tool", 1);

                // Auto-equip into first empty unlocked slot, else Slot 2 (collector slot!)
                int targetSlot = -1;
                for (int i = 0; i < UnlockedSlotCount; i++)
                {
                    if (slots[i] == ToolId.None) { targetSlot = i; break; }
                }
                if (targetSlot < 0) targetSlot = 1;
                slots[targetSlot] = def.GrantsTool;
                activeSlotIndex = targetSlot;

                OnShopMessage?.Invoke($"{def.Title} satın alındı ve Slot {targetSlot + 1}'e kuşanıldı!");
            }
            else
            {
                if (id == ShopItemId.BeltPouch) UpdateQuestProgress("buy_tool", 1);
                string msg = def.MaxLevel > 1
                    ? $"{def.Title} Lv.{levels[id]} satın alındı!"
                    : $"{def.Title} aktif edildi!";
                OnShopMessage?.Invoke(msg);
            }

            ApplyAllUpgrades();
            OnInventoryChanged?.Invoke();
            OnWalletChanged?.Invoke();
            return true;
        }

        public bool TryCollectBall(int count = 1)
        {
            int maxCap = GetCurrentMaxCapacity();
            if (carriedBalls >= maxCap) return false;
            int added = Mathf.Min(count, maxCap - carriedBalls);
            if (added <= 0) return false;

            carriedBalls += added;
            UpdateQuestProgress("collect_10", totalPlayerCollectedBalls + carriedBalls);
            OnWalletChanged?.Invoke();
            return true;
        }

        public int BankCarriedBalls()
        {
            if (carriedBalls <= 0) return 0;

            int banked = carriedBalls;
            carriedBalls = 0;
            totalPlayerCollectedBalls += banked;

            int perBall = coinValuePerBall + (GetLevel(ShopItemId.GoldenGolfBalls) > 0 ? 10 : 0);
            int earned = banked * perBall;
            coins += earned;

            UpdateQuestProgress("collect_10", totalPlayerCollectedBalls);
            UpdateQuestProgress("collect_50", totalPlayerCollectedBalls);

            OnWalletChanged?.Invoke();
            OnShopMessage?.Invoke($"+{banked} Golf Topu teslim edildi! (+{earned:N0} Altın)");
            return banked;
        }

        public bool TryClaimQuest(string questId)
        {
            var q = Quests.Find(x => x.Id == questId);
            if (q == null || q.Claimed || !q.IsComplete) return false;
            q.Claimed = true;
            coins += q.RewardCoins;
            OnWalletChanged?.Invoke();
            OnShopMessage?.Invoke($"Görev Ödülü Alındı: +{q.RewardCoins:N0} Altın!");
            return true;
        }

        private void UpdateQuestProgress(string questId, int newVal)
        {
            var q = Quests.Find(x => x.Id == questId);
            if (q == null) return;
            if (newVal > q.Current)
            {
                q.Current = Mathf.Min(q.Target, newVal);
            }
        }

        public void AddBonusCoins(int amount)
        {
            coins += amount;
            OnWalletChanged?.Invoke();
            OnShopMessage?.Invoke($"+{amount:N0} Altın eklendi!");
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
