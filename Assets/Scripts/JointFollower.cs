using UnityEngine;

namespace GolfPrototype
{
    /// <summary>
    /// Dirsek ve diz yuvarlak bükülsün diye ElbowMid / KneeMid kemikleri eklem açısının yarısını takip eder.
    /// Animasyon kliplerinde bu hazır gelir; kolu veya bacağı kodla büken her şeyden (alet tutuşu, araba, yüzme) sonra yeniden hesaplanır.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class JointFollower : MonoBehaviour
    {
        private struct Pair { public Transform Lower, Mid; public Quaternion RestLower, RestMid; }

        private readonly Pair[] pairs = new Pair[4];

        public static void Attach(GameObject owner, Transform visual)
        {
            if (owner == null || visual == null) return;
            var f = owner.GetComponent<JointFollower>();
            if (f == null) f = owner.AddComponent<JointFollower>();
            f.Init(visual);
        }

        public void Init(Transform visual)
        {
            string[] lower = { "LowerArm.L", "LowerArm.R", "LowerLeg.L", "LowerLeg.R" };
            string[] mid = { "ElbowMid.L", "ElbowMid.R", "KneeMid.L", "KneeMid.R" };
            for (int i = 0; i < 4; i++) pairs[i] = new Pair { RestLower = Quaternion.identity, RestMid = Quaternion.identity };
            foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
                for (int i = 0; i < 4; i++)
                {
                    if (t.name == lower[i]) pairs[i].Lower = t;
                    else if (t.name == mid[i]) pairs[i].Mid = t;
                }

            foreach (var smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                Transform[] bones = smr.bones;
                Matrix4x4[] binds = smr.sharedMesh.bindposes;
                for (int i = 0; i < 4; i++)
                {
                    if (pairs[i].Lower == null || pairs[i].Mid == null) continue;
                    int p = System.Array.IndexOf(bones, pairs[i].Lower.parent), l = System.Array.IndexOf(bones, pairs[i].Lower), m = System.Array.IndexOf(bones, pairs[i].Mid);
                    if (p < 0 || l < 0 || m < 0) continue;
                    pairs[i].RestLower = (binds[p] * binds[l].inverse).rotation;
                    pairs[i].RestMid = (binds[p] * binds[m].inverse).rotation;
                }
            }
        }

        private void LateUpdate() => Apply();

        public void Apply()
        {
            for (int i = 0; i < 4; i++)
            {
                Pair p = pairs[i];
                if (p.Lower == null || p.Mid == null) continue;
                Quaternion bend = p.Lower.localRotation * Quaternion.Inverse(p.RestLower);
                p.Mid.localRotation = Quaternion.Slerp(Quaternion.identity, bend, 0.5f) * p.RestMid;
            }
        }
    }
}
