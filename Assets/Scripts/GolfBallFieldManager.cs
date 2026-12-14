using System.Collections.Generic;
using UnityEngine;

namespace GolfPrototype
{
    /// <summary>
    /// Ultra-lightweight pooled golf ball spawner & collector across the fairway, bunkers, and river edges.
    /// Zero per-ball Rigidbodies at rest -> 0.05ms CPU budget and crisp FPS even with 250+ visible balls.
    /// </summary>
    public class GolfBallFieldManager : MonoBehaviour
    {
        public static GolfBallFieldManager Instance { get; private set; }

        [Header("Spawning")]
        public int landBallCount = 210;
        public int waterBallCount = 36;
        public float ballVisualRadius = 0.078f;
        public float spawnSpreadRadius = 56f;
        public float respawnDelay = 45f;

        [Header("Drop-off Points (Optional — auto-detected if left empty)")]
        public Transform shopDropPoint;
        public Transform holeDropPoint;
        public float dropOffRadius = 8.5f;

        private struct BallEntry
        {
            public Transform Tr;
            public Vector3 HomePos;
            public Vector3 Pos;
            public Vector3 Vel;
            public bool InWater;
            public bool Collected;
            public bool Flying;
            public float RespawnAt;
            public float BobPhase;
        }

        private readonly List<BallEntry> balls = new List<BallEntry>();
        private Transform ballContainer;
        private Material sharedBallMat;
        private Mesh sharedSphereMesh;
        private Collider waterCollider;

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
            var waterObj = GameObject.Find("River_Water_Surface");
            if (waterObj != null) waterCollider = waterObj.GetComponent<Collider>();

            AutoFindDropPoints();
            CreateSharedVisuals();
            SpawnAllBalls();
        }

        private void AutoFindDropPoints()
        {
            if (shopDropPoint == null)
            {
                var sk = FindFirstObjectByType<ShopkeeperInteractable>();
                if (sk != null) shopDropPoint = sk.transform;
            }
            if (holeDropPoint == null)
            {
                foreach (var tr in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                {
                    string n = tr.name.ToLowerInvariant();
                    if (n.Contains("flag") || n.Contains("cup") || n.Contains("green_hole"))
                    {
                        holeDropPoint = tr;
                        break;
                    }
                }
            }
        }

        private void CreateSharedVisuals()
        {
            var tempSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sharedSphereMesh = tempSphere.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tempSphere);

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");
            sharedBallMat = new Material(urpLit) { name = "Shared_Collectable_GolfBall_Mat" };
            sharedBallMat.enableInstancing = true;
            if (sharedBallMat.HasProperty("_BaseColor")) sharedBallMat.SetColor("_BaseColor", new Color(0.97f, 0.98f, 1f, 1f));
            else sharedBallMat.color = new Color(0.97f, 0.98f, 1f, 1f);
            if (sharedBallMat.HasProperty("_Smoothness")) sharedBallMat.SetFloat("_Smoothness", 0.72f);
            if (sharedBallMat.HasProperty("_Metallic")) sharedBallMat.SetFloat("_Metallic", 0.04f);

            var rootObj = new GameObject("CollectableGolfBalls");
            rootObj.transform.SetParent(transform, false);
            ballContainer = rootObj.transform;
        }

        private void SpawnAllBalls()
        {
            Vector3 playerCenter = Vector3.zero;
            var fps = FindFirstObjectByType<FPSController>();
            if (fps != null) playerCenter = fps.transform.position;

            // Derive exact course bounds from BoundaryResetZone.MasterInstance polygon!
            float minX = playerCenter.x - spawnSpreadRadius, maxX = playerCenter.x + spawnSpreadRadius;
            float minZ = playerCenter.z - spawnSpreadRadius, maxZ = playerCenter.z + spawnSpreadRadius;
            var bz = BoundaryResetZone.MasterInstance;
            if (bz != null && bz.boundaryPolygonXZ != null && bz.boundaryPolygonXZ.Length >= 3)
            {
                minX = float.MaxValue; maxX = float.MinValue;
                minZ = float.MaxValue; maxZ = float.MinValue;
                for (int i = 0; i < bz.boundaryPolygonXZ.Length; i++)
                {
                    Vector2 pt = bz.boundaryPolygonXZ[i];
                    if (pt.x < minX) minX = pt.x;
                    if (pt.x > maxX) maxX = pt.x;
                    if (pt.y < minZ) minZ = pt.y;
                    if (pt.y > maxZ) maxZ = pt.y;
                }
            }

            int groundMask = ~(1 << 4);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) groundMask &= ~(1 << boundaryLayer);
            int vehicleLayer = LayerMask.NameToLayer("Vehicle");
            if (vehicleLayer >= 0) groundMask &= ~(1 << vehicleLayer);

