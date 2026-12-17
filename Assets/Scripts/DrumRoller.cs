using UnityEngine;

namespace GolfPrototype
{
    /// <summary>
    /// Tamburlu aletlerin (3'lü Mini Tambur, Orta Boy Döner Kafes) döner parçasını gerçek bir teker gibi yuvarlar:
    /// oyuncu yerde yürürken / koşarken aldığı yola göre döner, geri giderken ters yöne döner. Zıplayınca, yüzerken ve dururken dönmez.
    /// Zemine değmeyen tambur çalışmaz: ne döner ne de top toplar.
    /// </summary>
    [DefaultExecutionOrder(60)] // GolfClubPoseAnimator aleti ele yerleştirdikten sonra
    public class DrumRoller : MonoBehaviour
    {
        private const float TouchGap = 0.035f, LeaveGap = 0.055f; // metre; aradaki pay engebede titremeyi önler

        private static readonly RaycastHit[] hits = new RaycastHit[12];

        private Transform owner;
        private FPSController player;
        private float barAngle = 18f; // kafesin iki teli arasındaki açı (derece)
        private Quaternion rest;
        private float radius, halfWidth, angle;
        private Vector3 lastOwner;
        private Quaternion lastYaw = Quaternion.identity;
        private bool hasLast, touched;

        /// <summary>Tambur şu an yerde sürülüyor.</summary>
        public bool OnGround { get; private set; }
        /// <summary>Tamburun altı ile zemin arasındaki boşluk (metre).</summary>
        public float Gap { get; private set; }
        public float Angle => angle;

        public static DrumRoller Attach(Transform drum, FPSController player, int bars)
        {
            var r = drum.gameObject.AddComponent<DrumRoller>();
            r.owner = player.transform;
            r.player = player;
            r.barAngle = 360f / bars;
            r.rest = drum.localRotation;
            r.radius = 0.11f;
            r.halfWidth = 0.15f;
            var mf = drum.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                r.radius = Mathf.Max(b.extents.y, b.extents.z);
                r.halfWidth = b.extents.x;
            }
            return r;
        }

        private void OnEnable()
        {
            hasLast = false;
            OnGround = false;
        }

        private void LateUpdate()
        {
            Vector3 pos = transform.position, axle = transform.right;
            float scale = Mathf.Abs(transform.lossyScale.x), r = radius * scale;

            // Tamburun iki ucunun ve ortasının altına bakılır: hangisi zemine yakınsa tambur ona basar
            float gap = float.MaxValue;
            Vector3 normal = Vector3.up;
            for (int i = -1; i <= 1; i++)
            {
                Vector3 p = pos + axle * (halfWidth * scale * 0.8f * i);
                if (!Ground(p, r, out RaycastHit hit)) continue;
                float g = Vector3.Dot(p - hit.point, hit.normal) - r;
                if (g < gap) { gap = g; normal = hit.normal; }
            }
            Gap = gap;
            bool touching = gap < (touched ? LeaveGap : TouchGap);
            touched = touching;
            OnGround = player.FeetOnGround && touching;

            // Yalnızca oyuncunun gidişi ve dönüşü sayılır: tambur oyuncuya bağlı dursaydı bu karede ne kadar yol alırdı?
            // (Nefes alma, yere inişte çömelme gibi kol ve gövde oynamaları tamburu döndürmez)
            Vector3 moved = pos - (lastOwner + lastYaw * (Quaternion.Inverse(owner.rotation) * (pos - owner.position)));
            lastOwner = owner.position;
            lastYaw = owner.rotation;
            bool follow = hasLast && moved.sqrMagnitude < 1f; // ışınlanma / alet değişimi sayılmaz
            hasLast = true;
            if (!OnGround || !follow) return;

            // Kaymadan yuvarlanma: aks boyunca (yana) gidilen yol tamburu döndürmez
            float turn = Vector3.Dot(Vector3.Cross(normal, moved), axle) / r * Mathf.Rad2Deg;
            if (Mathf.Abs(turn) < 0.02f) return;
            // Teller bir karede aralarının yarısından çok ilerlerse göz kafesi duruyor ya da ters dönüyor sanır:
            // hızlı sürüşte dönüş, gözün izleyebileceği en yüksek hızda tutulur
            // (ekran saniyede 60 kare gösterir; oyun daha hızlı çalışsa da sınır süreye göre hesaplanır)
            float limit = Mathf.Max(0.0001f, barAngle * 0.40f * Mathf.Min(1f, Time.deltaTime * 60f));
            turn = limit * (float)System.Math.Tanh(turn * 0.28f / limit);
            angle = Mathf.Repeat(angle + turn, 360f);
            transform.localRotation = rest * Quaternion.AngleAxis(angle, Vector3.right);
        }

        private bool Ground(Vector3 p, float r, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.45f, Vector3.down, hits, 0.45f + r + 0.4f, ~(1 << 4), QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].normal.y < 0.3f || (owner != null && hits[i].transform.IsChildOf(owner))) continue;
                if (hits[i].point.y > p.y + r * 0.5f) continue; // tamburun üstündeki dal, korkuluk vb. zemin değildir
                if (!found || hits[i].point.y > best.point.y) { best = hits[i]; found = true; }
            }
            return found;
        }
    }
}
