using Unity.Netcode;
using UnityEngine;

namespace QuietHands
{
    public enum ItemKind { Fuse, Keycard, Bottle }

    /// <summary>Something a player can hold by gripping. The host decides who holds it.</summary>
    [DefaultExecutionOrder(100)]
    public class CarryItem : NetworkBehaviour
    {
        public ItemKind kind;
        const ulong Nobody = ulong.MaxValue;
        const float GrabRange = .34f, BreakSpeed = 3.2f;
        static readonly Collider[] touching = new Collider[8];
        static readonly RaycastHit[] hits = new RaycastHit[12];

        readonly NetworkVariable<ulong> holder = new NetworkVariable<ulong>(Nobody);
        readonly NetworkVariable<bool> inLeft = new NetworkVariable<bool>();
        readonly NetworkVariable<Vector3> rest = new NetworkVariable<Vector3>();
        readonly NetworkVariable<bool> available = new NetworkVariable<bool>();

        public bool Held => holder.Value != Nobody;
        public bool Available => available.Value;
        public Vector3 At => transform.position;
        Vector3 velocity, home;
        bool falling;
        float height, fallTime;

        public override void OnNetworkSpawn()
        {
            available.OnValueChanged += (_, on) => Show(on);
            holder.OnValueChanged += (_, now) => { if (now != Nobody) SoundDirector.Play("grab", transform.position, .5f); };
            Show(available.Value);
            var r = GetComponentInChildren<Renderer>();
            height = r != null ? Mathf.Max(.03f, r.bounds.extents.y * .5f) : .05f;
        }

        void Show(bool on) { foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = on; }

        public void Place(Vector3 at)
        {
            holder.Value = Nobody;
            rest.Value = home = at;
            transform.position = at;
            falling = false;
            available.Value = true;
        }

        /// <summary>Host only: carried along by the lift.</summary>
        public void Shift(Vector3 by)
        {
            transform.position += by;
            rest.Value = transform.position;
        }

        public void Remove()
        {
            holder.Value = Nobody;
            available.Value = false;
            falling = false;
        }

        PlayerAvatar Holder()
        {
            foreach (var p in PlayerAvatar.All) if (p.OwnerClientId == holder.Value) return p;
            return null;
        }

        void Update()
        {
            if (!IsSpawned || !available.Value) return;
            if (IsServer) HostUpdate();
        }

        /// <summary>After the hands have moved, so that a held thing never trails behind them.</summary>
        void LateUpdate()
        {
            if (!IsSpawned || !available.Value) return;
            var h = Held ? Holder() : null;
            if (h != null)
            {
                var hand = h.Hand(inLeft.Value);
                var flat = kind == ItemKind.Keycard;
                h.Hold(inLeft.Value, flat);
                InHand(hand, inLeft.Value, flat, out var at, out var turn);
                transform.SetPositionAndRotation(at, turn);
            }
            else if (!IsServer) transform.position = Vector3.Lerp(transform.position, rest.Value, 1 - Mathf.Exp(-14 * Time.deltaTime));
        }

        /// <summary>In the crook of the fingers, under the palm. Tall things stand up towards the thumb, and a card lies flat.</summary>
        public static void InHand(Transform hand, bool left, bool flat, out Vector3 at, out Quaternion turn)
        {
            at = hand.position + hand.rotation * (flat ? new Vector3(0, -.030f, .085f) : new Vector3(0, -.058f, .052f));
            turn = flat ? hand.rotation * Quaternion.Euler(90, 0, 0) : Quaternion.LookRotation(hand.forward, hand.rotation * (left ? Vector3.right : Vector3.left));
        }

        void HostUpdate()
        {
            if (Held)
            {
                var h = Holder();
                if (h != null && !h.Caught.Value && h.Grip(inLeft.Value))
                {
                    var next = h.HandAt(inLeft.Value);
                    velocity = Vector3.Lerp(velocity, (next - rest.Value) / Mathf.Max(Time.deltaTime, .001f), .4f);
                    rest.Value = next;
                    return;
                }
                holder.Value = Nobody;
                // Let go with the hand inside something: bring it back out to the player, or to where it was found.
                var from = rest.Value;
                if (Buried(from) || h != null && Outside(from, h.HeadAt)) { from = h != null ? h.HeadAt + Vector3.down * .25f : home; velocity = Vector3.zero; }
                if (Buried(from) || h != null && Outside(from, h.HeadAt)) from = home;
                transform.position = rest.Value = from;
                velocity = Vector3.ClampMagnitude(velocity, kind == ItemKind.Bottle ? 9 : 5);
                falling = true;
                fallTime = 0;
                return;
            }
            if (falling) { Fall(); return; }
            foreach (var p in PlayerAvatar.All)
            {
                if (p.Caught.Value) continue;
                foreach (var left in new[] { true, false })
                    if (p.Grip(left) && !Busy(p, left) && (p.HandAt(left) - transform.position).sqrMagnitude < GrabRange * GrabRange)
                    {
                        inLeft.Value = left;
                        holder.Value = p.OwnerClientId;
                        rest.Value = p.HandAt(left);
                        velocity = Vector3.zero;
                        return;
                    }
            }
        }