            var rng = new System.Random(202612);
            int spawnedLand = 0;
            int spawnedWater = 0;

            // 1) Guarantee a welcoming cluster of 28 balls right in front of the player / shop lawn so player sees & collects them immediately!
            for (int i = 0; i < 80 && spawnedLand < 28; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = 3.0f + (float)rng.NextDouble() * 18.0f;
                Vector3 probe = new Vector3(playerCenter.x + Mathf.Cos(ang) * dist, playerCenter.y + 22f, playerCenter.z + Mathf.Sin(ang) * dist);
                if (TryPlaceBallAt(probe, groundMask, false, rng, out BallEntry entry))
                {
                    balls.Add(entry);
                    spawnedLand++;
                }
            }

            // 2) Scatter remaining land & river-edge balls evenly across the full playable fence polygon!
            int attempts = 0;
            while ((spawnedLand < landBallCount || spawnedWater < waterBallCount) && attempts < 3600)
            {
                attempts++;
                float rx = Mathf.Lerp(minX, maxX, (float)rng.NextDouble());
                float rz = Mathf.Lerp(minZ, maxZ, (float)rng.NextDouble());
                Vector3 probe = new Vector3(rx, 65f, rz);

                bool wantWater = spawnedWater < waterBallCount && (attempts % 3 == 0);
                if (wantWater && TryPlaceBallAt(probe, groundMask, true, rng, out BallEntry wEntry))
                {
                    balls.Add(wEntry);
                    spawnedWater++;
                }
                else if (spawnedLand < landBallCount && TryPlaceBallAt(probe, groundMask, false, rng, out BallEntry lEntry))
                {
                    balls.Add(lEntry);
                    spawnedLand++;
                }
            }

