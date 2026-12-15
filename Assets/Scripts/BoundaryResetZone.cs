using System.Collections.Generic;
using UnityEngine;

namespace GolfPrototype
{
    /// <summary>
    /// Enforces an impassable 360-degree inner fence slide-clamp alongside the physical BoundaryWalls
    /// (so players & golf carts physically slide cleanly along the fence and NEVER cross behind it or
    /// get unexpectedly teleported back to the store), while reserving safeResetPoint strictly for
    /// genuine fall-through-world emergencies (Y < minSafeY / ResetTrigger_FallCatchFloor).
    /// </summary>
    public class BoundaryResetZone : MonoBehaviour
    {
        public static BoundaryResetZone MasterInstance { get; private set; }

        [Header("Safe Reset Target (Fall-Through-World Only)")]
        [Tooltip("Yalnızca harita altına düşme gibi acil durumlarda ışınlanılacak güvenli nokta.")]
        public Transform safeResetPoint;

        [Tooltip("Aynı obje için art arda tetiklenmeyi önleyen bekleme süresi (saniye).")]
        public float resetCooldown = 0.65f;

        [Header("Impassable Fence Contour & Fall Guard (Master Manager)")]
        [Tooltip("Aktifse 96 köşeli çit poligonunu anlık takip ederek çit dışına sızmayı doğrudan engeller.")]
        public bool enableContourFailSafe = false;

        [Tooltip("Çit hattının kaç metre iç tarafında durulacağı (direklere tırmanmayı ve geçmeyi engeller).")]
        public float innerSlideMargin = 0.85f;

        [Tooltip("Harita altına düşme sınırı (dünya Y yüksekliği).")]
        public float minSafeY = -10.0f;

        [Tooltip("Saha çit hattının sıralı 2D (X, Z) poligon köşeleri.")]
        public Vector2[] boundaryPolygonXZ;

        [Header("Debug Gizmos")]
        public bool drawDebugGizmos = true;

        private readonly Dictionary<int, float> lastResetTimes = new Dictionary<int, float>();
        private Vector2 polygonCentroid;
        private FPSController cachedPlayer;
        private GolfCartController[] cachedCarts;

        private void Awake()
        {
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0)
            {
                Physics.IgnoreLayerCollision(0, boundaryLayer, false);
            }

            if (enableContourFailSafe)
            {
                MasterInstance = this;
                ComputePolygonCentroid();
            }
        }

        private void OnDestroy()
        {
            if (MasterInstance == this) MasterInstance = null;
        }

