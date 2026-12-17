using System.Collections.Generic;
using UnityEngine;

namespace GolfPrototype
{
    /// <summary>
    /// Bir elin parmak kemiklerini silindirik bir sapın çevresine gerçekten sarar.
    /// Her parmak, gerçek kavramadaki gibi kökten uca sırayla kapanır: boğum sapa değdiği anda durur, sıradaki boğum devam eder.
    /// Böylece sapın kalınlığı ne olursa olsun arada boşluk kalmaz. Baş parmak karşı yönden kapanır; golfte sap boyunca uzanır.
    /// Sonuçlar sapın avuçtaki birkaç çapraz açısı için önceden hesaplanır, oyun sırasında aralarında karıştırılır.
    /// </summary>
    public sealed class HandGrip
    {
        // Sapın avuçtaki çapraz açısı (derece): düz yumruk ↔ golfteki gibi parmak diplerinden topuğa çapraz tutuş
        public const float TiltMin = 4f, TiltMax = 34f;
        private const int Samples = 6;

        // Ölçüler el kemiği uzayında (metre): +Y parmak yönü, -Z baş parmak tarafı, avuç solda +X / sağda -X
        private const float PalmReach = 0.0645f;   // bilekten sapın eksenine
        private const float FistReach = 0.0595f;   // yumrukta sap avucun içine, baş parmak köküne daha yakın oturur
        private const float PalmSkin = 0.0108f;    // el kemiğinden avuç yüzeyine
        private const float Squeeze = 0.0006f;     // deri sapa bu kadar yaslanır

        private static readonly string[] Names = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
        private static readonly float[] Radius = { 0.0072f, 0.0074f, 0.0071f, 0.0064f, 0.0089f };
        private static readonly float[] TipLength = { 0.0189f, 0.0198f, 0.0189f, 0.0165f, 0.0236f };
        private static readonly float[] TipTaper = { 0.90f, 0.90f, 0.90f, 0.90f, 0.90f };
        // Boğumların insan elindeki bükülme sınırı (derece): kök, orta, uç
        private static readonly float[] MaxCurl = { 88f, 108f, 72f };
        // Yumrukta parmaklar birbirine yaklaşır (işaret, orta, yüzük, serçe)
        private static readonly float[] Gather = { 8f, 2.2f, -5f, -11.5f };

        private class Finger
        {
            public readonly Transform[] Bone = new Transform[3];
            public readonly Quaternion[] Rest = new Quaternion[3]; // bağlama pozundaki yerel dönüş
            public readonly Vector3[] Offset = new Vector3[3];     // ebeveyn uzayında eklem yeri
            public float R, Tip;
        }

        private struct Capsule { public Vector3 A, B; public float R; }

        /// <summary>Belirli bir sap kalınlığı için hazırlanmış kavrama.</summary>
        public sealed class Shape
        {
            public float Radius, Reach, Depth;
            internal Quaternion[][] Pose; // [açı][parmak*3 + boğum]
        }

        private readonly Transform hand;
        private readonly float side;
        private readonly Finger[] fingers = new Finger[5];
        private readonly Dictionary<int, Shape> cache = new Dictionary<int, Shape>();

        private HandGrip(Transform handBone, bool left)
        {
            hand = handBone;
            side = left ? 1f : -1f;
        }

        /// <summary>Parmak kemikleri yoksa null döner (eski model).</summary>
        public static HandGrip Create(Transform visual, Transform handBone, bool left)
        {
            var g = new HandGrip(handBone, left);
            string sfx = left ? ".L" : ".R";
            foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                var bones = new List<Transform>(smr.bones);
                int iHand = bones.IndexOf(handBone);
                if (iHand < 0) continue;
                Matrix4x4[] binds = smr.sharedMesh.bindposes;

                bool ok = true;
                for (int f = 0; f < 5 && ok; f++)
                {
                    var fg = new Finger { R = Radius[f], Tip = TipLength[f] };
                    Matrix4x4 parent = binds[iHand];
                    for (int j = 0; j < 3; j++)
                    {
                        string n = Names[f] + (j + 1) + sfx;
                        int i = bones.FindIndex(t => t != null && t.name == n);
                        if (i < 0) { ok = false; break; }
                        Matrix4x4 local = parent * binds[i].inverse;
                        fg.Bone[j] = bones[i];
                        fg.Rest[j] = local.rotation;
                        fg.Offset[j] = local.GetColumn(3);
                        parent = binds[i];
                    }
                    g.fingers[f] = fg;
                }
                if (ok) return g;
            }
            return null;
        }

