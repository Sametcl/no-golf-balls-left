using UnityEngine;

namespace GolfPrototype
{
    // The simulation uses unit-scale bodies so the imported skeleton's bone scales
    // never affect joint anchors or collision radii.
    internal sealed class FriendRagdollPart : MonoBehaviour
    {
        public Rigidbody Body { get; private set; }
        public Transform Bone { get; private set; }
        public CapsuleCollider Shape { get; private set; }
        public Quaternion FallenRotation { get; private set; }
        public float LastSupport { get; private set; }
        public bool HitSomething { get; private set; }
        Quaternion boneOffset;

        public void Init(Transform bone, Vector3 end, float radius, float mass)
        {
            Bone = bone;
            Vector3 segment = end - bone.position;
            transform.SetPositionAndRotation(bone.position, Quaternion.FromToRotation(Vector3.up, segment));
            boneOffset = Quaternion.Inverse(transform.rotation) * bone.rotation;
            Shape = gameObject.AddComponent<CapsuleCollider>();
            // Water is a solid mesh used as a height probe, not a floor for the ragdoll.
            Shape.excludeLayers = FriendCarryController.WaterMask;
            Shape.center = Vector3.up * (segment.magnitude * 0.5f);
            Shape.radius = radius;
            Shape.height = Mathf.Max(radius * 2f, segment.magnitude + radius * 0.65f);
            Body = gameObject.AddComponent<Rigidbody>();
            Body.mass = mass;
            Body.solverIterations = 12;
            Body.solverVelocityIterations = 4;
            Body.angularDamping = 1.1f;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        public void Connect(FriendRagdollPart parent, Vector3 right, Vector3 forward, float min, float max, float swing)
        {
            var joint = gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parent.Body;
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedAnchor = parent.transform.InverseTransformPoint(transform.position);
            joint.axis = transform.InverseTransformDirection(right);
            joint.swingAxis = transform.InverseTransformDirection(forward);
            joint.lowTwistLimit = new SoftJointLimit { limit = min };
            joint.highTwistLimit = new SoftJointLimit { limit = max };
            joint.swing1Limit = new SoftJointLimit { limit = swing };
            joint.swing2Limit = new SoftJointLimit { limit = Mathf.Min(30f, swing) };
            joint.enablePreprocessing = false;
            joint.enableProjection = true;
            joint.projectionDistance = 0.03f;
            joint.projectionAngle = 12f;
        }

        public void Align()
        {
            HitSomething = false;
            LastSupport = float.NegativeInfinity;
            transform.SetPositionAndRotation(Bone.position, Bone.rotation * Quaternion.Inverse(boneOffset));
        }

        public void FollowPhysics(bool pelvis)
        {
            if (pelvis) Bone.position = transform.position;
            Bone.rotation = transform.rotation * boneOffset;
        }

        public void RememberPose(bool pelvis)
        {
            FallenRotation = pelvis ? Bone.rotation : Bone.localRotation;
        }

        void OnCollisionEnter(Collision collision) => CheckSupport(collision);
        void OnCollisionStay(Collision collision) => CheckSupport(collision);

        void CheckSupport(Collision collision)
        {
            HitSomething = true;
            for (int i = 0; i < collision.contactCount; i++)
                if (collision.GetContact(i).normal.y > 0.5f)
                {
                    LastSupport = Time.time;
                    return;
                }
        }
    }
}
