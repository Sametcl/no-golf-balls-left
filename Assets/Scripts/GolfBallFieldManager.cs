using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfPrototype
{
    /// <summary>
    /// High-performance GPU-instanced golf ball field supporting 10,000+ simultaneous balls at silky FPS:
    /// - Zero per-ball GameObjects / Transforms / Rigidbodies (flat struct array + precomputed TRS matrices)
    /// - 2-tier automatic LOD rendered via Graphics.RenderMeshInstanced (1023 instances/batch):
    ///     * LOD0 (&lt; 24m): full dimpled GolfBallLowPoly mesh + normal map + grounded shadows
    ///     * LOD1 (24m..165m): crisp 80-tri icosphere (no normal shimmer, zero shadow overhead)
    /// - 14m x 14m spatial hash grid for O(1) camera frustum culling, crosshair targeting, roller pickup &amp; club strikes!
    /// </summary>
    public class GolfBallFieldManager : MonoBehaviour
    {
        public static GolfBallFieldManager Instance { get; private set; }

        [Header("Spawning (10,000 Total Balls — Permanent Cleanup!)")]
        public int landBallCount = 9100;
        public int waterBallCount = 900;
        public int caveWaterBallCount = 130;
        public int caveLandBallCount = 75;
        public float ballVisualRadius = 0.078f;
        public float spawnSpreadRadius = 120f;
        public bool respawnCollectedBalls = false;
        public float respawnDelay = 90f;

        public int TotalSpawnedBalls => balls.Count;
        public int CollectedBallCount => collectedCount;
        public int RemainingBallCount => Mathf.Max(0, balls.Count - collectedCount);
        public event System.Action OnAllBallsCollected;

        private int collectedCount = 0;
        private bool allBallsCompletedNotified = false;

        [Header("GPU Instancing & LOD")]
        public float lod0Distance = 24f;
        public float maxRenderDistance = 165f;
        public float spatialCellSize = 14f;

        [Header("Custom Golf Ball Visuals (Auto-Wired)")]
        public Mesh customBallMesh;
        public Material customBallMaterial;

        [Header("Drop-off Point (Center Flag Hole — auto-detected from Cup_01_Recess bounds)")]
        public Transform shopDropPoint;
        public Transform holeDropPoint;
        public float dropOffRadius = 3.8f;

        private Vector3 holeCupWorldPos;
        private bool holeCupPosReady;
        private GameObject holeRingIndicator;
        private Material holeRingMat;

        private struct PouringBall
        {
            public GameObject Obj;
            public Vector3 StartPos;
            public Vector3 EndPos;
            public float Delay;
            public float Elapsed;
            public float Duration;
        }
        private readonly List<PouringBall> pouringBalls = new List<PouringBall>(20);

        private struct BallEntry
        {
            public Vector3 HomePos;
            public Vector3 Pos;
            public Quaternion Rot;
            public Vector3 Vel;
            public Matrix4x4 Matrix;
            public float RespawnAt;
            public float BobPhase;
            public int CellIndex;
            public bool InWater;
            public bool Collected;
            public bool Flying;
        }

        private class SpatialCell
        {
            public readonly List<int> Indices = new List<int>(48);
            public Bounds Bounds;
            public bool HasBounds;
            public Vector3 Center;
        }

        private const int MaxBatchSize = 1023;

        private readonly List<BallEntry> balls = new List<BallEntry>(10240);
        private readonly List<int> flyingIndices = new List<int>(64);
        private readonly List<int> collectedIndices = new List<int>(512);

        private SpatialCell[] gridCells;
        private int gridCols;
        private int gridRows;
        private float gridMinX;
        private float gridMinZ;
        private float invCellSize;
        private Bounds courseWorldBounds = new Bounds(Vector3.zero, new Vector3(400f, 120f, 400f));

        private Mesh lod0Mesh;
        private Mesh lod1Mesh;
        private Material sharedBallMat;
        private Material sharedLod1Mat;
        private Vector3 ballUniformScale = Vector3.one * 0.078f;
        private Collider waterCollider;

        // Pre-allocated zero-GC instancing buffers & frustum planes
        private readonly Matrix4x4[] lod0ShadowBatch = new Matrix4x4[MaxBatchSize];
        private readonly Matrix4x4[] lod0NoShadowBatch = new Matrix4x4[MaxBatchSize];
        private readonly Matrix4x4[] lod1Batch = new Matrix4x4[MaxBatchSize];
        private readonly Plane[] frustumPlanes = new Plane[6];
        private Camera cachedCamera;

        private RenderParams rpLod0Shadow;
        private RenderParams rpLod0NoShadow;
        private RenderParams rpLod1;
        private bool renderParamsReady;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (lod1Mesh != null) Destroy(lod1Mesh);
            if (sharedLod1Mat != null && sharedLod1Mat != sharedBallMat) Destroy(sharedLod1Mat);
            if (holeRingMat != null) Destroy(holeRingMat);
        }

        private void Start()
        {
            var waterObj = GameObject.Find("River_Water_Surface");
            if (waterObj != null) waterCollider = waterObj.GetComponent<Collider>();

            AutoFindDropPoints();
            CreateSharedVisuals();
            SpawnAllBalls();
            if (PlayerWallet.Instance != null && balls.Count > 0)
            {
                PlayerWallet.Instance.SetGlobalGoal(balls.Count);
            }
        }

        private void AutoFindDropPoints()
        {
            if (shopDropPoint == null)
            {
                var sk = FindFirstObjectByType<ShopkeeperInteractable>();
                if (sk != null) shopDropPoint = sk.transform;
            }

            // Cup_01_Recess and Golf_Hole_Flag have baked world-space vertices at transform.position=(0,0,0),
            // so we MUST measure the actual world position from Renderer.bounds!
            Renderer cupRend = null;
            Renderer flagRend = null;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r == null) continue;
                string n = r.name.ToLowerInvariant();
                if (n.Contains("cup_01") || n.Contains("cup_recess") || n == "cup")
                {
                    cupRend = r;
                    break;
                }
                if (flagRend == null && (n.Contains("golf_hole_flag") || n.Contains("flag")))
                {
                    flagRend = r;
                }
            }

            if (cupRend != null)
            {
                holeDropPoint = cupRend.transform;
                Bounds b = cupRend.bounds;
                holeCupWorldPos = new Vector3(b.center.x, b.max.y, b.center.z);
                holeCupPosReady = true;
            }
            else if (flagRend != null)
            {
                holeDropPoint = flagRend.transform;
                Bounds b = flagRend.bounds;
                holeCupWorldPos = new Vector3(b.center.x, b.min.y + 0.52f, b.center.z);
                holeCupPosReady = true;
            }
            else if (holeDropPoint != null)
            {
                holeCupWorldPos = holeDropPoint.position;
                holeCupPosReady = true;
            }

            if (holeCupPosReady)
            {
                BuildHoleDropRingIndicator();
            }
        }

        private void BuildHoleDropRingIndicator()
        {
            // Clean subtle glowing ring around the center flag hole rim when carrying balls!
            holeRingIndicator = new GameObject("FlagHoleDropRing");
            holeRingIndicator.transform.position = holeCupWorldPos + Vector3.up * 0.03f;

            var mf = holeRingIndicator.AddComponent<MeshFilter>();
            var mr = holeRingIndicator.AddComponent<MeshRenderer>();

            const int segs = 40;
            const float innerR = 0.24f;
            const float outerR = 0.36f;
            var verts = new Vector3[segs * 2];
            var tris = new int[segs * 6];
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                verts[i * 2]     = new Vector3(c * innerR, 0f, s * innerR);
                verts[i * 2 + 1] = new Vector3(c * outerR, 0f, s * outerR);

                int next = (i + 1) % segs;
                int ti = i * 6;
                tris[ti + 0] = i * 2;
                tris[ti + 1] = next * 2 + 1;
                tris[ti + 2] = i * 2 + 1;
                tris[ti + 3] = i * 2;
                tris[ti + 4] = next * 2;
                tris[ti + 5] = next * 2 + 1;
            }
            var mesh = new Mesh { name = "FlagHoleRingMesh" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mf.sharedMesh = mesh;

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            holeRingMat = new Material(sh);
            if (holeRingMat.HasProperty("_BaseColor")) holeRingMat.SetColor("_BaseColor", new Color(1f, 0.86f, 0.24f, 0.90f));
            else holeRingMat.color = new Color(1f, 0.86f, 0.24f, 0.90f);
            mr.sharedMaterial = holeRingMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            holeRingIndicator.SetActive(false);
        }

        public Vector3 GetFlagHolePosition() => holeCupPosReady ? holeCupWorldPos : Vector3.zero;

        public bool IsNearFlagHole(Vector3 playerPos)
        {
            if (!holeCupPosReady) return false;
            Vector2 delta = new Vector2(playerPos.x - holeCupWorldPos.x, playerPos.z - holeCupWorldPos.z);
            float dy = Mathf.Abs(playerPos.y - holeCupWorldPos.y);
            return delta.sqrMagnitude <= dropOffRadius * dropOffRadius && dy <= 3.5f;
        }

        public bool IsNearDropOff(Vector3 playerPos) => IsNearFlagHole(playerPos);

        /// <summary>
        /// Spawns a snappy visual burst of collected golf balls arcing from the player straight down into the center flag cup!
        /// </summary>
        public void PlayHoleDepositEffect(Vector3 fromPos, int ballCount)
        {
            if (!holeCupPosReady || ballCount <= 0) return;
            int visCount = Mathf.Clamp(ballCount, 1, 14);
            for (int i = 0; i < visCount; i++)
            {
                var go = new GameObject("PourBall_" + i);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = lod0Mesh != null ? lod0Mesh : lod1Mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sharedBallMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                go.transform.localScale = ballUniformScale;

                Vector3 jitter = new Vector3(Random.Range(-0.18f, 0.18f), Random.Range(-0.08f, 0.12f), Random.Range(-0.18f, 0.18f));
                Vector3 start = fromPos + jitter;
                go.transform.position = start;
                go.SetActive(false);

                pouringBalls.Add(new PouringBall
                {
                    Obj = go,
                    StartPos = start,
                    EndPos = holeCupWorldPos + new Vector3(Random.Range(-0.05f, 0.05f), -0.22f, Random.Range(-0.05f, 0.05f)),
                    Delay = i * 0.032f,
                    Elapsed = 0f,
                    Duration = 0.36f
                });
            }
        }

        private void CreateSharedVisuals()
        {
            if (customBallMesh != null)
            {
                lod0Mesh = customBallMesh;
            }
            else
            {
                var tempSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                lod0Mesh = tempSphere.GetComponent<MeshFilter>().sharedMesh;
                Destroy(tempSphere);
            }

            // Auto-normalize scale from actual mesh bounds (handles radius=1.0 FBX vs radius=0.5 Unity Sphere!)
            float meshRadius = 0.5f;
            if (lod0Mesh != null)
            {
                Vector3 ext = lod0Mesh.bounds.extents;
                float r = Mathf.Max(ext.x, Mathf.Max(ext.y, ext.z));
                if (r > 0.001f) meshRadius = r;
            }
            float unitScale = ballVisualRadius / meshRadius;
            ballUniformScale = new Vector3(unitScale, unitScale, unitScale);

            // Lightweight 80-tri icosphere sized to the exact same meshRadius so LOD0 & LOD1 share identical Matrix4x4!
            lod1Mesh = BuildCrispIcosphereMesh(meshRadius);

            if (customBallMaterial != null)
            {
                sharedBallMat = customBallMaterial;
                sharedBallMat.enableInstancing = true;
            }
            else
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                if (urpLit == null) urpLit = Shader.Find("Standard");
                sharedBallMat = new Material(urpLit) { name = "Shared_Collectable_GolfBall_Mat" };
                sharedBallMat.enableInstancing = true;
                if (sharedBallMat.HasProperty("_BaseColor")) sharedBallMat.SetColor("_BaseColor", new Color(0.97f, 0.98f, 1f, 1f));
                else sharedBallMat.color = new Color(0.97f, 0.98f, 1f, 1f);
                if (sharedBallMat.HasProperty("_Smoothness")) sharedBallMat.SetFloat("_Smoothness", 0.70f);
                if (sharedBallMat.HasProperty("_Metallic")) sharedBallMat.SetFloat("_Metallic", 0.02f);
            }

            // Clean shimmer-free LOD1 material (identical albedo & smoothness, skips distant normal-map sampling!)
            sharedLod1Mat = new Material(sharedBallMat) { name = "Shared_GolfBall_LOD1_Mat" };
            sharedLod1Mat.DisableKeyword("_NORMALMAP");
            if (sharedLod1Mat.HasProperty("_BumpMap")) sharedLod1Mat.SetTexture("_BumpMap", null);
            sharedLod1Mat.enableInstancing = true;

            RefreshRenderParams();
        }

        private void RefreshRenderParams()
        {
            rpLod0Shadow = new RenderParams(sharedBallMat)
            {
                shadowCastingMode = ShadowCastingMode.On,
                receiveShadows = true,
                worldBounds = courseWorldBounds
            };
            rpLod0NoShadow = new RenderParams(sharedBallMat)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                worldBounds = courseWorldBounds
            };
            rpLod1 = new RenderParams(sharedLod1Mat)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                worldBounds = courseWorldBounds
            };
            renderParamsReady = (lod0Mesh != null && lod1Mesh != null && sharedBallMat != null && sharedLod1Mat != null);
        }

        private void SpawnAllBalls()
        {
            balls.Clear();
            flyingIndices.Clear();
            collectedIndices.Clear();
            collectedCount = 0;
            allBallsCompletedNotified = false;

            Vector3 playerCenter = Vector3.zero;
            var fps = FindFirstObjectByType<FPSController>();
            if (fps != null) playerCenter = fps.transform.position;

            // Derive exact course bounds & cached polygon from BoundaryResetZone.MasterInstance!
            float minX = playerCenter.x - spawnSpreadRadius, maxX = playerCenter.x + spawnSpreadRadius;
            float minZ = playerCenter.z - spawnSpreadRadius, maxZ = playerCenter.z + spawnSpreadRadius;
            Vector2[] poly = null;
            var bz = BoundaryResetZone.MasterInstance;
            if (bz != null && bz.boundaryPolygonXZ != null && bz.boundaryPolygonXZ.Length >= 3)
            {
                poly = bz.boundaryPolygonXZ;
                minX = float.MaxValue; maxX = float.MinValue;
                minZ = float.MaxValue; maxZ = float.MinValue;
                for (int i = 0; i < poly.Length; i++)
                {
                    Vector2 pt = poly[i];
                    if (pt.x < minX) minX = pt.x;
                    if (pt.x > maxX) maxX = pt.x;
                    if (pt.y < minZ) minZ = pt.y;
                    if (pt.y > maxZ) maxZ = pt.y;
                }
            }

            // The hall extends past the fence. Keep its balls in correctly centred
            // spatial cells and include them in the instanced draw bounds.
            Collider caveShellCol = GameObject.Find("Cave_Shell")?.GetComponent<Collider>();
            var fieldBounds = new Bounds();
            fieldBounds.SetMinMax(new Vector3(minX, -50f, minZ), new Vector3(maxX, 70f, maxZ));
            if (caveShellCol != null) fieldBounds.Encapsulate(caveShellCol.bounds);
            InitSpatialGrid(fieldBounds.min.x - 6f, fieldBounds.max.x + 6f,
                fieldBounds.min.z - 6f, fieldBounds.max.z + 6f);

            int groundMask = ~(1 << 4);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) groundMask &= ~(1 << boundaryLayer);
            int vehicleLayer = LayerMask.NameToLayer("Vehicle");
            if (vehicleLayer >= 0) groundMask &= ~(1 << vehicleLayer);

            // Fast O(1) spatial spacing hash (0.26m cell) prevents any two balls overlapping out of 10,000!
            const float spacingInv = 1f / 0.26f;
            var occupied = new HashSet<long>(landBallCount + waterBallCount + 512);

            bool TryReserveCell(float x, float z)
            {
                int gx = Mathf.FloorToInt(x * spacingInv);
                int gz = Mathf.FloorToInt(z * spacingInv);
                long key = ((long)gx << 32) | (uint)gz;
                return occupied.Add(key);
            }

            bool hasWater = waterCollider != null;
            Bounds waterBounds = hasWater ? waterCollider.bounds : default;

            var rng = new System.Random(202612);
            int spawnedLand = 0;
            int spawnedWater = 0;

            // 1) Welcoming starter cluster around Golf Store & player spawn (120 balls within 3..26m)
            int starterTarget = Mathf.Min(120, landBallCount);
            for (int i = 0; i < 420 && spawnedLand < starterTarget; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = 2.8f + Mathf.Sqrt((float)rng.NextDouble()) * 23.5f;
                float rx = playerCenter.x + Mathf.Cos(ang) * dist;
                float rz = playerCenter.z + Mathf.Sin(ang) * dist;
                if (poly != null && !PointInPolygonXZ(rx, rz, poly)) continue;
                if (TryPlaceLandBall(rx, rz, playerCenter.y + 22f, groundMask, hasWater, waterBounds, rng, TryReserveCell))
                {
                    spawnedLand++;
                }
            }

            // 2) Rich golf-ball clusters inside ALL 5 sculpted sand bunkers (~240 balls per bunker = ~1,200 balls!)
            var bunkerCols = new List<Collider>(6);
            foreach (var col in FindObjectsByType<MeshCollider>(FindObjectsSortMode.None))
            {
                if (col != null && col.name.ToLowerInvariant().Contains("bunker"))
                    bunkerCols.Add(col);
            }
            if (bunkerCols.Count > 0 && landBallCount >= 1000)
            {
                int perBunker = Mathf.Min(240, Mathf.Max(40, (landBallCount - spawnedLand) / (bunkerCols.Count * 7)));
                for (int b = 0; b < bunkerCols.Count && spawnedLand < landBallCount; b++)
                {
                    Collider bc = bunkerCols[b];
                    Bounds bb = bc.bounds;
                    int placedHere = 0;
                    for (int a = 0; a < perBunker * 5 && placedHere < perBunker && spawnedLand < landBallCount; a++)
                    {
                        float rx = Mathf.Lerp(bb.min.x, bb.max.x, (float)rng.NextDouble());
                        float rz = Mathf.Lerp(bb.min.z, bb.max.z, (float)rng.NextDouble());
                        Ray ray = new Ray(new Vector3(rx, bb.max.y + 8f, rz), Vector3.down);
                        if (!bc.Raycast(ray, out RaycastHit bHit, bb.size.y + 18f)) continue;
                        if (bHit.normal.y < 0.65f) continue;
                        if (!TryReserveCell(rx, rz)) continue;
                        AddBall(bHit.point + Vector3.up * ballVisualRadius, false, 0f, rng);
                        placedHere++;
                        spawnedLand++;
                    }
                }
            }

            // 3) Water balls distributed cleanly along the river surface (fast bounding-box sampling!)
            if (hasWater && waterBallCount > 0)
            {
                int maxWaterAttempts = waterBallCount * 16;
                for (int a = 0; a < maxWaterAttempts && spawnedWater < waterBallCount; a++)
                {
                    float rx = Mathf.Lerp(waterBounds.min.x, waterBounds.max.x, (float)rng.NextDouble());
                    float rz = Mathf.Lerp(waterBounds.min.z, waterBounds.max.z, (float)rng.NextDouble());
                    if (poly != null && !PointInPolygonXZ(rx, rz, poly)) continue;
                    if (!waterCollider.Raycast(new Ray(new Vector3(rx, waterBounds.max.y + 10f, rz), Vector3.down), out RaycastHit wHit, 30f))
                        continue;
                    if (!TryReserveCell(rx, rz)) continue;
                    AddBall(new Vector3(rx, wHit.point.y - 0.01f, rz), true, (float)rng.NextDouble() * 6.28318f, rng);
                    spawnedWater++;
                }
            }

            // 3b) Cave Interior Balls: submerged riverbed balls beneath BOTH River_Water_Surface & Cave_Water_Surface
            //     (using native Layer 4 "Water" MeshColliders!) + dry balls along the perimeter walk.
            int spawnedCaveWater = 0;
            int spawnedCaveLand = 0;
            if (caveShellCol != null)
            {
                Bounds sb = caveShellCol.bounds;
                const int waterLayerMask = 1 << 4;

                // Sample the water annulus around the central island.
                int backWaterQuota = Mathf.Min(55, caveWaterBallCount / 2);
                int spawnedBackWater = 0;
                for (int a = 0; a < backWaterQuota * 18 && spawnedBackWater < backWaterQuota; a++)
                {
                    float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float radius = Mathf.Lerp(6.6f, 13.5f, (float)rng.NextDouble());
                    Vector2 point = CaveHall.At(angle, radius);
                    float rx = point.x;
                    float rz = point.y;
                    if (!Physics.Raycast(new Ray(new Vector3(rx, 5.5f, rz), Vector3.down), out RaycastHit wHit, 5.0f, waterLayerMask, QueryTriggerInteraction.Ignore))
                        continue;
                    if (!caveShellCol.Raycast(new Ray(new Vector3(rx, wHit.point.y + 0.5f, rz), Vector3.down), out RaycastHit cHit, 6.0f))
                        continue;
                    if (cHit.normal.y < 0.60f) continue;
                    if (cHit.point.y >= wHit.point.y - 0.30f || cHit.point.y < -0.25f) continue;
                    if (!TryReserveCell(rx, rz)) continue;
                    AddBall(cHit.point + Vector3.up * ballVisualRadius, true, (float)rng.NextDouble() * 6.28318f, rng);
                    spawnedBackWater++;
                    spawnedCaveWater++;
                    spawnedWater++;
                }

                // Remaining cave underwater riverbed balls across entire front + back lagoon
                for (int a = 0; a < caveWaterBallCount * 16 && spawnedCaveWater < caveWaterBallCount; a++)
                {
                    float rx = Mathf.Lerp(sb.min.x + 1.5f, sb.max.x - 1.5f, (float)rng.NextDouble());
                    float rz = Mathf.Lerp(sb.min.z + 2.0f, sb.max.z - 1.5f, (float)rng.NextDouble());
                    if (!Physics.Raycast(new Ray(new Vector3(rx, 5.5f, rz), Vector3.down), out RaycastHit wHit, 5.0f, waterLayerMask, QueryTriggerInteraction.Ignore))
                        continue;
                    if (!caveShellCol.Raycast(new Ray(new Vector3(rx, wHit.point.y + 0.5f, rz), Vector3.down), out RaycastHit cHit, 6.0f))
                        continue;
                    if (cHit.normal.y < 0.60f) continue;
                    if (cHit.point.y >= wHit.point.y - 0.30f || cHit.point.y < -0.25f) continue;
                    if (!TryReserveCell(rx, rz)) continue;
                    AddBall(cHit.point + Vector3.up * ballVisualRadius, true, (float)rng.NextDouble() * 6.28318f, rng);
                    spawnedCaveWater++;
                    spawnedWater++;
                }

                // Keep field balls on the walk, clear of the reward island and the inlet.
                for (int a = 0; a < caveLandBallCount * 24 && spawnedCaveLand < caveLandBallCount; a++)
                {
                    float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float radius = Mathf.Lerp(CaveHall.ShoreRadius(angle) + 0.9f, 17.45f, (float)rng.NextDouble());
                    Vector2 point = CaveHall.At(angle, radius);
                    float rx = point.x;
                    float rz = point.y;
                    if (!caveShellCol.Raycast(new Ray(new Vector3(rx, 6.4f, rz), Vector3.down), out RaycastHit cHit, 5.5f))
                        continue;
                    if (cHit.normal.y < 0.78f || cHit.point.y < 3.55f) continue;
                    if (!TryReserveCell(rx, rz)) continue;
                    AddBall(cHit.point + Vector3.up * ballVisualRadius, false, 0f, rng);
                    spawnedCaveLand++;
                    spawnedLand++;
                }
            }

            // 4) Scatter all remaining land balls evenly across the entire playable fence polygon!
            int maxLandAttempts = Mathf.Max(25000, (landBallCount - spawnedLand) * 8);
            for (int a = 0; a < maxLandAttempts && spawnedLand < landBallCount; a++)
            {
                float rx = Mathf.Lerp(minX, maxX, (float)rng.NextDouble());
                float rz = Mathf.Lerp(minZ, maxZ, (float)rng.NextDouble());
                if (poly != null && !PointInPolygonXZ(rx, rz, poly)) continue;
                if (TryPlaceLandBall(rx, rz, 68f, groundMask, hasWater, waterBounds, rng, TryReserveCell))
                {
                    spawnedLand++;
                }
            }

            // Expand world bounds cleanly for Unity GPU-instancing frustum stability
            courseWorldBounds = fieldBounds;
            courseWorldBounds.Expand(new Vector3(40f, 0f, 40f));
            RefreshRenderParams();

            Debug.Log($"[GolfBallFieldManager] GPU-Instanced {spawnedLand} kara + {spawnedWater} su = {spawnedLand + spawnedWater} golf topu yerleştirildi ({gridCols}x{gridRows} grid).");
        }

        private bool TryPlaceLandBall(
            float rx, float rz, float probeY, int groundMask,
            bool hasWater, Bounds waterBounds, System.Random rng,
            System.Func<float, float, bool> reserveCell)
        {
            Vector3 probeTop = new Vector3(rx, probeY, rz);

            // Fast AABB pre-check skips water raycast on ~85% of land probes!
            if (hasWater && rx >= waterBounds.min.x && rx <= waterBounds.max.x &&
                rz >= waterBounds.min.z && rz <= waterBounds.max.z)
            {
                if (waterCollider.Raycast(new Ray(probeTop, Vector3.down), out _, 90f))
                    return false;
            }

            if (!Physics.Raycast(probeTop, Vector3.down, out RaycastHit hit, 95f, groundMask, QueryTriggerInteraction.Ignore))
                return false;

            if (hit.normal.y < 0.72f) return false;

            string hitName = hit.collider.name;
            if (IsForbiddenBallSurface(hitName))
                return false;

            if (!reserveCell(rx, rz)) return false;

            AddBall(hit.point + Vector3.up * ballVisualRadius, false, 0f, rng);
            return true;
        }

        private static bool IsForbiddenBallSurface(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            // Fast case-insensitive check without allocating lowercase strings 10,000+ times!
            return name.IndexOf("shop", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("roof", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("tree", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("rock", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("fence", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("cart", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("outer", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("cave", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("bridge", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("smoothcol", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("golfstore", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("parking", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("parkedcar", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("caravan", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("gate", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("cafe", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("picnic", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("chalkboard", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("streetlamp", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool PointInPolygonXZ(float px, float pz, Vector2[] poly)
        {
            bool inside = false;
            int n = poly.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float yi = poly[i].y;
                float yj = poly[j].y;
                if (((yi > pz) != (yj > pz)) &&
                    (px < (poly[j].x - poly[i].x) * (pz - yi) / (yj - yi + 1e-7f) + poly[i].x))
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        private void InitSpatialGrid(float minX, float maxX, float minZ, float maxZ)
        {
            float cell = Mathf.Max(6f, spatialCellSize);
            invCellSize = 1f / cell;
            gridMinX = minX;
            gridMinZ = minZ;
            gridCols = Mathf.Max(1, Mathf.CeilToInt((maxX - minX) * invCellSize));
            gridRows = Mathf.Max(1, Mathf.CeilToInt((maxZ - minZ) * invCellSize));

            int total = gridCols * gridRows;
            gridCells = new SpatialCell[total];
            for (int r = 0; r < gridRows; r++)
            {
                for (int c = 0; c < gridCols; c++)
                {
                    var sc = new SpatialCell
                    {
                        Center = new Vector3(gridMinX + (c + 0.5f) * cell, 5f, gridMinZ + (r + 0.5f) * cell)
                    };
                    gridCells[r * gridCols + c] = sc;
                }
            }
        }

        private int PositionToCellIndex(Vector3 pos)
        {
            int c = Mathf.Clamp(Mathf.FloorToInt((pos.x - gridMinX) * invCellSize), 0, gridCols - 1);
            int r = Mathf.Clamp(Mathf.FloorToInt((pos.z - gridMinZ) * invCellSize), 0, gridRows - 1);
            return r * gridCols + c;
        }

        private static Quaternion NormalizeSafe(Quaternion q)
        {
            float magSq = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
            if (float.IsNaN(magSq) || float.IsInfinity(magSq) || magSq < 1e-6f)
            {
                return Quaternion.identity;
            }
            float inv = 1f / Mathf.Sqrt(magSq);
            return new Quaternion(q.x * inv, q.y * inv, q.z * inv, q.w * inv);
        }

        private void AddBall(Vector3 pos, bool inWater, float bobPhase, System.Random rng)
        {
            Quaternion rot = NormalizeSafe(Quaternion.Euler(
                (float)rng.NextDouble() * 360f,
                (float)rng.NextDouble() * 360f,
                (float)rng.NextDouble() * 360f));

            int idx = balls.Count;
            int cellIdx = PositionToCellIndex(pos);

            var entry = new BallEntry
            {
                HomePos = pos,
                Pos = pos,
                Rot = rot,
                Vel = Vector3.zero,
                Matrix = Matrix4x4.TRS(pos, rot, ballUniformScale),
                RespawnAt = 0f,
                BobPhase = bobPhase,
                CellIndex = cellIdx,
                InWater = inWater,
                Collected = false,
                Flying = false
            };

            balls.Add(entry);

            SpatialCell cell = gridCells[cellIdx];
            cell.Indices.Add(idx);
            ExpandCellBounds(cell, pos);
        }

        private void ExpandCellBounds(SpatialCell cell, Vector3 pos)
        {
            float pad = ballVisualRadius + 0.12f;
            Vector3 size = new Vector3(pad * 2f, pad * 2f, pad * 2f);
            if (!cell.HasBounds)
            {
                cell.Bounds = new Bounds(pos, size);
                cell.HasBounds = true;
            }
            else
            {
                cell.Bounds.Encapsulate(pos + new Vector3(pad, pad, pad));
                cell.Bounds.Encapsulate(pos - new Vector3(pad, pad, pad));
            }
            cell.Center = cell.Bounds.center;
        }

        private void MoveBallToCell(int ballIndex, int oldCellIdx, int newCellIdx, Vector3 newPos)
        {
            if (oldCellIdx == newCellIdx)
            {
                ExpandCellBounds(gridCells[newCellIdx], newPos);
                return;
            }
            if (oldCellIdx >= 0 && oldCellIdx < gridCells.Length)
            {
                gridCells[oldCellIdx].Indices.Remove(ballIndex);
            }
            SpatialCell target = gridCells[newCellIdx];
            target.Indices.Add(ballIndex);
            ExpandCellBounds(target, newPos);
        }

        private void UpdateHoleDropVisuals(float now, float dt)
        {
            // Gently pulse the golden ring around the center flag hole whenever the player is carrying balls!
            if (holeRingIndicator != null)
            {
                bool hasBalls = PlayerWallet.Instance != null && PlayerWallet.Instance.carriedBalls > 0;
                if (holeRingIndicator.activeSelf != hasBalls) holeRingIndicator.SetActive(hasBalls);
                if (hasBalls)
                {
                    float s = 1.0f + 0.14f * Mathf.Sin(now * 4.5f);
                    holeRingIndicator.transform.localScale = new Vector3(s, 1f, s);
                }
            }

            // Animate visual balls arcing down into the hole cup on deposit!
            for (int i = pouringBalls.Count - 1; i >= 0; i--)
            {
                var p = pouringBalls[i];
                if (p.Obj == null)
                {
                    pouringBalls.RemoveAt(i);
                    continue;
                }

                if (p.Delay > 0f)
                {
                    p.Delay -= dt;
                    pouringBalls[i] = p;
                    continue;
                }

                if (!p.Obj.activeSelf) p.Obj.SetActive(true);
                p.Elapsed += dt;
                float t = Mathf.Clamp01(p.Elapsed / p.Duration);
                Vector3 pos = Vector3.Lerp(p.StartPos, p.EndPos, t);
                pos.y += Mathf.Sin(t * Mathf.PI) * 0.55f; // Crisp parabolic toss into cup!
                p.Obj.transform.position = pos;
                p.Obj.transform.Rotate(380f * dt, 260f * dt, 0f, Space.Self);

                if (t >= 1f)
                {
                    Destroy(p.Obj);
                    pouringBalls.RemoveAt(i);
                }
                else
                {
                    pouringBalls[i] = p;
                }
            }
        }

        private void Update()
        {
            float now = Time.time;
            float dt = Time.deltaTime;

            UpdateHoleDropVisuals(now, dt);

            // 1) Process respawn ONLY if respawnCollectedBalls is explicitly enabled (disabled by default for permanent cleanup!)
            if (respawnCollectedBalls && collectedIndices.Count > 0)
            {
                for (int k = collectedIndices.Count - 1; k >= 0; k--)
                {
                    int idx = collectedIndices[k];
                    var b = balls[idx];
                    if (!b.Collected)
                    {
                        collectedIndices.RemoveAt(k);
                        continue;
                    }
                    if (now >= b.RespawnAt)
                    {
                        int oldCell = b.CellIndex;
                        int homeCell = PositionToCellIndex(b.HomePos);
                        b.Collected = false;
                        b.Flying = false;
                        b.Pos = b.HomePos;
                        b.Vel = Vector3.zero;
                        b.Rot = NormalizeSafe(b.Rot);
                        b.Matrix = Matrix4x4.TRS(b.Pos, b.Rot, ballUniformScale);
                        b.CellIndex = homeCell;
                        balls[idx] = b;
                        if (oldCell != homeCell) MoveBallToCell(idx, oldCell, homeCell, b.Pos);
                        collectedIndices.RemoveAt(k);
                        if (collectedCount > 0) collectedCount--;
                        allBallsCompletedNotified = false;
                    }
                }
            }

            // 2) Simulate ONLY balls currently flying/rolling from a golf club strike (typically 0..10!)
            if (flyingIndices.Count > 0)
            {
                int groundMask = ~(1 << 4);
                for (int k = flyingIndices.Count - 1; k >= 0; k--)
                {
                    int idx = flyingIndices[k];
                    var b = balls[idx];
                    if (b.Collected || !b.Flying)
                    {
                        flyingIndices.RemoveAt(k);
                        continue;
                    }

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

                    float spd = b.Vel.magnitude;
                    if (spd > 0.25f)
                    {
                        Vector3 rollAxis = Vector3.Cross(Vector3.up, b.Vel / spd);
                        if (rollAxis.sqrMagnitude < 0.01f) rollAxis = Vector3.right;
                        float spinDeg = (spd / Mathf.Max(0.03f, ballVisualRadius)) * Mathf.Rad2Deg * dt;
                        b.Rot = NormalizeSafe(Quaternion.AngleAxis(spinDeg, rollAxis.normalized) * b.Rot);
                    }
                    else
                    {
                        b.Rot = NormalizeSafe(b.Rot);
                    }

                    b.Matrix = Matrix4x4.TRS(b.Pos, b.Rot, ballUniformScale);
                    int newCell = PositionToCellIndex(b.Pos);
                    if (newCell != b.CellIndex)
                    {
                        MoveBallToCell(idx, b.CellIndex, newCell, b.Pos);
                        b.CellIndex = newCell;
                    }
                    else
                    {
                        ExpandCellBounds(gridCells[newCell], b.Pos);
                    }

                    balls[idx] = b;
                    if (!b.Flying) flyingIndices.RemoveAt(k);
                }
            }
        }

        private void LateUpdate()
        {
            if (!renderParamsReady || gridCells == null || balls.Count == 0) return;

            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
                cachedCamera = Camera.main;
            if (cachedCamera == null) return;

            Vector3 camPos = cachedCamera.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cachedCamera, frustumPlanes);

            float lod0Dist2 = lod0Distance * lod0Distance;
            float maxDist2 = maxRenderDistance * maxRenderDistance;
            // Cell culling radius padding (half diagonal of 14m cell ~10m)
            float maxCellDist2 = (maxRenderDistance + spatialCellSize) * (maxRenderDistance + spatialCellSize);
            float now = Time.time;

            int cLod0Shadow = 0;
            int cLod0NoShadow = 0;
            int cLod1 = 0;

            for (int ci = 0; ci < gridCells.Length; ci++)
            {
                SpatialCell cell = gridCells[ci];
                int n = cell.Indices.Count;
                if (n == 0 || !cell.HasBounds) continue;

                // Ultra-fast coarse distance reject before frustum test
                Vector3 toCell = cell.Center - camPos;
                if (toCell.sqrMagnitude > maxCellDist2) continue;

                // Reject entire cell of ~30 balls in one single AABB frustum check!
                if (!GeometryUtility.TestPlanesAABB(frustumPlanes, cell.Bounds)) continue;

                var list = cell.Indices;
                for (int k = 0; k < n; k++)
                {
                    int idx = list[k];
                    var b = balls[idx];
                    if (b.Collected) continue;

                    float dx = b.Pos.x - camPos.x;
                    float dy = b.Pos.y - camPos.y;
                    float dz = b.Pos.z - camPos.z;
                    float dist2 = dx * dx + dy * dy + dz * dz;
                    if (dist2 > maxDist2) continue;

                    Matrix4x4 m = b.Matrix;
                    if (b.InWater)
                    {
                        // Zero-TRS bobbing: update ONLY translation Y directly in the precomputed matrix!
                        m.m13 = b.Pos.y + Mathf.Sin(now * 2.2f + b.BobPhase) * 0.018f;
                    }

                    if (dist2 <= lod0Dist2)
                    {
                        if (b.InWater)
                        {
                            lod0NoShadowBatch[cLod0NoShadow++] = m;
                            if (cLod0NoShadow == MaxBatchSize)
                            {
                                Graphics.RenderMeshInstanced(rpLod0NoShadow, lod0Mesh, 0, lod0NoShadowBatch, cLod0NoShadow);
                                cLod0NoShadow = 0;
                            }
                        }
                        else
                        {
                            lod0ShadowBatch[cLod0Shadow++] = m;
                            if (cLod0Shadow == MaxBatchSize)
                            {
                                Graphics.RenderMeshInstanced(rpLod0Shadow, lod0Mesh, 0, lod0ShadowBatch, cLod0Shadow);
                                cLod0Shadow = 0;
                            }
                        }
                    }
                    else
                    {
                        lod1Batch[cLod1++] = m;
                        if (cLod1 == MaxBatchSize)
                        {
                            Graphics.RenderMeshInstanced(rpLod1, lod1Mesh, 0, lod1Batch, cLod1);
                            cLod1 = 0;
                        }
                    }
                }
            }

            if (cLod0Shadow > 0)
                Graphics.RenderMeshInstanced(rpLod0Shadow, lod0Mesh, 0, lod0ShadowBatch, cLod0Shadow);
            if (cLod0NoShadow > 0)
                Graphics.RenderMeshInstanced(rpLod0NoShadow, lod0Mesh, 0, lod0NoShadowBatch, cLod0NoShadow);
            if (cLod1 > 0)
                Graphics.RenderMeshInstanced(rpLod1, lod1Mesh, 0, lod1Batch, cLod1);
        }

        /// <summary>
        /// Finds the closest uncollected golf ball directly under the center crosshair aim ray
        /// within reach of the player's body — O(1) spatial grid scan (only checks nearby cells!).
        /// </summary>
        public bool FindBallUnderCrosshair(Ray aimRay, Vector3 playerPos, float maxPlayerDist, out int bestIndex, out bool isWaterBall, out Vector3 bestPos)
        {
            bestIndex = -1;
            isWaterBall = false;
            bestPos = Vector3.zero;
            if (gridCells == null || balls.Count == 0) return false;

            Vector3 playerRef = playerPos + Vector3.up * 0.90f;
            float maxPlayerDist2 = maxPlayerDist * maxPlayerDist;
            float bestScore = float.MaxValue;

            int minC = Mathf.Clamp(Mathf.FloorToInt((playerPos.x - maxPlayerDist - gridMinX) * invCellSize), 0, gridCols - 1);
            int maxC = Mathf.Clamp(Mathf.FloorToInt((playerPos.x + maxPlayerDist - gridMinX) * invCellSize), 0, gridCols - 1);
            int minR = Mathf.Clamp(Mathf.FloorToInt((playerPos.z - maxPlayerDist - gridMinZ) * invCellSize), 0, gridRows - 1);
            int maxR = Mathf.Clamp(Mathf.FloorToInt((playerPos.z + maxPlayerDist - gridMinZ) * invCellSize), 0, gridRows - 1);

            for (int r = minR; r <= maxR; r++)
            {
                int rowOff = r * gridCols;
                for (int c = minC; c <= maxC; c++)
                {
                    var list = gridCells[rowOff + c].Indices;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int i = list[k];
                        var b = balls[i];
                        if (b.Collected) continue;

                        if ((b.Pos - playerRef).sqrMagnitude > maxPlayerDist2) continue;

                        Vector3 toBall = b.Pos - aimRay.origin;
                        float along = Vector3.Dot(toBall, aimRay.direction);
                        if (along < 0.25f || along > maxPlayerDist + 5.5f) continue;

                        Vector3 closestOnRay = aimRay.origin + aimRay.direction * along;
                        float perpDist = Vector3.Distance(b.Pos, closestOnRay);

                        float hitRadius = Mathf.Max(0.20f, ballVisualRadius * 2.2f + along * 0.032f);
                        if (perpDist <= hitRadius)
                        {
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
            b.RespawnAt = respawnCollectedBalls ? (Time.time + respawnDelay) : float.PositiveInfinity;
            balls[index] = b;
            if (respawnCollectedBalls) collectedIndices.Add(index);
            RegisterNormalBallCollected(1);
            return true;
        }

        private void RegisterNormalBallCollected(int count)
        {
            if (count <= 0) return;
            collectedCount = Mathf.Min(balls.Count, collectedCount + count);
            if (!allBallsCompletedNotified && balls.Count > 0 && collectedCount >= balls.Count)
            {
                allBallsCompletedNotified = true;
                OnAllBallsCollected?.Invoke();
            }
        }

        public int CollectBallsNear(Vector3 center, float radius, bool allowWater, int maxToCollect)
        {
            if (maxToCollect <= 0 || gridCells == null || balls.Count == 0) return 0;
            float r2 = radius * radius;
            int taken = 0;
            float respawnTime = respawnCollectedBalls ? (Time.time + respawnDelay) : float.PositiveInfinity;

            int minC = Mathf.Clamp(Mathf.FloorToInt((center.x - radius - gridMinX) * invCellSize), 0, gridCols - 1);
            int maxC = Mathf.Clamp(Mathf.FloorToInt((center.x + radius - gridMinX) * invCellSize), 0, gridCols - 1);
            int minR = Mathf.Clamp(Mathf.FloorToInt((center.z - radius - gridMinZ) * invCellSize), 0, gridRows - 1);
            int maxR = Mathf.Clamp(Mathf.FloorToInt((center.z + radius - gridMinZ) * invCellSize), 0, gridRows - 1);

            for (int r = minR; r <= maxR && taken < maxToCollect; r++)
            {
                int rowOff = r * gridCols;
                for (int c = minC; c <= maxC && taken < maxToCollect; c++)
                {
                    var list = gridCells[rowOff + c].Indices;
                    for (int k = 0; k < list.Count && taken < maxToCollect; k++)
                    {
                        int i = list[k];
                        var b = balls[i];
                        if (b.Collected) continue;
                        if (b.InWater && !allowWater) continue;

                        Vector3 diff = b.Pos - center;
                        diff.y *= 0.55f;
                        if (diff.sqrMagnitude <= r2)
                        {
                            b.Collected = true;
                            b.Flying = false;
                            b.RespawnAt = respawnTime;
                            balls[i] = b;
                            if (respawnCollectedBalls) collectedIndices.Add(i);
                            taken++;
                        }
                    }
                }
            }

            if (taken > 0) RegisterNormalBallCollected(taken);
            return taken;
        }

        public bool HitBallByIndex(int index, Vector3 forwardDir, float launchSpeed = 24f)
        {
            if (index < 0 || index >= balls.Count) return false;
            var b = balls[index];
            if (b.Collected || b.InWater) return false;

            Vector3 flatFwd = new Vector3(forwardDir.x, 0f, forwardDir.z).normalized;
            if (flatFwd.sqrMagnitude < 0.01f) flatFwd = Vector3.forward;

            float spread = Random.Range(-0.06f, 0.06f);
            Vector3 side = Vector3.Cross(Vector3.up, flatFwd);
            Vector3 dir = (flatFwd + side * spread + Vector3.up * Random.Range(0.38f, 0.52f)).normalized;
            b.Vel = dir * (launchSpeed * Random.Range(0.92f, 1.08f));
            if (!b.Flying)
            {
                b.Flying = true;
                flyingIndices.Add(index);
            }
            balls[index] = b;
            return true;
        }

        public int HitBallsWithClub(Vector3 strikeCenter, Vector3 forwardDir, float radius, float launchSpeed = 24f)
        {
            if (gridCells == null || balls.Count == 0) return 0;
            float r2 = radius * radius;
            int bestIndex = -1;
            float bestDistSq = r2;

            int minC = Mathf.Clamp(Mathf.FloorToInt((strikeCenter.x - radius - gridMinX) * invCellSize), 0, gridCols - 1);
            int maxC = Mathf.Clamp(Mathf.FloorToInt((strikeCenter.x + radius - gridMinX) * invCellSize), 0, gridCols - 1);
            int minR = Mathf.Clamp(Mathf.FloorToInt((strikeCenter.z - radius - gridMinZ) * invCellSize), 0, gridRows - 1);
            int maxR = Mathf.Clamp(Mathf.FloorToInt((strikeCenter.z + radius - gridMinZ) * invCellSize), 0, gridRows - 1);

            for (int r = minR; r <= maxR; r++)
            {
                int rowOff = r * gridCols;
                for (int c = minC; c <= maxC; c++)
                {
                    var list = gridCells[rowOff + c].Indices;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int i = list[k];
                        var b = balls[i];
                        if (b.Collected || b.InWater) continue;

                        Vector3 diff = b.Pos - strikeCenter;
                        diff.y *= 0.5f;
                        float dSq = diff.sqrMagnitude;
                        if (dSq <= bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestIndex = i;
                        }
                    }
                }
            }

            return bestIndex >= 0 && HitBallByIndex(bestIndex, forwardDir, launchSpeed) ? 1 : 0;
        }

        /// <summary>
        /// Generates a crisp 80-triangle (1-subdivision) smooth unit icosphere scaled to <paramref name="radius"/>
        /// for ultra-fast GPU-instanced distant rendering (24m..165m).
        /// </summary>
        private static Mesh BuildCrispIcosphereMesh(float radius)
        {
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var verts = new List<Vector3>(42)
            {
                new Vector3(-1,  t,  0).normalized, new Vector3( 1,  t,  0).normalized,
                new Vector3(-1, -t,  0).normalized, new Vector3( 1, -t,  0).normalized,
                new Vector3( 0, -1,  t).normalized, new Vector3( 0,  1,  t).normalized,
                new Vector3( 0, -1, -t).normalized, new Vector3( 0,  1, -t).normalized,
                new Vector3( t,  0, -1).normalized, new Vector3( t,  0,  1).normalized,
                new Vector3(-t,  0, -1).normalized, new Vector3(-t,  0,  1).normalized,
            };

            int[] baseTris =
            {
                0,11,5,  0,5,1,   0,1,7,   0,7,10,  0,10,11,
                1,5,9,   5,11,4,  11,10,2, 10,7,6,  7,1,8,
                3,9,4,   3,4,2,   3,2,6,   3,6,8,   3,8,9,
                4,9,5,   2,4,11,  6,2,10,  8,6,7,   9,8,1
            };

            var midCache = new Dictionary<long, int>(60);
            int GetMid(int a, int b)
            {
                long key = a < b ? (((long)a << 32) | (uint)b) : (((long)b << 32) | (uint)a);
                if (midCache.TryGetValue(key, out int idx)) return idx;
                Vector3 mid = (verts[a] + verts[b]).normalized;
                idx = verts.Count;
                verts.Add(mid);
                midCache[key] = idx;
                return idx;
            }

            var tris = new List<int>(240);
            for (int i = 0; i < baseTris.Length; i += 3)
            {
                int v0 = baseTris[i];
                int v1 = baseTris[i + 1];
                int v2 = baseTris[i + 2];
                int a = GetMid(v0, v1);
                int b = GetMid(v1, v2);
                int c = GetMid(v2, v0);
                tris.Add(v0); tris.Add(a); tris.Add(c);
                tris.Add(v1); tris.Add(b); tris.Add(a);
                tris.Add(v2); tris.Add(c); tris.Add(b);
                tris.Add(a);  tris.Add(b); tris.Add(c);
            }

            var scaledVerts = new Vector3[verts.Count];
            var normals = new Vector3[verts.Count];
            var uvs = new Vector2[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 n = verts[i];
                normals[i] = n;
                scaledVerts[i] = n * radius;
                uvs[i] = new Vector2(0.5f + Mathf.Atan2(n.z, n.x) / (2f * Mathf.PI), 0.5f - Mathf.Asin(n.y) / Mathf.PI);
            }

            var mesh = new Mesh { name = "GolfBall_LOD1_Icosphere80" };
            mesh.vertices = scaledVerts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
