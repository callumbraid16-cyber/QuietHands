using System;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace QuietHands
{
    public enum Hunt : byte { Resting, Patrol, Investigate, Warning, Chase, Search, Catching, Listen }

    /// <summary>
    /// Almost blind: it follows sound, and only notices a silent player who is within touching distance.
    /// Now and then it stops breathing to listen, and then it hears much further. When it loses someone it looks into
    /// nearby lockers, and it goes back to where it has heard people before. Every fuse makes it a little faster.
    /// The host thinks for it and everyone else sees the result.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class MonsterBrain : NetworkBehaviour
    {
        public Animator animator;
        public Transform face;

        public readonly NetworkVariable<Hunt> State = new NetworkVariable<Hunt>();
        readonly NetworkVariable<Vector3> place = new NetworkVariable<Vector3>();
        readonly NetworkVariable<float> yaw = new NetworkVariable<float>();
        readonly NetworkVariable<float> speed = new NetworkVariable<float>();

        public event Action<Hunt> Changed;
        public float Speed => speed.Value;

        const float PatrolSpeed = 1.25f, InvestigateSpeed = 2.3f, ChaseSpeed = 4.3f, PoweredBoost = 1.25f;
        const float ListenSeconds = 3.4f, ListenBoost = 1.6f, LockerSeconds = 2;
        const float FeelDistance = 1.15f, CatchDistance = 1.35f, WarningSeconds = 2.4f, LoseSeconds = 4.5f, SearchSeconds = 11f, CatchSeconds = 2.2f;

        NavMeshAgent agent;
        PlayerAvatar prey;
        Vector3 heardAt;
        float heardTime, stateTime, nextPoint, graceUntil;
        int shown = -1;
        MonsterHead neck;
        float listenAt, lockerUntil;
        Vector3? locker;
        /// <summary>Where it has heard people, newest last.</summary>
        readonly System.Collections.Generic.List<Vector3> haunts = new System.Collections.Generic.List<Vector3>();
        public int LockersChecked { get; private set; }
        static bool explained;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.enabled = false;
            agent.updateRotation = false;
            neck = new MonsterHead(face, animator.transform);
        }

        /// <summary>For tests: listen now.</summary>
        public void ListenNow() { if (IsServer && State.Value == Hunt.Patrol) Enter(Hunt.Listen); }

        void LateUpdate()
        {
            if (!IsSpawned || State.Value == Hunt.Resting) return;
            var keen = State.Value == Hunt.Chase || State.Value == Hunt.Warning || State.Value == Hunt.Catching;
            neck.Move(keen ? MonsterHead.Nearest(face.position, 12) : null, State.Value == Hunt.Listen ? 34 : 0, 60);
        }

        public override void OnNetworkSpawn()
        {
            State.OnValueChanged += (_, now) => { Changed?.Invoke(now); Explain(now); };
            if (!IsServer) return;
            Noise.Made += Hear;
            Rest();
        }

        public override void OnNetworkDespawn() => Noise.Made -= Hear;

        /// <summary>The first time it listens near a player, says what the silence means.</summary>
        void Explain(Hunt now)
        {
            var cam = Camera.main;
            if (now != Hunt.Listen || explained || cam == null || ObjectiveHint.Instance == null || Vector3.Distance(cam.transform.position, transform.position) > 14) return;
            explained = true;
            ObjectiveHint.Instance.Say("It stopped breathing.\nIt is listening. Do not make a sound.");
        }

        /// <summary>Host only: a round has started, so appear far from the lobby.</summary>
        public void Begin()
        {
            agent.enabled = false;
            transform.position = FacilityPlan.Centre(0, 20, 16.6f);
            agent.enabled = true;
            agent.Warp(transform.position);
            graceUntil = Time.time + 8;
            prey = null;
            haunts.Clear();
            locker = null;
            listenAt = Time.time + UnityEngine.Random.Range(26f, 42f);
            Enter(Hunt.Patrol);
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
            State.Value = next;
            lockerUntil = 0;
            if (next != Hunt.Search) locker = null;
            else if (!locker.HasValue) locker = NearLocker();
            if (next == Hunt.Warning) RoundManager.Instance.FlickerLights(WarningSeconds * .55f);
        }

        void Hear(Vector3 at, float radius, PlayerAvatar source)
        {
            if (State.Value == Hunt.Resting || State.Value == Hunt.Catching || Time.time < graceUntil) return;
            if (InLobby(at) || FacilityPlan.LevelAt(at.y) > 1) return;
            var ears = transform.position + Vector3.up * 1.9f;
            var distance = Vector3.Distance(ears, at);
            var muffled = Physics.Linecast(ears, at + (ears - at).normalized * .25f, ~0, QueryTriggerInteraction.Ignore) ? .62f : 1f;
            if (distance > radius * muffled * (State.Value == Hunt.Listen ? ListenBoost : 1)) return;

            heardAt = at;
            heardTime = Time.time;
            if (source != null && !haunts.Any(h => Vector3.Distance(h, at) < 6)) { haunts.Add(at); if (haunts.Count > 5) haunts.RemoveAt(0); }
            var close = source != null && distance < 9 && radius > 6;
            switch (State.Value)
            {
                case Hunt.Chase:
                case Hunt.Warning:
                    if (source != null) prey = source;
                    break;
                default:
                    if (close) { prey = source; Enter(Hunt.Warning); }
                    else if (State.Value != Hunt.Investigate) Enter(Hunt.Investigate);
                    else nextPoint = 0;
                    break;
            }
        }

        static bool InLobby(Vector3 p) => FacilityPlan.Safe(p);

        /// <summary>A locker near the last sound that it will open, or nothing if it does not think of it this time.</summary>
        Vector3? NearLocker()
        {
            if (UnityEngine.Random.value > .6f) return null;
            var near = RoundManager.Instance.lockers.Where(l => Mathf.Abs(l.y - transform.position.y) < 2 && Vector3.Distance(l, heardAt) < 6).OrderBy(l => Vector3.Distance(l, heardAt)).ToList();
            return near.Count == 0 ? (Vector3?)null : near[UnityEngine.Random.Range(0, Mathf.Min(2, near.Count))];
        }

        /// <summary>For tests: search near here, beginning with the nearest locker.</summary>
        public void SearchLockers(Vector3 near)
        {
            heardAt = near;
            locker = RoundManager.Instance.lockers.OrderBy(l => Vector3.Distance(l, near)).First();
            Enter(Hunt.Search);
        }

        /// <summary>Walks to the front of a locker and leans in. Whoever is inside had better have left.</summary>
        bool CheckLocker()
        {
            if (!locker.HasValue) return false;
            if (stateTime > 14) { locker = null; return false; }
            if (nextPoint == 0) { GoTo(locker.Value); nextPoint = 1; return true; }
            if (!Arrived()) return true;
            if (lockerUntil == 0) { lockerUntil = stateTime + LockerSeconds; LockersChecked++; LockerClientRpc(locker.Value); }
            var inside = RoundManager.Instance.LockerInside(locker.Value);
            Face(inside);
            if (stateTime < lockerUntil) return true;
            locker = null;
            nextPoint = Time.time;
            return false;
        }

        [ClientRpc]
        void LockerClientRpc(Vector3 at) { SoundDirector.Play("door_creak", at + Vector3.up, .9f); SoundDirector.Play("growl", face.position, .7f); }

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
        }

        void Think()
        {
            stateTime += Time.deltaTime;
            if (State.Value != Hunt.Resting)
            {
                var boost = (RoundManager.Instance.Powered ? PoweredBoost : 1) + .03f * RoundManager.Instance.Fuses.Value;
                switch (State.Value)
                {
                    case Hunt.Listen:
                        // Dead still, head on one side, not even breathing.
                        agent.speed = 0;
                        if (stateTime < ListenSeconds) break;
                        listenAt = Time.time + UnityEngine.Random.Range(22f, 45f);
                        Enter(Hunt.Patrol);
                        break;
                    case Hunt.Patrol:
                        agent.speed = PatrolSpeed * boost;
                        if (Time.time > listenAt) { Enter(Hunt.Listen); break; }
                        if (Arrived() && Time.time > nextPoint)
                        {
                            if (nextPoint > 0) GoTo(PatrolPoint());
                            nextPoint = Time.time + UnityEngine.Random.Range(1f, 3.5f);
                        }
                        break;
                    case Hunt.Investigate:
                        agent.speed = InvestigateSpeed * boost;
                        if (nextPoint == 0) { GoTo(heardAt); nextPoint = 1; }
                        else if (Arrived() || stateTime > 25) Enter(Hunt.Search);
                        break;
                    case Hunt.Warning:
                        // It stops dead and listens. The lights flicker, it breathes, then there is silence.
                        agent.speed = 0;
                        Face(heardAt);
                        if (stateTime >= WarningSeconds) { heardTime = Time.time; Enter(Hunt.Chase); }
                        break;
                    case Hunt.Chase:
                        agent.speed = ChaseSpeed * boost;
                        if (prey == null || prey.Caught.Value || InLobby(prey.HeadAt)) { Enter(Hunt.Search); break; }
                        // Within a few metres it can follow breathing. Beyond that it only knows where the last sound was.
                        if (Vector3.Distance(transform.position, prey.HeadAt) < 3.2f && Clear(prey.HeadAt)) { heardAt = prey.HeadAt; heardTime = Time.time; }
                        // Cuts off someone who runs in a straight line, instead of only following.
                        if (Time.time > nextPoint) { GoTo(heardAt + Lead()); nextPoint = Time.time + .15f; }
                        if (Time.time - heardTime > LoseSeconds || Arrived() && Time.time - heardTime > 1.2f) Enter(Hunt.Search);
                        break;
                    case Hunt.Search:
                        agent.speed = InvestigateSpeed * .8f * boost;
                        if (CheckLocker()) break;
                        if (Arrived() && Time.time > nextPoint)
                        {
                            var around = heardAt + UnityEngine.Random.insideUnitSphere * 6;
                            GoTo(new Vector3(around.x, heardAt.y, around.z));
                            nextPoint = Time.time + UnityEngine.Random.Range(1.2f, 2.4f);
                        }
                        if (stateTime > SearchSeconds) Enter(Hunt.Patrol);
                        break;
                    case Hunt.Catching:
                        agent.speed = 0;
                        if (prey != null) Face(prey.HeadAt);
                        if (stateTime > CatchSeconds) { prey = null; Enter(Hunt.Search); }
                        break;
                }
                if (State.Value != Hunt.Catching && State.Value != Hunt.Warning && Time.time > graceUntil) Feel();
                if (agent.enabled && agent.velocity.sqrMagnitude > .05f) Face(transform.position + agent.velocity);
            }
            if ((place.Value - transform.position).sqrMagnitude > .0001f) place.Value = transform.position;
            if (Mathf.Abs(Mathf.DeltaAngle(yaw.Value, transform.eulerAngles.y)) > .5f) yaw.Value = transform.eulerAngles.y;
            var v = agent.enabled ? agent.velocity.magnitude : 0;
            if (Mathf.Abs(speed.Value - v) > .05f) speed.Value = v;
        }

        Vector3 preyWas, preyGoing;
        Vector3 Lead()
        {
            if (prey == null) return Vector3.zero;
            var step = Vector3.ProjectOnPlane(prey.HeadAt - preyWas, Vector3.up);
            preyWas = prey.HeadAt;
            preyGoing = step.magnitude > 2 ? Vector3.zero : Vector3.Lerp(preyGoing, step / .15f, .5f);
            // Only when it is close enough to follow their breathing. Otherwise it has to guess.
            var gap = Vector3.Distance(transform.position, prey.HeadAt);
            return gap > 1.8f && gap < 3.2f && (heardAt - prey.HeadAt).sqrMagnitude < .1f ? Vector3.ClampMagnitude(preyGoing * .35f, 1.2f) : Vector3.zero;
        }

        void Feel()
        {
            foreach (var p in RoundManager.Alive())
            {
                if (InLobby(p.HeadAt)) continue;
                // It opens the locker first. Whoever is inside gets one second to go for the gap.
                if (locker.HasValue && (lockerUntil == 0 || stateTime < lockerUntil - LockerSeconds + 1) && Vector3.ProjectOnPlane(p.HeadAt - RoundManager.Instance.LockerInside(locker.Value), Vector3.up).magnitude < .4f) continue;
                var gap = p.HeadAt - transform.position;
                var flat = new Vector2(gap.x, gap.z).magnitude;
                // Its long arms reach most ceilings, but not into vents or up the shafts.
                if (gap.y < -.6f || gap.y > 3 || !Clear(p.HeadAt)) continue;
                if (State.Value == Hunt.Chase ? flat < CatchDistance : flat < FeelDistance)
                {
                    prey = p;
                    heardAt = p.HeadAt;
                    Enter(Hunt.Catching);
                    p.Catch();
                    return;
                }
            }
        }

        bool Clear(Vector3 to)
        {
            var from = transform.position + Vector3.up * 1.7f;
            return !Physics.Linecast(from, to + (from - to).normalized * .2f, out var hit, ~0, QueryTriggerInteraction.Ignore) || hit.rigidbody != null;
        }

        /// <summary>Wanders, but drifts towards the players so that a quiet round still has pressure.</summary>
        Vector3 PatrolPoint()
        {
            var players = RoundManager.Alive().Where(p => !InLobby(p.HeadAt) && FacilityPlan.LevelAt(p.HeadAt.y) < 2).ToList();
            var best = transform.position;
            var bestScore = float.MaxValue;
            for (var i = 0; i < 16; i++)
            {
                var level = RoundManager.Instance.State.Value == Phase.Escape ? UnityEngine.Random.Range(0, 2) : 0;
                int c = UnityEngine.Random.Range(1, FacilityPlan.Cols - 1), r = UnityEngine.Random.Range(1, FacilityPlan.BaseRows - 1);
                if (!FacilityPlan.MonsterAllowed(FacilityPlan.At(level, c, r))) continue;
                var at = FacilityPlan.Centre(level, c, r);
                if (Vector3.Distance(at, transform.position) < 6) continue;
                var score = UnityEngine.Random.Range(0, 24f) - (haunts.Any(h => Vector3.Distance(h, at) < 7) ? 7 : 0) + (players.Count > 0 ? players.Min(p => Vector3.Distance(p.HeadAt, at)) : 0);
                if (score < bestScore) { bestScore = score; best = at; }
            }
            return best;
        }

        void GoTo(Vector3 at)
        {
            if (!agent.isOnNavMesh) return;
            if (NavMesh.SamplePosition(at, out var hit, 3.5f, 1)) agent.SetDestination(hit.position);
        }

        bool Arrived() => agent.isOnNavMesh && !agent.pathPending && (!agent.hasPath || agent.remainingDistance < .5f);

        void Face(Vector3 at)
        {
            var d = Vector3.ProjectOnPlane(at - transform.position, Vector3.up);
            if (d.sqrMagnitude > .01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), 1 - Mathf.Exp(-7 * Time.deltaTime));
        }

        void Animate()
        {
            var v = speed.Value;
            var clip = State.Value == Hunt.Catching ? 4 : State.Value == Hunt.Chase && v > 1 ? 2 : v > .15f ? 1 : State.Value == Hunt.Search || State.Value == Hunt.Investigate ? 3 : 0;
            if (State.Value == Hunt.Listen) clip = 0;
            if (clip != shown)
            {
                shown = clip;
                animator.CrossFadeInFixedTime(new[] { "Idle", "Walk", "Run", "Search", "Grab" }[clip], clip == 4 ? .06f : .25f);
            }
            animator.speed = State.Value == Hunt.Listen ? .12f : clip == 1 ? Mathf.Clamp(v / 1.15f, .6f, 2.2f) : clip == 2 ? Mathf.Clamp(v / 4.2f, .7f, 1.5f) : 1;
        }
    }
}
