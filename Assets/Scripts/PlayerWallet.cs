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

    public enum SkillBranch
    {
        Endurance = 0,   // DAYANIKLILIK & KONDİSYON
        Efficiency = 1,  // TOPLAMA HIZI & VERİMLİLİK
        Mobility = 2     // MOBİLİTE & KAPASİTE
    }

    public enum SkillId
    {
        None = 0,
        // Branch 0: Dayanıklılık & Kondisyon
        BasicConditioning = 1,
        FatigueReduction = 2,
        FastRecovery = 3,
        InfiniteSprint = 4,
        // Branch 1: Toplama Hızı & Verimlilik
        FastCollect = 5,
        RapidSweep = 6,
        DoubleBallChance = 7,
        CollectMaster = 8,
        // Branch 2: Mobilite & Kapasite
        RunSpeed = 9,
        BackpackCap = 10,
        SwimAndJump = 11,
        MaxCapacity = 12
    }

    [Serializable]
    public class ToolDef
    {
        public ToolId Id;
        public string Title;
        public string ShortDesc;
        public string LongDesc;
        public string IconResource;
        public int BaseCapacity;
        public float CollectRadius;
        public bool CanCollectInWater;
        public bool IsRoller;
        public bool IsClub;

        // Workshop Detail Panel 8-segment stat bars (1..8)
        public string CapStatText;
        public int CapBars;
        public string RangeStatText;
        public int RangeBars;
        public string SpeedStatText;
        public int SpeedBars;
        public string WeightStatText;
        public int WeightBars;
    }

    [Serializable]
    public class ShopItemDef
    {
        public ShopItemId Id;
        public ShopCategory Category;
        public ToolId GrantsTool = ToolId.None;
        public string Title;
        public string Subtitle;
        public string Description;
        public string IconResource;
        public int BasePrice;
        public int PriceStep;
        public int MaxLevel;
    }

    [Serializable]
    public class SkillDef
    {
        public SkillId Id;
        public SkillBranch Branch;
        public int TierIndex; // 0..3 left-to-right
        public string Title;
        public string ShortTitle;
        public string IconResource;
        public int MaxLevel;
        public int BasePrice;
        public int PriceStep;
        public SkillId PrereqSkill = SkillId.None;
        public int PrereqLevel = 0;
        public string CurrentDescFormat;
        public string NextDescFormat;
        public float StepValue;
        public float SecondaryStepValue;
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
        public int globalGoalBalls = 10000;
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
            { ToolId.GolfClub, new ToolDef {
                Id = ToolId.GolfClub, Title = "Golf Sopası (Iron)",
                ShortDesc = "Başlangıç • Sert Vuruş",
                LongDesc = "Sert ve dengeli vuruşlarla golf toplarını uzak mesafelere göndermek için ideal başlangıç sopası. Elle 3 top taşıyabilir.",
                IconResource = "UI/Icons/icon_tool_00_golfclub",
                BaseCapacity = 3, CollectRadius = 1.15f, CanCollectInWater = false, IsRoller = false, IsClub = true,
                CapStatText = "+3 Top", CapBars = 2,
                RangeStatText = "+1.2m", RangeBars = 3,
                SpeedStatText = "Standart", SpeedBars = 4,
                WeightStatText = "Çok Hafif", WeightBars = 2
            }},
            { ToolId.Grabber, new ToolDef {
                Id = ToolId.Grabber, Title = "Teleskopik Tutucu",
                ShortDesc = "+2m Menzil • Hassas",
                LongDesc = "Uzayan teleskopik gövdesi ve altın halka ucuyla zor köşelerdeki topları uzaktan zahmetsizce yakalar.",
                IconResource = "UI/Icons/icon_tool_01_grabber",
                BaseCapacity = 5, CollectRadius = 1.65f, CanCollectInWater = false, IsRoller = false, IsClub = false,
                CapStatText = "+5 Top", CapBars = 3,
                RangeStatText = "+2.0m", RangeBars = 6,
                SpeedStatText = "+10%", SpeedBars = 5,
                WeightStatText = "Çok Hafif", WeightBars = 2
            }},
            { ToolId.MiniRoller, new ToolDef {
                Id = ToolId.MiniRoller, Title = "3'lü Mini Tambur",
                ShortDesc = "Otomatik Toplama",
                LongDesc = "Çim üzerinde yürürken dönen tel kafesiyle üzerinden geçtiğin topları eğilmeden otomatik olarak içine hapseder.",
                IconResource = "UI/Icons/icon_tool_02_miniroller",
                BaseCapacity = 10, CollectRadius = 1.45f, CanCollectInWater = false, IsRoller = true, IsClub = false,
                CapStatText = "+10 Top", CapBars = 5,
                RangeStatText = "+1.5m", RangeBars = 4,
                SpeedStatText = "+25%", SpeedBars = 6,
                WeightStatText = "Hafif", WeightBars = 3
            }},
            { ToolId.WaterScoopNet, new ToolDef {
                Id = ToolId.WaterScoopNet, Title = "Su Kepçesi (Nehir Filesi)",
                ShortDesc = "+15 Kapasite",
                LongDesc = "Nehir ve göllerdeki kayıp topları toplamak için idealdir. Suya düşen topları geniş file sepetiyle kolayca çeker.",
                IconResource = "UI/Icons/icon_tool_03_waterscoop",
                BaseCapacity = 15, CollectRadius = 1.85f, CanCollectInWater = true, IsRoller = false, IsClub = false,
                CapStatText = "+15 Top", CapBars = 6,
                RangeStatText = "+2.5m", RangeBars = 7,
                SpeedStatText = "+20%", SpeedBars = 5,
                WeightStatText = "Hafif", WeightBars = 3
            }},
            { ToolId.MedRoller, new ToolDef {
                Id = ToolId.MedRoller, Title = "Orta Boy Döner Kafes",
                ShortDesc = "+25 Kapasite",
                LongDesc = "Geniş çift tekerlekli ağır hizmet tamburu ile kalabalık sahaları ve kum çukurlarını tek seferde süpürür.",
                IconResource = "UI/Icons/icon_tool_04_medroller",
                BaseCapacity = 25, CollectRadius = 1.95f, CanCollectInWater = false, IsRoller = true, IsClub = false,
                CapStatText = "+25 Top", CapBars = 8,
                RangeStatText = "+2.2m", RangeBars = 6,
                SpeedStatText = "+35%", SpeedBars = 7,
                WeightStatText = "Orta", WeightBars = 5
            }},
        };

        public readonly List<ShopItemDef> Catalog = new List<ShopItemDef>
        {
            // --- TOOLS & SLOTS TAB (exact order matching Konsept 2 mockup!) ---
            new ShopItemDef { Id = ShopItemId.BeltPouch,          Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.None,          Title = "Kemer Top Kesesi",         Subtitle = "+10 Kapasite",     Description = "Karakterin beline kalıcı olarak takılır ve kullandığın tüm aletlerin toplama kapasitesine +10 top ekler.", IconResource = "UI/Icons/icon_tool_01_pouch",      BasePrice = 200, PriceStep = 0, MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.Tool_MiniRoller,    Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.MiniRoller,    Title = "3'lü Mini Tambur",         Subtitle = "Otomatik Toplama", Description = "Yürürken dönen tel kafes ile 10/Sefer otomatik top toplar.",                                                IconResource = "UI/Icons/icon_tool_02_miniroller", BasePrice = 350, PriceStep = 0, MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.Tool_WaterScoopNet, Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.WaterScoopNet, Title = "Su Kepçesi (Nehir Filesi)",Subtitle = "+15 Kapasite",     Description = "Nehir ve göllerdeki kayıp topları toplamak için idealdir. Suya düşen topları kolayca çeker.",              IconResource = "UI/Icons/icon_tool_03_waterscoop", BasePrice = 550, PriceStep = 0, MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.Tool_MedRoller,     Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.MedRoller,     Title = "Orta Boy Döner Kafes",     Subtitle = "+25 Kapasite",     Description = "Geniş tamburlu profesyonel toplayıcı — tek seferde 25 top otomatik süpürür.",                              IconResource = "UI/Icons/icon_tool_04_medroller",  BasePrice = 950, PriceStep = 0, MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.Slot3Unlock,        Category = ShopCategory.ToolsAndSlots, GrantsTool = ToolId.None,          Title = "3. Ekipman Slotu Kilidi",  Subtitle = "Kalıcı Slot Aç",   Description = "Alt bardaki 3. kilitli ekipman slotunu kalıcı olarak açar. Aynı anda 3 farklı aleti [1][2][3] tuşlarıyla taşı!", IconResource = "UI/Icons/icon_lock",         BasePrice = Slot3UnlockPrice, PriceStep = 0, MaxLevel = 1 },

            // --- LEGACY COMPAT UPGRADES (kept so existing references never break) ---
            new ShopItemDef { Id = ShopItemId.SpeedShoes,         Category = ShopCategory.Upgrades, GrantsTool = ToolId.None, Title = "Koşu Ayakkabısı",        Subtitle = "+%20 Hız",   Description = "Yürüme ve koşma hızını artırır.",         IconResource = "UI/Icons/icon_sprint",          BasePrice = 100, PriceStep = 80, MaxLevel = 3 },
            new ShopItemDef { Id = ShopItemId.JumpBoots,          Category = ShopCategory.Upgrades, GrantsTool = ToolId.None, Title = "Esnek Zıplama Botu",     Subtitle = "+%25 Zıplama",Description = "Zıplama yüksekliğini artırır.",           IconResource = "UI/Icons/icon_sprint",          BasePrice = 120, PriceStep = 90, MaxLevel = 3 },
            new ShopItemDef { Id = ShopItemId.SwimFins,           Category = ShopCategory.Upgrades, GrantsTool = ToolId.None, Title = "Yüzücü Paleti",          Subtitle = "+%35 Yüzme", Description = "Nehirde yüzme hızını artırır.",           IconResource = "UI/Icons/icon_tool_03_waterscoop", BasePrice = 90, PriceStep = 70, MaxLevel = 2 },
            new ShopItemDef { Id = ShopItemId.GoldenGolfBalls,    Category = ShopCategory.Upgrades, GrantsTool = ToolId.None, Title = "Altın Top Bonusu",       Subtitle = "+10 Altın",  Description = "Teslim edilen her toptan +10 altın.",     IconResource = "UI/Icons/icon_coin",            BasePrice = 240, PriceStep = 0,  MaxLevel = 1 },
            new ShopItemDef { Id = ShopItemId.ChampionOutfit,     Category = ShopCategory.Upgrades, GrantsTool = ToolId.None, Title = "Şampiyon Kostümü",       Subtitle = "Altın Forma",Description = "Altın-Şampiyon görünümünü açar.",         IconResource = "UI/Icons/icon_crown",           BasePrice = 280, PriceStep = 0,  MaxLevel = 1 },
        };

        // 12-Node Interactive Character Skill Tree (3 Branches x 4 Tiers — Konsept 2!)
        public readonly List<SkillDef> SkillCatalog = new List<SkillDef>
        {
            // === BRANCH 0: DAYANIKLILIK & KONDİSYON ===
            new SkillDef {
                Id = SkillId.BasicConditioning, Branch = SkillBranch.Endurance, TierIndex = 0,
                Title = "Temel Kondisyon", ShortTitle = "Temel\nKondisyon",
                IconResource = "UI/Icons/icon_skill_dumbbell",
                MaxLevel = 5, BasePrice = 120, PriceStep = 60,
                PrereqSkill = SkillId.None, PrereqLevel = 0,
                StepValue = 15f,
                CurrentDescFormat = "Maksimum koşu enerjisi +{0:0} puan.",
                NextDescFormat    = "Maksimum koşu enerjisi +{0:0} puan (+15 Artış)."
            },
            new SkillDef {
                Id = SkillId.FatigueReduction, Branch = SkillBranch.Endurance, TierIndex = 1,
                Title = "Yorulma Hızı Azaltma", ShortTitle = "Yorulma Hızı\nAzaltma",
                IconResource = "UI/Icons/icon_skill_fatigue",
                MaxLevel = 5, BasePrice = 200, PriceStep = 80,
                PrereqSkill = SkillId.BasicConditioning, PrereqLevel = 2,
                StepValue = 10f,
                CurrentDescFormat = "Depar esnasında %{0:0} daha yavaş yorulma.",
                NextDescFormat    = "Depar esnasında %{0:0} daha yavaş yorulma (+%10 Artış)."
            },
            new SkillDef {
                Id = SkillId.FastRecovery, Branch = SkillBranch.Endurance, TierIndex = 2,
                Title = "Hızlı Yenilenme", ShortTitle = "Hızlı\nYenilenme",
                IconResource = "UI/Icons/icon_skill_recover",
                MaxLevel = 3, BasePrice = 400, PriceStep = 150,
                PrereqSkill = SkillId.FatigueReduction, PrereqLevel = 2,
                StepValue = 30f,
                CurrentDescFormat = "Nefes toplama ve enerji dolumu +%{0:0} daha hızlı.",
                NextDescFormat    = "Nefes toplama ve enerji dolumu +%{0:0} daha hızlı (+%30 Artış)."
            },
            new SkillDef {
                Id = SkillId.InfiniteSprint, Branch = SkillBranch.Endurance, TierIndex = 3,
                Title = "Sınırsız Koşu", ShortTitle = "Sınırsız\nKoşu",
                IconResource = "UI/Icons/icon_skill_infinity",
                MaxLevel = 1, BasePrice = 1200, PriceStep = 0,
                PrereqSkill = SkillId.FastRecovery, PrereqLevel = 3,
                StepValue = 100f,
                CurrentDescFormat = "Depar enerjisi hiç tükenmez (Sınırsız Koşu).",
                NextDescFormat    = "Depar enerjisi kalıcı olarak sınırsız olur!"
            },

            // === BRANCH 1: TOPLAMA HIZI & VERİMLİLİK ===
            new SkillDef {
                Id = SkillId.FastCollect, Branch = SkillBranch.Efficiency, TierIndex = 0,
                Title = "Hızlı Toplama I", ShortTitle = "Hızlı\nToplama I",
                IconResource = "UI/Icons/icon_skill_collect",
                MaxLevel = 3, BasePrice = 140, PriceStep = 70,
                PrereqSkill = SkillId.None, PrereqLevel = 0,
                StepValue = 15f, SecondaryStepValue = 0.35f,
                CurrentDescFormat = "Toplama hızı +%{0:0}, uzanma menzili +{1:0.00}m.",
                NextDescFormat    = "Toplama hızı +%{0:0}, uzanma menzili +{1:0.00}m."
            },
            new SkillDef {
                Id = SkillId.RapidSweep, Branch = SkillBranch.Efficiency, TierIndex = 1,
                Title = "Seri Toplama II", ShortTitle = "Seri\nToplama II",
                IconResource = "UI/Icons/icon_skill_sweep",
                MaxLevel = 3, BasePrice = 260, PriceStep = 110,
                PrereqSkill = SkillId.FastCollect, PrereqLevel = 2,
                StepValue = 18f,
                CurrentDescFormat = "Tambur ve kepçe süpürme alanı +%{0:0} geniş.",
                NextDescFormat    = "Tambur ve kepçe süpürme alanı +%{0:0} geniş (+%18 Artış)."
            },
            new SkillDef {
                Id = SkillId.DoubleBallChance, Branch = SkillBranch.Efficiency, TierIndex = 2,
                Title = "Çift Toplama Şansı", ShortTitle = "Çift Toplama\nŞansı",
                IconResource = "UI/Icons/icon_skill_double",
                MaxLevel = 3, BasePrice = 500, PriceStep = 200,
                PrereqSkill = SkillId.RapidSweep, PrereqLevel = 2,
                StepValue = 15f,
                CurrentDescFormat = "Her top toplamada %{0:0} şansla +1 ekstra bonus top.",
                NextDescFormat    = "Her top toplamada %{0:0} şansla +1 ekstra bonus top (+%15)."
            },
            new SkillDef {
                Id = SkillId.CollectMaster, Branch = SkillBranch.Efficiency, TierIndex = 3,
                Title = "Toplama Ustası", ShortTitle = "Toplama\nUstası",
                IconResource = "UI/Icons/icon_skill_master",
                MaxLevel = 1, BasePrice = 1100, PriceStep = 0,
                PrereqSkill = SkillId.DoubleBallChance, PrereqLevel = 2,
                StepValue = 10f,
                CurrentDescFormat = "Her teslim edilen toptan +10 Altın & +%25 süpürme alanı.",
                NextDescFormat    = "Tüm toplardan +10 ekstra Altın & +%25 alan açılır!"
            },

            // === BRANCH 2: MOBİLİTE & KAPASİTE ===
            new SkillDef {
                Id = SkillId.RunSpeed, Branch = SkillBranch.Mobility, TierIndex = 0,
                Title = "Koşma Hızı I", ShortTitle = "Koşma\nHızı I",
                IconResource = "UI/Icons/icon_skill_speed",
                MaxLevel = 3, BasePrice = 150, PriceStep = 80,
                PrereqSkill = SkillId.None, PrereqLevel = 0,
                StepValue = 12f,
                CurrentDescFormat = "Yürüme ve koşma hızı +%{0:0} artış.",
                NextDescFormat    = "Yürüme ve koşma hızı +%{0:0} artış (+%12 Artış)."
            },
            new SkillDef {
                Id = SkillId.BackpackCap, Branch = SkillBranch.Mobility, TierIndex = 1,
                Title = "Sırt Çantası +5", ShortTitle = "Sırt Çantası\n+5",
                IconResource = "UI/Icons/icon_skill_backpack",
                MaxLevel = 3, BasePrice = 220, PriceStep = 110,
                PrereqSkill = SkillId.RunSpeed, PrereqLevel = 1,
                StepValue = 5f,
                CurrentDescFormat = "Tüm aletlere kalıcı +{0:0} top taşıma kapasitesi.",
                NextDescFormat    = "Tüm aletlere kalıcı +{0:0} top taşıma kapasitesi (+5 Artış)."
            },
            new SkillDef {
                Id = SkillId.SwimAndJump, Branch = SkillBranch.Mobility, TierIndex = 2,
                Title = "Yüzme & Zıplama", ShortTitle = "Yüzme &\nZıplama",
                IconResource = "UI/Icons/icon_skill_swim",
                MaxLevel = 3, BasePrice = 350, PriceStep = 140,
                PrereqSkill = SkillId.BackpackCap, PrereqLevel = 2,
                StepValue = 20f, SecondaryStepValue = 12f,
                CurrentDescFormat = "Nehirde yüzme +%{0:0}, zıplama yüksekliği +%{1:0}.",
                NextDescFormat    = "Nehirde yüzme +%{0:0}, zıplama yüksekliği +%{1:0}."
            },
            new SkillDef {
                Id = SkillId.MaxCapacity, Branch = SkillBranch.Mobility, TierIndex = 3,
                Title = "Maksimum Kapasite", ShortTitle = "Maksimum\nKapasite",
                IconResource = "UI/Icons/icon_skill_maxcap",
                MaxLevel = 1, BasePrice = 1000, PriceStep = 0,
                PrereqSkill = SkillId.SwimAndJump, PrereqLevel = 2,
                StepValue = 25f,
                CurrentDescFormat = "Kalıcı +25 dev kapasite & Altın Şampiyon forması aktif.",
                NextDescFormat    = "+25 dev top kapasitesi & Altın Şampiyon forması açılır!"
            },
        };

        public readonly List<QuestState> Quests = new List<QuestState>
        {
            new QuestState { Id = "collect_10",  Title = "İlk 10 Golf Topunu Topla",       Target = 10, RewardCoins = 200 },
            new QuestState { Id = "buy_tool",    Title = "Mağazadan Yeni Bir Alet Al",     Target = 1,  RewardCoins = 250 },
            new QuestState { Id = "unlock_slot3",Title = "3. Ekipman Slotunun Kilidini Aç",Target = 1,  RewardCoins = 400 },
            new QuestState { Id = "collect_50",  Title = "Toplam 50 Golf Topu Teslim Et",  Target = 50, RewardCoins = 650 },
        };

        private readonly Dictionary<ShopItemId, int> levels = new Dictionary<ShopItemId, int>();
        private readonly Dictionary<SkillId, int> skillLevels = new Dictionary<SkillId, int>();
        private readonly HashSet<ToolId> ownedTools = new HashSet<ToolId>();

        public event Action OnWalletChanged;
        public event Action OnInventoryChanged;
        public event Action<string> OnShopMessage;

        public bool HasBeltPouch => GetLevel(ShopItemId.BeltPouch) > 0;
        public ToolId ActiveTool => (activeSlotIndex >= 0 && activeSlotIndex < MaxSlots) ? slots[activeSlotIndex] : ToolId.None;
        public int UnlockedSlotCount => isSlot3Unlocked ? 3 : 2;

        // Live Skill Tree Gameplay Multipliers
        public float CollectCooldownMultiplier => 1f / (1f + GetSkillLevel(SkillId.FastCollect) * 0.15f);
        public float CollectReachBonus => GetSkillLevel(SkillId.FastCollect) * 0.35f;
        public float CollectRadiusMultiplier => 1f + GetSkillLevel(SkillId.RapidSweep) * 0.18f + (GetSkillLevel(SkillId.CollectMaster) > 0 ? 0.25f : 0f);
        public float DoubleBallChance => Mathf.Clamp01(GetSkillLevel(SkillId.DoubleBallChance) * 0.15f);

        public int TotalCharacterLevel
        {
            get
            {
                int total = 1;
                foreach (var kv in skillLevels) total += kv.Value;
                return total;
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            foreach (var item in Catalog) levels[item.Id] = 0;
            foreach (var sk in SkillCatalog) skillLevels[sk.Id] = 0;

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

        public bool OwnsTool(ToolId tool) => tool != ToolId.None && ownedTools.Contains(tool);

        public ToolDef GetToolDef(ToolId tool) => ToolCatalog.TryGetValue(tool, out var def) ? def : null;

        public SkillDef GetSkillDef(SkillId id) => SkillCatalog.Find(x => x.Id == id);

        public int GetSkillLevel(SkillId id) => skillLevels.TryGetValue(id, out int lvl) ? lvl : 0;

        public int GetSkillPrice(SkillDef def) => def == null ? 0 : def.BasePrice + GetSkillLevel(def.Id) * def.PriceStep;

        public bool IsSkillUnlocked(SkillDef def)
        {
            if (def == null) return false;
            if (def.PrereqSkill == SkillId.None || def.PrereqLevel <= 0) return true;
            return GetSkillLevel(def.PrereqSkill) >= def.PrereqLevel;
        }

        public bool TryUpgradeSkill(SkillId id)
        {
            var def = GetSkillDef(id);
            if (def == null) return false;

            if (!IsSkillUnlocked(def))
            {
                var pre = GetSkillDef(def.PrereqSkill);
                string preName = pre != null ? pre.Title : "Önceki yetenek";
                OnShopMessage?.Invoke($"Kilitli! Önce {preName} Seviye {def.PrereqLevel} olmalı.");
                return false;
            }

            int lvl = GetSkillLevel(id);
            if (lvl >= def.MaxLevel)
            {
                OnShopMessage?.Invoke($"{def.Title} zaten maksimum seviyede!");
                return false;
            }

            int cost = GetSkillPrice(def);
            if (coins < cost)
            {
                OnShopMessage?.Invoke($"Yetersiz altın! Gerekli: {cost:N0} Altın");
                return false;
            }

            coins -= cost;
            skillLevels[id] = lvl + 1;

            ApplyAllUpgrades();
            OnInventoryChanged?.Invoke();
            OnWalletChanged?.Invoke();
            OnShopMessage?.Invoke($"{def.Title} Seviye {lvl + 1}/{def.MaxLevel} geliştirildi!");
            return true;
        }

        public int GetCurrentMaxCapacity()
        {
            int baseCap = 3;
            var def = GetToolDef(ActiveTool);
            if (def != null) baseCap = Mathf.Max(3, def.BaseCapacity);
            if (HasBeltPouch) baseCap += 10;
            baseCap += GetSkillLevel(SkillId.BackpackCap) * 5;
            if (GetSkillLevel(SkillId.MaxCapacity) > 0) baseCap += 25;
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

        public void HolsterTool()
        {
            if (activeSlotIndex == -1) return;
            activeSlotIndex = -1;
            OnInventoryChanged?.Invoke();
            OnWalletChanged?.Invoke();
        }

        public void CycleSlot(int direction)
        {
            int count = UnlockedSlotCount;
            if (count <= 0) return;
            if (activeSlotIndex < 0)
            {
                SelectSlot(direction >= 0 ? 0 : count - 1);
                return;
            }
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

        public int GetLevel(ShopItemId id) => levels.TryGetValue(id, out int lvl) ? lvl : 0;

        public int GetPrice(ShopItemDef def) => def.BasePrice + GetLevel(def.Id) * def.PriceStep;

        public bool TryUnlockSlot3() => TryBuy(ShopItemId.Slot3Unlock);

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

            int bonusGold = (GetLevel(ShopItemId.GoldenGolfBalls) > 0 || GetSkillLevel(SkillId.CollectMaster) > 0) ? 10 : 0;
            int perBall = coinValuePerBall + bonusGold;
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

        public void SetGlobalGoal(int newGoal)
        {
            globalGoalBalls = Mathf.Max(1, newGoal);
            OnWalletChanged?.Invoke();
        }

        public void AddBonusCoins(int amount)
        {
            coins += amount;
            OnWalletChanged?.Invoke();
            OnShopMessage?.Invoke($"+{amount:N0} Altın eklendi!");
        }

        public bool TrySpendCoins(int amount, string successMessage = null)
        {
            if (amount < 0) return false;
            if (coins < amount)
            {
                OnShopMessage?.Invoke($"Yetersiz altın! Gerekli: {amount:N0} Altın");
                return false;
            }
            coins -= amount;
            OnWalletChanged?.Invoke();
            if (!string.IsNullOrEmpty(successMessage))
            {
                OnShopMessage?.Invoke(successMessage);
            }
            return true;
        }

        private void ApplyAllUpgrades()
        {
            if (playerController != null)
            {
                float speedMult = 1f + GetLevel(ShopItemId.SpeedShoes) * 0.20f + GetSkillLevel(SkillId.RunSpeed) * 0.12f;
                float jumpMult  = 1f + GetLevel(ShopItemId.JumpBoots)  * 0.25f + GetSkillLevel(SkillId.SwimAndJump) * 0.12f;
                float swimMult  = 1f + GetLevel(ShopItemId.SwimFins)   * 0.35f + GetSkillLevel(SkillId.SwimAndJump) * 0.20f;
                playerController.ApplyMovementUpgrades(speedMult, jumpMult, swimMult);

                float bonusMaxStamina = GetSkillLevel(SkillId.BasicConditioning) * 15f;
                float drainMult       = Mathf.Clamp(1f - GetSkillLevel(SkillId.FatigueReduction) * 0.10f, 0.35f, 1f);
                float regenMult       = 1f + GetSkillLevel(SkillId.FastRecovery) * 0.30f;
                bool infSprint        = GetSkillLevel(SkillId.InfiniteSprint) > 0;
                playerController.ApplyStaminaUpgrades(bonusMaxStamina, drainMult, regenMult, infSprint);
            }

            if ((GetLevel(ShopItemId.ChampionOutfit) > 0 || GetSkillLevel(SkillId.MaxCapacity) > 0) && playerBodyRenderer != null)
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
