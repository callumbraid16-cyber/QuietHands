using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace QuietHands
{
    public enum Phase : byte { Lobby, FindFuses, StartGenerator, FindKeycard, Escape, Won, Lost }

    /// <summary>The rules of a round. The host runs them and everyone else sees the result.</summary>
    public class RoundManager : NetworkBehaviour
    {
        public static RoundManager Instance { get; private set; }

        public CarryItem[] items;
        public Transform startButton, fuseBox, lever, keyReader, blastDoor, lift;
        public GameObject[] shaftGrates;
        public GameObject[] fittedFuses;
        public Light[] lamps;
        public MonsterBrain monster;
        public CrawlerBrain crawler;
        public NavMeshData navMesh;
        public Material lampMaterial;

        public readonly NetworkVariable<Phase> State = new NetworkVariable<Phase>();
        public readonly NetworkVariable<int> Fuses = new NetworkVariable<int>();
        /// <summary>Seconds until the round is lost because nobody is left, or 0 while someone is.</summary>
        public readonly NetworkVariable<byte> Closing = new NetworkVariable<byte>();

        /// <summary>Comebacks per player in a round, how long being caught costs, and how long an empty round waits for one.</summary>
        public const byte RoundRespawns = 2;
        public const float RespawnSeconds = 6, WaitSeconds = 25;
        /// <summary>Where a caught player waits when there is nobody to watch.</summary>
        public static Vector3 WaitingPlace => FacilityPlan.Centre(0, 3, 3) + Vector3.up * .1f;
        /// <summary>In front of every locker, for the monster to look into.</summary>
        public Vector3[] lockers;
        /// <summary>The middle of each of those lockers, in the same order.</summary>
        public Vector3[] lockerMiddles;
        public Vector3 LockerInside(Vector3 front) => lockerMiddles[Array.IndexOf(lockers, front)];
        float emptyFor;

        public event Action<Phase> Changed;
        public bool Powered => State.Value >= Phase.FindKeycard && State.Value != Phase.Lost || poweredThisRound;
        bool poweredThisRound;

        const float EndSeconds = 6, LiftSeconds = 3, LiftRadius = 2.2f, LampRange = 28;
        float timer, flickerUntil;
        float[] lampPower;
        bool[] safe;
        NavMeshDataInstance nav;
        Vector3 doorClosed;
        Quaternion leverUp;

        // Squares where fuses and the keycard may appear: (level, column, row). One area each, so they are always spread out.
        static readonly (int, float, float)[][] FuseAreas =
        {
            new[] { (0, 8.6f, 1.4f), (0, 11.8f, 3f) }, new[] { (0, 15.6f, 4.6f), (0, 18.8f, 3.2f) },
            new[] { (0, 2f, 14f), (0, 7f, 11.6f) }, new[] { (0, 12f, 10.6f), (0, 13.6f, 13.6f) }, new[] { (0, 22.8f, 13.6f), (0, 24.2f, 10.4f) },
            new[] { (0, 18.6f, 20.6f), (0, 25.8f, 20.4f) }, new[] { (0, 1.9f, 20.2f), (0, 5f, 21f) }, new[] { (0, 8.3f, 19.2f), (0, 14.9f, 19f) },
            new[] { (0, 29f, 3f), (0, 31.8f, 2.4f) }, new[] { (0, 36.4f, 3f), (0, 34.3f, 4.8f) }, new[] { (0, 30f, 12f), (0, 36.6f, 10.4f) }, new[] { (0, 29.2f, 20.3f), (0, 34.6f, 20f) },
            new[] { (0, 2.6f, 27f), (0, 9f, 28f) }, new[] { (0, 13f, 26.6f), (0, 21.4f, 29f) }, new[] { (0, 27f, 27f), (0, 26.4f, 28.6f) }, new[] { (0, 33f, 27.6f), (0, 37.2f, 28.4f) }
        };
        /// <summary>One fuse is always on a deep floor, so the lift is part of every round.</summary>
        static readonly (int, float, float)[][] DeepFuseAreas =
        {
            new[] { (2, 13f, 10.4f), (2, 10.4f, 13f) }, new[] { (2, 21.4f, 12.6f), (2, 17.6f, 11.4f) }, new[] { (2, 30.8f, 12.6f), (2, 29f, 10.4f) }, new[] { (2, 12f, 15.4f), (2, 30f, 15.6f) },
            new[] { (3, 11f, 12f), (3, 14f, 12.8f) }, new[] { (3, 20f, 12.4f) }, new[] { (3, 26.6f, 11.4f), (3, 30f, 12.4f) }, new[] { (3, 12.6f, 16.4f), (3, 27.4f, 15.6f) }
        };
        static readonly (int, float, float)[] CardSpots = { (2, 10.6f, 11f), (3, 21f, 16.4f), (0, 1.4f, 16f), (0, 25.6f, 16.6f), (0, 1.6f, 12.6f), (0, 11.4f, 1.6f), (0, 23.4f, 12.4f), (0, 21f, 21f), (0, 2f, 19f), (0, 31.4f, 16.9f), (0, 37f, 14.1f), (0, 21.6f, 30f), (0, 33.4f, 30f), (0, 1.4f, 28f) };

        static readonly (int, float, float)[] BottleSpots = { (2, 13f, 7.8f), (2, 23.4f, 10.6f), (3, 22.6f, 7.8f), (0, 10f, 1.5f), (0, 17f, 4.2f), (0, 7.9f, 7.7f), (0, 18f, 8.2f), (0, 19.4f, 20f), (0, 4.4f, 20.4f), (0, 12.2f, 20.9f), (0, 4f, 11.4f), (0, 4f, 16.4f), (0, 22.5f, 11f), (0, 14.2f, 16.8f), (0, 29f, 8f), (0, 35.8f, 16.4f), (0, 11.4f, 23.4f), (0, 28.2f, 24.1f), (0, 12.6f, 28.8f), (0, 32.6f, 26.4f), (0, 31f, 19.9f) };

        /// <summary>Every place an item can appear, for the map test.</summary>
        public IEnumerable<(string, Vector3)> ItemSpots()
        {
            foreach (var s in FuseAreas.Concat(DeepFuseAreas).SelectMany(a => a)) yield return ("fuse at " + s, Spot(s));
            foreach (var s in CardSpots) yield return ("keycard at " + s, Spot(s));
            foreach (var s in BottleSpots) yield return ("bottle at " + s, Spot(s));
        }

        void Awake()
        {
            Instance = this;
            doorClosed = blastDoor.position;
            leverUp = lever.localRotation;
            lampPower = lamps.Select(l => l.intensity).ToArray();
            safe = lamps.Select(l => FacilityPlan.Safe(l.transform.position)).ToArray();
            nav = NavMesh.AddNavMeshData(navMesh);
            Application.quitting += () => Shader.SetGlobalFloat(LampCountId, 0);
        }

        public override void OnDestroy()
        {
            nav.Remove();
            if (Instance == this) Instance = null;
            base.OnDestroy();
        }

        public override void OnNetworkSpawn()
        {
            State.OnValueChanged += (_, now) => Apply(now);
            Fuses.OnValueChanged += (_, n) => ShowFuses(n);
            Apply(State.Value);
            ShowFuses(Fuses.Value);
            if (IsServer)
            {
                foreach (var i in items) i.Remove();
                NetworkManager.OnClientConnectedCallback += Joined;
                foreach (var p in PlayerAvatar.All) SendToLobby(p);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && NetworkManager != null) NetworkManager.OnClientConnectedCallback -= Joined;
        }

        void Joined(ulong id)
        {
            var p = PlayerAvatar.All.FirstOrDefault(a => a.OwnerClientId == id);
            if (p == null) return;
            // Someone who joins mid-round watches until the next one.
            if (State.Value != Phase.Lobby || HuntGame.Active)
            {
                p.Caught.Value = true;
                p.Respawns.Value = HuntGame.Active ? (byte)1 : RoundRespawns;
            }
            SendToLobby(p);
        }

        public bool Playing => State.Value > Phase.Lobby && State.Value < Phase.Won;

        /// <summary>Host only: a caught player has asked to come back.</summary>
        public void Respawn(PlayerAvatar p)
        {
            // A little early is fine: their clock started a moment after this one.
            if (!IsServer || !p.Caught.Value || p.Respawns.Value == 0 || Time.time - p.CaughtAt < RespawnSeconds - .5f) return;
            if (HuntGame.Active) { if (!HuntGame.Instance.Respawn(p)) return; }
            else if (Playing) SendToLobby(p);
            else return;
            p.Respawns.Value--;
            p.Caught.Value = false;
        }

        public static void SendToLobby(PlayerAvatar p)
        {
            // By place in the room, not by ID: IDs keep growing as people leave and rejoin.
            var i = Mathf.Max(0, PlayerAvatar.All.IndexOf(p)) % 8;
            p.TeleportClientRpc(FacilityPlan.Centre(0, 2f + i % 4 * .7f, 2.9f + i / 4 * .8f) + Vector3.up * .1f, 0);
        }

        void ShowFuses(int n) { for (var i = 0; i < fittedFuses.Length; i++) fittedFuses[i].SetActive(i < n); }

        void Apply(Phase now)
        {
            if (now == Phase.Lobby) poweredThisRound = false;
            if (now == Phase.FindKeycard) poweredThisRound = true;
            var open = now == Phase.Escape || now == Phase.Won;
            blastDoor.GetComponent<NavMeshObstacle>().enabled = !open;
            foreach (var g in shaftGrates) g.SetActive(!open);
            Changed?.Invoke(now);
        }

        void Update()
        {
            if (!IsSpawned) return;
            var open = State.Value == Phase.Escape || State.Value == Phase.Won;
            blastDoor.position = Vector3.MoveTowards(blastDoor.position, open ? doorClosed + Vector3.up * 2.35f : doorClosed, Time.deltaTime * (open ? .8f : 20));
            lever.localRotation = Quaternion.Slerp(lever.localRotation, poweredThisRound ? leverUp * Quaternion.Euler(110, 0, 0) : leverUp, Time.deltaTime * 6);
            Lights();
            if (IsServer) Host();
        }

        void Host()
        {
            switch (State.Value)
            {
                case Phase.Lobby:
                    if (!HuntGame.Active && Touching(startButton.position, .2f)) StartRound();
                    break;
                case Phase.FindFuses:
                    foreach (var i in items)
                        if (i.kind == ItemKind.Fuse && i.Available && Near(i.At, fuseBox.position, .6f))
                        {
                            i.Remove();
                            Noise.Emit(fuseBox.position, 6, null);
                            if (++Fuses.Value >= 3) { State.Value = Phase.StartGenerator; break; }
                        }
                    break;
                case Phase.StartGenerator:
                    if (Touching(lever.position + Vector3.up * .3f, .32f))
                    {
                        var spot = CardSpots[UnityEngine.Random.Range(0, CardSpots.Length)];
                        items.First(i => i.kind == ItemKind.Keycard).Place(Spot(spot));
                        State.Value = Phase.FindKeycard;
                        Noise.Emit(lever.position, 40, null);
                    }
                    break;
                case Phase.FindKeycard:
                    var card = items.First(i => i.kind == ItemKind.Keycard);
                    if (card.Available && Near(card.At, keyReader.position, .45f))
                    {
                        card.Remove();
                        State.Value = Phase.Escape;
                        Noise.Emit(keyReader.position, 14, null);
                    }
                    break;
                case Phase.Escape:
                    var alive = Alive().ToList();
                    var all = alive.Count > 0 && alive.All(p => Near(new Vector3(p.HeadAt.x, lift.position.y, p.HeadAt.z), lift.position, LiftRadius) && p.HeadAt.y < lift.position.y + 3);
                    timer = all ? timer + Time.deltaTime : 0;
                    if (timer >= LiftSeconds) End(Phase.Won);
                    break;
                case Phase.Won:
                case Phase.Lost:
                    timer += Time.deltaTime;
                    if (timer >= EndSeconds) BackToLobby();
                    break;
            }
            if (!Playing || Alive().Any()) { emptyFor = 0; if (Closing.Value != 0) Closing.Value = 0; return; }
            // Everyone is out. Wait a while if someone could still come back.
            emptyFor += Time.deltaTime;
            var left = PlayerAvatar.All.Any(p => p.Respawns.Value > 0) ? WaitSeconds - emptyFor : 0;
            var shown = (byte)Mathf.Max(0, Mathf.CeilToInt(left));
            if (Closing.Value != shown) Closing.Value = shown;
            if (left <= 0) End(Phase.Lost);
        }

        public static IEnumerable<PlayerAvatar> Alive() => PlayerAvatar.All.Where(p => !p.Caught.Value);
        static bool Near(Vector3 a, Vector3 b, float r) => (a - b).sqrMagnitude < r * r;
        static bool Touching(Vector3 at, float r) => Alive().Any(p => Near(p.HandAt(true), at, r) || Near(p.HandAt(false), at, r));

        static Vector3 Spot((int level, float col, float row) s)
        {
            // Drop from above so the item lands on whatever furniture is there.
            var p = FacilityPlan.Centre(s.level, s.col, s.row);
            return Physics.Raycast(p + Vector3.up * 1.9f, Vector3.down, out var hit, 3) ? hit.point + Vector3.up * .06f : p + Vector3.up * .06f;
        }

        public void StartRound()
        {
            if (!IsServer || State.Value != Phase.Lobby || HuntGame.Active) return;
            Fuses.Value = 0;
            foreach (var p in PlayerAvatar.All) p.Respawns.Value = RoundRespawns;
            var areas = DeepFuseAreas.OrderBy(_ => UnityEngine.Random.value).Take(1).Concat(FuseAreas.OrderBy(_ => UnityEngine.Random.value)).ToArray();
            var bottles = BottleSpots.OrderBy(_ => UnityEngine.Random.value).ToArray();
            int n = 0, b = 0;
            foreach (var i in items)
            {
                if (i.kind == ItemKind.Bottle) { i.Place(Spot(bottles[b++])); continue; }
                if (i.kind != ItemKind.Fuse) { i.Remove(); continue; }
                var area = areas[n++];
                i.Place(Spot(area[UnityEngine.Random.Range(0, area.Length)]));
            }
            monster.Begin();
            crawler.Begin();
            State.Value = Phase.FindFuses;
        }

        void End(Phase how)
        {
            timer = emptyFor = 0;
            Closing.Value = 0;
            monster.Rest();
            crawler.Rest();
            State.Value = how;
        }

        void BackToLobby()
        {
            timer = 0;
            foreach (var i in items) i.Remove();
            foreach (var p in PlayerAvatar.All) { p.Caught.Value = false; SendToLobby(p); }
            Fuses.Value = 0;
            State.Value = Phase.Lobby;
        }

        static readonly Vector4[] lampPlaces = new Vector4[12], lampColours = new Vector4[12];
        static readonly int LampsId = Shader.PropertyToID("_QHLamps"), LampColoursId = Shader.PropertyToID("_QHLampColours"), LampCountId = Shader.PropertyToID("_QHLampCount"), LampAverageId = Shader.PropertyToID("_QHLampAverage");
        readonly float[] lampGaps = new float[12];

        /// <summary>Tells the walls how bright the nearest lamps are, nearest first, so that their stored light flickers too.</summary>
        void ShareLamps(Vector3 eye)
        {
            var count = 0;
            for (var i = 0; i < lamps.Length; i++)
            {
                if (!lamps[i].enabled) continue;
                var at = lamps[i].transform.position;
                var gap = (at - eye).sqrMagnitude;
                var k = count < 12 ? count++ : 11;
                if (k == 11 && count == 12 && lampGaps[11] > 0 && lampGaps[11] <= gap) continue;
                while (k > 0 && lampGaps[k - 1] > gap) { lampGaps[k] = lampGaps[k - 1]; lampPlaces[k] = lampPlaces[k - 1]; lampColours[k] = lampColours[k - 1]; k--; }
                lampGaps[k] = gap;
                lampPlaces[k] = new Vector4(at.x, at.y, at.z, lamps[i].intensity / Mathf.Max(.01f, lampPower[i]));
                var c = lamps[i].color.linear * lampPower[i];
                lampColours[k] = new Vector4(c.r, c.g, c.b, lampPower[i]);
            }
            for (var i = 0; i < 12; i++) lampGaps[i] = 0;
            Shader.SetGlobalVectorArray(LampsId, lampPlaces);
            Shader.SetGlobalVectorArray(LampColoursId, lampColours);
            Shader.SetGlobalFloat(LampCountId, count);
            Shader.SetGlobalFloat(LampAverageId, GameSettings.Brightness * (poweredThisRound ? 1.35f : 1));
        }

        /// <summary>The ramp joins the top two levels. The deep floors are each on their own.</summary>
        static bool SameFloors(float a, float b) => Mathf.Max(1, FacilityPlan.LevelAt(a)) == Mathf.Max(1, FacilityPlan.LevelAt(b));

        public void FlickerLights(float seconds) => FlickerClientRpc(seconds);

        [ClientRpc]
        void FlickerClientRpc(float seconds) => flickerUntil = Time.time + seconds;

        void Lights()
        {
            var flicker = Time.time < flickerUntil;
            var calm = GameSettings.ReducedFlashing;
            var cam = Camera.main;
            for (var i = 0; i < lamps.Length; i++)
            {
                // The fog hides distant lamps, and the headset can only draw so many lights at once.
                if (cam != null) lamps[i].enabled = (lamps[i].transform.position - cam.transform.position).sqrMagnitude < LampRange * LampRange && SameFloors(lamps[i].transform.position.y, cam.transform.position.y);
                var power = lampPower[i] * (poweredThisRound ? 1.35f : 1f);
                if (safe[i]) { lamps[i].intensity = lampPower[i] * GameSettings.Brightness; continue; }
                if (flicker) power *= calm ? .35f : Mathf.PerlinNoise(Time.time * 13, i * 7.3f) > .5f ? 1 : .06f;
                else if (!poweredThisRound && i % 3 == 1) power *= calm ? .85f : Mathf.PerlinNoise(Time.time * 2.3f, i * 3.1f) > .3f ? 1 : .35f;
                // The dark follows it: lamps fail as it comes near and recover once it has passed.
                {
                    var near = 0f;
                    if (monster.State.Value != Hunt.Resting) near = Mathf.InverseLerp(8, 3, Vector3.Distance(lamps[i].transform.position, monster.transform.position + Vector3.up * 1.5f));
                    if (crawler.State.Value != Hunt.Resting) near = Mathf.Max(near, Mathf.InverseLerp(6.5f, 3, Vector3.Distance(lamps[i].transform.position, crawler.transform.position + Vector3.up * 1.5f)));
                    if (near > 0) power *= Mathf.Lerp(1, calm ? .45f : Mathf.PerlinNoise(Time.time * 9, i * 5.7f) > .42f ? .6f : .12f, near);
                }
                lamps[i].intensity = Mathf.Lerp(lamps[i].intensity, power * GameSettings.Brightness, Time.deltaTime * (calm ? 4 : 30));
            }
            if (cam != null) ShareLamps(cam.transform.position);
        }
    }
}
