using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GolfPrototype
{
    /// <summary>
    /// Equips & animates the player's Faz 1 Blender 3D tools across both FPS viewmodel and TPS Hand.R,
    /// handles 1/2/3 + scroll hotbar selection, spins roller drums dynamically, shows collected balls
    /// inside drums/baskets, mounts the Belt Pouch on Hips when owned, and triggers golf ball collection/hits.
    /// </summary>
    public class PlayerToolController : MonoBehaviour
    {
        public static bool IsTargetingBall { get; private set; }

        [Header("Serialized Tool Prefabs (Auto-assigned by GolfPrototypeBuilder)")]
        public GameObject prefabGolfClub;
        public GameObject prefabGrabber;
        public GameObject prefabBeltPouch;
        public GameObject prefabMiniRoller;
        public GameObject prefabWaterScoopNet;
        public GameObject prefabMedRoller;

        [Header("References")]
        public FPSController fpsController;
        public Mesh customBallMesh;
        public Material customBallMaterial;

        private Transform fpsPivot;
        private Transform tpsHandBone;
        private Transform hipsBone;
        private GameObject activeToolObj;
        private Transform activeSpinDrum;
        private DrumRoller roller;
        private Transform activeFillPoint;
        private GameObject beltPouchInstance;
        private GolfClubPoseAnimator clubPose; // Tüm aletlerde iki elle tutuş + golf salınımı (FPS & TPS)

        private ToolId currentBuiltTool = ToolId.None;
        private bool currentBuiltInFps = false;

        // Miniature visual balls inside the roller drum / scoop basket so you literally see balls fill up!
        private readonly List<GameObject> insideVisualBalls = new List<GameObject>();
        private Mesh miniBallMesh;
        private Material miniBallMat;
        private float miniBallScaleFactor = 0.082f;

        // Smooth animation states
        private float equipAnim = 1f;
        private float actionAnim = 0f;
        private float actionCooldown = 0f;
        private float swayTimer = 0f;
        private float autoRollCollectTimer = 0f;
        private bool dropPromptShown = false;

        // Per-tool tuned FPS Viewmodel offsets (relative to Main Camera)
        private struct PoseOffset
        {
            public Vector3 Pos;
            public Vector3 Euler;
            public float Scale;
            public PoseOffset(Vector3 p, Vector3 e, float s) { Pos = p; Euler = e; Scale = s; }
        }

        private PoseOffset GetFpsPose(ToolId tool)
        {
            switch (tool)
            {
                case ToolId.GolfClub:
                    return new PoseOffset(new Vector3(0.32f, -0.34f, 0.42f), new Vector3(44f, -20f, 16f), 0.72f);
                case ToolId.Grabber:
                    return new PoseOffset(new Vector3(0.34f, -0.30f, 0.34f), new Vector3(20f, -14f, 6f), 0.78f);
                case ToolId.MiniRoller:
                    return new PoseOffset(new Vector3(0.28f, -0.26f, 0.28f), new Vector3(14f, -12f, 4f), 0.80f);
                case ToolId.WaterScoopNet:
                    return new PoseOffset(new Vector3(0.32f, -0.28f, 0.24f), new Vector3(14f, -14f, 4f), 0.74f);
                case ToolId.MedRoller:
                    return new PoseOffset(new Vector3(0.26f, -0.24f, 0.24f), new Vector3(12f, -10f, 3f), 0.74f);
                default:
                    return new PoseOffset(new Vector3(0.30f, -0.30f, 0.35f), new Vector3(16f, -12f, 0f), 0.78f);
            }
        }

        private PoseOffset GetTpsPose(ToolId tool)
        {
            // Relative to character's Hand.R bone
            switch (tool)
            {
                case ToolId.GolfClub:
                    return new PoseOffset(new Vector3(0.02f, 0.04f, 0.02f), new Vector3(72f, 15f, -90f), 0.92f);
                case ToolId.Grabber:
                    return new PoseOffset(new Vector3(0.02f, 0.05f, 0.02f), new Vector3(62f, 0f, -85f), 0.92f);
                case ToolId.MiniRoller:
                    return new PoseOffset(new Vector3(0.02f, 0.05f, 0.02f), new Vector3(52f, 0f, -85f), 0.90f);
                case ToolId.WaterScoopNet:
                    return new PoseOffset(new Vector3(0.02f, 0.05f, 0.02f), new Vector3(54f, 0f, -85f), 0.88f);
                case ToolId.MedRoller:
                    return new PoseOffset(new Vector3(0.02f, 0.05f, 0.02f), new Vector3(48f, 0f, -85f), 0.88f);
                default:
                    return new PoseOffset(Vector3.zero, Vector3.zero, 0.90f);
            }
        }

        private void Start()
        {
            if (fpsController == null) fpsController = GetComponent<FPSController>();
            if (fpsController == null) fpsController = FindFirstObjectByType<FPSController>();

            CreateMiniBallAssets();
            SetupMounts();

            if (PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnInventoryChanged += RefreshEquippedVisuals;
                PlayerWallet.Instance.OnWalletChanged += RefreshInsideVisualBalls;
            }

            RefreshEquippedVisuals();
        }

        private void OnDestroy()
        {
            IsTargetingBall = false;
            if (PlayerWallet.Instance != null)
            {
                PlayerWallet.Instance.OnInventoryChanged -= RefreshEquippedVisuals;
                PlayerWallet.Instance.OnWalletChanged -= RefreshInsideVisualBalls;
            }
        }

        private void CreateMiniBallAssets()
        {
            if (customBallMesh != null)
            {
                miniBallMesh = customBallMesh;
            }
            else
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                miniBallMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tmp);
            }

            float meshDiameter = 1f;
            if (miniBallMesh != null)
            {
                Vector3 ext = miniBallMesh.bounds.extents;
                float r = Mathf.Max(ext.x, Mathf.Max(ext.y, ext.z));
                if (r > 0.001f) meshDiameter = r * 2f;
            }
            // Target ~8.2cm visual ball inside drums/scoop regardless of whether mesh diameter is 2.0m (FBX) or 1.0m (Unity Sphere)!
            miniBallScaleFactor = 0.082f / meshDiameter;

            if (customBallMaterial != null)
            {
                miniBallMat = customBallMaterial;
                miniBallMat.enableInstancing = true;
            }
            else
            {
                Shader s = Shader.Find("Universal Render Pipeline/Lit");
                if (s == null) s = Shader.Find("Standard");
                miniBallMat = new Material(s) { name = "ToolInside_GolfBall_Mat" };
                miniBallMat.enableInstancing = true;
                if (miniBallMat.HasProperty("_BaseColor")) miniBallMat.SetColor("_BaseColor", new Color(0.97f, 0.98f, 1f, 1f));
                else miniBallMat.color = Color.white;
                if (miniBallMat.HasProperty("_Smoothness")) miniBallMat.SetFloat("_Smoothness", 0.70f);
            }
        }

        private void SetupMounts()
        {
            if (fpsController == null) return;

            if (fpsController.playerCamera != null && fpsPivot == null)
            {
                var pObj = new GameObject("FPSToolViewmodelPivot");
                pObj.transform.SetParent(fpsController.playerCamera.transform, false);
                fpsPivot = pObj.transform;
            }

            if (fpsController.characterVisual != null)
            {
                foreach (Transform t in fpsController.characterVisual.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Hand.R") tpsHandBone = t;
                    else if (t.name == "Hips") hipsBone = t;
                }

                if (clubPose == null)
                {
                    var pose = fpsController.gameObject.AddComponent<GolfClubPoseAnimator>();
                    if (pose.Init(fpsController, fpsController.characterVisual.transform)) clubPose = pose;
                    else Destroy(pose); // İskelet bulunamadı → eski sabit tutuş kullanılır
                    JointFollower.Attach(fpsController.gameObject, fpsController.characterVisual.transform);
                }
            }
        }

        private GameObject GetPrefabForTool(ToolId tool)
        {
            switch (tool)
            {
                case ToolId.GolfClub:      return prefabGolfClub;
                case ToolId.Grabber:       return prefabGrabber;
                case ToolId.MiniRoller:    return prefabMiniRoller;
                case ToolId.WaterScoopNet: return prefabWaterScoopNet;
                case ToolId.MedRoller:     return prefabMedRoller;
                default:                   return null;
            }
        }

        public void RefreshEquippedVisuals()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null || fpsController == null) return;

            if (fpsPivot == null || tpsHandBone == null) SetupMounts();

            // 1) Passive Belt Pouch on Hips whenever owned!
            if (wallet.HasBeltPouch && prefabBeltPouch != null && hipsBone != null)
            {
                if (beltPouchInstance == null)
                {
                    beltPouchInstance = Instantiate(prefabBeltPouch, hipsBone, false);
                    beltPouchInstance.name = "Equipped_BeltPouch";
                    StripCollidersAndNormalizeRenderers(beltPouchInstance, false);
                    beltPouchInstance.transform.localPosition = new Vector3(0.21f, -0.02f, 0.04f);
                    beltPouchInstance.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    beltPouchInstance.transform.localScale = Vector3.one * 0.92f;
                }
                beltPouchInstance.SetActive(!fpsController.IsDriving);
            }
            else if (beltPouchInstance != null)
            {
                beltPouchInstance.SetActive(false);
            }

            // 2) Active Hand Tool (FPS Viewmodel vs TPS Hand.R)
            ToolId desiredTool = wallet.ActiveTool;
            bool desiredFps = !fpsController.isThirdPerson;

            if (desiredTool != currentBuiltTool || desiredFps != currentBuiltInFps || (desiredTool != ToolId.None && activeToolObj == null))
            {
                RebuildActiveTool(desiredTool, desiredFps);
            }

            if (activeToolObj != null)
            {
                bool shouldShow = !fpsController.IsDriving && !fpsController.HandsBusy && desiredTool != ToolId.None;
                activeToolObj.SetActive(shouldShow);
            }

            RefreshInsideVisualBalls();
        }

        private void RebuildActiveTool(ToolId tool, bool inFps)
        {
            if (clubPose != null) clubPose.SetTool(null, tool);
            if (activeToolObj != null)
            {
                Destroy(activeToolObj);
                activeToolObj = null;
            }
            insideVisualBalls.Clear();
            activeSpinDrum = null;
            activeFillPoint = null;

            currentBuiltTool = tool;
            currentBuiltInFps = inFps;

            GameObject prefab = GetPrefabForTool(tool);
            if (prefab == null) return;

            Transform parent = inFps ? fpsPivot : (tpsHandBone != null ? tpsHandBone : transform);
            if (parent == null) return;

            activeToolObj = Instantiate(prefab, parent, false);
            activeToolObj.name = "Equipped_" + tool;
            bool heldByHands = clubPose != null;
            StripCollidersAndNormalizeRenderers(activeToolObj, inFps && !heldByHands);

            PoseOffset pose = inFps ? GetFpsPose(tool) : GetTpsPose(tool);
            activeToolObj.transform.localPosition = pose.Pos;
            activeToolObj.transform.localRotation = Quaternion.Euler(pose.Euler);
            activeToolObj.transform.localScale = Vector3.one * pose.Scale;
            if (heldByHands) clubPose.SetTool(activeToolObj.transform, tool); // Konumu artık eller belirler

            // Locate mechanical sockets exported from Blender!
            foreach (Transform ch in activeToolObj.GetComponentsInChildren<Transform>(true))
            {
                // Blender aynı adı ikinci kez kullanınca sonuna ".001" ekler (Orta Boy Döner Kafes: "Spin_Drum.001")
                if (ch.name.StartsWith("Spin_Drum")) activeSpinDrum = ch;
                else if (ch.name.StartsWith("Hopper_Fill")) activeFillPoint = ch;
            }
            roller = activeSpinDrum == null ? null : DrumRoller.Attach(activeSpinDrum, fpsController, tool == ToolId.MedRoller ? 24 : 20); // yerde sürülünce döner

            // Pre-build visual collected balls inside the drum / water scoop basket!
            BuildInsideVisualBalls(tool);
            RefreshInsideVisualBalls(); // alet ya da kamera değişince toplanan toplar kaybolmasın

            equipAnim = 0f;
            actionAnim = 0f;
        }

        private void BuildInsideVisualBalls(ToolId tool)
        {
            if (activeToolObj == null || miniBallMesh == null) return;

            Transform container = null;
            Vector3[] offsets = null;

            if (tool == ToolId.MiniRoller && activeSpinDrum != null)
            {
                container = activeSpinDrum;
                offsets = new[]
                {
                    new Vector3(-0.085f, -0.02f,  0.00f),
                    new Vector3( 0.000f, -0.02f,  0.02f),
                    new Vector3( 0.085f, -0.02f, -0.02f),
                    new Vector3(-0.045f,  0.04f, -0.03f),
                    new Vector3( 0.045f,  0.04f,  0.03f),
                    new Vector3( 0.000f, -0.05f, -0.04f),
                    new Vector3(-0.075f,  0.03f,  0.04f),
                    new Vector3( 0.075f,  0.03f, -0.04f),
                };
            }
            else if (tool == ToolId.MedRoller && activeSpinDrum != null)
            {
                container = activeSpinDrum;
                offsets = new[]
                {
                    new Vector3(-0.15f, -0.03f,  0.00f),
                    new Vector3(-0.05f, -0.03f,  0.02f),
                    new Vector3( 0.05f, -0.03f, -0.02f),
                    new Vector3( 0.15f, -0.03f,  0.01f),
                    new Vector3(-0.11f,  0.04f, -0.04f),
                    new Vector3( 0.00f,  0.04f,  0.04f),
                    new Vector3( 0.11f,  0.04f, -0.03f),
                    new Vector3(-0.06f, -0.06f, -0.05f),
                    new Vector3( 0.06f, -0.06f,  0.05f),
                    new Vector3(-0.14f,  0.05f,  0.04f),
                    new Vector3( 0.14f,  0.05f,  0.04f),
                    new Vector3( 0.00f,  0.00f,  0.00f),
                };
            }
            else if (tool == ToolId.WaterScoopNet && activeFillPoint != null)
            {
                // Sepet taşınırken tabanı -Z tarafıdır: toplar tel tabana iki sıra dizilir
                container = activeFillPoint;
                offsets = new[]
                {
                    new Vector3( 0.000f,  0.050f, -0.030f),
                    new Vector3(-0.090f,  0.045f, -0.030f),
                    new Vector3( 0.090f,  0.050f, -0.030f),
                    new Vector3(-0.045f, -0.035f, -0.030f),
                    new Vector3( 0.045f, -0.030f, -0.030f),
                    new Vector3(-0.045f,  0.025f,  0.038f),
                    new Vector3( 0.048f,  0.028f,  0.038f),
                    new Vector3( 0.130f, -0.030f, -0.030f),
                };
            }

            if (container == null || offsets == null) return;

            for (int i = 0; i < offsets.Length; i++)
            {
                var bObj = new GameObject("InsideBall_" + i);
                bObj.transform.SetParent(container, false);
                bObj.transform.localPosition = offsets[i];
                bObj.transform.localRotation = Quaternion.Euler(i * 47f, i * 83f, i * 29f);
                bObj.transform.localScale = Vector3.one * miniBallScaleFactor;
                var mf = bObj.AddComponent<MeshFilter>();
                mf.sharedMesh = miniBallMesh;
                var mr = bObj.AddComponent<MeshRenderer>();
                mr.sharedMaterial = miniBallMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bObj.SetActive(false);
                insideVisualBalls.Add(bObj);
            }
        }

        private void RefreshInsideVisualBalls()
        {
            if (insideVisualBalls.Count == 0 || PlayerWallet.Instance == null) return;
            int carried = PlayerWallet.Instance.carriedBalls;
            int maxCap = Mathf.Max(1, PlayerWallet.Instance.GetCurrentMaxCapacity());
            int visibleCount = carried <= 0
                ? 0
                : Mathf.Clamp(Mathf.CeilToInt((carried / (float)maxCap) * insideVisualBalls.Count), 1, insideVisualBalls.Count);

            for (int i = 0; i < insideVisualBalls.Count; i++)
            {
                if (insideVisualBalls[i] != null)
                {
                    insideVisualBalls[i].SetActive(i < visibleCount);
                }
            }
        }

        private void StripCollidersAndNormalizeRenderers(GameObject root, bool isFpsViewmodel)
        {
            foreach (var col in root.GetComponentsInChildren<Collider>(true))
            {
                Destroy(col);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = isFpsViewmodel
                    ? UnityEngine.Rendering.ShadowCastingMode.Off
                    : UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
            }
        }

        private void Update()
        {
            var wallet = PlayerWallet.Instance;
            if (wallet == null || fpsController == null) return;

            // Keep FPS/TPS attachment & driving visibility strictly in sync!
            bool desiredFps = !fpsController.isThirdPerson;
            bool shouldShow = !fpsController.IsDriving && !fpsController.HandsBusy && !PlayerEmoteController.IsAnyEmoting && wallet.ActiveTool != ToolId.None;

            if (wallet.ActiveTool != currentBuiltTool || desiredFps != currentBuiltInFps)
            {
                RebuildActiveTool(wallet.ActiveTool, desiredFps);
            }
            if (activeToolObj != null && activeToolObj.activeSelf != shouldShow)
            {
                activeToolObj.SetActive(shouldShow);
            }
            if (beltPouchInstance != null)
            {
                bool showPouch = wallet.HasBeltPouch && !fpsController.IsDriving;
                if (beltPouchInstance.activeSelf != showPouch) beltPouchInstance.SetActive(showPouch);
            }

            if (fpsController.IsDriving || fpsController.IsUiOpen || fpsController.HandsBusy || PlayerEmoteController.IsAnyWheelOpen)
            {
                if (IsTargetingBall)
                {
                    IsTargetingBall = false;
                    GolfGameHUD.Instance?.SetBallPickupPrompt(false);
                }
                return;
            }

            HandleHotbarInput(wallet);
            HandleToolActions(wallet);
            AnimateActiveTool(wallet);
        }

        private void HandleHotbarInput(PlayerWallet wallet)
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) wallet.SelectSlot(0);
                else if (kb.digit2Key.wasPressedThisFrame) wallet.SelectSlot(1);
                else if (kb.digit3Key.wasPressedThisFrame) wallet.SelectSlot(2);
                else if (kb.zKey.wasPressedThisFrame) wallet.HolsterTool();
            }

            if (mouse != null && Cursor.lockState == CursorLockMode.Locked && !fpsController.IsInspecting)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll > 10f) wallet.CycleSlot(-1);
                else if (scroll < -10f) wallet.CycleSlot(1);
            }
        }

        private void HandleToolActions(PlayerWallet wallet)
        {
            float dt = Time.deltaTime;
            if (actionCooldown > 0f) actionCooldown -= dt;

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var field = GolfBallFieldManager.Instance;
            ToolDef def = wallet.GetToolDef(wallet.ActiveTool);

            // 1) Deposit carried balls STRICTLY at the center Flag Hole (NO remote [R] delete anywhere!)
            bool nearFlagHole = field != null && field.IsNearFlagHole(transform.position);
            if (wallet.carriedBalls > 0 && nearFlagHole)
            {
                if (GolfShopUI.Instance != null && !GolfShopUI.Instance.IsOpen)
                {
                    dropPromptShown = true;
                    int perBall = wallet.coinValuePerBall + ((wallet.GetLevel(ShopItemId.GoldenGolfBalls) > 0 || wallet.GetSkillLevel(SkillId.CollectMaster) > 0) ? 10 : 0);
                    int reward = wallet.carriedBalls * perBall;
                    GolfShopUI.Instance.SetInteractPrompt(true, $"[F] Bayrak Deliğine Bırak ({wallet.carriedBalls} Top → +{reward:N0} Altın)");
                }
            }
            else if (dropPromptShown)
            {
                dropPromptShown = false;
                if (GolfShopUI.Instance != null) GolfShopUI.Instance.SetInteractPrompt(false, "");
            }

            // Deposit into Flag Hole with [F] (only while standing right at the center flag hole!)
            if (kb != null && kb.fKey.wasPressedThisFrame && nearFlagHole && wallet.carriedBalls > 0)
            {
                int depositCount = wallet.carriedBalls;
                Vector3 pourOrigin = transform.position + Vector3.up * 1.05f + transform.forward * 0.45f;
                field?.PlayHoleDepositEffect(pourOrigin, depositCount);
                wallet.BankCarriedBalls();
                RefreshInsideVisualBalls();
                if (dropPromptShown)
                {
                    dropPromptShown = false;
                    GolfShopUI.Instance?.SetInteractPrompt(false, "");
                }
            }

            // 2) Automatic walk-rolling pickup for MiniRoller & MedRoller!
            // Tambur yalnızca zeminde çalışır: zıplarken, düşerken ve yüzerken top toplamaz
            bool rollerWorks = roller != null && roller.OnGround;
            if (def != null && def.IsRoller && rollerWorks && field != null && fpsController.HorizontalSpeed > 0.35f)
            {
                autoRollCollectTimer -= dt;
                if (autoRollCollectTimer <= 0f)
                {
                    autoRollCollectTimer = 0.14f * wallet.CollectCooldownMultiplier;
                    int room = wallet.GetCurrentMaxCapacity() - wallet.carriedBalls;
                    if (room > 0)
                    {
                        Vector3 collectPos = roller.transform.position; // toplar tamburun geçtiği yerden toplanır
                        float effectiveRadius = def.CollectRadius * wallet.CollectRadiusMultiplier;
                        int got = field.CollectBallsNear(collectPos, effectiveRadius, def.CanCollectInWater, room);
                        if (got > 0)
                        {
                            int bonus = RollDoubleBallBonus(wallet, got);
                            int before = wallet.carriedBalls;
                            if (wallet.TryCollectBall(got + bonus))
                            {
                                int added = wallet.carriedBalls - before;
                                if (added > 0) GolfGameHUD.Instance?.ShowBallPickupFeed(added, bonus > 0);
                            }
                            RefreshInsideVisualBalls();
                        }
                    }
                }
            }

            // 3) Crosshair-Targeted [E] TOPLA Pickup (NO mouse click ball pickup — exact match to user request!)
            IsTargetingBall = false;
            int aimedBallIdx = -1;
            bool aimedBallInWater = false;
            float aimedBallDist = float.MaxValue;
            bool rollerInAir = def != null && def.IsRoller && !fpsController.FeetOnGround && !fpsController.IsInWater;
            if (field != null && fpsController.playerCamera != null && !rollerInAir)
            {
                Ray aimRay = fpsController.AimRay;
                float reachDist = ((def != null && def.CanCollectInWater) ? 5.2f : 4.4f) + wallet.CollectReachBonus;
                if (field.FindBallUnderCrosshair(aimRay, transform.position, reachDist, out int targetIdx, out bool isWaterBall, out Vector3 targetPos))
                {
                    IsTargetingBall = true;
                    aimedBallIdx = targetIdx;
                    aimedBallInWater = isWaterBall;
                    aimedBallDist = Vector3.Distance(transform.position, targetPos);
                    bool canTakeWater = (def != null && def.CanCollectInWater);
                    int room = wallet.GetCurrentMaxCapacity() - wallet.carriedBalls;

                    if (isWaterBall && !canTakeWater)
                    {
                        GolfGameHUD.Instance?.SetBallPickupPrompt(true, "!", "SU KEPÇESİ LAZIM", true);
                    }
                    else if (room <= 0)
                    {
                        GolfGameHUD.Instance?.SetBallPickupPrompt(true, "!", "DOLU — BAYRAK DELİĞİNE BIRAK", true);
                    }
                    else
                    {
                        GolfGameHUD.Instance?.SetBallPickupPrompt(true, "E", "TOPLA", false);
                    }

                    if (kb != null && kb.eKey.wasPressedThisFrame && actionCooldown <= 0f)
                    {
                        if (isWaterBall && !canTakeWater)
                        {
                            GolfShopUI.Instance?.ShowToast("Sudaki topları toplamak için Su Kepçesi kuşanmalısın!");
                        }
                        else if (room <= 0)
                        {
                            GolfShopUI.Instance?.ShowToast("Toplama kapasitesi dolu! Ortadaki bayrak dibindeki deliğe [F] ile bırak.");
                        }
                        else
                        {
                            actionAnim = 1f;
                            if (clubPose != null) clubPose.PlayCollect(targetPos);
                            actionCooldown = 0.22f * wallet.CollectCooldownMultiplier;
                            int collected = 0;
                            if (field.CollectBallByIndex(targetIdx))
                            {
                                collected++;
                            }
                            // Wide collector tools (Rollers / WaterScoop) also sweep immediate neighbor balls around target!
                            if (def != null && !def.IsClub && def.Id != ToolId.Grabber && (room - collected) > 0)
                            {
                                float sweepRad = Mathf.Max(0.75f, def.CollectRadius * 0.65f * wallet.CollectRadiusMultiplier);
                                collected += field.CollectBallsNear(targetPos, sweepRad, canTakeWater, room - collected);
                            }
                            if (collected > 0)
                            {
                                int bonus = RollDoubleBallBonus(wallet, collected);
                                int before = wallet.carriedBalls;
                                if (wallet.TryCollectBall(collected + bonus))
                                {
                                    int added = wallet.carriedBalls - before;
                                    if (added > 0) GolfGameHUD.Instance?.ShowBallPickupFeed(added, bonus > 0);
                                }
                                RefreshInsideVisualBalls();
                            }
                        }
                    }
                }
                else
                {
                    GolfGameHUD.Instance?.SetBallPickupPrompt(false);
                }
            }
            else
            {
                GolfGameHUD.Instance?.SetBallPickupPrompt(false);
            }

            // 4) Left-Click ONLY swings the Golf Club (`Tool_00_GolfClub`) to hit STRICTLY ONE ball — NEVER collects balls!
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked && mouse.leftButton.wasPressedThisFrame && actionCooldown <= 0f)
            {
                if (def != null && def.IsClub && field != null)
                {
                    int targetBall = aimedBallIdx >= 0 && !aimedBallInWater && aimedBallDist <= 3.2f ? aimedBallIdx : -1;
                    if (clubPose != null && clubPose.HasClub)
                    {
                        // Top, sopa başı aşağı inip vurduğu anda fırlar (GolfClubPoseAnimator.ImpactTime)
                        if (clubPose.StartSwing(() => StrikeBall(targetBall)))
                        {
                            actionCooldown = 0.85f;
                        }
                    }
                    else
                    {
                        actionAnim = 1f;
                        actionCooldown = 0.50f;
                        StrikeBall(targetBall);
                    }
                }
            }
        }

        private void StrikeBall(int ballIndex)
        {
            var field = GolfBallFieldManager.Instance;
            if (field == null || fpsController == null) return;

            Vector3 dir = fpsController.playerCamera != null ? fpsController.AimRay.direction : transform.forward;
            // Nişan alınan top salınım sırasında toplandıysa öndeki en yakın topa vur
            if (ballIndex >= 0 && field.HitBallByIndex(ballIndex, dir, 26f)) return;

            Vector3 hitPos = transform.position + transform.forward * 1.25f;
            field.HitBallsWithClub(hitPos, dir, 1.45f, 26f);
        }

        private static int RollDoubleBallBonus(PlayerWallet wallet, int collected)
        {
            if (wallet == null || collected <= 0) return 0;
            float chance = wallet.DoubleBallChance;
            if (chance <= 0.001f) return 0;
            int bonus = 0;
            for (int i = 0; i < collected; i++)
            {
                if (Random.value < chance) bonus++;
            }
            return bonus;
        }

        private void AnimateActiveTool(PlayerWallet wallet)
        {
            if (activeToolObj == null || !activeToolObj.activeSelf) return;

            float dt = Time.deltaTime;
            equipAnim = Mathf.MoveTowards(equipAnim, 1f, dt * 4.5f);
            actionAnim = Mathf.MoveTowards(actionAnim, 0f, dt * 3.4f);

            ToolDef def = wallet.GetToolDef(wallet.ActiveTool);

            // Smooth FPS Viewmodel draw-in, walk sway, and swing/scoop motion!
            if (currentBuiltInFps && !(clubPose != null && clubPose.HasTool))
            {
                PoseOffset basePose = GetFpsPose(wallet.ActiveTool);

                float speedNorm = Mathf.Clamp01(fpsController.HorizontalSpeed / 6.0f);
                if (speedNorm > 0.05f)
                {
                    swayTimer += dt * (fpsController.IsSprinting ? 11.5f : 7.8f);
                }
                float bobX = Mathf.Cos(swayTimer) * 0.012f * speedNorm;
                float bobY = Mathf.Abs(Mathf.Sin(swayTimer)) * 0.016f * speedNorm;

                // Draw-in ease curve
                float drawOffsetY = -(1f - equipAnim) * (1f - equipAnim) * 0.28f;

                // Action animation (golf swing vs forward scoop/dip)
                float swingT = Mathf.Sin(actionAnim * Mathf.PI);
                Vector3 actPos = Vector3.zero;
                Vector3 actRot = Vector3.zero;
                if (def != null && def.IsClub)
                {
                    actPos = new Vector3(-swingT * 0.24f, swingT * 0.05f, swingT * 0.12f);
                    actRot = new Vector3(-swingT * 28f, -swingT * 68f, swingT * 32f);
                }
                else
                {
                    actPos = new Vector3(0f, -swingT * 0.06f, swingT * 0.16f);
                    actRot = new Vector3(swingT * 24f, 0f, 0f);
                }

                activeToolObj.transform.localPosition = basePose.Pos + new Vector3(bobX, bobY + drawOffsetY, 0f) + actPos;
                activeToolObj.transform.localRotation = Quaternion.Euler(basePose.Euler + actRot);
            }
        }
    }
}