        private void ComputePolygonCentroid()
        {
            if (boundaryPolygonXZ == null || boundaryPolygonXZ.Length == 0)
            {
                polygonCentroid = Vector2.zero;
                return;
            }
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < boundaryPolygonXZ.Length; i++) sum += boundaryPolygonXZ[i];
            polygonCentroid = sum / boundaryPolygonXZ.Length;
        }

        private void LateUpdate()
        {
            if (!enableContourFailSafe || boundaryPolygonXZ == null || boundaryPolygonXZ.Length < 3) return;

            if (cachedPlayer == null) cachedPlayer = FindFirstObjectByType<FPSController>();
            if (cachedCarts == null || cachedCarts.Length == 0)
            {
                cachedCarts = FindObjectsByType<GolfCartController>(FindObjectsSortMode.None);
            }

            // Directly keep player & golf carts smoothly inside the fence line (ZERO crossing behind fence, ZERO store teleports!)
            if (cachedPlayer != null && !cachedPlayer.IsDriving && !DevNoclipController.IsNoclipActive)
            {
                if (cachedPlayer.transform.position.y < minSafeY)
                {
                    ResetObjectToSafeZone(cachedPlayer.gameObject, "Fall-Below-World (Player)");
                }
                else
                {
                    EnforceInsideFence(cachedPlayer.transform, cachedPlayer.GetComponent<CharacterController>(), innerSlideMargin);
                }
            }

            if (cachedCarts != null)
            {
                for (int i = 0; i < cachedCarts.Length; i++)
                {
                    var cart = cachedCarts[i];
                    if (cart == null) continue;
                    if (cart.transform.position.y < minSafeY)
                    {
                        ResetObjectToSafeZone(cart.gameObject, "Fall-Below-World (GolfCart)");
                    }
                    else
                    {
                        EnforceInsideFence(cart.transform, cart.GetComponent<CharacterController>(), innerSlideMargin + 0.45f);
                    }
                }
            }
        }

        /// <summary>
        /// Immediately slides any CharacterController smoothly onto the inside face of the fence contour
        /// if it ever tries to cross or clip past the physical BoundaryWalls — never teleports back to the store!
        /// </summary>
        public static bool ClampControllerInsideFence(Transform targetTransform, CharacterController cc, float extraMargin = 0f)
        {
            if (MasterInstance == null || targetTransform == null) return false;
            return MasterInstance.EnforceInsideFence(targetTransform, cc, MasterInstance.innerSlideMargin + extraMargin);
        }

        /// <summary>
        /// Returns true when the player is swimming inside the underground cave throat tunnel
        /// (X: 68..128, Z: -32.5..-17.0, Y <= 6.1m) or exploring the shifted outside-fence cathedral hall
        /// (X: 120..165, Z: -43.5..+19.0, Y <= 17.5m). Inside the cave, the watertight Cave_Shell collider
        /// keeps the player safely enclosed while surface players above the tunnel (Y > 6.1m) stay fenced in!
        /// </summary>
        public static bool IsInsideCavePassageOrHall(Vector3 pos)
        {
            bool inThroatTunnel = pos.x >= 68.0f && pos.x <= 128.0f &&
                                  pos.z >= -32.5f && pos.z <= -17.0f &&
                                  pos.y <= 6.1f;
            bool inShiftedCathedral = pos.x >= 120.0f && pos.x <= 165.0f &&
                                      pos.z >= -43.5f && pos.z <= 19.0f &&
                                      pos.y <= 17.5f;
            return inThroatTunnel || inShiftedCathedral;
        }

        public bool EnforceInsideFence(Transform t, CharacterController cc, float margin)
        {
            if (boundaryPolygonXZ == null || boundaryPolygonXZ.Length < 3 || t == null) return false;

            Vector3 pos = t.position;
            // Allow the player (NOT golf carts!) to swim freely through the underwater cave throat tunnel
            // into the shifted outside-fence cathedral cave hall!
            if (t.GetComponent<GolfCartController>() == null && IsInsideCavePassageOrHall(pos))
            {
                return false;
            }
            Vector2 pt = new Vector2(pos.x, pos.z);
            bool inside = IsPointInPolygon(pt, boundaryPolygonXZ);
            FindClosestEdgePoint(pt, boundaryPolygonXZ, out Vector2 closestPt, out float dist);

            if (inside && dist >= margin)
            {
                return false;
            }

            // Compute inward unit direction from the closest fence edge point toward the course interior
            Vector2 inward = (polygonCentroid - closestPt);
            if (inward.sqrMagnitude < 1e-6f) inward = Vector2.up;
            else inward.Normalize();

            // Project cleanly onto the safe inner rail of the fence so movement slides tangentially with zero sticking!
            Vector2 clampedXZ = closestPt + inward * (margin + 0.02f);
            Vector3 clampedPos = new Vector3(clampedXZ.x, pos.y, clampedXZ.y);

            bool wasEnabled = cc != null && cc.enabled;
            if (wasEnabled) cc.enabled = false;
            t.position = clampedPos;
            if (wasEnabled) cc.enabled = true;
            Physics.SyncTransforms();
            return true;
        }

        private void OnTriggerEnter(Collider other)
        {
            HandleFallTrigger(other);
        }

        private void HandleFallTrigger(Collider other)
        {
            if (other == null) return;

            var cart = other.GetComponentInParent<GolfCartController>();
            if (cart != null)
            {
                ResetObjectToSafeZone(cart.gameObject, $"FallTrigger ({name}) -> GolfCart");
                return;
            }

            var fps = other.GetComponentInParent<FPSController>();
            if (fps != null)
            {
                if (DevNoclipController.IsNoclipActive) return;
                if (fps.IsDriving && GolfCartController.ActiveCart != null)
                {
                    ResetObjectToSafeZone(GolfCartController.ActiveCart.gameObject, $"FallTrigger ({name}) -> ActiveCart");
                }
                else
                {
                    ResetObjectToSafeZone(fps.gameObject, $"FallTrigger ({name}) -> Player");
                }
                return;
            }

            var rb = other.attachedRigidbody;
            if (rb != null && !rb.isKinematic)
            {
                ResetObjectToSafeZone(rb.gameObject, $"FallTrigger ({name}) -> Rigidbody");
            }
        }

        public void ResetObjectToSafeZone(GameObject target, string reason)
        {
            if (target == null) return;

            int id = target.GetInstanceID();
            float now = Time.time;
            if (lastResetTimes.TryGetValue(id, out float prevTime) && (now - prevTime) < resetCooldown)
            {
                return;
            }
            lastResetTimes[id] = now;

            Vector3 destPos = safeResetPoint != null ? safeResetPoint.position : new Vector3(65f, 12f, -102f);
            Quaternion destRot = safeResetPoint != null ? safeResetPoint.rotation : Quaternion.identity;

            var cart = target.GetComponent<GolfCartController>();
            if (cart != null)
            {
                Vector3 cartDest = destPos + destRot * new Vector3(3.0f, 0f, 0f);
                cart.TeleportToSafePosition(cartDest, destRot);
                Debug.Log($"[BoundaryResetZone] Harita altından kurtarıldı ({reason}).");
                return;
            }

            var fps = target.GetComponent<FPSController>();
            if (fps != null)
            {
                fps.TeleportToSafePosition(SnapToSafeGround(destPos), destRot);
                Debug.Log($"[BoundaryResetZone] Harita altından kurtarıldı ({reason}).");
                return;
            }

            var cc = target.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.enabled = false;
                target.transform.SetPositionAndRotation(SnapToSafeGround(destPos), destRot);
                cc.enabled = true;
                Physics.SyncTransforms();
                return;
            }

            var rb = target.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                target.transform.SetPositionAndRotation(SnapToSafeGround(destPos) + Vector3.up * 0.5f, destRot);
            }
        }

        private Vector3 SnapToSafeGround(Vector3 candidate)
        {
            int mask = ~(1 << 4);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);

            if (Physics.Raycast(candidate + Vector3.up * 25f, Vector3.down, out RaycastHit hit, 80f, mask, QueryTriggerInteraction.Ignore))
            {
                return hit.point + Vector3.up * 0.06f;
            }
            return candidate;
        }

        private static bool IsPointInPolygon(Vector2 pt, Vector2[] poly)
        {
            bool inside = false;
            int n = poly.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 pi = poly[i];
                Vector2 pj = poly[j];
                bool intersect = ((pi.y > pt.y) != (pj.y > pt.y))
                    && (pt.x < (pj.x - pi.x) * (pt.y - pi.y) / (pj.y - pi.y + 1e-6f) + pi.x);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        private static void FindClosestEdgePoint(Vector2 pt, Vector2[] poly, out Vector2 bestPoint, out float bestDist)
        {
            float minSq = float.MaxValue;
            bestPoint = poly[0];
            int n = poly.Length;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % n];
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                float t = lenSq > 1e-6f ? Mathf.Clamp01(Vector2.Dot(pt - a, ab) / lenSq) : 0f;
                Vector2 proj = a + ab * t;
                float dSq = (pt - proj).sqrMagnitude;
                if (dSq < minSq)
                {
                    minSq = dSq;
                    bestPoint = proj;
                }
            }
            bestDist = Mathf.Sqrt(minSq);
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawDebugGizmos) return;

            if (safeResetPoint != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(safeResetPoint.position + Vector3.up * 0.9f, 0.9f);
                Gizmos.DrawRay(safeResetPoint.position + Vector3.up * 0.9f, safeResetPoint.forward * 2.5f);
            }

            if (boundaryPolygonXZ != null && boundaryPolygonXZ.Length >= 3)
            {
                Gizmos.color = new Color(0.15f, 1f, 0.35f, 0.95f);
                float y = safeResetPoint != null ? safeResetPoint.position.y + 1.5f : 10f;
                for (int i = 0; i < boundaryPolygonXZ.Length; i++)
                {
                    Vector2 a = boundaryPolygonXZ[i];
                    Vector2 b = boundaryPolygonXZ[(i + 1) % boundaryPolygonXZ.Length];
                    Gizmos.DrawLine(new Vector3(a.x, y, a.y), new Vector3(b.x, y, b.y));
                }
            }
        }
    }
}
