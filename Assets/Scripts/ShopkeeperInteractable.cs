using UnityEngine;
using UnityEngine.InputSystem;

namespace GolfPrototype
{
    /// <summary>
    /// Golf mağazasının kapısı / kapıdaki görevli. Mağazanın içine girilmez: oyuncu kapıya ya da kapının
    /// önündeki görevliye bakıp [F] ile konuşur ve mağaza açılır.
    /// - Kapı modu (eski kurulum): görünmez etkileşim noktası, sadece kapıya bakınca çalışır.
    /// - Görevli modu (<see cref="facePlayer"/> / <see cref="showNameTag"/>): animasyonlu NPC oyuncuya döner,
    ///   isim etiketi gösterir, selamlar; ona bakmak da kapıya bakmak gibi sayılır.
    /// </summary>
    public class ShopkeeperInteractable : MonoBehaviour
    {
        /// <summary>Oyuncu mağaza kapısının / görevlinin konuşma mesafesinde mi? (mağaza buna göre açılabilir)</summary>
        public static bool IsPlayerInRange { get; private set; }

        [Header("Interaction")]
        public float interactDistance = 5.2f;
        public float lookAtDistance = 9.0f;
        public float turnSpeed = 4.0f;
        public string npcName = "Golf Satıcısı";
        [Tooltip("Basit yukarı-aşağı nefes alma hareketi (animatörü olmayan NPC'ler için).")]
        public bool animateIdle = true;
        [Tooltip("Kapı aranacak kök (boşsa parent kullanılır).")]
        public Transform doorSearchRoot;

        [Header("Attendant NPC")]
        [Tooltip("Oyuncu yaklaşınca ona doğru döner.")]
        public bool facePlayer = false;
        [Tooltip("Başının üstünde isim etiketi gösterir.")]
        public bool showNameTag = false;
        public float nameTagHeight = 2.15f;
        public string greetingLine = "";
        public string farewellLine = "";

        private Transform playerTransform;
        private FPSController fpsController;
        private Vector3 baseLocalPos;
        private Quaternion baseRotation;
        private bool isPlayerNear;
        private bool openedByDoor;
        private bool wasShopOpen;

        private Animator animator;
        private readonly System.Collections.Generic.HashSet<int> animatorParams = new System.Collections.Generic.HashSet<int>();
        private Transform nameTag;
        private MeshRenderer nameTagRenderer;

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveZHash = Animator.StringToHash("MoveZ");
        private static readonly int GroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int SwimmingHash = Animator.StringToHash("IsSwimming");

        // Exact front double-door world bounds & colliders (auto-detected from parent GolfStore_Custom)
        private readonly System.Collections.Generic.List<Collider> doorColliders = new System.Collections.Generic.List<Collider>(4);
        private Bounds doorWorldBounds;
        private bool hasDoorBounds;

        private void Start()
        {
            baseLocalPos = transform.localPosition;
            baseRotation = transform.rotation;

            fpsController = FindFirstObjectByType<FPSController>();
            if (fpsController != null)
            {
                playerTransform = fpsController.transform;
            }

            animator = GetComponentInChildren<Animator>();
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                foreach (var p in animator.parameters) animatorParams.Add(p.nameHash);
            }

            CacheStoreDoorTargets();
            if (showNameTag) CreateNameTag();
        }

        private void OnDisable()
        {
            if (isPlayerNear || IsPlayerInRange) IsPlayerInRange = false;
            isPlayerNear = false;
        }

        private void CacheStoreDoorTargets()
        {
            doorColliders.Clear();
            hasDoorBounds = false;

            Transform searchRoot = doorSearchRoot != null ? doorSearchRoot : (transform.parent != null ? transform.parent : transform);
            foreach (Transform t in searchRoot.GetComponentsInChildren<Transform>(true))
            {
                string ln = t.name.ToLowerInvariant();
                if (ln.Contains("door_front_left") || ln.Contains("door_front_right") || ln.Contains("door_main"))
                {
                    foreach (var rend in t.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!hasDoorBounds)
                        {
                            doorWorldBounds = rend.bounds;
                            hasDoorBounds = true;
                        }
                        else
                        {
                            doorWorldBounds.Encapsulate(rend.bounds);
                        }
                    }
                    foreach (var col in t.GetComponentsInChildren<Collider>(true))
                    {
                        doorColliders.Add(col);
                    }
                }
            }

