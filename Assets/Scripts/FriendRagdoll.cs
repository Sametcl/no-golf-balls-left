using System.Collections.Generic;
using UnityEngine;

namespace GolfPrototype
{
    internal sealed class FriendRagdoll
    {
        const float RestTime = 2.5f, RiseTime = 0.85f;
        readonly List<FriendRagdollPart> parts = new List<FriendRagdollPart>(11);
        readonly GameObject simulation;
        readonly FriendWindTrail wind;
        readonly Animator animator;
        readonly Transform root;
        readonly FriendRagdollPart hips, chest;
        readonly List<FlightLimbs> limbs = new List<FlightLimbs>(2);
        readonly JointFollower joints;
        readonly List<RecoveryLeg> legs = new List<RecoveryLeg>(2);
        float landedAt, risingSince, launchedAt;
        Vector3 fallenHips, releaseOffset;
        bool submerged, flailing;
        Quaternion chestFrame, hipFrame;
        public bool Flying => simulation.activeSelf;
        public bool Rising { get; private set; }
        public Vector3 Position => hips.transform.position;

        public FriendRagdoll(Transform root, Animator animator)
        {
            this.root = root;
            this.animator = animator;
            simulation = new GameObject("FriendPhysics");
            simulation.SetActive(false);
            simulation.transform.SetParent(root, false);
            wind = simulation.AddComponent<FriendWindTrail>();
            JointFollower.Attach(root.gameObject, animator.transform);
            joints = root.GetComponent<JointFollower>();
            var bones = new Dictionary<string, Transform>();
            foreach (Transform bone in animator.GetComponentsInChildren<Transform>(true)) bones[bone.name] = bone;

            FriendRagdollPart Add(string name, Vector3 end, float radius, float mass,
                FriendRagdollPart parent = null, float min = -30f, float max = 30f, float swing = 22f)
            {
                // Ignore Raycast keeps the puppet out of the player's targeting and ground probes.
                var go = new GameObject("Physics_" + name) { layer = LayerMask.NameToLayer("Ignore Raycast") };
                go.transform.SetParent(simulation.transform, false);
                var part = go.AddComponent<FriendRagdollPart>();
                part.Init(bones[name], end, radius, mass);
                if (parent != null) part.Connect(parent, root.right, root.forward, min, max, swing);
                parts.Add(part);
                return part;
            }

            hips = Add("Hips", bones["Chest"].position, 0.135f, 7f);
            chest = Add("Chest", bones["Neck"].position, 0.145f, 8f, hips);
            Add("Head", bones["Head"].position + Vector3.up * 0.38f, 0.215f, 4f, chest, -35f, 35f, 30f);
            foreach (string side in new[] { ".L", ".R" })
            {
                var arm = Add("UpperArm" + side, bones["LowerArm" + side].position, 0.058f, 1.6f, chest, -105f, 70f, 75f);
                var forearm = Add("LowerArm" + side, bones["Hand" + side].position, 0.052f, 1.2f, arm, -110f, 8f, 12f);
                var leg = Add("UpperLeg" + side, bones["LowerLeg" + side].position, 0.084f, 4f, hips, -85f, 35f, 40f);
                var shin = Add("LowerLeg" + side, bones["Foot" + side].position, 0.073f, 2.5f, leg, -8f, 115f, 8f);
                limbs.Add(new FlightLimbs(side == ".L" ? -1f : 1f, arm.Body, forearm.Body, leg.Body, shin.Body));
                legs.Add(new RecoveryLeg { Thigh = leg.Bone, Shin = bones["LowerLeg" + side], Foot = bones["Foot" + side] });
            }
        }

