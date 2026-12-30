using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace QuietHands
{
    /// <summary>
    /// The thing on the two deep floors. It is deaf, but its fourteen eyes catch movement. When it notices someone it stops,
    /// clicks and stares: whoever holds still until it looks away is safe. It often crawls along the ceiling, and drops
    /// when it charges. The host thinks for it.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class CrawlerBrain : NetworkBehaviour
    {
        public Animator animator;
        public Transform face;

        public readonly NetworkVariable<Hunt> State = new NetworkVariable<Hunt>();
        readonly NetworkVariable<Vector3> place = new NetworkVariable<Vector3>();
        readonly NetworkVariable<float> yaw = new NetworkVariable<float>();
        readonly NetworkVariable<float> speed = new NetworkVariable<float>();
        /// <summary>It wants to be on the ceiling. Each copy of the game moves it there by itself.</summary>
        readonly NetworkVariable<bool> above = new NetworkVariable<bool>();
        public bool OnCeiling => up > .5f;
        public event Action<Hunt> Changed;
        MonsterHead neck;
        float up, roof = 2.6f;
        const float LowRoof = 1.9f, HighRoof = 4.6f;
        static readonly RaycastHit[] overhead = new RaycastHit[8];

        const float PatrolSpeed = 1.5f, ChaseSpeed = 4.5f, PoweredBoost = 1.15f;
        const float SightRange = 13, SightAngle = 80, TouchDistance = .95f, CatchDistance = 1.5f;
        const float StareSeconds = 2.2f, LoseSeconds = 3.2f, SearchSeconds = 8, CatchSeconds = 2.2f;
        /// <summary>Slower than this counts as standing still. Real people always sway a little.</summary>
        public const float StillHead = .45f, StillHand = 1.3f;

        class Motion { public Vector3 Head, Left, Right; public float HeadSpeed, HandSpeed; }
        readonly Dictionary<PlayerAvatar, Motion> motions = new Dictionary<PlayerAvatar, Motion>();

        NavMeshAgent agent;
        PlayerAvatar prey;
        Vector3 seenAt, was;
        float seenTime, stateTime, nextPoint, graceUntil, noticed, emptyFor, clickAt, walked;
        int shown = -1, level = 2;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.enabled = false;
            agent.updateRotation = false;
            neck = new MonsterHead(face, animator.transform);
        }

        /// <summary>For tests: go up or come down.</summary>
        public void Climb(bool on) { if (IsServer) above.Value = on; }

        /// <summary>How high the ceiling is here, or nothing where it is too low or too far up to cling to.</summary>
        float? Roof()
        {
            var n = Physics.RaycastNonAlloc(transform.position + Vector3.up * 1.2f, Vector3.up, overhead, HighRoof, ~0, QueryTriggerInteraction.Ignore);
            var nearest = 99f;
            for (var i = 0; i < n; i++) if (overhead[i].rigidbody == null) nearest = Mathf.Min(nearest, overhead[i].distance + 1.2f);
            return nearest < LowRoof || nearest > HighRoof ? (float?)null : nearest;
        }

        void LateUpdate()
        {
            if (!IsSpawned || State.Value == Hunt.Resting) return;
            var here = above.Value ? Roof() : null;
            if (here.HasValue) roof = Mathf.Lerp(roof, here.Value, 1 - Mathf.Exp(-8 * Time.deltaTime));
            var was = up;
            // Up a wall slowly, down all at once.
            up = Mathf.MoveTowards(up, here.HasValue ? 1 : 0, Time.deltaTime / (here.HasValue ? 1.1f : .28f));
            if (was > 0 && up <= 0 && State.Value != Hunt.Patrol) { SoundDirector.Play("slap_concrete", transform.position, 1); SoundDirector.Play("crawler_step", transform.position, 1); }
            var body = animator.transform;
            body.localPosition = Vector3.up * (roof * Mathf.SmoothStep(0, 1, up));
            body.localRotation = Quaternion.Euler(0, 0, 180 * Mathf.SmoothStep(0, 1, up));
            var keen = State.Value == Hunt.Chase || State.Value == Hunt.Warning || State.Value == Hunt.Catching;
            neck.Move(keen ? MonsterHead.Nearest(face.position, 14) : null, State.Value == Hunt.Warning ? Mathf.Sin(Time.time * 1.7f) * 24 : 0, 65);
        }

        public override void OnNetworkSpawn()
        {
            State.OnValueChanged += (_, now) => { Changed?.Invoke(now); Voice(now); };
            if (IsServer) Rest();
        }

        /// <summary>Host only: a round has started, so appear at the far end of one of its floors.</summary>
        public void Begin()
        {
            motions.Clear();
            Appear(UnityEngine.Random.value < .5f ? 2 : 3);
            Enter(Hunt.Patrol);
        }

        void Appear(int on)
        {
            level = on;
            agent.enabled = false;
            // As far from everyone as it can be, and never right outside the lift.
            var ends = on == 2 ? new[] { FacilityPlan.Centre(2, 31, 15.6f), FacilityPlan.Centre(2, 11, 15.6f), FacilityPlan.Centre(2, 32, 7.6f) } : new[] { FacilityPlan.Centre(3, 12, 11), FacilityPlan.Centre(3, 29, 11), FacilityPlan.Centre(3, 21, 16.4f) };
            var here = RoundManager.Alive().Where(p => FacilityPlan.LevelAt(p.HeadAt.y) == on).ToList();
            transform.position = ends.OrderByDescending(s => here.Count == 0 ? UnityEngine.Random.value : here.Min(p => Vector3.Distance(p.HeadAt, s))).First();
            agent.enabled = true;
            agent.Warp(transform.position);
            graceUntil = Time.time + 5;
            emptyFor = noticed = 0;
            prey = null;
        }

        public void Rest()
        {
            if (!IsServer) return;
            agent.enabled = false;
            transform.position = new Vector3(0, -60, 0);
            prey = null;
            Enter(Hunt.Resting);
        }

        void Enter(Hunt next)
        {
            stateTime = 0;
            nextPoint = 0;
            noticed = 0;
            State.Value = next;
            if (next == Hunt.Chase || next == Hunt.Resting || next == Hunt.Catching) above.Value = false;
        }

        void Voice(Hunt now)
        {
            if (now == Hunt.Warning) SoundDirector.Play("crawler_click", face.position, 1);
            if (now == Hunt.Chase) SoundDirector.Play("crawler_shriek", face.position, 1);
            clickAt = Time.time + 1;
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) Think();
            else
            {
                var far = (transform.position - place.Value).sqrMagnitude > 16;
                transform.position = far ? place.Value : Vector3.Lerp(transform.position, place.Value, 1 - Mathf.Exp(-12 * Time.deltaTime));
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, yaw.Value, 0), 1 - Mathf.Exp(-10 * Time.deltaTime));
            }
            Animate();
            if (State.Value == Hunt.Resting) return;
            var moved = Vector3.Distance(transform.position, was);
            was = transform.position;
            walked = moved > 1 ? 0 : walked + moved;
            if (walked > (State.Value == Hunt.Chase ? .8f : .5f)) { walked = 0; SoundDirector.Play("crawler_step", transform.position, State.Value == Hunt.Chase ? .9f : .5f, .12f); }
            if (Time.time > clickAt)
            {
                SoundDirector.Play("crawler_click", face.position, State.Value == Hunt.Warning ? 1 : .6f, .12f);
                clickAt = Time.time + (State.Value == Hunt.Warning ? .8f : UnityEngine.Random.Range(4f, 9f));
            }
        }

        void Measure()
        {
            var dt = Time.deltaTime;
            if (dt <= 0) return;
            foreach (var p in PlayerAvatar.All)
            {
                if (!motions.TryGetValue(p, out var m)) { motions[p] = new Motion { Head = p.HeadAt, Left = p.HandAt(true), Right = p.HandAt(false) }; continue; }
                var head = p.HeadAt - m.Head;
                var hands = Mathf.Max((p.HandAt(true) - m.Left - head).magnitude, (p.HandAt(false) - m.Right - head).magnitude);
                m.Head = p.HeadAt; m.Left = p.HandAt(true); m.Right = p.HandAt(false);
                // A lift ride or a teleport is not running.
                if (head.magnitude > 1.5f) { m.HeadSpeed = m.HandSpeed = 0; continue; }
                var k = 1 - Mathf.Exp(-10 * dt);
                m.HeadSpeed = Mathf.Lerp(m.HeadSpeed, head.magnitude / dt, k);
                m.HandSpeed = Mathf.Lerp(m.HandSpeed, hands / dt, k);
            }
            if (motions.Count > PlayerAvatar.All.Count + 8) motions.Clear();
        }

        bool Moving(PlayerAvatar p) => motions.TryGetValue(p, out var m) && (m.HeadSpeed > StillHead || m.HandSpeed > StillHand);

        bool Sees(PlayerAvatar p, float range)
        {
            var gap = p.HeadAt - transform.position;
            if (FacilityPlan.LevelAt(p.HeadAt.y) != level || gap.magnitude > range) return false;
            if (gap.magnitude > 2.5f && Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(gap, Vector3.up)) > SightAngle) return false;
            return Clear(p.HeadAt);
        }

        bool Clear(Vector3 to)
        {
            var from = transform.position + Vector3.up * (OnCeiling ? Mathf.Max(.95f, roof - .5f) : .95f);
            return !Physics.Linecast(from, to + (from - to).normalized * .2f, out var hit, ~0, QueryTriggerInteraction.Ignore) || hit.rigidbody != null;
        }

        void Think()
        {
            stateTime += Time.deltaTime;
            Measure();
            if (State.Value != Hunt.Resting)
            {
                var boost = RoundManager.Instance.Powered ? PoweredBoost : 1;
                var alert = Time.time > graceUntil;
                switch (State.Value)
                {
                    case Hunt.Patrol:
                    case Hunt.Search:
                        agent.speed = PatrolSpeed * boost * (State.Value == Hunt.Search ? 1.4f : 1);
                        if (Arrived() && Time.time > nextPoint)
                        {
                            if (nextPoint > 0 || State.Value == Hunt.Search) GoTo(State.Value == Hunt.Search ? seenAt + new Vector3(UnityEngine.Random.Range(-5f, 5f), 0, UnityEngine.Random.Range(-5f, 5f)) : PatrolPoint());
                            nextPoint = Time.time + UnityEngine.Random.Range(.8f, 2.6f);
                            // It changes between the floor and the ceiling only when nobody is right under it.
                            if (State.Value == Hunt.Patrol && RoundManager.Alive().All(p => Vector3.Distance(p.HeadAt, transform.position) > 3)) above.Value = UnityEngine.Random.value < .55f;
                        }
                        if (State.Value == Hunt.Search && stateTime > SearchSeconds) { Enter(Hunt.Patrol); break; }
                        var mover = alert ? RoundManager.Alive().Where(p => Moving(p) && Sees(p, SightRange)).OrderBy(p => (p.HeadAt - transform.position).sqrMagnitude).FirstOrDefault() : null;
                        noticed = mover != null ? noticed + Time.deltaTime : Mathf.Max(0, noticed - Time.deltaTime);
                        if (noticed > .3f) { prey = mover; seenAt = mover.HeadAt; Enter(Hunt.Warning); }
                        break;
                    case Hunt.Warning:
                        // It stares. Moving now is what sets it off.
                        agent.speed = 0;
                        Face(seenAt);
                        if (prey == null || prey.Caught.Value) { Enter(Hunt.Patrol); break; }
                        if (stateTime > .8f && Moving(prey) && Sees(prey, SightRange + 3)) noticed += Time.deltaTime;
                        if (noticed > .2f) { seenAt = prey.HeadAt; seenTime = Time.time; Enter(Hunt.Chase); }
                        else if (stateTime > StareSeconds) { prey = null; graceUntil = Time.time + 1.5f; Enter(Hunt.Patrol); }
                        break;
                    case Hunt.Chase:
                        agent.speed = ChaseSpeed * boost;
                        if (prey == null || prey.Caught.Value) { Enter(Hunt.Search); break; }
                        if ((Moving(prey) || Vector3.Distance(prey.HeadAt, transform.position) < 2.5f) && Sees(prey, SightRange + 3)) { seenAt = prey.HeadAt; seenTime = Time.time; }
                        if (Time.time > nextPoint) { GoTo(seenAt); nextPoint = Time.time + .15f; }
                        if (Time.time - seenTime > LoseSeconds || Arrived() && Time.time - seenTime > 1) Enter(Hunt.Search);
                        break;
                    case Hunt.Catching:
                        agent.speed = 0;
                        if (prey != null) Face(prey.HeadAt);
                        if (stateTime > CatchSeconds) { prey = null; Enter(Hunt.Search); }
                        break;
                }
                if (alert && State.Value != Hunt.Catching && State.Value != Hunt.Warning) Feel();
                if (agent.enabled && agent.velocity.sqrMagnitude > .05f) Face(transform.position + agent.velocity);
                Follow();
            }
            if ((place.Value - transform.position).sqrMagnitude > .0001f) place.Value = transform.position;
            if (Mathf.Abs(Mathf.DeltaAngle(yaw.Value, transform.eulerAngles.y)) > .5f) yaw.Value = transform.eulerAngles.y;
            var v = agent.enabled ? agent.velocity.magnitude : 0;
            if (Mathf.Abs(speed.Value - v) > .05f) speed.Value = v;
        }

        /// <summary>It uses the shafts: when only its other floor has players, it turns up there a while later, far from the lift.</summary>
        void Follow()
        {
            var alive = RoundManager.Alive().Select(p => FacilityPlan.LevelAt(p.HeadAt.y)).ToList();
            var other = 5 - level;
            emptyFor = !alive.Contains(level) && alive.Contains(other) ? emptyFor + Time.deltaTime : 0;
            if (emptyFor > 9) { Appear(other); Enter(Hunt.Patrol); }
        }

        void Feel()
        {
            // From the ceiling it can only stare. It has to drop first.
            if (up > .1f) return;
            foreach (var p in RoundManager.Alive())
            {
                var gap = p.HeadAt - transform.position;
                if (gap.y < -.6f || gap.y > 2.4f || !Clear(p.HeadAt)) continue;
                if (new Vector2(gap.x, gap.z).magnitude > (State.Value == Hunt.Chase ? CatchDistance : TouchDistance)) continue;
                prey = p;
                seenAt = p.HeadAt;
                Enter(Hunt.Catching);
                p.Catch(true);
                return;
            }
        }

        Vector3 PatrolPoint()
        {
            var players = RoundManager.Alive().Where(p => FacilityPlan.LevelAt(p.HeadAt.y) == level).ToList();
            var best = transform.position;
            var bestScore = float.MaxValue;
            for (var i = 0; i < 24; i++)
            {
                int c = UnityEngine.Random.Range(8, 35), r = UnityEngine.Random.Range(7, 18);
                if (!FacilityPlan.MonsterAllowed(FacilityPlan.At(level, c, r))) continue;
                var at = FacilityPlan.Centre(level, c, r);
                if (Vector3.Distance(at, transform.position) < 6) continue;
                var score = UnityEngine.Random.Range(0, 26f) + (players.Count > 0 ? players.Min(p => Vector3.Distance(p.HeadAt, at)) : 0);
                if (score < bestScore) { bestScore = score; best = at; }
            }
            return best;
        }

        void GoTo(Vector3 at)
        {
            at.y = FacilityPlan.FloorOf(level);
            if (agent.isOnNavMesh && NavMesh.SamplePosition(at, out var hit, 3, 1)) agent.SetDestination(hit.position);
        }

        bool Arrived() => agent.isOnNavMesh && !agent.pathPending && (!agent.hasPath || agent.remainingDistance < .5f);

        void Face(Vector3 at)
        {
            var d = Vector3.ProjectOnPlane(at - transform.position, Vector3.up);
            if (d.sqrMagnitude > .01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), 1 - Mathf.Exp(-8 * Time.deltaTime));
        }

        void Animate()
        {
            var v = speed.Value;
            var clip = State.Value == Hunt.Catching ? 4 : State.Value == Hunt.Chase && v > 1 ? 2 : v > .15f ? 1 : State.Value == Hunt.Search ? 3 : 0;
            if (clip != shown)
            {
                shown = clip;
                animator.CrossFadeInFixedTime(new[] { "Idle", "Walk", "Run", "Search", "Grab" }[clip], clip == 4 ? .06f : .2f);
            }
            animator.speed = clip == 1 ? Mathf.Clamp(v / 1.1f, .6f, 2.4f) : clip == 2 ? Mathf.Clamp(v / 3.4f, .7f, 1.8f) : 1;
        }
    }
}
