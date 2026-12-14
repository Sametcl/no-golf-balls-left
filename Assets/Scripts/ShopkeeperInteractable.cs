using UnityEngine;
using UnityEngine.InputSystem;

namespace GolfPrototype
{
    public class ShopkeeperInteractable : MonoBehaviour
    {
        [Header("Interaction")]
        public float interactDistance = 5.2f;
        public float lookAtDistance = 9.0f;
        public float turnSpeed = 4.0f;
        public string npcName = "Golf Satıcısı";
        public bool animateIdle = true;

        private Transform playerTransform;
        private FPSController fpsController;
        private Vector3 baseLocalPos;
        private Quaternion baseRotation;
        private bool isPlayerNear;
        private bool openedByDoor;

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

            CacheStoreDoorTargets();
        }

        private void CacheStoreDoorTargets()
        {
            doorColliders.Clear();
            hasDoorBounds = false;

            Transform searchRoot = transform.parent != null ? transform.parent : transform;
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
        }

        private Vector3 GetDoorFocusCenter()
        {
            return hasDoorBounds ? doorWorldBounds.center : transform.position;
        }

        private bool IsPlayerLookingAtDoor()
        {
            if (fpsController == null || fpsController.IsDriving) return false;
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

            // 1) Direct raycast hit against actual store front door leaf colliders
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
            // Gentle idle breathing animation (only for animated NPCs, not static door triggers)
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

            // Smoothly turn toward approaching player (only for animated NPCs)
            if (animateIdle)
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

            bool shopOpen = GolfShopUI.Instance != null && GolfShopUI.Instance.IsOpen;
            bool nowLookingAtDoor = !shopOpen && dist <= interactDistance && IsPlayerLookingAtDoor();
            if (nowLookingAtDoor != isPlayerNear)
            {
                isPlayerNear = nowLookingAtDoor;
                if (GolfShopUI.Instance != null)
                {
                    GolfShopUI.Instance.SetInteractPrompt(isPlayerNear, $"[F] {npcName} — Mağazayı Aç");
                }
            }

            var kb = Keyboard.current;
            if (kb == null || GolfShopUI.Instance == null) return;

            if (isPlayerNear && kb.fKey.wasPressedThisFrame)
            {
                GolfShopUI.Instance.SetShopOpen(true);
                openedByDoor = true;
            }
            else if (shopOpen && (kb.escapeKey.wasPressedThisFrame || (openedByDoor && kb.fKey.wasPressedThisFrame)))
            {
                GolfShopUI.Instance.SetShopOpen(false);
                openedByDoor = false;
            }
            else if (openedByDoor && shopOpen && dist > interactDistance + 2.5f)
            {
                GolfShopUI.Instance.SetShopOpen(false);
                openedByDoor = false;
            }
            else if (!shopOpen)
            {
                openedByDoor = false;
            }
        }
    }
}