        public void Launch(Vector3 velocity, Collider owner, Vector3 carryOffset)
        {
            animator.enabled = false;
            joints.enabled = true;
            landedAt = -1f;
            launchedAt = Time.time;
            releaseOffset = carryOffset;
            foreach (var part in parts) part.Align();
            chestFrame = Quaternion.Inverse(chest.transform.rotation) * root.rotation;
            hipFrame = Quaternion.Inverse(hips.transform.rotation) * root.rotation;
            flailing = true;
            simulation.SetActive(true);
            // Spin about the whole body's centre of mass so rotation adds no sideways launch speed.
            Vector3 centre = Vector3.zero;
            float totalMass = 0f;
            foreach (var part in parts)
            {
                centre += part.Body.worldCenterOfMass * part.Body.mass;
                totalMass += part.Body.mass;
            }
            centre /= totalMass;
            Vector3 spin = root.right * 0.95f + root.forward * 0.18f;
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                // Unity restores the previous angular limit when the body is reactivated.
                part.Body.maxAngularVelocity = 3.5f;
                Physics.IgnoreCollision(part.Shape, owner);
                // The stylized head and shoulder shapes overlap in the default pose.
                for (int j = 0; j < i; j++) Physics.IgnoreCollision(part.Shape, parts[j].Shape);
                part.Body.linearVelocity = velocity + Vector3.Cross(spin, part.Body.worldCenterOfMass - centre);
                part.Body.angularVelocity = spin;
            }
            foreach (var limb in limbs) limb.SetFlightLimits(true);
        }

        public static float WaterDepth(Vector3 point)
        {
            return Physics.Raycast(point + Vector3.up * 25f, Vector3.down, out var surface, 26f,
                FriendCarryController.WaterMask, QueryTriggerInteraction.Ignore) ? surface.point.y - point.y : 0f;
        }

        public void FixedUpdate()
        {
            // A single surface sample for the whole puppet keeps limbs from pulling against each other.
            SetSubmerged(WaterDepth(hips.Body.worldCenterOfMass) > 0f);
            if (!flailing) return;
            foreach (var part in parts)
            {
                if (!submerged && !part.HitSomething) continue;
                flailing = false;
                foreach (var limb in limbs) limb.SetFlightLimits(false);
                return;
            }
            float age = Time.time - launchedAt;
            foreach (var limb in limbs)
                limb.Flap(age, chest.Body.rotation * chestFrame, hips.Body.rotation * hipFrame);
        }

        // Drive the actual jointed bodies, keeping the rendered limbs and colliders together.
        sealed class FlightLimbs
        {
            readonly Rigidbody arm, forearm, thigh, shin;
            readonly float side;

            public FlightLimbs(float side, Rigidbody arm, Rigidbody forearm, Rigidbody thigh, Rigidbody shin)
            {
                this.side = side;
                this.arm = arm;
                this.forearm = forearm;
                this.thigh = thigh;
                this.shin = shin;
            }

            public void SetFlightLimits(bool active)
            {
                arm.maxAngularVelocity = forearm.maxAngularVelocity = active ? 12f : 3.5f;
                thigh.maxAngularVelocity = shin.maxAngularVelocity = active ? 8f : 3.5f;
            }

            public void Flap(float age, Quaternion torso, Quaternion pelvis)
            {
                float strength = Mathf.SmoothStep(0f, 1f, age / 0.16f);
                float phase = age * (Mathf.PI * 2f * 1.72f) + side * 0.65f;
                float sweep = 62f + 44f * Mathf.Sin(phase);
                float bend = 38f + 22f * Mathf.Sin(phase - 0.9f);
                Quaternion shoulder = torso * Quaternion.AngleAxis(side * sweep, Vector3.forward);
                Drive(arm, shoulder * Vector3.down, strength);
                Drive(forearm, shoulder * Quaternion.AngleAxis(-bend, Vector3.right) * Vector3.down, strength);

                float kick = side * Mathf.Sin(age * 9f);
                Quaternion hip = pelvis * Quaternion.AngleAxis(side * 13f, Vector3.forward);
                Drive(thigh, hip * Quaternion.AngleAxis(-28f - 23f * kick, Vector3.right) * Vector3.down, strength);
                Drive(shin, hip * Quaternion.AngleAxis(28f - 15f * kick, Vector3.right) * Vector3.down, strength);
            }

            static void Drive(Rigidbody body, Vector3 target, float strength)
            {
                Vector3 axis = body.rotation * Vector3.up;
                Vector3 error = Vector3.Cross(axis, target);
                Vector3 speed = Vector3.ProjectOnPlane(body.angularVelocity, axis);
                body.AddTorque((error * 1250f - speed * 52f) * strength, ForceMode.Acceleration);
            }
        }

