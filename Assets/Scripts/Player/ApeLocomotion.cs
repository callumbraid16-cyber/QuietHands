using System;
using UnityEngine;

namespace QuietHands
{
    /// <summary>
    /// Moves the player only by pushing off surfaces with the hands.
    /// A hand that presses into a surface stays planted there, and the body moves to make up the difference.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ApeLocomotion : MonoBehaviour
    {
        [Serializable]
        public class Hand
        {
            public Transform controller;
            public Vector3 palmOffset;
            [NonSerialized] public Vector3 position;
            [NonSerialized] public Vector3 normal;
            [NonSerialized] public bool planted;
            [NonSerialized] public Collider surface;
            [NonSerialized] public Vector3 lastLocalTarget;
            [NonSerialized] public float quietUntil;
        }

        public Transform head;
        public Hand left = new Hand();
        public Hand right = new Hand();
        public LayerMask surfaces = ~(1 << HallDoor.Layer);

        [Header("Feel")]
        public float armLength = 1.35f;
        public float handRadius = 0.05f;
        public float headRadius = 0.13f;
        public float jumpMultiplier = 1.12f;
        public float maxLaunchSpeed = 6.5f;
        public float minLaunchSpeed = 0.35f;
        public float maxPushSpeed = 9f;
        public float unstickDistance = 0.9f;

        /// <summary>Hand (true = left), place, impact speed in m/s and the surface that was hit.</summary>
        public event Action<bool, Vector3, float, Collider> Slapped;

        public Rigidbody Body { get; private set; }
        public bool Frozen { get; set; }
        public bool AnyHandPlanted => left.planted || right.planted;

        const float Skin = 0.004f;
        const int HistoryLength = 6;
        readonly Vector3[] history = new Vector3[HistoryLength];
        readonly Collider[] overlaps = new Collider[8];
        readonly RaycastHit[] hits = new RaycastHit[12];
        int historyIndex, historyCount;
        bool wasPushing;
        float clock;

        void Awake() { Setup(); }

        public void Setup()
        {
            Body = GetComponent<Rigidbody>();
            Body.useGravity = true;
            Body.freezeRotation = true;
            Body.drag = 0;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            ResetHands();
        }

        public void ResetHands()
        {
            foreach (var hand in new[] { left, right })
            {
                if (hand.controller == null) continue;
                hand.planted = false;
                hand.position = Target(hand);
                hand.lastLocalTarget = transform.InverseTransformPoint(hand.position);
            }
            historyCount = 0;
            wasPushing = false;
        }

        public void Teleport(Vector3 feet, float yaw)
        {
            transform.rotation = Quaternion.Euler(0, yaw - head.localEulerAngles.y, 0);
            var offset = head.position - transform.position;
            transform.position = feet - new Vector3(offset.x, 0, offset.z);
            Body.position = transform.position;
            Body.velocity = Vector3.zero;
            ResetHands();
        }

        /// <summary>Moves the player and their hands together without disturbing what they are doing, for the lift.</summary>
        public void Shift(Vector3 by)
        {
            transform.position += by;
            Body.position = transform.position;
            left.position += by;
            right.position += by;
            Physics.SyncTransforms();
        }

        void FixedUpdate() { Step(Time.fixedDeltaTime); }

        /// <summary>One physics step. Public so that tests can drive it without a headset.</summary>
        public void Step(float dt)
        {
            if (left.controller == null || right.controller == null || head == null) return;
            clock += dt;
            if (Frozen)
            {
                Body.velocity = Vector3.zero;
                ResetHands();
                return;
            }

            var pushLeft = MoveHand(left, true, dt);
            var pushRight = MoveHand(right, false, dt);
            var pushing = left.planted || right.planted;

            if (pushing)
            {
                var push = left.planted && right.planted ? (pushLeft + pushRight) * 0.5f : pushLeft + pushRight;
                push = LimitByHead(push);
                var velocity = Vector3.ClampMagnitude(push / dt, maxPushSpeed);
                // Cancels the gravity that the physics step is about to add, so a planted hand holds you up.
                Body.velocity = velocity - Physics.gravity * dt;
                Remember(velocity);
            }
            else if (wasPushing)
            {
                var launch = Average() * jumpMultiplier;
                Body.velocity = launch.magnitude < minLaunchSpeed ? Vector3.zero : Vector3.ClampMagnitude(launch, maxLaunchSpeed);
                historyCount = 0;
            }
            wasPushing = pushing;
        }

        Vector3 Target(Hand hand)
        {
            var wanted = hand.controller.TransformPoint(hand.palmOffset);
            return head.position + Vector3.ClampMagnitude(wanted - head.position, armLength);
        }

        Vector3 MoveHand(Hand hand, bool isLeft, float dt)
        {
            var target = Target(hand);
            var local = transform.InverseTransformPoint(target);
            var handVelocity = transform.TransformVector(local - hand.lastLocalTarget) / dt + (hand.planted ? Vector3.zero : Body.velocity);
            hand.lastLocalTarget = local;

            if (hand.planted)
            {
                var stillThere = hand.surface != null && hand.surface.enabled && hand.surface.gameObject.activeInHierarchy;
                var beyond = Vector3.Dot(target - hand.position, hand.normal) < 0.001f;
                if (stillThere && beyond && (target - hand.position).sqrMagnitude < unstickDistance * unstickDistance)
                    return hand.position - target;
                hand.planted = false;
                if (stillThere && beyond) { hand.position = target; return Vector3.zero; }
            }

            var move = target - hand.position;
            var distance = move.magnitude;
            if (distance < 1e-5f) return Vector3.zero;
            var direction = move / distance;

            if (Cast(hand.position, handRadius, direction, distance + Skin, out var hit))
            {
                hand.position += direction * Mathf.Max(0, hit.distance - Skin);
                hand.normal = hit.normal;
                hand.surface = hit.collider;
                hand.planted = true;
                var impact = Mathf.Max(0, -Vector3.Dot(handVelocity, hit.normal));
                if (impact > 0.15f && clock >= hand.quietUntil)
                {
                    hand.quietUntil = clock + 0.12f;
                    Slapped?.Invoke(isLeft, hit.point, impact, hit.collider);
                }
                return hand.position - target;
            }
            hand.position = target;
            return Vector3.zero;
        }

        /// <summary>Stops a push from driving the head through a wall or ceiling.</summary>
        Vector3 LimitByHead(Vector3 push)
        {
            for (var i = 0; i < 2; i++)
            {
                var distance = push.magnitude;
                if (distance < 1e-5f) return push;
                if (!Cast(head.position, headRadius * 0.9f, push / distance, distance + Skin, out var hit)) return push;
                var into = Vector3.Dot(push, hit.normal);
                if (into >= 0) return push;
                push -= hit.normal * (into + Mathf.Min(-into, Mathf.Max(0, hit.distance - Skin)));
            }
            return push;
        }

        bool Cast(Vector3 from, float radius, Vector3 direction, float distance, out RaycastHit best)
        {
            best = default;
            var found = false;
            var count = Physics.SphereCastNonAlloc(from, radius, direction, hits, distance, surfaces, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.collider.attachedRigidbody == Body) continue;
                // A zero distance means the sphere began inside the collider, which gives no usable normal.
                if (h.distance <= 0f) continue;
                if (found && h.distance >= best.distance) continue;
                best = h;
                found = true;
            }
            return found;
        }

        /// <summary>True if the head has been pushed inside something solid, used to black out the view.</summary>
        public bool HeadInsideWall()
        {
            var n = Physics.OverlapSphereNonAlloc(head.position, 0.05f, overlaps, surfaces, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < n; i++) if (overlaps[i].attachedRigidbody != Body) return true;
            return false;
        }

        void Remember(Vector3 velocity)
        {
            history[historyIndex] = velocity;
            historyIndex = (historyIndex + 1) % HistoryLength;
            historyCount = Mathf.Min(historyCount + 1, HistoryLength);
        }

        Vector3 Average()
        {
            if (historyCount == 0) return Vector3.zero;
            var sum = Vector3.zero;
            for (var i = 1; i <= historyCount; i++) sum += history[(historyIndex - i + HistoryLength) % HistoryLength];
            return sum / historyCount;
        }
    }
}
