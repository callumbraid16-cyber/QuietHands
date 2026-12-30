using System.Collections.Generic;
using UnityEngine;

namespace QuietHands
{
    /// <summary>
    /// A pair of swinging doors. They give way to hands, bodies and the monster, and fall shut again.
    /// Closed doors block sight and muffle sound. Easing through is quiet, but crashing through is loud.
    /// Every copy of the game works this out from where everyone is, so nothing extra is sent over the network.
    /// </summary>
    public class HallDoor : MonoBehaviour
    {
        /// <summary>Hands and bodies pass through this layer, because the doors swing out of their way.</summary>
        public const int Layer = 8;
        public const float SlamSpeed = 2.6f;
        const float HalfWidth = 1.05f, MostTurn = 80, OpenRate = 5.5f, CloseRate = .8f;

        public Transform left, right;

        /// <summary>0 is shut and 1 is wide open.</summary>
        public float Open { get; private set; }
        public int MonsterVisits { get; private set; }

        class Pace { public Vector3 At; public float Speed; }
        static readonly Dictionary<PlayerAvatar, Pace> paces = new Dictionary<PlayerAvatar, Pace>();
        static int pacedFrame = -1;

        float side = 1, shown = -1;
        bool moving;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { paces.Clear(); pacedFrame = -1; }

        void Awake() => Physics.IgnoreLayerCollision(0, Layer);

        /// <summary>How fast each player is moving. A teleport does not count as running.</summary>
        static void MeasurePaces()
        {
            if (pacedFrame == Time.frameCount) return;
            pacedFrame = Time.frameCount;
            var dt = Time.deltaTime;
            if (dt <= 0) return;
            foreach (var p in PlayerAvatar.All)
            {
                if (!paces.TryGetValue(p, out var pace)) { paces[p] = new Pace { At = p.HeadAt }; continue; }
                var moved = Vector3.Distance(p.HeadAt, pace.At);
                pace.At = p.HeadAt;
                pace.Speed = moved > 1 ? 0 : Mathf.Lerp(pace.Speed, moved / dt, 1 - Mathf.Exp(-9 * dt));
            }
            if (paces.Count > PlayerAvatar.All.Count + 8) paces.Clear();
        }

        /// <summary>How far something at this point pushes the doors, from 0 to 1.</summary>
        float Push(Vector3 at, float starts, float full, out float from)
        {
            var p = transform.InverseTransformPoint(at);
            from = p.z >= 0 ? 1 : -1;
            if (Mathf.Abs(p.x) > HalfWidth || p.y < -.6f || p.y > 2.7f) return 0;
            return Mathf.InverseLerp(starts, full, Mathf.Abs(p.z));
        }

        void Update()
        {
            MeasurePaces();
            float target = 0, from = 1;
            PlayerAvatar who = null;
            foreach (var p in PlayerAvatar.All)
            {
                if (p.Caught.Value) continue;
                Try(Push(p.HeadAt, .95f, .45f, out var a), a, p);
                Try(Push(p.HandAt(true), .5f, .1f, out var b), b, p);
                Try(Push(p.HandAt(false), .5f, .1f, out var c), c, p);
            }
            foreach (var b in PreyBot.All) if (b.Playing) Try(Push(b.HeadAt, 1.1f, .5f, out var d), d, null);
            var round = RoundManager.Instance;
            var byMonster = false;
            if (round != null && round.monster.State.Value != Hunt.Resting)
            {
                var push = Push(round.monster.transform.position + Vector3.up, 1.5f, .8f, out var m);
                if (push > target) { target = push; from = m; byMonster = true; }
            }
            if (round != null && round.crawler.State.Value != Hunt.Resting) Try(Push(round.crawler.transform.position + Vector3.up * .8f, 1.6f, .9f, out var n), n, null);
            void Try(float push, float f, PlayerAvatar p) { if (push > target) { target = push; from = f; who = p; } }

            if (target > .05f && !moving)
            {
                moving = true;
                side = from;
                if (byMonster) MonsterVisits++;
                Announce(byMonster ? null : who, byMonster && round.monster.State.Value == Hunt.Chase, byMonster);
            }
            Open = Mathf.MoveTowards(Open, target, Time.deltaTime * (target > Open ? OpenRate : CloseRate));
            if (moving && target <= .05f && Open <= 0) moving = false;
            if (Mathf.Abs(Open - shown) > .001f) Turn();
        }

        void Announce(PlayerAvatar who, bool slam, bool monster)
        {
            var speed = who != null && paces.TryGetValue(who, out var pace) ? pace.Speed : 0;
            slam |= speed > SlamSpeed;
            var at = transform.position + Vector3.up * 1.1f;
            SoundDirector.Play(slam ? "door_slam" : "door_creak", at, slam ? .9f : monster ? .7f : .35f);
            // Only the host's monster listens, and it never hunts its own noise.
            if (slam && who != null && Hosting) Noise.Emit(at, Mathf.Clamp(4 + speed * 1.7f, 8, 14), who);
        }

        static bool Hosting => RoundManager.Instance != null && RoundManager.Instance.IsSpawned && RoundManager.Instance.IsServer;

        void Turn()
        {
            shown = Open;
            // They swing away from whoever pushes.
            var angle = Mathf.SmoothStep(0, MostTurn, Open) * side;
            left.localRotation = Quaternion.Euler(0, angle, 0);
            right.localRotation = Quaternion.Euler(0, -angle, 0);
        }
    }
}