            if (hasDoorBounds)
            {
                // Generous tight doorway margin (covers double door leaves & frame cleanly, never triggers from side windows!)
                doorWorldBounds.Expand(new Vector3(0.45f, 0.35f, 0.45f));
            }
            else
            {
                doorWorldBounds = new Bounds(transform.position + Vector3.up * 0.25f, new Vector3(2.4f, 2.4f, 1.4f));
                hasDoorBounds = true;
            }

            // Attendant: looking at the NPC itself counts as looking at the door.
            foreach (var col in GetComponentsInChildren<Collider>(true))
            {
                doorColliders.Add(col);
                doorWorldBounds.Encapsulate(col.bounds);
            }
        }

        private Vector3 GetDoorFocusCenter()
        {
            return hasDoorBounds ? doorWorldBounds.center : transform.position;
        }

        private bool IsPlayerLookingAtDoor()
        {
            if (fpsController == null || fpsController.IsDriving || fpsController.IsInspecting) return false;
            Camera playerCam = fpsController.playerCamera != null ? fpsController.playerCamera : Camera.main;
            if (playerCam == null) return false;

            Vector3 doorCenter = GetDoorFocusCenter();
            Vector3 playerRef = playerTransform.position + Vector3.up * 1.15f;
            Vector3 camFwd = playerCam.transform.forward;

            // Strictly reject when player's back is turned or looking away from the store door (works in both FPS & TPS!)
            Vector3 toDoorFlat = new Vector3(doorCenter.x - playerRef.x, 0f, doorCenter.z - playerRef.z);
            Vector3 camFwdFlat = new Vector3(camFwd.x, 0f, camFwd.z);
            if (toDoorFlat.sqrMagnitude > 0.04f && camFwdFlat.sqrMagnitude > 0.001f)
            {
                if (Vector3.Dot(camFwdFlat.normalized, toDoorFlat.normalized) < 0.35f)
                    return false;
            }

            Ray aimRay = playerCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float camToPlayer = Vector3.Distance(playerCam.transform.position, playerRef);
            float maxRayDist = interactDistance + camToPlayer + 2.5f;
            float playerAlongRay = Vector3.Dot(playerRef - aimRay.origin, aimRay.direction);
            float minHitDist = Mathf.Max(0.1f, playerAlongRay - 0.65f);

            // 1) Direct raycast hit against actual store front door leaf colliders (and the attendant)
            for (int i = 0; i < doorColliders.Count; i++)
            {
                Collider c = doorColliders[i];
                if (c == null || !c.enabled) continue;
                if (c.Raycast(aimRay, out RaycastHit dh, maxRayDist) && dh.distance >= minHitDist)
                {
                    return true;
                }
            }

            // 2) Tight doorway bounding-box intersection
            if (hasDoorBounds && doorWorldBounds.IntersectRay(aimRay, out float hitDist))
            {
                return hitDist >= minHitDist && hitDist <= maxRayDist;
            }

            return false;
        }

        private void Update()
        {
            KeepIdlePose();

            // Gentle idle breathing animation (only for non-animated NPCs, not static door triggers)
            if (animateIdle)
            {
                float breathe = Mathf.Sin(Time.time * 2.1f) * 0.025f;
                transform.localPosition = baseLocalPos + new Vector3(0f, breathe, 0f);
            }

            if (playerTransform == null)
            {
                fpsController = FindFirstObjectByType<FPSController>();
                if (fpsController != null) playerTransform = fpsController.transform;
                if (playerTransform == null) return;
            }

            Vector3 doorCenter = GetDoorFocusCenter();
            float dist = Vector3.Distance(new Vector3(doorCenter.x, playerTransform.position.y, doorCenter.z), playerTransform.position);
            bool driving = fpsController != null && fpsController.IsDriving;
            IsPlayerInRange = dist <= interactDistance && !driving;

            // Smoothly turn toward approaching player
            if (animateIdle || facePlayer)
            {
                if (dist <= lookAtDistance)
                {
                    Vector3 toPlayer = playerTransform.position - transform.position;
                    toPlayer.y = 0f;
                    if (toPlayer.sqrMagnitude > 0.01f)
                    {
                        Quaternion targetRot = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
                        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSpeed);
                    }
                }
                else
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, baseRotation, Time.deltaTime * 2f);
                }
            }

            var shop = GolfShopUI.Instance;
            bool shopOpen = shop != null && shop.IsOpen;

            // Greeting / farewell (whichever way the shop was opened while standing here)
            if (shopOpen != wasShopOpen)
            {
                wasShopOpen = shopOpen;
                string line = shopOpen ? greetingLine : farewellLine;
                if (shop != null && IsPlayerInRange && !string.IsNullOrEmpty(line))
                {
                    shop.ShowToast($"{npcName}: {line}");
                }
            }

            bool nowLookingAtDoor = !shopOpen && dist <= interactDistance && IsPlayerLookingAtDoor();
            if (nowLookingAtDoor != isPlayerNear)
            {
                isPlayerNear = nowLookingAtDoor;
                if (shop != null)
                {
                    string prompt = showNameTag
                        ? $"[F] {npcName} ile Konuş — Alışveriş"
                        : $"[F] {npcName} — Mağazayı Aç";
                    shop.SetInteractPrompt(isPlayerNear, prompt);
                }
            }

            var kb = Keyboard.current;
            if (kb == null || shop == null) return;

            if (isPlayerNear && kb.fKey.wasPressedThisFrame)
            {
                shop.SetShopOpen(true);
                openedByDoor = true;
            }
            else if (shopOpen && (kb.escapeKey.wasPressedThisFrame || (openedByDoor && kb.fKey.wasPressedThisFrame)))
            {
                shop.SetShopOpen(false);
                openedByDoor = false;
            }
            else if (shopOpen && dist > interactDistance + 2.5f)
            {
                // Walking away from the door / attendant ends shopping
                shop.SetShopOpen(false);
                openedByDoor = false;
            }
            else if (!shopOpen)
            {
                openedByDoor = false;
            }
        }

        private void LateUpdate()
        {
            if (nameTag == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 toCam = nameTag.position - cam.transform.position;

            // Hide the tag when the camera is right on top of it (otherwise it fills the screen)
            if (nameTagRenderer != null) nameTagRenderer.enabled = toCam.sqrMagnitude > 2.4f * 2.4f;
            if (toCam.sqrMagnitude > 0.0001f)
            {
                nameTag.rotation = Quaternion.LookRotation(toCam.normalized, Vector3.up);
            }
        }

        private void KeepIdlePose()
        {
            if (animatorParams.Count == 0) return;
            if (animatorParams.Contains(SpeedHash)) animator.SetFloat(SpeedHash, 0f);
            if (animatorParams.Contains(MoveXHash)) animator.SetFloat(MoveXHash, 0f);
            if (animatorParams.Contains(MoveZHash)) animator.SetFloat(MoveZHash, 0f);
            if (animatorParams.Contains(GroundedHash)) animator.SetBool(GroundedHash, true);
            if (animatorParams.Contains(SwimmingHash)) animator.SetBool(SwimmingHash, false);
        }

        private void CreateNameTag()
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) return;

            var go = new GameObject("NameTag");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, nameTagHeight, 0f);

            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = npcName;
            tm.fontSize = 48;
            tm.characterSize = 0.045f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = new Color(1f, 0.86f, 0.32f);

            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            nameTag = go.transform;
            nameTagRenderer = mr;
        }
    }
}
