using UnityEngine;

namespace GolfPrototype
{
    /// <summary>
    /// Ayakları gerçek zemine oturtur. Animasyon düz zemine göre yapılmıştır; eğimde, basamakta ve tahta zeminde
    /// her ayağın altı ayrı ölçülür: alçakta kalan ayak için kalça iner, yüksekte kalan ayakta diz bükülür,
    /// taban zeminin eğimine yatar. Yürürken havadaki ayak serbest kalır.
    /// </summary>
    public class FootGrounding
    {
        private class Leg
        {
            public Transform Upper, Lower, Foot, Toe;
            public Vector3 Heel, Ball, Tip;  // tabanın topuk, ayak topu ve burun noktaları (kemiğin kendi uzayında)
            public bool HasSole;
            public Vector3 GroundPoint, GroundNormal = Vector3.up; // ayağın altındaki zemin
            public Transform Shadow;
            public Renderer ShadowRenderer;
            public float Side;              // -1 sol, +1 sağ
            public float Ankle;             // bileğin tabandan yüksekliği (model birimi)
            public float Offset, Want;      // zeminin, karakter tabanına göre yüksekliği
            public Vector3 Normal = Vector3.up;
            public bool Known;
            public Quaternion Flat, Placed;  // eğim verilmeden önceki ve sonraki ayak yönü
            public Vector3 Shift;            // zemine oturtmak için bileğe eklenen kayma
            public float Contact;            // 1 = yere basıyor, 0 = adım atarken havada
            public float TurnOffset;         // gövde döndükten sonra bastığı yeni noktanın yüksekliği ve eğimi
            public Vector3 TurnNormal = Vector3.up, Goal;
            public Quaternion GoalRot;
        }

        private const float StepLimit = 0.45f;   // bundan derin fark zemin değil, uçurumdur
        private const float ClimbLimit = 0.32f;  // bundan yüksek olan zemin değil, engeldir
        private const float MaxTilt = 38f;       // ayak bileğinin yatabileceği en büyük eğim
        private const float ToeOut = 9f;         // ayakta dururken ayak uçlarının dışa açısı
        private const float HeelLength = 0.045f, BallLength = 0.10f, TipLength = 0.055f; // bileğin gerisi ve önü (model birimi)

        private static readonly RaycastHit[] Hits = new RaycastHit[12];

        private readonly Leg left = new Leg { Side = -1f }, right = new Leg { Side = 1f };
        private Transform visual, hips, body;
        private Vector3 hipsRest;
        private bool moved, ready;
        private float weight, stand, hipOffset, step;
        private int applied, reseated = -10;

        public void Init(Transform visualRoot, Transform hipBone, Transform upL, Transform loL, Transform ftL, Transform upR, Transform loR, Transform ftR)
        {
            visual = visualRoot;
            hips = hipBone;
            left.Upper = upL; left.Lower = loL; left.Foot = ftL;
            right.Upper = upR; right.Lower = loR; right.Foot = ftR;
            ready = hips != null && upL != null && loL != null && ftL != null && upR != null && loR != null && ftR != null;
            if (!ready) return;
            var owner = visual.GetComponentInParent<CharacterController>();
            body = owner != null ? owner.transform : visual;
            MeasureSoles();
        }

