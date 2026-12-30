using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace QuietHands
{
    public enum LiftStage : byte { Open, Closing, Moving, Opening }

    /// <summary>
    /// A lift between the main floor and the two deep floors. There are three of them. Every stop has an identical car, and riders are
    /// passed from one to the other while the doors are shut. Nothing seems to slide past, which keeps it comfortable in VR.
    /// </summary>
    public class LiftCar : NetworkBehaviour
    {
        /// <summary>The lift in the middle of the main hall.</summary>
        public static LiftCar Instance { get; private set; }
        public static readonly List<LiftCar> All = new List<LiftCar>();
        public int column = 20;
        /// <summary>Everything that belongs to each stop, so that only the one on the player's own floor is drawn.</summary>
        public Transform[] stops;
        public static readonly int[] Levels = { 0, 2, 3 };
        public static readonly string[] Names = { "MAIN FLOOR", "WARDS", "THE NEST" };
        public const float DoorSeconds = 1.5f, RideSeconds = 4.5f;

        /// <summary>Two door halves for each stop, left then right.</summary>
        public Transform[] doors;
        /// <summary>Three buttons in each car, one for each stop.</summary>
        public Transform[] floorButtons;
        public Transform[] callButtons;

        public readonly NetworkVariable<byte> Stop = new NetworkVariable<byte>();
        public readonly NetworkVariable<LiftStage> Stage = new NetworkVariable<LiftStage>();

        float timer;
        int going;
        static bool warned;
        Renderer[][] looks;
        int drawn = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() { All.Clear(); Instance = null; warned = false; }
        Vector3[] shut;
        readonly float[] open = new float[3];

        public Vector3 Middle(int stop) => FacilityPlan.Centre(Levels[stop], column, FacilityPlan.LiftRow);

        public bool Inside(Vector3 p, int stop)
        {
            var d = p - Middle(stop);
            return Mathf.Abs(d.x) < 1 && Mathf.Abs(d.z) < 1 && d.y > -.5f && d.y < 2.6f;
        }

        void Awake()
        {
            All.Add(this);
            if (column == FacilityPlan.LiftCols[0]) Instance = this;
            looks = stops.Select(s => s.GetComponentsInChildren<Renderer>()).ToArray();
            shut = doors.Select(d => d.position).ToArray();
        }

        public override void OnDestroy()
        {
            All.Remove(this);
            if (Instance == this) Instance = null;
            base.OnDestroy();
        }

        public override void OnNetworkSpawn()
        {
            open[Stop.Value] = Stage.Value == LiftStage.Open ? 1 : 0;
            Stop.OnValueChanged += Carry;
            Stage.OnValueChanged += (_, now) =>
            {
                var at = Middle(Stop.Value) + Vector3.up * 1.4f;
                if (now == LiftStage.Closing) { SoundDirector.Play("button", at, .7f); SoundDirector.Play("door_creak", at, .7f); }
                if (now == LiftStage.Moving) SoundDirector.Play("lift", at, .9f, 0);
                if (now == LiftStage.Opening) { SoundDirector.Play("card_ok", at, .5f, 0); SoundDirector.Play("door_creak", at, .7f); }
            };
        }

        /// <summary>Everyone runs this for their own player. The host also brings along anything lying on the floor.</summary>
        void Carry(byte was, byte now)
        {
            var by = Middle(now) - Middle(was);
            var rig = PlayerRig.Instance;
            var me = PlayerAvatar.Local;
            if (rig != null && me != null && !me.Caught.Value && Inside(rig.head.position, was))
            {
                rig.Move.Shift(by);
                if (now > 0 && !warned && ObjectiveHint.Instance != null)
                {
                    warned = true;
                    ObjectiveHint.Instance.SayAt("Something else lives down here.\nIt is deaf, but it sees movement.\nWhen it clicks, stand perfectly still.", .6f);
                }
            }
            if (IsServer) foreach (var i in RoundManager.Instance.items) if (i.Available && !i.Held && Inside(i.At, was)) i.Shift(by);
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) Host();
            for (var s = 0; s < 3; s++)
            {
                var wanted = s == Stop.Value && (Stage.Value == LiftStage.Open || Stage.Value == LiftStage.Opening) ? 1 : 0;
                open[s] = Mathf.MoveTowards(open[s], wanted, Time.deltaTime / DoorSeconds);
                var slide = Mathf.SmoothStep(0, .93f, open[s]);
                doors[s * 2].position = shut[s * 2] + Vector3.left * slide;
                doors[s * 2 + 1].position = shut[s * 2 + 1] + Vector3.right * slide;
            }
            var rig = PlayerRig.Instance;
            if (Stage.Value == LiftStage.Moving && rig != null && Inside(rig.head.position, Stop.Value))
            {
                PlayerRig.Buzz(true, .07f, .04f);
                PlayerRig.Buzz(false, .07f, .04f);
            }
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var level = FacilityPlan.LevelAt(cam.transform.position.y);
            if (level == drawn) return;
            drawn = level;
            for (var s = 0; s < stops.Length; s++) foreach (var r in looks[s]) r.enabled = Levels[s] == level;
        }

        static bool Touched(Vector3 at) => RoundManager.Alive().Any(p => (p.HandAt(true) - at).sqrMagnitude < .0169f || (p.HandAt(false) - at).sqrMagnitude < .0169f);

        /// <summary>Someone standing between the doors keeps them open.</summary>
        bool Blocked()
        {
            var door = Middle(Stop.Value) + new Vector3(0, 0, -.93f);
            return RoundManager.Alive().Any(p => { var d = p.HeadAt - door; return Mathf.Abs(d.x) < 1.1f && Mathf.Abs(d.z) < .28f && d.y > -.5f && d.y < 2.6f; });
        }

        void Host()
        {
            timer += Time.deltaTime;
            switch (Stage.Value)
            {
                case LiftStage.Open:
                    if (timer < .6f) break;
                    for (var s = 0; s < 3; s++)
                        if (s != Stop.Value && (Touched(callButtons[s].position) || Touched(floorButtons[Stop.Value * 3 + s].position)))
                        {
                            going = s;
                            Next(LiftStage.Closing);
                            break;
                        }
                    break;
                case LiftStage.Closing:
                    if (Blocked()) { Next(LiftStage.Opening); break; }
                    if (timer > DoorSeconds + .2f) Next(LiftStage.Moving);
                    break;
                case LiftStage.Moving:
                    if (timer > RideSeconds * .5f && Stop.Value != going) Stop.Value = (byte)going;
                    if (timer > RideSeconds) Next(LiftStage.Opening);
                    break;
                case LiftStage.Opening:
                    if (timer > DoorSeconds) Next(LiftStage.Open);
                    break;
            }
        }

        void Next(LiftStage stage) { timer = 0; Stage.Value = stage; }
    }
}