        static bool Busy(PlayerAvatar p, bool left)
        {
            foreach (var i in RoundManager.Instance.items) if (i.available.Value && i.holder.Value == p.OwnerClientId && i.inLeft.Value == left) return true;
            return false;
        }

        [ClientRpc]
        void DroppedClientRpc(Vector3 at, float speed, bool broke) => SoundDirector.Play(broke ? "glass_break" : "item_drop", at, broke ? 1 : Mathf.Clamp01(speed * .2f));

        static bool Buried(Vector3 at)
        {
            var n = Physics.OverlapSphereNonAlloc(at, .03f, touching, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < n; i++) if (touching[i].attachedRigidbody == null) return true;
            return false;
        }

        /// <summary>
        /// Under the floor or behind a wall of the level the player is on. The rock there is hollow, so an item
        /// let go in it would drop to the locked level below.
        /// </summary>
        static bool Outside(Vector3 at, Vector3 head)
        {
            int col = Mathf.FloorToInt(at.x / FacilityPlan.Cell), row = Mathf.FloorToInt(-at.z / FacilityPlan.Cell);
            // Ramps and shafts join the two levels, so there is no wrong side there.
            var level = FacilityPlan.LevelAt(head.y);
            var kind = FacilityPlan.At(level, col, row);
            if (kind == 'S' || kind == 'O' || kind == 'E' || level < 2 && FacilityPlan.At(0, col, row) == 'S') return false;
            if (kind == '#') return true;
            FacilityPlan.Heights(level, kind, -at.z / FacilityPlan.Cell, out var floor, out _);
            return at.y < floor - .02f;
        }

        /// <summary>The first solid thing on the way. Players do not count, or an item could slip past the floor beneath them.</summary>
        bool Cast(Vector3 step, out RaycastHit best)
        {
            best = default;
            var found = false;
            var n = Physics.SphereCastNonAlloc(transform.position, .025f, step.normalized, hits, step.magnitude + .01f, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < n; i++)
            {
                if (hits[i].rigidbody != null || hits[i].distance <= 0 || found && hits[i].distance >= best.distance) continue;
                best = hits[i];
                found = true;
            }
            return found;
        }

        void Fall()
        {
            velocity += Physics.gravity * Time.deltaTime;
            var step = velocity * Time.deltaTime;
            fallTime += Time.deltaTime;
            if (Cast(step, out var hit))
            {
                var speed = velocity.magnitude;
                if (kind == ItemKind.Bottle && speed > BreakSpeed)
                {
                    // Loud, and nobody's fault: the monster goes to the noise and not to the thrower.
                    Noise.Emit(hit.point + hit.normal * .1f, 20, null);
                    DroppedClientRpc(hit.point, speed, true);
                    Remove();
                    return;
                }
                transform.position += step.normalized * Mathf.Max(0, hit.distance - .005f);
                if (hit.normal.y > .6f)
                {
                    falling = false;
                    transform.position = hit.point + Vector3.up * height;
                }
                else velocity = Vector3.ProjectOnPlane(velocity, hit.normal) * .5f;
                if (speed > 1)
                {
                    Noise.Emit(hit.point, Mathf.Clamp(speed * 3.2f, 5, 15), null);
                    DroppedClientRpc(hit.point, speed, false);
                }
            }
            else transform.position += step;
            // Never lose a fuse or the keycard: anything that leaves the map goes back to where it was found.
            if (transform.position.y < FacilityPlan.FloorOf(FacilityPlan.Levels - 1) - 1 || fallTime > 4) { transform.position = home; velocity = Vector3.zero; falling = false; }
            rest.Value = transform.position;
        }
    }
}