        /// <param name="radius">Sapın yarıçapı (karakterin kendi ölçüsünde, metre).</param>
        /// <param name="thumbAlong">0 = baş parmak sapı karşıdan sarar, 1 = sap boyunca uzanır (golf).</param>
        public Shape Solve(float radius, float thumbAlong)
        {
            int key = Mathf.RoundToInt(radius * 10000f) * 100 + Mathf.RoundToInt(thumbAlong * 20f);
            if (cache.TryGetValue(key, out Shape s)) return s;

            s = new Shape { Radius = radius, Reach = thumbAlong < 0.7f ? FistReach : PalmReach, Depth = PalmSkin + radius - Squeeze, Pose = new Quaternion[Samples][] };
            float[] thumb = null;
            for (int i = 0; i < Samples; i++)
            {
                float a = Mathf.Lerp(TiltMin, TiltMax, i / (Samples - 1f)) * Mathf.Deg2Rad;
                var q = new Quaternion[15];
                var caps = new List<Capsule>();
                Vector3 c = new Vector3(side * s.Depth, s.Reach, 0f);
                Vector3 dir = new Vector3(0f, Mathf.Sin(a), -Mathf.Cos(a)); // baş parmak tarafına
                for (int f = 0; f < 4; f++) CloseFinger(f, c, dir, radius, q, caps);
                thumb = CloseThumb(c, dir, radius, thumbAlong, caps, thumb, q);
                s.Pose[i] = q;
            }
            cache[key] = s;
            return s;
        }

