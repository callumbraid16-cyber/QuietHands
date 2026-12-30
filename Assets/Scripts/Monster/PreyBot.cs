using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace QuietHands
{
    /// <summary>A computer-controlled ape for the player monster to hunt. It sneaks about, hides, and runs noisily when it is found.</summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class PreyBot : NetworkBehaviour
    {
        public static readonly List<PreyBot> All = new List<PreyBot>();

        public Transform head, torso, leftHand, rightHand, leftUpper, rightUpper, leftFore, rightFore;

        readonly NetworkVariable<bool> playing = new NetworkVariable<bool>();
        readonly NetworkVariable<Vector3> place = new NetworkVariable<Vector3>();
        readonly NetworkVariable<float> yaw = new NetworkVariable<float>();
        public bool Playing => playing.Value;
        public Vector3 HeadAt => transform.position + Vector3.up * HeadHeight;
        public bool Running { get; private set; }

        const float HeadHeight = .78f, SneakSpeed = 1.1f, RunSpeed = 3.1f;
        NavMeshAgent agent;
        Renderer[] shown;
        float waitUntil, fleeUntil, noiseAt, stride, pace;
        Vector3 was;
        bool halted;

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.enabled = false;
            shown = GetComponentsInChildren<Renderer>(true);
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            playing.OnValueChanged += (_, on) => Show(on);
            Show(playing.Value);
        }

        public override void OnNetworkDespawn() => All.Remove(this);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => All.Clear();

        void Show(bool on) { foreach (var r in shown) r.enabled = on; }

        public void Begin(Vector3 at)
        {
            agent.enabled = false;
            transform.position = place.Value = was = at;
            agent.enabled = true;
            agent.Warp(at);
            halted = false;
            waitUntil = Time.time + Random.Range(0f, 1.5f);
            fleeUntil = 0;
            playing.Value = true;
        }

        /// <summary>Host only: a screech close by makes it bolt.</summary>
        public void Panic(Vector3 from)
        {
            if (halted || !agent.isOnNavMesh) return;
            RunFrom(from);
            fleeUntil = Time.time + 3;
        }

        public void Halt()
        {
            halted = true;
            if (agent.enabled && agent.isOnNavMesh) agent.ResetPath();
        }

        public void Leave()
        {
            agent.enabled = false;
            transform.position = place.Value = new Vector3(0, -60, 0);
            playing.Value = false;
        }

        public void Catch()
        {
            CaughtClientRpc(HeadAt);
            Leave();
        }

        [ClientRpc]
        void CaughtClientRpc(Vector3 at)
        {
            SoundDirector.Play("growl", at, 1);
            SoundDirector.Play("slap_concrete", at, .9f);
            if (HuntGame.Instance != null && HuntGame.Instance.LocalIsMonster) { PlayerRig.Buzz(true, .9f, .25f); PlayerRig.Buzz(false, .9f, .25f); }
        }

        void Update()
        {
            if (!IsSpawned || !playing.Value) return;
            if (IsServer) Think();
            else
            {
                var far = (transform.position - place.Value).sqrMagnitude > 16;
                transform.position = far ? place.Value : Vector3.Lerp(transform.position, place.Value, 1 - Mathf.Exp(-12 * Time.deltaTime));
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, yaw.Value, 0), 1 - Mathf.Exp(-10 * Time.deltaTime));
            }
            Pose();
        }

        void Think()
        {
            if (!halted && agent.isOnNavMesh)
            {
                var hunt = HuntGame.Instance;
                var monster = hunt.Stage.Value == HuntStage.Hunting ? PlayerAvatar.All.FirstOrDefault(p => p.OwnerClientId == hunt.MonsterId.Value) : null;
                var gap = monster != null ? Vector3.Distance(monster.HeadAt, HeadAt) : 99;
                var seen = gap < 7.5f && !Physics.Linecast(HeadAt, Vector3.MoveTowards(monster.HeadAt, HeadAt, .45f), ~0, QueryTriggerInteraction.Ignore) || gap < 2.2f;
                if (seen)
                {
                    if (Time.time > fleeUntil - 1.2f) { RunFrom(monster.HeadAt); fleeUntil = Time.time + 2.6f; }
                }
                Running = Time.time < fleeUntil;
                agent.speed = Running ? RunSpeed : hunt.Stage.Value == HuntStage.Hiding ? 2.2f : SneakSpeed;
                var arrived = !agent.pathPending && (!agent.hasPath || agent.remainingDistance < .4f);
                if (arrived && !Running)
                {
                    // It crouches somewhere for a while, then creeps on. Staying put for ever would be dull to hunt.
                    if (waitUntil == 0) waitUntil = Time.time + Random.Range(3f, 9f);
                    else if (Time.time > waitUntil) { waitUntil = 0; agent.SetDestination(Pick(_ => Random.value)); }
                }
                if (hunt.Stage.Value == HuntStage.Hunting && agent.velocity.magnitude > .4f && Time.time > noiseAt)
                {
                    // Running hands slap; creeping hands only brush.
                    Noise.Emit(transform.position + Vector3.up * .1f, Running ? 9 : 4, null);
                    StepClientRpc(transform.position, Running);
                    noiseAt = Time.time + (Running ? .55f : 1.9f);
                }
            }
            if (agent.enabled && agent.velocity.sqrMagnitude > .05f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(agent.velocity, Vector3.up)), 1 - Mathf.Exp(-9 * Time.deltaTime));
            if ((place.Value - transform.position).sqrMagnitude > .0004f) place.Value = transform.position;
            if (Mathf.Abs(Mathf.DeltaAngle(yaw.Value, transform.eulerAngles.y)) > 1) yaw.Value = transform.eulerAngles.y;
        }

        [ClientRpc]
        void StepClientRpc(Vector3 at, bool loud) => SoundDirector.Slap(at, loud ? 3 : .9f, "concrete");

        Vector3 Pick(System.Func<Vector3, float> score) => HuntGame.Spots(HuntGame.Instance.Map.Value).OrderByDescending(score).DefaultIfEmpty(transform.position).First();

        void RunFrom(Vector3 danger)
        {
            // Somewhere far from the monster that does not lead past it.
            var away = (transform.position - danger).normalized;
            agent.SetDestination(Pick(s => Mathf.Min(18, Vector3.Distance(s, danger)) + 7 * Vector3.Dot((s - transform.position).normalized, away) - .25f * Vector3.Distance(s, transform.position) + Random.value * 4));
        }

        void Pose()
        {
            var moved = Vector3.Distance(transform.position, was);
            was = transform.position;
            pace = Mathf.Lerp(pace, moved > 1 ? 0 : moved / Mathf.Max(Time.deltaTime, .001f), 1 - Mathf.Exp(-8 * Time.deltaTime));
            stride += moved > 1 ? 0 : moved * 3.4f;
            var go = Mathf.Clamp01(pace / .8f);
            head.position = transform.position + Vector3.up * (HeadHeight + Mathf.Sin(stride * 2) * .03f * go - (1 - go) * .10f);
            head.rotation = transform.rotation * Quaternion.Euler(0, (1 - go) * Mathf.Sin(Time.time * .9f + GetInstanceID()) * 45, 0);
            torso.rotation = transform.rotation;
            torso.position = head.position + Vector3.down * .165f - torso.forward * .05f;
            Hand(leftHand, -1, stride);
            Hand(rightHand, 1, stride + Mathf.PI);
            PlayerAvatar.Arm(torso, leftUpper, leftFore, leftHand, -1);
            PlayerAvatar.Arm(torso, rightUpper, rightFore, rightHand, 1);

            void Hand(Transform hand, int side, float phase)
            {
                hand.position = transform.TransformPoint(new Vector3(side * .24f, .06f + Mathf.Max(0, Mathf.Cos(phase)) * .20f * go, .14f + Mathf.Sin(phase) * .34f * go));
                hand.rotation = transform.rotation;
            }
        }
    }
}