            Debug.Log($"[GolfBallFieldManager] {spawnedLand} kara + {spawnedWater} su golf topu yerleştirildi.");
        }

        private bool TryPlaceBallAt(Vector3 probeTop, int groundMask, bool requireWater, System.Random rng, out BallEntry entry)
        {
            entry = default;

            bool overWater = false;
            float waterY = 0f;
            if (waterCollider != null)
            {
                if (waterCollider.Raycast(new Ray(probeTop, Vector3.down), out RaycastHit wHit, 80f))
                {
                    overWater = true;
                    waterY = wHit.point.y;
                }
            }

            if (requireWater)
            {
                if (!overWater) return false;
                Vector3 pos = new Vector3(probeTop.x, waterY - 0.01f, probeTop.z);
                if (!IsInsidePlayableArea(pos)) return false;
                entry = CreateBallObject(pos, true, (float)rng.NextDouble() * 6.28f);
                return true;
            }

            if (overWater) return false;

            if (!Physics.Raycast(probeTop, Vector3.down, out RaycastHit hit, 80f, groundMask, QueryTriggerInteraction.Ignore))
                return false;

            if (hit.normal.y < 0.72f) return false;

            string hitName = hit.collider.name.ToLowerInvariant();
            if (hitName.Contains("shop") || hitName.Contains("roof") || hitName.Contains("tree") ||
                hitName.Contains("rock") || hitName.Contains("fence") || hitName.Contains("cart") ||
                hitName.Contains("outer") || hitName.Contains("cave") || hitName.Contains("bridge"))
            {
                return false;
            }

            Vector3 landPos = hit.point + Vector3.up * ballVisualRadius;
            if (!IsInsidePlayableArea(landPos)) return false;

            entry = CreateBallObject(landPos, false, 0f);
            return true;
        }

        private bool IsInsidePlayableArea(Vector3 p)
        {
            var bz = BoundaryResetZone.MasterInstance;
            if (bz != null && bz.boundaryPolygonXZ != null && bz.boundaryPolygonXZ.Length >= 3)
            {
                Vector2 pt = new Vector2(p.x, p.z);
                Vector2[] poly = bz.boundaryPolygonXZ;
                bool inside = false;
                int n = poly.Length;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    if (((poly[i].y > pt.y) != (poly[j].y > pt.y)) &&
                        (pt.x < (poly[j].x - poly[i].x) * (pt.y - poly[i].y) / (poly[j].y - poly[i].y + 1e-7f) + poly[i].x))
                    {
                        inside = !inside;
                    }
                }
                return inside;
            }
            return true;
        }

        private BallEntry CreateBallObject(Vector3 pos, bool inWater, float bobPhase)
        {
            var go = new GameObject(inWater ? "GolfBall_Water" : "GolfBall");
            go.transform.SetParent(ballContainer, false);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * (ballVisualRadius * 2f);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = sharedSphereMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedBallMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;

            return new BallEntry
            {
                Tr = go.transform,
                HomePos = pos,
                Pos = pos,
                Vel = Vector3.zero,
                InWater = inWater,
                Collected = false,
                Flying = false,
                RespawnAt = 0f,
                BobPhase = bobPhase
            };
        }

        private void Update()
        {
            float now = Time.time;
            float dt = Time.deltaTime;
            int groundMask = ~(1 << 4);

            for (int i = 0; i < balls.Count; i++)
            {
                var b = balls[i];
                if (b.Collected)
                {
                    if (now >= b.RespawnAt)
                    {
                        b.Collected = false;
                        b.Flying = false;
                        b.Pos = b.HomePos;
                        b.Vel = Vector3.zero;
                        if (b.Tr != null)
                        {
                            b.Tr.position = b.Pos;
                            b.Tr.gameObject.SetActive(true);
                        }
                        balls[i] = b;
                    }
                    continue;
                }

                if (b.Flying)
                {
                    b.Vel.y -= 18.5f * dt;
                    Vector3 nextPos = b.Pos + b.Vel * dt;

                    if (Physics.Linecast(b.Pos, nextPos + Vector3.down * ballVisualRadius, out RaycastHit hit, groundMask, QueryTriggerInteraction.Ignore))
                    {
                        nextPos = hit.point + Vector3.up * ballVisualRadius;
                        if (Mathf.Abs(b.Vel.y) > 1.4f)
                        {
                            b.Vel = Vector3.Reflect(b.Vel, hit.normal) * 0.48f;
                        }
                        else
                        {
                            b.Vel.y = 0f;
                            b.Vel *= Mathf.Exp(-4.5f * dt);
                            if (b.Vel.sqrMagnitude < 0.08f)
                            {
                                b.Vel = Vector3.zero;
                                b.Flying = false;
                            }
                        }
                    }

                    b.Pos = nextPos;
                    if (b.Pos.y < -15f)
                    {
                        b.Pos = b.HomePos;
                        b.Vel = Vector3.zero;
                        b.Flying = false;
                    }
                    if (b.Tr != null) b.Tr.position = b.Pos;
                    balls[i] = b;
                }
                else if (b.InWater && b.Tr != null)
                {
                    float bob = Mathf.Sin(now * 2.2f + b.BobPhase) * 0.018f;
                    b.Tr.position = b.Pos + Vector3.up * bob;
                }
            }
        }

        /// <summary>
        /// Finds the closest uncollected golf ball directly under the center crosshair aim ray
        /// within reach of the player's body (works cleanly in both FPS and TPS!).
        /// </summary>
        public bool FindBallUnderCrosshair(Ray aimRay, Vector3 playerPos, float maxPlayerDist, out int bestIndex, out bool isWaterBall, out Vector3 bestPos)
        {
            bestIndex = -1;
            isWaterBall = false;
            bestPos = Vector3.zero;

            Vector3 playerRef = playerPos + Vector3.up * 0.90f;
            float maxPlayerDist2 = maxPlayerDist * maxPlayerDist;
            float bestScore = float.MaxValue;

            for (int i = 0; i < balls.Count; i++)
            {
                var b = balls[i];
                if (b.Collected) continue;

                // Must be physically reachable from the player character (prevents picking up balls 15m away!)
                if ((b.Pos - playerRef).sqrMagnitude > maxPlayerDist2) continue;

                Vector3 toBall = b.Pos - aimRay.origin;
                float along = Vector3.Dot(toBall, aimRay.direction);
                if (along < 0.25f || along > maxPlayerDist + 5.5f) continue;

                Vector3 closestOnRay = aimRay.origin + aimRay.direction * along;
                float perpDist = Vector3.Distance(b.Pos, closestOnRay);

                // Generous crisp hit cone right around the golf ball (0.20m min radius, scaling slightly with camera distance)
                float hitRadius = Mathf.Max(0.20f, ballVisualRadius * 2.2f + along * 0.032f);
                if (perpDist <= hitRadius)
                {
                    // Prefer the ball dead-center under the white dot (tie-break by distance)
                    float score = perpDist + along * 0.015f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestIndex = i;
                        isWaterBall = b.InWater;
                        bestPos = b.Pos;
                    }
                }
            }

            return bestIndex >= 0;
        }

        public bool CollectBallByIndex(int index)
        {
            if (index < 0 || index >= balls.Count) return false;
            var b = balls[index];
            if (b.Collected) return false;

            b.Collected = true;
            b.Flying = false;
            b.RespawnAt = Time.time + respawnDelay;
            if (b.Tr != null) b.Tr.gameObject.SetActive(false);
            balls[index] = b;
            return true;
        }

        public int CollectBallsNear(Vector3 center, float radius, bool allowWater, int maxToCollect)
        {
            if (maxToCollect <= 0) return 0;
            float r2 = radius * radius;
            int taken = 0;
            float respawnTime = Time.time + respawnDelay;

            for (int i = 0; i < balls.Count && taken < maxToCollect; i++)
            {
                var b = balls[i];
                if (b.Collected) continue;
                if (b.InWater && !allowWater) continue;

                Vector3 diff = b.Pos - center;
                diff.y *= 0.55f; // Generous vertical pickup tolerance on hills & water surface!
                if (diff.sqrMagnitude <= r2)
                {
                    b.Collected = true;
                    b.Flying = false;
                    b.RespawnAt = respawnTime;
                    if (b.Tr != null) b.Tr.gameObject.SetActive(false);
                    balls[i] = b;
                    taken++;
                }
            }

            return taken;
        }

        public int HitBallsWithClub(Vector3 strikeCenter, Vector3 forwardDir, float radius, float launchSpeed = 24f)
        {
            float r2 = radius * radius;
            int hitCount = 0;
            Vector3 flatFwd = new Vector3(forwardDir.x, 0f, forwardDir.z).normalized;
            if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;

            for (int i = 0; i < balls.Count; i++)
            {
                var b = balls[i];
                if (b.Collected || b.InWater) continue;

                Vector3 diff = b.Pos - strikeCenter;
                diff.y *= 0.5f;
                if (diff.sqrMagnitude <= r2)
                {
                    float spread = Random.Range(-0.08f, 0.08f);
                    Vector3 side = Vector3.Cross(Vector3.up, flatFwd);
                    Vector3 dir = (flatFwd + side * spread + Vector3.up * Random.Range(0.38f, 0.52f)).normalized;
                    b.Vel = dir * (launchSpeed * Random.Range(0.90f, 1.12f));
                    b.Flying = true;
                    balls[i] = b;
                    hitCount++;
                }
            }

            return hitCount;
        }

        public bool IsNearDropOff(Vector3 playerPos)
        {
            if (shopDropPoint != null && Vector3.Distance(playerPos, shopDropPoint.position) <= dropOffRadius)
                return true;
            if (holeDropPoint != null && Vector3.Distance(playerPos, holeDropPoint.position) <= dropOffRadius)
                return true;
            return false;
        }
    }
}