        void SetSubmerged(bool underwater)
        {
            if (underwater == submerged) return;
            submerged = underwater;
            foreach (var part in parts)
            {
                part.Body.linearDamping = underwater ? 4f : 0f;
                part.Body.angularDamping = underwater ? 5f : 1.1f;
            }
        }

        public bool CanRise()
        {
            bool supported = false;
            foreach (var part in parts)
                if (Time.time - part.LastSupport < 0.12f || part.Body.IsSleeping()) supported = true;
            if (!supported) landedAt = -1f;
            else if (landedAt < 0f) landedAt = Time.time;
            return landedAt >= 0f && Time.time - landedAt >= RestTime && Mathf.Abs(hips.Body.linearVelocity.y) < 1.5f;
        }

        public void StandAt(Vector3 feet)
        {
            FollowPhysics();
            fallenHips = hips.Bone.position;
            foreach (var part in parts) part.RememberPose(part == hips);
            foreach (var leg in legs) leg.Fallen = new Pose(leg.Foot.position, leg.Foot.rotation);
            Reset();
            root.position = feet;
            animator.Rebind();
            animator.SetBool("IsSwimming", false);
            animator.SetBool("IsGrounded", true);
            animator.SetBool("Jumped", false);
            risingSince = Time.time;
            Rising = true;
            joints.enabled = true;
        }

        public void Reset()
        {
            SetSubmerged(false);
            simulation.SetActive(false);
            joints.enabled = false;
            animator.enabled = true;
            Rising = false;
        }

        void FollowPhysics()
        {
            // Apply parents first. The skeleton retains its exact limb lengths even on hard impacts.
            foreach (var part in parts) part.FollowPhysics(part == hips);
            // Ease out of the hand position while the colliders start clear of the player.
            hips.Bone.position += releaseOffset * (1f - Mathf.SmoothStep(0f, 1f, (Time.time - launchedAt) / 0.16f));
        }

        public void LateUpdate()
        {
            if (Flying)
            {
                FollowPhysics();
                Vector3 centre = Vector3.Lerp(hips.Bone.position, chest.Bone.position, 0.65f);
                wind.Draw(centre, hips.Body.linearVelocity, Time.time - launchedAt, flailing);
            }
            if (!Rising) return;
            float t = Mathf.Clamp01((Time.time - risingSince) / RiseTime);
            if (t >= 1f) { Rising = false; joints.enabled = false; return; }
            foreach (var leg in legs) leg.Idle = new Pose(leg.Foot.position, leg.Foot.rotation);
            float straighten = Mathf.SmoothStep(0f, 1f, t);
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 1f, t));
            hips.Bone.position = Vector3.Lerp(fallenHips, hips.Bone.position, rise);
            hips.Bone.rotation = Quaternion.Slerp(hips.FallenRotation, hips.Bone.rotation, straighten);
            for (int i = 1; i < parts.Count; i++)
            {
                var part = parts[i];
                part.Bone.localRotation = Quaternion.Slerp(part.FallenRotation, part.Bone.localRotation, straighten);
            }
            foreach (var leg in legs) leg.Plant(root, t);
        }

        // Pull the feet under the body first, then extend the knees as the pelvis rises.
        sealed class RecoveryLeg
        {
            public Transform Thigh, Shin, Foot;
            public Pose Fallen, Idle;

            public void Plant(Transform root, float t)
            {
                float tuck = Mathf.SmoothStep(0f, 1f, t / 0.68f);
                Vector3 target = Vector3.Lerp(Fallen.position, Idle.position, tuck);
                if (Physics.Raycast(target + Vector3.up * 0.42f, Vector3.down, out var hit, 0.85f,
                    Physics.DefaultRaycastLayers & ~FriendCarryController.WaterMask, QueryTriggerInteraction.Ignore))
                    target.y = Mathf.Max(target.y, hit.point.y + 0.08f);
                Vector3 pole = Vector3.Lerp(Shin.position, Thigh.position + root.forward + Vector3.up * 0.45f, tuck);
                float weight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.84f, 1f, t));
                GolfClubPoseAnimator.SolveTwoBone(Thigh, Shin, Foot, target, pole, weight);
                Foot.rotation = Quaternion.Slerp(Fallen.rotation, Idle.rotation, tuck);
            }
        }
    }
}