        /// <summary>Bileğin taban üstündeki yüksekliği modelin kendisinden ölçülür (bağlama duruşu düz basar).</summary>
        private void MeasureSoles()
        {
            left.Ankle = right.Ankle = 0.094f;
            foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                Transform[] bones = smr.bones;
                Matrix4x4[] binds = smr.sharedMesh.bindposes;
                Vector3 up = smr.transform.InverseTransformDirection(visual.up);
                foreach (Leg leg in new[] { left, right })
                {
                    int i = System.Array.IndexOf(bones, leg.Foot);
                    if (i < 0 || i >= binds.Length) continue;
                    Vector3 ankle = binds[i].inverse.MultiplyPoint3x4(Vector3.zero);
                    float h = Vector3.Dot(smr.transform.TransformVector(ankle), visual.up) / Mathf.Max(0.001f, visual.lossyScale.y);
                    if (h <= 0.05f || h >= 0.15f) continue;
                    leg.Ankle = h;

                    // Taban noktaları: topuk bileğin gerisinde, ayak topu parmak kökünün altında, burun onun önünde
                    if (leg.Foot.childCount == 0) continue;
                    leg.Toe = leg.Foot.GetChild(0);
                    int t = System.Array.IndexOf(bones, leg.Toe);
                    if (t < 0 || t >= binds.Length) continue;
                    float unit = visual.lossyScale.y / Mathf.Max(1e-5f, smr.transform.TransformVector(up.normalized).magnitude);
                    Vector3 n = up.normalized, fwd = smr.transform.InverseTransformDirection(visual.forward).normalized;
                    Vector3 toe = binds[t].inverse.MultiplyPoint3x4(Vector3.zero);
                    Vector3 Floor(Vector3 p) => p - n * Vector3.Dot(p, n);
                    leg.Heel = binds[i].MultiplyPoint3x4(Floor(ankle) - fwd * (HeelLength * unit));
                    leg.Ball = binds[i].MultiplyPoint3x4(Floor(toe));
                    leg.Tip = binds[t].MultiplyPoint3x4(Floor(toe) + fwd * (TipLength * unit));
                    leg.HasSole = true;
                }
            }
        }

        public void Reset()
        {
            weight = stand = hipOffset = 0f;
            left.Offset = right.Offset = 0f;
            left.Known = right.Known = false;
        }

        public void Restore()
        {
            if (!moved) return;
            hips.localPosition = hipsRest;
            moved = false;
        }

