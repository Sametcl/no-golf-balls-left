using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfPrototype
{
    /// <summary>
    /// Ultra-lightweight, FPS-friendly wheel grounding & suspension alignment for vehicles
    /// without heavy WheelCollider physics.
    /// Casts 4 short non-allocating raycasts from fixed upper suspension origins down along
    /// <c>-rayOrigin.up</c> in <see cref="LateUpdate"/>, smoothly updating ONLY each wheel's
    /// local Y offset so existing steering and spin rotations never conflict.
    /// Optionally applies subtle suspension tilt to a visual-only body mesh.
    /// </summary>
    [DisallowMultipleComponent]
    public class SimpleWheelGrounder : MonoBehaviour
    {
        [Serializable]
        public class WheelSlot
        {
            public string label = "Wheel";
            [Tooltip("Görsel tekerlek objesi (sadece localPosition.y güncellenir, dönme/direksiyon korunur).")]
            public Transform wheelMesh;
            [Tooltip("Tekerleğin üstündeki sabit ışın çıkış noktası (tekerlekle birlikte aşağı-yukarı hareket etmez).")]
            public Transform rayOrigin;
            [Tooltip("Tekerlek yarıçapı (metre). Auto Calculate açıksa mesh bounds'tan otomatik ölçülür.")]
            public float wheelRadius = 0.31f;
            [Tooltip("Ön tekerlek mi? (Gövde eğim hesabı için).")]
            public bool isFront = true;
            [Tooltip("Sol tekerlek mi? (Gövde eğim hesabı için).")]
            public bool isLeft = true;

            [HideInInspector] public Vector3 restLocalPosition;
            [HideInInspector] public float restRayDistance = 0.55f;
            [HideInInspector] public float currentOffset;
            [HideInInspector] public bool isGrounded;
            [HideInInspector] public Vector3 lastHitPoint;
            [HideInInspector] public bool initialized;
        }

        [Header("Wheels & Auto-Setup")]
        [Tooltip("4 tekerlek slotu (boş bırakılırsa Wheel_FL/FR/RL/RR otomatik eşleştirilir).")]
        public List<WheelSlot> wheels = new List<WheelSlot>();

        [Tooltip("Başlangıçta tekerlek yarıçaplarını mesh bounds üzerinden otomatik hesapla.")]
        public bool autoCalculateWheelRadius = true;

        [Tooltip("Otomatik oluşturulan rayOrigin noktalarının tekerlek merkezinden ne kadar yukarıda olacağı (m).")]
        [Range(0.20f, 1.20f)]
        public float rayOriginHeightOffset = 0.55f;

        [Header("Suspension & Grounding")]
        [Tooltip("Sadece zemin, yol ve köprü katmanlarını seçin (araç, su ve trigger'lar otomatik dışlanır).")]
        public LayerMask groundLayer = 1 << 0;

        [Tooltip("Zemin boşlukta kaldığında tekerleğin maksimum aşağı sarkma mesafesi (m).")]
        [Range(0.04f, 0.50f)]
        public float maxSuspensionDrop = 0.28f;

        [Tooltip("Tümseklerde tekerleğin çamurluk içine maksimum yukarı sıkışma mesafesi (m).")]
        [Range(0.05f, 0.40f)]
        public float maxSuspensionCompression = 0.18f;

        [Tooltip("Tümsek/iniş anında tekerleğin yukarı sıkışma tepki hızı.")]
        [Range(6f, 40f)]
        public float compressionSmoothSpeed = 20f;

        [Tooltip("Çukurda tekerleğin aşağı inme (rebound) hızı.")]
        [Range(3f, 25f)]
        public float reboundSmoothSpeed = 16f;

        [Tooltip("Lastik tabanının zemine hafifçe oturması için ince dikey düzeltme (m).")]
        [Range(-0.05f, 0.05f)]
        public float tireContactOffset = -0.01f;

        [Tooltip("Dikey duvar veya korkulukların tekerleği yukarı zıplatmasını engellemek için minimum zemin normal Y değeri.")]
        [Range(0.2f, 0.85f)]
        public float minGroundNormalY = 0.42f;

        [Tooltip("Araç park halindeyken tekerlekler oturduktan sonra raycast'leri uyku moduna alarak 0 CPU harca.")]
        public bool sleepWhenStationary = true;

        [Header("Optional Subtle Visual Body Tilt")]
        [Tooltip("Dört tekerlek yükseklik farkına göre sadece görsel gövdeyi hafifçe yatırır (fizik collider etkilenmez).")]
        public bool enableBodyTilt = true;

        [Tooltip("Sadece görsel gövde mesh'i (ör. Cart_Body). Fizik collider'lı kök obje verilmemelidir.")]
        public Transform bodyVisualTransform;

        [Range(0f, 1.5f)]
        [Tooltip("Tekerlek yükseklik farkının görsel gövde eğimine etki katsayısı.")]
        public float bodyTiltStrength = 0.55f;

        [Range(0f, 12f)]
        [Tooltip("Görsel gövdenin maksimum ek eğim açısı (derece).")]
        public float maxBodyTiltAngle = 4.5f;

        [Range(0f, 0.5f)]
        [Tooltip("Dört tekerlek ortalama sıkışmasına göre gövdenin hafif dikey yaylanma oranı (0 = zıplama yok).")]
        public float bodyHeaveStrength = 0.0f;

        [Range(2f, 20f)]
        [Tooltip("Görsel gövde eğimi yumuşatma hızı.")]
        public float bodyTiltSmoothSpeed = 10f;

        [Header("Debug")]
        public bool drawDebugGizmos = true;

        // Pre-allocated zero-GC raycast buffer
        private readonly RaycastHit[] _hitBuffer = new RaycastHit[6];
        private Vector3 _bodyRestLocalPos;
        private Quaternion _bodyRestLocalRot = Quaternion.identity;
        private bool _bodyRestCaptured;
        private float _wheelbase = 2.4f;
        private float _trackWidth = 1.2f;
        private bool _hasCartController;

        /// <summary>
        /// Smoothed suspension pitch/roll (degrees) exposed for unified cabin controllers
        /// so Cart_Body, Steering_Pivot, Seat_Driver, and the seated driver tilt together as one rigid cabin.
        /// </summary>
        public float CurrentSuspensionPitchDeg { get; private set; }
        public float CurrentSuspensionRollDeg { get; private set; }

        // Stationary sleep cache (tracks both root & visual slope frame!)
        private Transform _visualFrame;
        private Vector3 _lastRootPos;
        private Quaternion _lastRootRot;
        private Vector3 _lastVisualPos;
        private Quaternion _lastVisualRot;
        private bool _isSleeping;
        private int _settleFrames;

        private void Awake()
        {
            _hasCartController = GetComponent<GolfCartController>() != null;
            EnsureSetup();
            CaptureRestState();
        }

        private void OnEnable()
        {
            _isSleeping = false;
            _settleFrames = 0;
        }

        /// <summary>
        /// Automatically detects Wheel_FL/FR/RL/RR, creates non-destructive sibling rayOrigin
        /// points above each wheel, calculates wheel radii from Mesh bounds, and binds Cart_Body.
        /// Safe to call both in Edit Mode (from Editor setup) and at runtime.
        /// </summary>
        [ContextMenu("Auto Setup Wheels & Ray Origins")]
        public void EnsureSetup()
        {
            Transform visualRoot = transform.Find("GolfCart_Model");
            if (visualRoot == null) visualRoot = transform;

            // 1) Auto-find wheels if list is empty or missing references
            bool needsAutoFind = wheels == null || wheels.Count == 0;
            if (!needsAutoFind)
            {
                bool anyValid = false;
                for (int i = 0; i < wheels.Count; i++)
                {
                    if (wheels[i] != null && wheels[i].wheelMesh != null)
                    {
                        anyValid = true;
                        break;
                    }
                }
                needsAutoFind = !anyValid;
            }

            if (needsAutoFind)
            {
                wheels = new List<WheelSlot>(4);
                var found = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
                foreach (Transform t in GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.Equals("Wheel_FL", StringComparison.OrdinalIgnoreCase) ||
                        t.name.Equals("Wheel_FR", StringComparison.OrdinalIgnoreCase) ||
                        t.name.Equals("Wheel_RL", StringComparison.OrdinalIgnoreCase) ||
                        t.name.Equals("Wheel_RR", StringComparison.OrdinalIgnoreCase))
                    {
                        found[t.name] = t;
                    }
                }

                AddSlotIfFound(found, "Wheel_FL", "Front Left",  true,  true);
                AddSlotIfFound(found, "Wheel_FR", "Front Right", true,  false);
                AddSlotIfFound(found, "Wheel_RL", "Rear Left",   false, true);
                AddSlotIfFound(found, "Wheel_RR", "Rear Right",  false, false);

                // Fallback for generic vehicles with "wheel" / "tire" in child mesh names
                if (wheels.Count == 0)
                {
                    foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
                    {
                        string ln = mf.name.ToLowerInvariant();
                        if (ln.Contains("steering")) continue;
                        if (ln.Contains("wheel") || ln.Contains("tire") || ln.Contains("tyre"))
                        {
                            Vector3 lp = visualRoot.InverseTransformPoint(mf.transform.position);
                            wheels.Add(new WheelSlot
                            {
                                label = mf.name,
                                wheelMesh = mf.transform,
                                isFront = lp.z >= 0f,
                                isLeft = lp.x <= 0f
                            });
                        }
                    }
                }
            }

            // 2) Create/reuse fixed SuspensionRayOrigins container under visualRoot (does NOT break FBX wheel hierarchy!)
            Transform originsRoot = visualRoot.Find("SuspensionRayOrigins");
            if (originsRoot == null)
            {
                var go = new GameObject("SuspensionRayOrigins");
                originsRoot = go.transform;
                originsRoot.SetParent(visualRoot, false);
                originsRoot.localPosition = Vector3.zero;
                originsRoot.localRotation = Quaternion.identity;
                originsRoot.localScale = Vector3.one;
            }

            for (int i = 0; i < wheels.Count; i++)
            {
                var slot = wheels[i];
                if (slot == null || slot.wheelMesh == null) continue;

                // Measure exact constant wheel radius from mesh bounds
                if (autoCalculateWheelRadius || slot.wheelRadius <= 0.01f)
                {
                    slot.wheelRadius = MeasureWheelRadius(slot.wheelMesh);
                }

                // Ensure a fixed rayOrigin sibling exists strictly ABOVE the wheel rest center
                if (slot.rayOrigin == null)
                {
                    string originName = "RayOrigin_" + slot.wheelMesh.name.Replace("Wheel_", "");
                    Transform existing = originsRoot.Find(originName);
                    if (existing == null)
                    {
                        var originGo = new GameObject(originName);
                        existing = originGo.transform;
                        existing.SetParent(originsRoot, false);
                    }

                    Vector3 wheelInVisual = visualRoot.InverseTransformPoint(slot.wheelMesh.position);
                    existing.localPosition = wheelInVisual + new Vector3(0f, rayOriginHeightOffset, 0f);
                    existing.localRotation = Quaternion.identity;
                    slot.rayOrigin = existing;
                }
            }

            // 3) Auto-bind visual-only body mesh (Cart_Body) without touching physics colliders
            if (bodyVisualTransform == null)
            {
                foreach (Transform t in visualRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name.Equals("Cart_Body", StringComparison.OrdinalIgnoreCase))
                    {
                        bodyVisualTransform = t;
                        break;
                    }
                }
            }

            // 4) Configure default groundLayer safely if unset
            if (groundLayer.value == 0)
            {
                int groundIdx = LayerMask.NameToLayer("Ground");
                groundLayer = groundIdx >= 0 ? (1 << groundIdx) | (1 << 0) : (1 << 0);
            }
        }

        private void AddSlotIfFound(Dictionary<string, Transform> map, string key, string label, bool isFront, bool isLeft)
        {
            if (map.TryGetValue(key, out Transform t) && t != null)
            {
                wheels.Add(new WheelSlot
                {
                    label = label,
                    wheelMesh = t,
                    isFront = isFront,
                    isLeft = isLeft
                });
            }
        }

        private void CaptureRestState()
        {
            float frontZSum = 0f, rearZSum = 0f, leftXSum = 0f, rightXSum = 0f;
            int frontCnt = 0, rearCnt = 0, leftCnt = 0, rightCnt = 0;

            for (int i = 0; i < wheels.Count; i++)
            {
                var slot = wheels[i];
                if (slot == null || slot.wheelMesh == null || slot.rayOrigin == null) continue;

                slot.restLocalPosition = slot.wheelMesh.localPosition;
                // Exact distance from fixed rayOrigin down to wheel rest hub along -rayOrigin.up
                Vector3 delta = slot.wheelMesh.position - slot.rayOrigin.position;
                float projectedDown = Vector3.Dot(delta, -slot.rayOrigin.up);
                slot.restRayDistance = projectedDown > 0.05f ? projectedDown : rayOriginHeightOffset;
                slot.currentOffset = 0f;
                slot.initialized = true;

                Vector3 rootLocal = transform.InverseTransformPoint(slot.rayOrigin.position);
                if (slot.isFront) { frontZSum += rootLocal.z; frontCnt++; }
                else              { rearZSum  += rootLocal.z; rearCnt++;  }
                if (slot.isLeft)  { leftXSum  += rootLocal.x; leftCnt++;  }
                else              { rightXSum += rootLocal.x; rightCnt++; }
            }

            if (frontCnt > 0 && rearCnt > 0)
                _wheelbase = Mathf.Max(0.5f, Mathf.Abs((frontZSum / frontCnt) - (rearZSum / rearCnt)));
            if (leftCnt > 0 && rightCnt > 0)
                _trackWidth = Mathf.Max(0.5f, Mathf.Abs((rightXSum / rightCnt) - (leftXSum / leftCnt)));

            if (bodyVisualTransform != null && bodyVisualTransform != transform)
            {
                _bodyRestLocalPos = bodyVisualTransform.localPosition;
                _bodyRestLocalRot = bodyVisualTransform.localRotation;
                _bodyRestCaptured = true;
            }

            _visualFrame = transform.Find("GolfCart_Model");
            if (_visualFrame == null && wheels.Count > 0 && wheels[0].rayOrigin != null && wheels[0].rayOrigin.parent != null)
            {
                _visualFrame = wheels[0].rayOrigin.parent;
            }
            if (_visualFrame == null) _visualFrame = transform;

            _lastRootPos = transform.position;
            _lastRootRot = transform.rotation;
            _lastVisualPos = _visualFrame.position;
            _lastVisualRot = _visualFrame.rotation;
            _isSleeping = false;
            _settleFrames = 0;
        }

        private static float MeasureWheelRadius(Transform wheelTransform)
        {
            var mf = wheelTransform.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds mb = mf.sharedMesh.bounds;
                Vector3 ls = mf.transform.lossyScale;
                float ry = mb.extents.y * Mathf.Abs(ls.y);
                float rz = mb.extents.z * Mathf.Abs(ls.z);
                float r = Mathf.Max(ry, rz);
                if (r > 0.05f) return r;
            }

            var rend = wheelTransform.GetComponentInChildren<Renderer>();
            if (rend != null)
            {
                float r = rend.bounds.extents.y;
                if (r > 0.05f) return r;
            }

            return 0.31f;
        }

        private void LateUpdate()
        {
            if (wheels == null || wheels.Count == 0) return;

            float dt = Time.deltaTime;
            if (dt <= 0.00001f) return;

            // Optional zero-CPU sleep when vehicle AND visual slope frame are completely settled
            if (sleepWhenStationary)
            {
                Transform vf = _visualFrame != null ? _visualFrame : transform;
                bool moved = (transform.position - _lastRootPos).sqrMagnitude > 0.000004f ||
                             Quaternion.Angle(transform.rotation, _lastRootRot) > 0.02f ||
                             (vf.position - _lastVisualPos).sqrMagnitude > 0.000004f ||
                             Quaternion.Angle(vf.rotation, _lastVisualRot) > 0.02f;
                if (moved)
                {
                    _lastRootPos = transform.position;
                    _lastRootRot = transform.rotation;
                    _lastVisualPos = vf.position;
                    _lastVisualRot = vf.rotation;
                    _isSleeping = false;
                    _settleFrames = 0;
                }
                else if (_isSleeping)
                {
                    return;
                }
            }

            int effectiveMask = ResolveEffectiveGroundMask();
            float compressT = 1f - Mathf.Exp(-compressionSmoothSpeed * dt);
            float reboundT  = 1f - Mathf.Exp(-reboundSmoothSpeed * dt);
            bool allSettled = true;

            float frontSum = 0f, rearSum = 0f, leftSum = 0f, rightSum = 0f, totalSum = 0f;
            int frontN = 0, rearN = 0, leftN = 0, rightN = 0, totalN = 0;

            for (int i = 0; i < wheels.Count; i++)
            {
                var slot = wheels[i];
                if (slot == null || slot.wheelMesh == null || slot.rayOrigin == null) continue;
                if (!slot.initialized) CaptureRestState();

                Vector3 origin = slot.rayOrigin.position;
                Vector3 downDir = -slot.rayOrigin.up;
                float maxRayDist = slot.restRayDistance + maxSuspensionDrop + slot.wheelRadius;

                // Non-allocating short raycast ignoring triggers, self colliders, water & boundary walls
                bool hitGround = TryRaycastGround(origin, downDir, maxRayDist, effectiveMask, out RaycastHit bestHit);

                float targetOffset;
                if (hitGround)
                {
                    slot.isGrounded = true;
                    slot.lastHitPoint = bestHit.point;

                    // Exact vertical hub offset so tire bottom sits flush with hit point
                    float desiredHubDist = bestHit.distance - slot.wheelRadius + tireContactOffset;
                    float rawOffset = slot.restRayDistance - desiredHubDist;
                    targetOffset = Mathf.Clamp(rawOffset, -maxSuspensionDrop, maxSuspensionCompression);
                }
                else
                {
                    slot.isGrounded = false;
                    slot.lastHitPoint = origin + downDir * maxRayDist;
                    targetOffset = -maxSuspensionDrop;
                }

                // Asymmetric shock absorber: fast compression on bumps/landing, gentler natural droop on dips/hops!
                float wheelLerpT = targetOffset > slot.currentOffset ? compressT : reboundT;
                float nextOffset = Mathf.Lerp(slot.currentOffset, targetOffset, wheelLerpT);
                if (Mathf.Abs(nextOffset - targetOffset) > 0.0015f)
                {
                    allSettled = false;
                }
                slot.currentOffset = nextOffset;

                // Update ONLY localPosition.y — never overwrites steering yaw or rolling X-spin!
                Vector3 lp = slot.wheelMesh.localPosition;
                lp.y = slot.restLocalPosition.y + slot.currentOffset;
                slot.wheelMesh.localPosition = lp;

                // Accumulate offsets for optional lightweight visual body tilt
                totalSum += slot.currentOffset;
                totalN++;
                if (slot.isFront) { frontSum += slot.currentOffset; frontN++; }
                else              { rearSum  += slot.currentOffset; rearN++;  }
                if (slot.isLeft)  { leftSum  += slot.currentOffset; leftN++;  }
                else              { rightSum += slot.currentOffset; rightN++; }
            }

            // Optional lightweight visual-only body tilt & subtle heave
            if (enableBodyTilt && bodyVisualTransform != null && _bodyRestCaptured && totalN > 0)
            {
                float frontAvg = frontN > 0 ? frontSum / frontN : 0f;
                float rearAvg  = rearN  > 0 ? rearSum  / rearN  : 0f;
                float leftAvg  = leftN  > 0 ? leftSum  / leftN  : 0f;
                float rightAvg = rightN > 0 ? rightSum / rightN : 0f;
                float meanOff  = totalSum / totalN;

                // Positive front-rear compression pitches nose slightly UP (-X in Unity left-handed space)
                float pitchDeg = -Mathf.Atan2(frontAvg - rearAvg, _wheelbase) * Mathf.Rad2Deg * bodyTiltStrength;
                // Positive right-left compression rolls slightly left (+Z)
                float rollDeg  =  Mathf.Atan2(rightAvg - leftAvg, _trackWidth) * Mathf.Rad2Deg * bodyTiltStrength;

                pitchDeg = Mathf.Clamp(pitchDeg, -maxBodyTiltAngle, maxBodyTiltAngle);
                rollDeg  = Mathf.Clamp(rollDeg, -maxBodyTiltAngle, maxBodyTiltAngle);

                float bodyT = 1f - Mathf.Exp(-bodyTiltSmoothSpeed * dt);
                CurrentSuspensionPitchDeg = Mathf.Lerp(CurrentSuspensionPitchDeg, pitchDeg, bodyT);
                CurrentSuspensionRollDeg  = Mathf.Lerp(CurrentSuspensionRollDeg,  rollDeg,  bodyT);

                // When GolfCartController manages the unified visualModel cabin (Cart_Body + Steering_Pivot + Seat + Driver),
                // let GolfCartController apply these angles to the whole cabin so Cart_Body NEVER shears into the seated driver!
                if (!_hasCartController)
                {
                    Quaternion targetRot = _bodyRestLocalRot * Quaternion.Euler(pitchDeg, 0f, rollDeg);
                    bodyVisualTransform.localRotation = Quaternion.Slerp(bodyVisualTransform.localRotation, targetRot, bodyT);

                    Vector3 targetPos = _bodyRestLocalPos + new Vector3(0f, meanOff * bodyHeaveStrength, 0f);
                    bodyVisualTransform.localPosition = Vector3.Lerp(bodyVisualTransform.localPosition, targetPos, bodyT);

                    if (Quaternion.Angle(bodyVisualTransform.localRotation, targetRot) > 0.05f)
                    {
                        allSettled = false;
                    }
                }
                else
                {
                    bodyVisualTransform.localRotation = _bodyRestLocalRot;
                    bodyVisualTransform.localPosition = _bodyRestLocalPos;
                    if (Mathf.Abs(CurrentSuspensionPitchDeg - pitchDeg) > 0.05f || Mathf.Abs(CurrentSuspensionRollDeg - rollDeg) > 0.05f)
                    {
                        allSettled = false;
                    }
                }
            }

            if (sleepWhenStationary && allSettled)
            {
                _settleFrames++;
                if (_settleFrames > 8)
                {
                    _isSleeping = true;
                }
            }
            else
            {
                _settleFrames = 0;
            }
        }

        private int ResolveEffectiveGroundMask()
        {
            int mask = groundLayer.value;
            // Strictly exclude Water (layer 4), Ignore Raycast (layer 2), Boundary, and Vehicle layers
            mask &= ~(1 << 4);
            mask &= ~(1 << 2);
            int boundaryLayer = LayerMask.NameToLayer("Boundary");
            if (boundaryLayer >= 0) mask &= ~(1 << boundaryLayer);
            int vehicleLayer = LayerMask.NameToLayer("Vehicle");
            if (vehicleLayer >= 0) mask &= ~(1 << vehicleLayer);
            return mask;
        }

        private bool TryRaycastGround(Vector3 origin, Vector3 dir, float maxDist, int mask, out RaycastHit bestHit)
        {
            bestHit = default;
            int count = Physics.RaycastNonAlloc(origin, dir, _hitBuffer, maxDist, mask, QueryTriggerInteraction.Ignore);
            if (count <= 0) return false;

            float nearest = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var h = _hitBuffer[i];
                if (h.collider == null) continue;
                // Strictly ignore any collider belonging to this vehicle (or seated passenger inside it)
                if (h.collider.transform.IsChildOf(transform)) continue;
                // Ignore near-vertical wall/railing/post grazes
                if (h.normal.y < minGroundNormalY) continue;

                if (h.distance < nearest)
                {
                    nearest = h.distance;
                    bestHit = h;
                    found = true;
                }
            }
            return found;
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawDebugGizmos || wheels == null) return;

            for (int i = 0; i < wheels.Count; i++)
            {
                var slot = wheels[i];
                if (slot == null || slot.rayOrigin == null) continue;

                Vector3 origin = slot.rayOrigin.position;
                Vector3 downDir = -slot.rayOrigin.up;
                float restDist = slot.initialized ? slot.restRayDistance : rayOriginHeightOffset;
                float maxDist = restDist + maxSuspensionDrop + slot.wheelRadius;

                Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(origin, 0.05f);

                Gizmos.color = slot.isGrounded ? Color.green : Color.red;
                Vector3 endPt = Application.isPlaying ? slot.lastHitPoint : (origin + downDir * maxDist);
                Gizmos.DrawLine(origin, endPt);
                Gizmos.DrawWireSphere(endPt, 0.04f);

                if (slot.wheelMesh != null)
                {
                    Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.85f);
                    Gizmos.DrawWireSphere(slot.wheelMesh.position, slot.wheelRadius);
                }
            }
        }
    }
}
