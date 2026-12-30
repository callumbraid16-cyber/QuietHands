// The hand, head and jump handling here is adapted from GorillaLocomotion, Copyright (c) 2021 Another-Axiom,
// used under the MIT License. The full text is in Assets/StreamingAssets/THIRD-PARTY-LICENCES.txt.
using System;
using UnityEngine;

namespace QuietHands
{
    /// <summary>
    /// Moves the player only by pushing off surfaces with the hands.
    /// It runs every frame, so the hands never lag behind the headset. A hand that touches something stays where it
    /// touched, and the body moves to make up the difference. Let go while moving and you keep that speed.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(10)]
    public class ApeLocomotion : MonoBehaviour
    {
        [Serializable]
        public class Hand
        {
            public Transform controller;
            public Vector3 palmOffset;
            [NonSerialized] public Vector3 position;
            [NonSerialized] public bool planted;
            [NonSerialized] public Vector3 normal;
            [NonSerialized] public Collider surface;
            [NonSerialized] public Vector3 lastLocalTarget;
            [NonSerialized] public float quietUntil;
        }

        public Transform head;
        public Hand left = new Hand();
        public Hand right = new Hand();
        public LayerMask surfaces = ~(1 << HallDoor.Layer);

        [Header("Feel")]
        public float armLength = 1.5f;
        public float handRadius = 0.05f;
        public float headRadius = 0.13f;
        public float jumpMultiplier = 1.1f;
        public float maxLaunchSpeed = 6.5f;
        public float minLaunchSpeed = 0.4f;
        public float unstickDistance = 1f;
        /// <summary>How much a hand slides when both are down. It stops two hands from fighting each other.</summary>
        public float slide = 0.03f;

        /// <summary>Hand (true = left), place, impact speed in m/s and the surface that was hit.</summary>
        public event Action<bool, Vector3, float, Collider> Slapped;

        public Rigidbody Body { get; private set; }
        public bool AnyHandPlanted => left.planted || right.planted;

        bool frozen;
        /// <summary>Held still, without even falling.</summary>
        public bool Frozen
        {
            get => frozen;
            set
            {
                frozen = value;
                if (Body == null) return;
                Body.useGravity = !value;
                if (value) Body.velocity = Vector3.zero;
            }
        }

        const float Precision = 0.995f, HoldSlide = 0.001f, Grip = 0.015f, Skin = 0.004f;
        const int HistoryLength = 8;
        readonly Vector3[] history = new Vector3[HistoryLength];
        readonly Collider[] overlaps = new Collider[8];
        readonly RaycastHit[] hits = new RaycastHit[16];
        int historyIndex;
        Vector3 average, lastPosition, lastHead;
        float clock, freeUntil;

        void Awake()
        {
            // As often as the headset draws. Any slower and the body judders between frames.
            Time.fixedDeltaTime = 1f / 72f;
            Setup();
        }

        public void Setup()
        {
            Body = GetComponent<Rigidbody>();
            Body.useGravity = !frozen;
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
                if (hand.controller == null || head == null) continue;
                hand.planted = false;
                hand.position = Target(hand);
                hand.lastLocalTarget = transform.InverseTransformPoint(hand.position);
            }
            Array.Clear(history, 0, HistoryLength);
            average = Vector3.zero;
            lastPosition = transform.position;
            if (head != null) lastHead = head.position;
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
            lastPosition += by;
            lastHead += by;
            Physics.SyncTransforms();
        }

        /// <summary>Throws the body, for the monster player's lunge.</summary>
        public void Launch(Vector3 velocity)
        {
            if (frozen) return;
            // The hands let go for a moment, or they would catch the floor and stop it.
            freeUntil = clock + .18f;
            ResetHands();
            Body.velocity = velocity;
        }

        void Update() { Step(Time.deltaTime); }