        /// <summary>Animasyonun yazdığı parmak pozunu kavramaya doğru karıştırır.</summary>
        public void Apply(Shape s, float tilt, float w)
        {
            if (s == null || w <= 0.0005f) return;
            float t = Mathf.InverseLerp(TiltMin, TiltMax, tilt) * (Samples - 1);
            int i = Mathf.Min((int)t, Samples - 2);
            Quaternion[] a = s.Pose[i], b = s.Pose[i + 1];
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < 3; j++)
                {
                    Transform bone = fingers[f].Bone[j];
                    Quaternion q = Quaternion.Slerp(a[f * 3 + j], b[f * 3 + j], t - i);
                    bone.localRotation = w >= 0.999f ? q : Quaternion.Slerp(bone.localRotation, q, w);
                }
        }

        /// <summary>
        /// Duran bir boruyu (direksiyon gibi) tutan elin dönüşünü ve bilek yerini verir.
        /// El, borunun etrafında ön kolun geldiği yöne döner; bilek bükülmeden sarar.
        /// </summary>
        public Quaternion Aim(Shape s, Vector3 point, Vector3 thumbSide, Vector3 forearm, float tilt, float scale, out Vector3 wrist)
        {
            Vector3 along = thumbSide.normalized;
            Vector3 reach = Vector3.ProjectOnPlane(forearm, along).normalized;
            float a = tilt * Mathf.Deg2Rad;
            Vector3 fingerDir = reach * Mathf.Cos(a) + along * Mathf.Sin(a);
            Vector3 thumb = along * Mathf.Cos(a) - reach * Mathf.Sin(a);
            Quaternion q = Quaternion.LookRotation(-thumb, fingerDir);
            wrist = point - q * new Vector3(side * s.Depth, s.Reach, 0f) * scale;
            return q;
        }

        // ------------------------------------------------------------------
        private void CloseFinger(int f, Vector3 c, Vector3 dir, float radius, Quaternion[] q, List<Capsule> caps)
        {
            Finger fg = fingers[f];
            Vector3 pos = fg.Offset[0];
            Quaternion frame = Quaternion.AngleAxis(Gather[f], Vector3.right) * fg.Rest[0];
            Quaternion local0 = frame;
            for (int j = 0; j < 3; j++)
            {
                float len = j < 2 ? fg.Offset[j + 1].magnitude : fg.Tip - fg.R * 0.8f;
                float r = fg.R * (j < 2 ? 1f : TipTaper[f]);
                float curl = j == 0 ? 8f : 4f;
                for (; curl < MaxCurl[j]; curl += 0.5f)
                {
                    Vector3 end = pos + frame * Quaternion.Euler(-(curl + 0.5f), 0f, 0f) * Vector3.up * len;
                    if (LineDistance(pos, end, c, dir) < radius + r - Squeeze) break;
                }
                Quaternion bend = Quaternion.Euler(-curl, 0f, 0f);
                q[f * 3 + j] = (j == 0 ? local0 : fg.Rest[j]) * bend;
                frame = frame * bend;
                Vector3 tip = pos + frame * Vector3.up * len;
                caps.Add(new Capsule { A = pos, B = tip, R = r });
                pos = tip;
                if (j < 2) frame = frame * fg.Rest[j + 1];
            }
        }

        // Baş parmak: kök eklemi üç yönde, öteki ikisi yalnız bükülür. Sapa değen, parmaklara girmeyen en rahat poz aranır.
        private static readonly float[] ThumbLow  = { -55f, -60f, -45f, -55f, -65f };
        private static readonly float[] ThumbHigh = {  40f,  60f,  45f,   8f,   6f };

        private float[] CloseThumb(Vector3 c, Vector3 dir, float radius, float along, List<Capsule> caps, float[] start, Quaternion[] q)
        {
            float[] best = null;
            float bestCost = float.MaxValue;
            if (start != null) Search((float[])start.Clone(), 6f);
            else
                foreach (float x in new[] { -30f, 0f, 25f })
                    foreach (float y in new[] { -30f, 0f, 30f })
                        foreach (float z in new[] { -20f, 0f, 20f })
                            Search(new[] { x, y * side, z * side, -15f, -15f }, 16f);

            ThumbPose(best, q);
            return best;

            void Search(float[] p, float step)
            {
                float cost = ThumbCost(p, c, dir, radius, along, caps);
                while (step > 0.4f)
                {
                    bool better = false;
                    for (int i = 0; i < 5; i++)
                        for (int s = -1; s <= 1; s += 2)
                        {
                            float old = p[i];
                            p[i] = Mathf.Clamp(old + s * step, ThumbLow[i], ThumbHigh[i]);
                            float n = ThumbCost(p, c, dir, radius, along, caps);
                            if (n < cost - 1e-7f) { cost = n; better = true; }
                            else p[i] = old;
                        }
                    if (!better) step *= 0.5f;
                }
                if (cost < bestCost) { bestCost = cost; best = p; }
            }
        }

        private void ThumbPose(float[] p, Quaternion[] q)
        {
            Finger t = fingers[4];
            q[12] = t.Rest[0] * Quaternion.Euler(0f, p[1], p[2]) * Quaternion.Euler(p[0], 0f, 0f);
            q[13] = t.Rest[1] * Quaternion.Euler(p[3], 0f, 0f);
            q[14] = t.Rest[2] * Quaternion.Euler(p[4], 0f, 0f);
        }

        private static readonly Quaternion[] thumbTmp = new Quaternion[15];

        private float ThumbCost(float[] p, Vector3 c, Vector3 dir, float radius, float along, List<Capsule> caps)
        {
            Finger t = fingers[4];
            ThumbPose(p, thumbTmp);
            Vector3 a = t.Offset[0];
            Quaternion q0 = thumbTmp[12], q1 = q0 * thumbTmp[13], q2 = q1 * thumbTmp[14];
            Vector3 b = a + q0 * t.Offset[1];
            Vector3 d = b + q1 * t.Offset[2];
            Vector3 e = d + q2 * Vector3.up * (t.Tip - t.R * 0.8f);
            const float mm = 1000f;
            float r = t.R, want = radius + r - Squeeze;
            if (along < 0.7f) return WrapCost(p, c, dir, radius, caps, a, b, d, e, q1, q2);

            // Uç boğum sapa değer, orta boğum yakın durur; hiçbiri sapın içine girmez
            float cost = Sq((PointDistance(e, c, dir) - want) * mm) * 1.0f
                       + Sq((PointDistance((d + e) * 0.5f, c, dir) - want) * mm) * 0.8f
                       + Sq((PointDistance(d, c, dir) - want) * mm) * 0.25f
                       + Sq(Mathf.Max(0f, want - LineDistance(a, b, c, dir)) * mm) * 1.5f
                       + Sq(Mathf.Max(0f, want - LineDistance(b, d, c, dir)) * mm) * 3f;

            // Parmaklarla iç içe geçmesin
            foreach (Capsule k in caps)
            {
                cost += Sq(Mathf.Max(0f, r * 0.94f + k.R - SegmentDistance(d, e, k.A, k.B)) * mm) * 2.5f;
                cost += Sq(Mathf.Max(0f, r + k.R - SegmentDistance(b, d, k.A, k.B)) * mm) * 1.2f;
            }

            // Parmak içi sapa bakar
            Vector3 pad = q2 * Vector3.back, mid = (d + e) * 0.5f;
            Vector3 toAxis = Vector3.ProjectOnPlane(c - mid, dir).normalized;
            cost += (1f - Vector3.Dot(pad, toAxis)) * 14f;
            pad = q1 * Vector3.back; mid = (b + d) * 0.5f;
            toAxis = Vector3.ProjectOnPlane(c - mid, dir).normalized;
            cost += (1f - Vector3.Dot(pad, toAxis)) * 5f;

            // Golfte sap boyunca aşağı uzanır; diğerlerinde sapı karşıdan sarar
            float run = Vector3.Dot((e - b).normalized, dir);
            cost += Sq(run - Mathf.Lerp(0.12f, 0.93f, along)) * 60f;

            // Rahat eklem açıları
            cost += Sq(p[0] / 30f) * 0.6f + Sq(p[1] / 30f) * 0.8f + Sq(p[2] / 30f) * 0.8f
                  + Sq((p[3] + 14f) / 30f) * 1.2f + Sq((p[4] + 18f) / 30f) * 1.2f;
            return cost;
        }

        /// <summary>
        /// Yumruk kavraması: baş parmak sapı parmakların karşısından dolanır ve işaret/orta parmağın üstüne yaslanır.
        /// İnce sapta parmakların üstüne biner, kalın sapta parmak uçlarının yanında sapa değer.
        /// </summary>
        private float WrapCost(float[] p, Vector3 c, Vector3 dir, float radius, List<Capsule> caps, Vector3 a, Vector3 b, Vector3 d, Vector3 e, Quaternion q1, Quaternion q2)
        {
            const float mm = 1000f;
            float r = fingers[4].R, cost = 0f;
            Vector3 away = Vector3.ProjectOnPlane(new Vector3(side, 0f, 0f), dir).normalized; // avuçtan uzağa
            Vector3 heel = Vector3.ProjectOnPlane(Vector3.down, dir).normalized;              // bileğe doğru

            // En yakın yüzeye (sap ya da parmak) uzaklık: uç yaslanır, hiçbir yer içeri girmez
            float tip = Gap(d, e), mid = Gap(b, d);
            cost += Sq(tip * mm) * (tip < 0f ? 5f : 1.6f) + Sq(Mathf.Min(0f, mid) * mm) * 3f + Sq(Mathf.Max(0f, mid - 0.001f) * mm) * 0.55f;
            cost += Sq(Mathf.Min(0f, LineDistance(a, b, c, dir) - radius - r) * mm) * 1.5f;

            // Uç, avucun karşısına ulaşır ve işaret parmağının hizasında kalır
            Vector3 pr = e - c;
            float ang = Mathf.Atan2(Vector3.Dot(pr, heel), Vector3.Dot(pr, away)) * Mathf.Rad2Deg;
            cost += Sq(Mathf.Max(0f, Mathf.Abs(ang - 12f) - 10f) / 10f) * 5f;
            cost += Sq((Vector3.Dot(pr, dir) - 0.018f) * mm) * 0.10f;

            // Parmak içi sapa döner
            Vector3 m2 = (d + e) * 0.5f, m1 = (b + d) * 0.5f;
            cost += (1f - Vector3.Dot(q2 * Vector3.back, Vector3.ProjectOnPlane(c - m2, dir).normalized)) * 16f;
            cost += (1f - Vector3.Dot(q1 * Vector3.back, Vector3.ProjectOnPlane(c - m1, dir).normalized)) * 6f;

            cost += Sq(p[0] / 30f) * 0.5f + Sq(p[1] / 30f) * 0.6f + Sq(p[2] / 30f) * 0.6f
                  + Sq((p[3] + 34f) / 30f) * 0.7f + Sq((p[4] + 34f) / 30f) * 0.7f;
            return cost;

            float Gap(Vector3 s0, Vector3 s1)
            {
                float g = LineDistance(s0, s1, c, dir) - radius - r + Squeeze;
                foreach (Capsule k in caps) g = Mathf.Min(g, SegmentDistance(s0, s1, k.A, k.B) - k.R - r * 0.96f);
                return g;
            }
        }

        // ------------------------------------------------------------------
        private static float Sq(float v) => v * v;

        private static float PointDistance(Vector3 p, Vector3 c, Vector3 dir) => Vector3.Cross(p - c, dir).magnitude;

        /// <summary>Doğru parçası ile sonsuz sap ekseni arasındaki en kısa uzaklık.</summary>
        private static float LineDistance(Vector3 a, Vector3 b, Vector3 c, Vector3 dir)
        {
            // Eksene dik düzleme izdüşür: nokta-doğru parçası uzaklığına iner
            Vector3 pa = Vector3.ProjectOnPlane(a - c, dir), pb = Vector3.ProjectOnPlane(b - c, dir);
            Vector3 ab = pb - pa;
            float l = ab.sqrMagnitude;
            float t = l < 1e-12f ? 0f : Mathf.Clamp01(-Vector3.Dot(pa, ab) / l);
            return (pa + ab * t).magnitude;
        }

        private static float SegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r), c = Vector3.Dot(d1, r), b = Vector3.Dot(d1, d2);
            float den = a * e - b * b;
            float s = den > 1e-14f ? Mathf.Clamp01((b * f - c * e) / den) : 0f;
            float t = (b * s + f) / e;
            if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
            else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
            return (p1 + d1 * s - (p2 + d2 * t)).magnitude;
        }
    }
}
