using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GolfPrototype
{
    // A single dynamic mesh holds the launch gust, the rolling wake and the detached flecks.
    internal sealed class FriendWindTrail : MonoBehaviour
    {
        const float Lifetime = 0.24f;
        const int Steps = 24;
        struct Sample { public Vector3 position; public float time; }
        readonly Sample[] history = new Sample[96];
        readonly Vector3[] path = new Vector3[Steps + 1];
        readonly Vector3[] curve = new Vector3[Steps + 1];
        readonly List<Vector3> vertices = new List<Vector3>(768);
        readonly List<Vector4> tangents = new List<Vector4>(768);
        readonly List<Vector3> profile = new List<Vector3>(768);
        readonly List<int> triangles = new List<int>(1800);
        Mesh mesh;
        Material material;
        MeshRenderer view;
        int first, count;
        Vector3 launchPoint, launchDir, right, launchUp;
        float power, speed, lastAirTime;
        Matrix4x4 toLocal;

        void Awake()
        {
            Shader shader = Resources.Load<Shader>("FriendWind");
            if (shader == null) return;
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            mesh = new Mesh { name = "WindWake", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            view = gameObject.AddComponent<MeshRenderer>();
            view.sharedMaterial = material;
            view.shadowCastingMode = ShadowCastingMode.Off;
            view.receiveShadows = false;
            view.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            view.enabled = false;
        }

        public void Draw(Vector3 centre, Vector3 velocity, float age, bool airborne)
        {
            if (view == null) return;
            if (airborne)
            {
                if (count == 0)
                {
                    launchPoint = centre;
                    launchDir = velocity.normalized;
                    right = Vector3.Cross(Vector3.up, launchDir).normalized;
                    if (right.sqrMagnitude < 0.5f) right = Vector3.right;
                    launchUp = Vector3.Cross(launchDir, right);
                    speed = velocity.magnitude;
                }
                speed = Mathf.Lerp(speed, velocity.magnitude, 1f - Mathf.Exp(-14f * Time.deltaTime));
                power = Mathf.InverseLerp(3f, 16f, speed);
                Record(centre, age);
                lastAirTime = age;
            }
            float after = (age - lastAirTime) / 0.17f;
            if (count < 2 || after >= 1f)
            {
                view.enabled = false;
                return;
            }

            vertices.Clear();
            tangents.Clear();
            profile.Clear();
            triangles.Clear();
            toLocal = transform.worldToLocalMatrix;
            Resample();
            Vector3 up = Vector3.Cross((path[0] - path[Steps]).normalized, right);
            float strength = Mathf.SmoothStep(0f, 1f, age / 0.13f) * (0.55f + power * 0.45f) * (1f - after);
            if (age < 0.39f) LaunchGust(age / 0.39f, strength);
            Wake(age, up, strength);
            Flecks(age, up, strength);
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, profile);
            mesh.SetUVs(1, tangents);
            mesh.SetTriangles(triangles, 0);
            view.enabled = triangles.Count > 0;
        }

        // Keep the real recent trajectory. Each sample remains in world space even as the ragdoll rolls.
        void Record(Vector3 centre, float age)
        {
            while (count >= history.Length || (count > 1 && history[(first + 1) % history.Length].time < age - Lifetime))
            {
                first = (first + 1) % history.Length;
                count--;
            }
            history[(first + count) % history.Length] = new Sample { position = centre, time = age };
            count++;
        }

        void Resample()
        {
            int k = count - 1;
            float duration = Mathf.Min(lastAirTime * 0.84f, Lifetime);
            for (int j = 0; j <= Steps; j++)
            {
                float time = lastAirTime - duration * j / Steps;
                while (k > 1 && history[(first + k - 1) % history.Length].time > time) k--;
                Sample a = history[(first + k - 1) % history.Length], b = history[(first + k) % history.Length];
                path[j] = Vector3.Lerp(a.position, b.position, Mathf.InverseLerp(a.time, b.time, time));
            }
        }

        // Broken, unequal crescents expand at the release point, then dissipate behind the golfer.
        void LaunchGust(float t, float strength)
        {
            float radius = (0.38f + 0.96f * (1f - (1f-t) * (1f-t))) * (0.74f + 0.26f * power);
            Vector3 origin = launchPoint + launchDir * (0.38f + t * 0.68f);
            float fade = strength * (1f - Mathf.SmoothStep(0f, 1f, t));
            for (int i = 0; i < 5; i++)
            {
                float start = i * 1.2566f + t * 0.92f;
                float span = i % 2 == 0 ? 1.09f : 0.66f;
                for (int j = 0; j <= 16; j++)
                {
                    float u = j / 16f;
                    float angle = start + span * u;
                    Vector3 radial = right * Mathf.Cos(angle) + launchUp * Mathf.Sin(angle);
                    curve[j] = origin + radial * (radius + u * 0.14f) - launchDir * (u * u * 0.48f);
                }
                Stroke(16, i % 2 == 0 ? 0.144f : 0.075f, fade, 0.38f);
            }
        }

        Vector3 AlongPath(float fraction)
        {
            float f = Mathf.Clamp01(fraction) * Steps;
            int k = Mathf.Min((int)f, Steps - 1);
            return Vector3.Lerp(path[k], path[k + 1], f - k);
        }

        void Wake(float age, Vector3 up, float strength)
        {
            // Stagger the wisps so each one peels off, travels down the wake and evaporates.
            for (int i = 0; i < 5; i++)
            {
                float tick = age * (2.6f + 0.18f * i) + i * 0.618f;
                float t = Mathf.Repeat(tick, 1f);
                float seed = i * 2.4f + Mathf.Floor(tick) * 1.5f;
                float sweep = (i % 2 == 0 ? 1f : -1f) * (0.88f + 0.48f * Mathf.Cos(seed));
                float span = (0.35f + 0.19f * Mathf.Sin(t * Mathf.PI)) * (1f - 0.08f * (i % 3));
                for (int j = 0; j <= Steps; j++)
                {
                    float u = j / (float)Steps;
                    float a = seed + sweep * (t * 0.68f + u * u);
                    float radius = 0.31f + 0.33f * t + (0.24f + power * 0.21f) * u;
                    Vector3 radial = right * Mathf.Cos(a) + up * Mathf.Sin(a);
                    curve[j] = AlongPath(0.015f + t * 0.51f + u * span) + radial * radius;
                }
                float width = (0.12f + power * 0.10f) * (1f - 0.13f * (i % 3));
                Stroke(Steps, width, strength * Mathf.Sin(t * Mathf.PI), 0.88f);
            }
        }

        void Flecks(float age, Vector3 up, float strength)
        {
            // Each dash starts at a different radius and drifts outwards along the wake.
            for (int i = 0; i < 12; i++)
            {
                float tick = age * (3.1f + 0.29f * (i % 5)) + i * 0.618f;
                float t = Mathf.Repeat(tick, 1f);
                float angle = i * 2.4f + Mathf.Floor(tick) * 1.7f;
                Vector3 radial = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                Vector3 tangent = up * Mathf.Cos(angle) - right * Mathf.Sin(angle);
                float length = 0.056f + (i % 4) * 0.047f;
                float r = 0.33f + (i % 3) * 0.12f + t * (0.24f + 0.38f * power);
                for (int j = 0; j <= 4; j++)
                {
                    float u = j * 0.25f;
                    curve[j] = AlongPath(t * 0.75f + u * length) + radial * (r + 0.12f * u)
                        + tangent * (0.12f * t + u * u * 0.055f);
                }
                Stroke(4, 0.022f + (i % 3) * 0.009f, strength * Mathf.Sin(t * Mathf.PI) * 0.91f, 0.08f);
            }
        }

        // The shader expands this centreline into a view-facing ribbon for each camera.
        void Stroke(int steps, float width, float alpha, float softness)
        {
            if (alpha < 0.015f) return;
            for (int j = 0; j <= steps; j++)
            {
                float t = j / (float)steps;
                float shape = 4f * t * (1f - t) * (1.25f - 0.82f * t);
                float fade = Mathf.SmoothStep(0f, 1f, t * 6f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.48f) * 1.92f));
                Vector3 local = toLocal.MultiplyPoint3x4(curve[j]);
                Vector3 d = (curve[Mathf.Min(steps, j + 1)] - curve[Mathf.Max(0, j - 1)]).normalized;
                float half = width * shape * 0.5f;
                int n = vertices.Count;
                vertices.Add(local); vertices.Add(local);
                tangents.Add(new Vector4(d.x, d.y, d.z, -half));
                tangents.Add(new Vector4(d.x, d.y, d.z, half));
                profile.Add(new Vector3(-1f, alpha * fade, softness));
                profile.Add(new Vector3(1f, alpha * fade, softness));
                if (j == 0) continue;
                triangles.Add(n - 2); triangles.Add(n - 1); triangles.Add(n);
                triangles.Add(n); triangles.Add(n - 1); triangles.Add(n + 1);
            }
        }

        void OnDisable()
        {
            count = first = 0;
            if (view != null) view.enabled = false;
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }
    }
}