        /// <summary>One frame of movement. Public so that tests can drive it without a headset.</summary>
        public void Step(float dt)
        {
            if (left.controller == null || right.controller == null || head == null || dt <= 0) return;
            clock += dt;
            if (frozen)
            {
                Body.velocity = Vector3.zero;
                ResetHands();
                return;
            }

            if (clock < freeUntil) { ResetHands(); return; }

            bool leftWas = left.planted, rightWas = right.planted;
            // Look a little below the hand too, so that a hand resting on something keeps hold as gravity pulls.
            var sag = Vector3.down * 2 * 9.8f * Mathf.Min(dt, .033f) * Mathf.Min(dt, .033f);
            var leftHit = First(left, sag, leftWas, out var pushLeft, out var leftNormal, out var leftPoint);
            var rightHit = First(right, sag, rightWas, out var pushRight, out var rightNormal, out var rightPoint);
            Impact(left, true, leftHit, leftNormal, leftPoint, dt);
            Impact(right, false, rightHit, rightNormal, rightPoint, dt);
            if (leftHit || rightHit) Body.velocity = Vector3.zero;

            var both = (leftHit || leftWas) && (rightHit || rightWas);
            var push = LimitByHead(both ? (pushLeft + pushRight) / 2 : pushLeft + pushRight);
            if (push != Vector3.zero) transform.position += push;
            lastHead = head.position;

            leftHit |= Settle(left, both);
            rightHit |= Settle(right, both);

            // Speed is averaged over the last few frames, so that a jump follows the whole push and not its last twitch.
            historyIndex = (historyIndex + 1) % HistoryLength;
            var speed = (transform.position - lastPosition) / dt;
            average += (speed - history[historyIndex]) / HistoryLength;
            history[historyIndex] = speed;
            lastPosition = transform.position;
            left.planted = leftHit && !Stuck(left);
            right.planted = rightHit && !Stuck(right);
            // The speed is handed over on letting go. Drifting on it while still holding would tear the hand off a wall.
            if (left.planted || right.planted) Body.velocity = Vector3.zero;
            else if ((leftWas || rightWas || leftHit || rightHit) && average.magnitude > minLaunchSpeed)
                Body.velocity = Vector3.ClampMagnitude(average * jumpMultiplier, maxLaunchSpeed);
        }

        Vector3 Target(Hand hand)
        {
            var wanted = hand.controller.TransformPoint(hand.palmOffset);
            return head.position + Vector3.ClampMagnitude(wanted - head.position, armLength);
        }

        /// <summary>Does this hand touch something on its way, and how far must the body move to leave it there?</summary>
        bool First(Hand hand, Vector3 sag, bool held, out Vector3 push, out Vector3 normal, out Vector3 point)
        {
            var target = Target(hand);
            push = Vector3.zero;
            var move = target - hand.position + sag;
            // Just touching counts as taking hold.
            if (!held && move.sqrMagnitude > 1e-10f) move += move.normalized * Skin;
            if (Sweep(hand.position, handRadius, move, HoldSlide, out var end, out var hit)) push = (held ? hand.position : end) - target;
            else if (held && Sweep(hand.position, handRadius, target - hand.position - hand.normal * Grip, HoldSlide, out end, out hit))
            {
                // Eased off, but still against the wall: it holds you up, which is what makes climbing possible.
                // It never pulls you towards the wall, or hands would feel sticky.
                push = hand.position - target;
                push -= hit.normal * Mathf.Min(0, Vector3.Dot(push, hit.normal));
            }
            else { normal = point = Vector3.zero; return false; }
            normal = hand.normal = hit.normal;
            point = hit.point;
            hand.surface = hit.collider;
            return true;
        }

        /// <summary>Puts the hand where it ends up once the body has moved.</summary>
        bool Settle(Hand hand, bool both)
        {
            var target = Target(hand);
            if (Sweep(hand.position, handRadius, target - hand.position, both ? slide : HoldSlide, out var end, out _)) { hand.position = end; return true; }
            hand.position = target;
            return false;
        }

        /// <summary>A hand left far behind lets go, as long as nothing stands between it and the real one.</summary>
        bool Stuck(Hand hand)
        {
            var target = Target(hand);
            if ((target - hand.position).magnitude <= unstickDistance) return false;
            var reach = target - head.position;
            if (Ball(head.position, handRadius * Precision, reach, reach.magnitude - handRadius, out _)) return false;
            hand.position = target;
            return true;
        }

        void Impact(Hand hand, bool isLeft, bool hit, Vector3 normal, Vector3 point, float dt)
        {
            var local = transform.InverseTransformPoint(Target(hand));
            var velocity = transform.TransformVector(local - hand.lastLocalTarget) / dt + (hand.planted ? Vector3.zero : Body.velocity);
            hand.lastLocalTarget = local;
            if (!hit) return;
            var speed = Mathf.Max(0, -Vector3.Dot(velocity, normal));
            if (!hand.planted && speed > 0.15f && clock >= hand.quietUntil) Slapped?.Invoke(isLeft, point, speed, hand.surface);
            // A hand that skips along a surface is one touch, not many slaps.
            hand.quietUntil = clock + 0.12f;
        }