        public void Apply(float dt, bool airborne, float standing, float spread, float speed)
        {
            if (!ready) return;
            weight = Mathf.MoveTowards(weight, airborne ? 0f : 1f, dt * 7f);
            stand = Mathf.MoveTowards(stand, standing, dt * 4f);
            if (weight <= 0.001f) { Reset(); return; }
            float w = weight * weight * (3f - 2f * weight), still = stand * stand * (3f - 2f * stand) * w;
            float sc = visual.lossyScale.y;
            step = dt;
            applied++;

            Vector3 pL = Stance(left, still, spread, sc, out Quaternion rL), pR = Stance(right, still, spread, sc, out Quaternion rR);
            Sample(left, pL, rL, sc, dt);
            Sample(right, pR, rR, sc, dt);

            // Kalça, yere basan ayakların alçakta kalanına göre iner; havadaki ayak kalçayı çekmez
            float cL = Contact(left, pL, sc), cR = Contact(right, pR, sc);
            float low = Mathf.Min(left.Offset * cL, right.Offset * cR);
            float high = Mathf.Max(cL, cR) > 0.01f ? (left.Offset * cL + right.Offset * cR) / (cL + cR) : 0f;
            float target = Mathf.Clamp(low < 0f ? low : Mathf.Min(high, 0.12f) * Mathf.Min(cL, cR), -StepLimit, 0.12f) * w;
            hipOffset = Mathf.Lerp(hipOffset, target, 1f - Mathf.Exp(-16f * dt));
            hipsRest = hips.localPosition;
            moved = true;
            hips.position += Vector3.up * (hipOffset - 0.006f * sc * still);

            Aim(left, pL, rL, w, sc);
            Aim(right, pR, rR, w, sc);
            hips.position += Vector3.down * Mathf.Max(Excess(left), Excess(right));
            Bend(left, left.Goal);
            Bend(right, right.Goal);
            left.Foot.rotation = left.Placed;
            right.Foot.rotation = right.Placed;

            // Yürürken her an bir ayak yere değer: iki taban da havadaysa gövde iner, gömülüyse kalkar (koşudaki uçuş evresi korunur)
            if (left.HasSole && right.HasSole)
            {
                float gap = Mathf.Min(Clearance(left), Clearance(right));
                float walking = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3.9f, 5.2f, speed));
                hips.position += Vector3.down * (Mathf.Clamp(gap, -0.03f * sc, 0.06f * sc * walking) * w);
            }
        }

        /// <summary>
        /// Duruş çevrilince (golf duruşu, vuruş) ayaklar başka bir noktaya basar: yeni yerlerindeki zemine yeniden oturtulur.
        /// Verilen konum ve yönler, oturtulmuş ayakların gövdeyle birlikte çevrilmiş halidir.
        /// </summary>
        public void Reseat(Quaternion stance, Vector3 pL, Quaternion rL, Vector3 pR, Quaternion rR)
        {
            if (!ready || weight <= 0.001f) return;
            float sc = visual.lossyScale.y, w = weight * weight * (3f - 2f * weight);
            bool fresh = reseated != applied - 1;
            reseated = applied;
            Turned(left, stance, pL, rL, sc, w, fresh);
            Turned(right, stance, pR, rR, sc, w, fresh);

            // Bacak yeni noktaya yetişmiyorsa ayak havada kalmasın: kalça o kadar iner
            hips.position += Vector3.down * Mathf.Max(Excess(left), Excess(right));
            Bend(left, left.Goal);
            Bend(right, right.Goal);
            left.Foot.rotation = left.GoalRot;
            right.Foot.rotation = right.GoalRot;
        }

        private void Turned(Leg leg, Quaternion stance, Vector3 p, Quaternion rot, float sc, float w, bool fresh)
        {
            Vector3 flat = p - stance * leg.Shift;
            Quaternion flatRot = rot * Quaternion.Inverse(leg.Placed) * leg.Flat;
            if (!Probe(leg, flat, flatRot, sc, out float h, out Vector3 n)) { h = 0f; n = Vector3.up; }
            if (fresh) { leg.TurnOffset = leg.Offset; leg.TurnNormal = leg.Normal; }
            float k = Follow(h - leg.TurnOffset, sc, step);
            leg.TurnOffset = Mathf.Lerp(leg.TurnOffset, h, k);
            leg.TurnNormal = Vector3.Slerp(leg.TurnNormal, n, k).normalized;
            Quaternion tilt = Tilt(leg.TurnNormal, leg.Contact);
            leg.Goal = flat + Vector3.up * (leg.TurnOffset * w) + (tilt * Vector3.up - Vector3.up) * (leg.Ankle * sc);
            leg.GoalRot = tilt * flatRot;
            leg.GroundPoint = new Vector3(flat.x, visual.position.y + leg.TurnOffset, flat.z);
            leg.GroundNormal = leg.TurnNormal;
        }

        /// <summary>Düzgün eğimi gecikmeden izler (ayak gömülmez/havada kalmaz); yalnızca basamak gibi ani farkları yumuşatır.</summary>
        private static float Follow(float gap, float sc, float dt)
        {
            float jump = Mathf.InverseLerp(0.03f, 0.10f, Mathf.Abs(gap) / sc);
            return 1f - Mathf.Exp(-Mathf.Lerp(220f, 24f, jump) * dt);
        }

        private static float Excess(Leg leg)
        {
            float reach = (Vector3.Distance(leg.Upper.position, leg.Lower.position) + Vector3.Distance(leg.Lower.position, leg.Foot.position)) * 0.997f;
            Vector3 d = leg.Upper.position - leg.Goal;
            float flat = d.x * d.x + d.z * d.z;
            if (flat >= reach * reach) return 0f;
            return Mathf.Clamp(d.y - Mathf.Sqrt(reach * reach - flat), 0f, 0.25f) * leg.Contact;
        }

        /// <summary>Tabanın en alçak noktasının zemine uzaklığı.</summary>
        private static float Clearance(Leg leg)
        {
            return Mathf.Min(Above(leg, leg.Foot.TransformPoint(leg.Heel)), Mathf.Min(Above(leg, leg.Foot.TransformPoint(leg.Ball)), Above(leg, leg.Toe.TransformPoint(leg.Tip))));
        }

        private static float Above(Leg leg, Vector3 p)
        {
            Vector3 g = leg.GroundPoint, n = leg.GroundNormal;
            return p.y - g.y + (n.x * (p.x - g.x) + n.z * (p.z - g.z)) / Mathf.Max(0.3f, n.y);
        }

        // ------------------------------------------------------------------
        // Temas gölgesi: gölgelik yerde de ayağın yere değdiği görülsün
        // ------------------------------------------------------------------
        private const float ShadowStrength = 0.62f;
        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static Mesh shadowMesh;
        private static Material shadowMaterial;
        private MaterialPropertyBlock block;

        /// <summary>Ayakların son yerine göre gölgeleri yerleştirir (poz tamamlandıktan sonra çağrılır).</summary>
        public void Shade()
        {
            if (!ready) return;
            Shade(left);
            Shade(right);
        }

        private void Shade(Leg leg)
        {
            float strength = 0f;
            if (weight > 0.001f && leg.HasSole && (leg.Shadow != null || CreateShadow(leg)))
                strength = ShadowStrength * weight * (1f - Mathf.SmoothStep(0f, 1f, Clearance(leg) / (0.10f * visual.lossyScale.y)));
            if (leg.Shadow == null) return;
            bool show = strength > 0.01f;
            if (leg.ShadowRenderer.enabled != show) leg.ShadowRenderer.enabled = show;
            if (!show) return;

            Vector3 heel = leg.Foot.TransformPoint(leg.Heel), tip = leg.Toe.TransformPoint(leg.Tip);
            Vector3 along = Vector3.ProjectOnPlane(tip - heel, leg.GroundNormal);
            if (along.sqrMagnitude < 1e-5f) along = Vector3.ProjectOnPlane(visual.forward, leg.GroundNormal);
            Vector3 mid = (heel + tip) * 0.5f;
            mid.y -= Above(leg, mid);
            float sc = visual.lossyScale.y;
            leg.Shadow.SetPositionAndRotation(mid + leg.GroundNormal * 0.004f, Quaternion.LookRotation(along, leg.GroundNormal));
            leg.Shadow.localScale = new Vector3(0.21f * sc, 1f, along.magnitude + 0.13f * sc);
            block ??= new MaterialPropertyBlock();
            block.SetFloat(StrengthId, strength);
            leg.ShadowRenderer.SetPropertyBlock(block);
        }

        private bool CreateShadow(Leg leg)
        {
            if (shadowMaterial == null)
            {
                var shader = Resources.Load<Shader>("FootContactShadow");
                if (shader == null) return false;
                shadowMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            }
            if (shadowMesh == null)
            {
                shadowMesh = new Mesh { name = "FootContactShadow", hideFlags = HideFlags.DontSave };
                shadowMesh.SetVertices(new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) });
                shadowMesh.SetUVs(0, new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
                shadowMesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            }
            var go = new GameObject(leg.Side < 0f ? "FootShadow_L" : "FootShadow_R") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(body, false);
            go.AddComponent<MeshFilter>().sharedMesh = shadowMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = shadowMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = false;
            leg.Shadow = go.transform;
            leg.ShadowRenderer = r;
            return true;
        }

        /// <summary>Ayakta dururken ayaklar kalça genişliğinde açılır, uçları hafif dışa bakar.</summary>
        private Vector3 Stance(Leg leg, float still, float spread, float sc, out Quaternion rot)
        {
            Quaternion turn = Quaternion.AngleAxis(leg.Side * ToeOut * still, Vector3.up);
            rot = turn * leg.Foot.rotation;
            float ahead = (leg.Side < 0f ? 0.014f : -0.014f) * sc; // sol ayak yarım parmak önde: askeri hizada durmaz
            return leg.Foot.position + (visual.right * (leg.Side * spread * sc) + visual.forward * ahead) * still;
        }

        private float Contact(Leg leg, Vector3 p, float sc)
        {
            float lift = (p.y - visual.position.y) / sc - leg.Ankle;
            return 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.03f, 0.14f, lift));
        }

        private void Sample(Leg leg, Vector3 p, Quaternion rot, float sc, float dt)
        {
            if (Probe(leg, p, rot, sc, out float h, out Vector3 n)) leg.Want = h;
            else { leg.Want = 0f; n = Vector3.up; }
            float k = leg.Known ? Follow(leg.Want - leg.Offset, sc, dt) : 1f;
            leg.Offset = Mathf.Lerp(leg.Offset, leg.Want, k);
            leg.Normal = Vector3.Slerp(leg.Normal, n, k).normalized;
            leg.Known = true;
        }

        /// <summary>Topuk ve parmak kökü altındaki zemini ölçer: h = bileğin altındaki yükseklik, n = tabanın yatacağı yön.</summary>
        private bool Probe(Leg leg, Vector3 p, Quaternion rot, float sc, out float h, out Vector3 n)
        {
            Vector3 toe = rot * Vector3.up; // ayak kemiği parmaklara doğru uzanır
            toe.y = 0f;
            toe = toe.sqrMagnitude > 1e-4f ? toe.normalized : visual.forward;
            bool a = Ground(p - toe * (HeelLength * sc), sc, out float hh, out Vector3 hn);
            bool b = Ground(p + toe * (BallLength * sc), sc, out float hb, out Vector3 bn);
            h = 0f;
            n = Vector3.up;
            if (!a && !b) return false;
            if (a && b && Mathf.Abs(hb - hh) < 0.11f * sc)
            {
                // İki nokta da destekli: taban ikisinin arasına yatar
                float run = (HeelLength + BallLength) * sc;
                h = Mathf.Lerp(hh, hb, HeelLength / (HeelLength + BallLength));
                Vector3 along = (toe * run + Vector3.up * (hb - hh)).normalized;
                Vector3 across = Vector3.ProjectOnPlane(Vector3.Cross(Vector3.up, toe), (hn + bn).normalized).normalized;
                n = Vector3.Cross(along, across).normalized;
                if (n.y < 0f) n = -n;
                return true;
            }
            // Basamak kenarı: ayak yüksek ve destekli tarafa düz basar
            bool heel = a && (!b || hh > hb);
            h = heel ? hh : hb;
            n = heel ? hn : bn;
            return true;
        }

        private bool Ground(Vector3 at, float sc, out float height, out Vector3 normal)
        {
            height = 0f;
            normal = Vector3.up;
            float root = visual.position.y;
            int count = Physics.RaycastNonAlloc(new Vector3(at.x, root + 0.55f * sc, at.z), Vector3.down, Hits, (0.55f + StepLimit) * sc, ~(1 << 4), QueryTriggerInteraction.Ignore);
            bool found = false;
            float best = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                if (hit.normal.y < 0.5f || hit.point.y <= best || hit.point.y > root + ClimbLimit * sc) continue;
                if (hit.rigidbody != null || hit.transform.IsChildOf(body)) continue; // toplar, araba ve karakterin kendisi zemin değil
                best = hit.point.y;
                normal = hit.normal;
                found = true;
            }
            height = best - root;
            return found;
        }

        private static Quaternion Tilt(Vector3 normal, float amount)
        {
            Vector3 n = Vector3.RotateTowards(Vector3.up, normal, MaxTilt * Mathf.Deg2Rad, 0f);
            return Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, n), amount);
        }

        private void Aim(Leg leg, Vector3 p, Quaternion rot, float w, float sc)
        {
            leg.Contact = Contact(leg, p, sc) * w;
            Quaternion tilt = Tilt(leg.Normal, leg.Contact);
            // Taban zeminle aynı düzlemde: bilek, basılan noktadan eğimin dikine ölçülür
            leg.Shift = Vector3.up * (leg.Offset * w) + (tilt * Vector3.up - Vector3.up) * (leg.Ankle * sc);
            leg.Goal = p + leg.Shift;
            leg.Flat = rot;
            leg.Placed = tilt * rot;
            leg.GroundPoint = new Vector3(p.x, visual.position.y + leg.Offset, p.z);
            leg.GroundNormal = leg.Normal;
        }

        private void Bend(Leg leg, Vector3 target)
        {
            Vector3 a = leg.Upper.position;
            float l1 = Vector3.Distance(a, leg.Lower.position), l2 = Vector3.Distance(leg.Lower.position, leg.Foot.position);
            Vector3 to = target - a;
            float dist = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 0.004f, (l1 + l2) * 0.999f);
            if (l1 < 0.001f || l2 < 0.001f || to.sqrMagnitude < 1e-6f) return;
            Vector3 dir = to.normalized;

            // Diz, ayağın baktığı yöne doğru bükülür
            Vector3 knee = leg.Lower.position - a, bend = Vector3.ProjectOnPlane(knee, dir);
            Vector3 fwd = Vector3.ProjectOnPlane(Quaternion.AngleAxis(leg.Side * 8f, Vector3.up) * visual.forward, dir).normalized;
            bend = (bend * 1.5f + fwd * 0.12f).normalized;
            float cos = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            Vector3 kneeDir = dir * cos + bend * Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos));
            leg.Upper.rotation = Quaternion.FromToRotation(knee, kneeDir) * leg.Upper.rotation;
            leg.Lower.rotation = Quaternion.FromToRotation(leg.Foot.position - leg.Lower.position, a + dir * dist - leg.Lower.position) * leg.Lower.rotation;
        }
    }
}