        /// <summary>Keeps the head out of walls, whether it is pushed there by the hands or leant there by the player.</summary>
        Vector3 LimitByHead(Vector3 push)
        {
            var leant = head.position - lastHead;
            var move = leant + push;
            var free = move;
            for (var i = 0; i < 3; i++)
            {
                var distance = free.magnitude;
                if (distance < 1e-5f) break;
                if (!Ball(lastHead, headRadius * 0.9f, free, distance + .004f, out var hit)) return free - leant;
                var into = Vector3.Dot(free, hit.normal);
                if (into >= 0) return free - leant;
                // Slide along the wall instead of stopping dead.
                free -= hit.normal * (into + Mathf.Min(-into, Mathf.Max(0, hit.distance - .004f)));
            }
            // Still blocked in a corner: do not move the head at all.
            return Ball(lastHead, headRadius * 0.9f, free, free.magnitude, out _) ? -leant : free - leant;
        }

        /// <summary>Moves a sphere until it touches something, then lets it slip a little way along the surface.</summary>
        bool Sweep(Vector3 from, float radius, Vector3 move, float slip, out Vector3 end, out RaycastHit hit)
        {
            if (Touch(from, radius * Precision, move, Precision, out end, out hit))
            {
                var first = end;
                var along = Vector3.ProjectOnPlane(from + move - first, hit.normal) * slip;
                var found = hit;
                if (Touch(end, radius, along, Precision * Precision, out end, out hit)) { hit = found; return true; }
                if (Touch(along + first, radius, from + move - (along + first), Precision * Precision * Precision, out end, out hit)) { hit = found; return true; }
                hit = found;
                end = first;
                return true;
            }
            // Already resting against something, which the first sweep cannot see: try again with a smaller sphere.
            if (Touch(from, radius * Precision * .66f, move.normalized * (move.magnitude + radius * Precision * .34f), Precision * .66f, out end, out hit)) { end = from; return true; }
            end = Vector3.zero;
            return false;
        }

        bool Touch(Vector3 from, float radius, Vector3 move, float precision, out Vector3 end, out RaycastHit hit)
        {
            if (Ball(from, radius * precision, move, move.magnitude + radius * (1 - precision), out hit))
            {
                end = hit.point + hit.normal * radius;
                var way = end - from;
                if (Ball(from, radius * precision * precision, way, way.magnitude + radius * (1 - precision * precision), out var inner))
                {
                    end = from + way.normalized * Mathf.Max(0, hit.distance - radius * (1 - precision * precision));
                    hit = inner;
                }
                else if (Line(from, way, way.magnitude + radius * precision * precision * .999f, out inner))
                {
                    end = from;
                    hit = inner;
                }
                return true;
            }
            end = from;
            return Line(from, move, move.magnitude + radius * precision * .999f, out hit);
        }

        bool Ball(Vector3 from, float radius, Vector3 way, float distance, out RaycastHit best)
        {
            if (distance <= 0 || way.sqrMagnitude < 1e-12f) { best = default; return false; }
            return Nearest(Physics.SphereCastNonAlloc(from, radius, way.normalized, hits, distance, surfaces, QueryTriggerInteraction.Ignore), out best);
        }

        bool Line(Vector3 from, Vector3 way, float distance, out RaycastHit best)
        {
            if (distance <= 0 || way.sqrMagnitude < 1e-12f) { best = default; return false; }
            return Nearest(Physics.RaycastNonAlloc(from, way.normalized, hits, distance, surfaces, QueryTriggerInteraction.Ignore), out best);
        }

        /// <summary>The nearest hit that is not the player's own body.</summary>
        bool Nearest(int count, out RaycastHit best)
        {
            best = default;
            var found = false;
            for (var i = 0; i < count; i++)
            {
                // A zero distance means it began inside the collider, which gives no usable direction.
                if (hits[i].distance <= 0 || hits[i].collider.attachedRigidbody == Body || found && hits[i].distance >= best.distance) continue;
                best = hits[i];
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
    }
}
