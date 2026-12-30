using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace QuietHands
{
    public enum HuntStage : byte { Off, Hiding, Hunting, Over }

    /// <summary>
    /// The mode where a player is the monster. Whoever presses the button becomes it and must catch every ape before time runs out.
    /// It sees poorly, but every noise shows up as a glow, even through walls. Computer apes fill in when there are few players.
    /// There are two monsters to play: the Listener sees noise, and the Crawler sees movement. Both can lunge and screech.
    /// The host runs the rules and everyone else sees the result.
    /// </summary>
    public class HuntGame : NetworkBehaviour
    {
        public static HuntGame Instance { get; private set; }
        public static bool Active => Instance != null && Instance.IsSpawned && Instance.Stage.Value != HuntStage.Off;
        public static readonly string[] MapNames = { "FREIGHT YARD", "WARD 9", "SNOWBOUND VILLAGE" };

        public Transform monsterButton, mapButton, kindButton;
        public TextMeshPro mapText, kindText;
        public static readonly string[] KindNames = { "THE LISTENER", "THE CRAWLER" };
        static readonly string[] KindWords = { "sees every noise", "sees everything that moves" };
        public PreyBot[] bots;
        public Material pingMaterial;

        [Serializable] public class Scenery { public Renderer[] pieces; }
        /// <summary>What to draw for each map, then each deep floor, and for the main game.</summary>
        public Scenery[] maps;
        public Scenery main;
        public int Drawn { get; private set; } = -2;

        /// <summary>Draws one monster map or deep floor, or the main game for -1, and nothing of the others.</summary>
        void Draw(int map)
        {
            if (Drawn == map) return;
            Drawn = map;
            for (var i = 0; i < maps.Length; i++) foreach (var r in maps[i].pieces) if (r != null) r.enabled = i == map;
            foreach (var r in main.pieces) if (r != null) r.enabled = map < 0;
            // Skipping hidden rooms only works in the main game. Elsewhere it would hide things that can be seen.
            if (Camera.main != null) Camera.main.useOcclusionCulling = map < 0;
        }

        void LateUpdate()
        {
            if (Stage.Value == HuntStage.Off && Camera.main != null) Draw(FacilityPlan.LevelAt(Camera.main.transform.position.y) >= 2 ? FacilityPlan.SceneryAt(Camera.main.transform.position) : -1);
        }

        public readonly NetworkVariable<byte> Map = new NetworkVariable<byte>();
        /// <summary>0 is the Listener and 1 the Crawler.</summary>
        public readonly NetworkVariable<byte> Kind = new NetworkVariable<byte>();
        public readonly NetworkVariable<ulong> MonsterId = new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<bool> MonsterWon = new NetworkVariable<bool>();
        public readonly NetworkVariable<byte> Left = new NetworkVariable<byte>();
        /// <summary>Whole seconds until the current stage ends.</summary>
        public readonly NetworkVariable<short> Clock = new NetworkVariable<short>();
        /// <summary>Kept last: clients read these in order, so everything else is up to date when this changes.</summary>
        public readonly NetworkVariable<HuntStage> Stage = new NetworkVariable<HuntStage>();

        /// <summary>Was I the monster, did my side win, and how many were caught.</summary>
        public event Action<bool, bool, int> Finished;
        public int PingsSeen { get; private set; }
        public bool LocalIsMonster => Stage.Value != HuntStage.Off && NetworkManager != null && MonsterId.Value == NetworkManager.LocalClientId;

        public const float HideSeconds = 12, HuntSeconds = 180, EndSeconds = 6;
        const int WantedPrey = 4;
        const float GrabReach = .40f;
        public const float LungeSpeed = 7.5f, LungeWait = 5, ScreechWait = 18, ScreechRange = 18, RageSeconds = 45;
        const float SightRange = 15, SightEvery = .35f, ComebackSeconds = 15;

        float timer, sightAt, screechedAt = -99, screechUntil, screechPing, lungedAt = -99;
        bool mapHeld, kindHeld;
        readonly Dictionary<object, Vector3> seenAt = new Dictionary<object, Vector3>();
        int preyAtStart;

        void Awake() { Instance = this; Draw(-1); }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public override void OnNetworkSpawn()
        {
            Map.OnValueChanged += (_, __) => ShowMap();
            Kind.OnValueChanged += (_, __) => ShowMap();
            Stage.OnValueChanged += (_, now) => Changed(now);
            Clock.OnValueChanged += (_, now) => Tick(now);
            ShowMap();
            Draw(Stage.Value == HuntStage.Off ? -1 : Map.Value);
            if (IsServer) Noise.Made += Heard;
        }

        public override void OnNetworkDespawn()
        {
            Noise.Made -= Heard;
            Restore();
        }

        void ShowMap()
        {
            mapText.text = "MAP " + (Map.Value + 1) + " OF 3\n<b>" + MapNames[Map.Value % 3] + "</b>\n<size=70%>touch to change</size>";
            kindText.text = "MONSTER\n<b>" + KindNames[Kind.Value % 2] + "</b>\n<size=70%>" + KindWords[Kind.Value % 2] + "</size>";
        }

        // ---- Host

        PlayerAvatar Monster => PlayerAvatar.All.FirstOrDefault(p => p.OwnerClientId == MonsterId.Value);
        static bool Touch(PlayerAvatar p, Vector3 at, float r) => (p.HandAt(true) - at).sqrMagnitude < r * r || (p.HandAt(false) - at).sqrMagnitude < r * r;

        void Host()
        {
            timer -= Time.deltaTime;
            var seconds = (short)Mathf.Max(0, Mathf.CeilToInt(timer));
            if (Stage.Value != HuntStage.Off && Clock.Value != seconds) Clock.Value = seconds;
            switch (Stage.Value)
            {
                case HuntStage.Off:
                    if (RoundManager.Instance == null || !RoundManager.Instance.IsSpawned || RoundManager.Instance.State.Value != Phase.Lobby) return;
                    var held = PlayerAvatar.All.Any(p => Touch(p, mapButton.position, .2f));
                    if (held && !mapHeld) Map.Value = (byte)((Map.Value + 1) % MapNames.Length);
                    mapHeld = held;
                    held = PlayerAvatar.All.Any(p => Touch(p, kindButton.position, .2f));
                    if (held && !kindHeld) Kind.Value = (byte)((Kind.Value + 1) % KindNames.Length);
                    kindHeld = held;
                    var who = PlayerAvatar.All.FirstOrDefault(p => Touch(p, monsterButton.position, .2f));
                    if (who != null) Begin(who);
                    break;
                case HuntStage.Hiding:
                    if (Monster == null) { End(false); break; }
                    if (timer <= 0) { Stage.Value = HuntStage.Hunting; timer = HuntSeconds; }
                    break;
                case HuntStage.Hunting:
                    var monster = Monster;
                    if (monster == null) { End(false); break; }
                    Grab(monster);
                    if (Kind.Value == 1) Watch(monster);
                    Echo(monster);
                    var left = Prey().Count() + bots.Count(b => b.Playing);
                    if (Left.Value != left) Left.Value = (byte)left;
                    // A caught ape who may still come back keeps the hunt open for a short while.
                    if (left == 0 && !PlayerAvatar.All.Any(p => p != monster && p.Caught.Value && p.Respawns.Value > 0 && Time.time - p.CaughtAt < ComebackSeconds)) End(true);
                    else if (timer <= 0) End(false);
                    break;
                case HuntStage.Over:
                    if (timer <= 0) BackToLobby();
                    break;
            }
        }

        IEnumerable<PlayerAvatar> Prey() => PlayerAvatar.All.Where(p => p.OwnerClientId != MonsterId.Value && !p.Caught.Value);

        public void Begin(PlayerAvatar who)
        {
            if (!IsServer || Stage.Value != HuntStage.Off || RoundManager.Instance.State.Value != Phase.Lobby) return;
            MonsterId.Value = who.OwnerClientId;
            MonsterWon.Value = false;
            foreach (var p in PlayerAvatar.All) p.Respawns.Value = (byte)(p == who ? 0 : 1);
            screechedAt = lungedAt = -99;
            screechUntil = 0;
            seenAt.Clear();
            var spots = Spots(Map.Value).OrderBy(_ => UnityEngine.Random.value).ToList();
            var den = spots[0];
            // Everyone else starts well away from the monster, and apart from each other where there is room.
            var far = spots.Skip(1).OrderByDescending(s => Mathf.Min(Vector3.Distance(s, den), 16)).ToList();
            who.TeleportClientRpc(den + Vector3.up * .1f, OpenWay(den));
            var next = 0;
            foreach (var p in PlayerAvatar.All.Where(p => p != who)) { p.TeleportClientRpc(far[next] + Vector3.up * .1f, OpenWay(far[next])); next++; }
            var fill = Mathf.Clamp(WantedPrey - next, 0, bots.Length);
            for (var i = 0; i < bots.Length; i++) if (i < fill) bots[i].Begin(far[next++]); else bots[i].Leave();
            preyAtStart = next;
            Left.Value = (byte)next;
            timer = HideSeconds;
            Stage.Value = HuntStage.Hiding;
        }

        /// <summary>The direction with the longest clear view, so that nobody starts with their nose to a wall.</summary>
        static float OpenWay(Vector3 feet) => Enumerable.Range(0, 8).Select(i => i * 45f).OrderByDescending(a => Physics.SphereCast(feet + Vector3.up * .9f, .25f, Quaternion.Euler(0, a, 0) * Vector3.forward, out var hit, 20, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 20).First();

        static readonly Dictionary<int, List<Vector3>> known = new Dictionary<int, List<Vector3>>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => known.Clear();

        /// <summary>Clear places to stand on one of the three maps.</summary>
        public static List<Vector3> Spots(int map)
        {
            if (known.TryGetValue(map, out var kept)) return kept;
            var found = new List<Vector3>();
            var area = FacilityPlan.Arena(map);
            for (var row = area.yMin; row < area.yMax; row++)
            for (var col = area.xMin; col < area.xMax; col++)
            {
                var k = FacilityPlan.At(0, col, row);
                if (k == '#' || k == 'D') continue;
                var at = FacilityPlan.Centre(0, col, row);
                if (Physics.CheckCapsule(at + Vector3.up * .45f, at + Vector3.up * 1.2f, .36f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (NavMesh.SamplePosition(at, out var hit, .5f, 1)) found.Add(hit.position);
            }
            if (Application.isPlaying) known[map] = found;
            return found;
        }

        /// <summary>Host only: puts a caught ape back in the hunt, as far from the monster as it can.</summary>
        public bool Respawn(PlayerAvatar p)
        {
            var monster = Monster;
            if (Stage.Value != HuntStage.Hunting || monster == null || p == monster) return false;
            var at = Spots(Map.Value).OrderByDescending(s => Mathf.Min(Vector3.Distance(s, monster.HeadAt), 16) + UnityEngine.Random.value * 3).First();
            p.TeleportClientRpc(at + Vector3.up * .1f, OpenWay(at));
            return true;
        }

        void Glow(Vector3 at, float size) => PingClientRpc(at, size, new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { MonsterId.Value } } });

        IEnumerable<(object who, Vector3 at)> Targets() => Prey().Select(p => ((object)p, p.HeadAt)).Concat(bots.Where(b => b.Playing).Select(b => ((object)b, b.HeadAt)));

        /// <summary>The Crawler's eyes: whatever moves nearby glows, and whatever keeps still does not.</summary>
        void Watch(PlayerAvatar monster)
        {
            if (Time.time < sightAt) return;
            sightAt = Time.time + SightEvery;
            foreach (var (who, at) in Targets().ToList())
            {
                var moved = seenAt.TryGetValue(who, out var was) ? Vector3.Distance(was, at) : 0;
                seenAt[who] = at;
                if (moved > CrawlerBrain.StillHead * SightEvery && moved < 4 && Vector3.Distance(at, monster.HeadAt) < SightRange) Glow(at, 7);
            }
        }

        /// <summary>For two seconds after a screech, everyone in range shows up wherever they hide.</summary>
        void Echo(PlayerAvatar monster)
        {
            if (Time.time > screechUntil || Time.time < screechPing) return;
            screechPing = Time.time + .6f;
            foreach (var (_, at) in Targets().ToList()) if (Vector3.Distance(at, monster.HeadAt) < ScreechRange) Glow(at, 16);
        }

        [ServerRpc(RequireOwnership = false)]
        public void ScreechServerRpc(ServerRpcParams from = default)
        {
            var monster = Monster;
            if (Stage.Value != HuntStage.Hunting || monster == null || from.Receive.SenderClientId != MonsterId.Value || Time.time - screechedAt < ScreechWait - .5f) return;
            screechedAt = Time.time;
            screechUntil = Time.time + 2;
            screechPing = 0;
            foreach (var b in bots) if (b.Playing && Vector3.Distance(b.HeadAt, monster.HeadAt) < 9) b.Panic(monster.HeadAt);
            ScreechClientRpc(monster.HeadAt);
        }

        [ClientRpc]
        void ScreechClientRpc(Vector3 at)
        {
            SoundDirector.Play(Kind.Value == 1 ? "crawler_shriek" : "scream", at, LocalIsMonster ? .5f : 1, .04f);
            var rig = PlayerRig.Instance;
            if (rig == null || LocalIsMonster || Vector3.Distance(rig.head.position, at) > ScreechRange) return;
            PlayerRig.Buzz(true, .8f, .5f);
            PlayerRig.Buzz(false, .8f, .5f);
        }

        [ServerRpc(RequireOwnership = false)]
        void LungeServerRpc(ServerRpcParams from = default)
        {
            if (Stage.Value != HuntStage.Hunting || from.Receive.SenderClientId != MonsterId.Value || Time.time - lungedAt < LungeWait - .5f || Monster == null) return;
            lungedAt = Time.time;
            LungeClientRpc(Monster.HeadAt);
        }

        [ClientRpc]
        void LungeClientRpc(Vector3 at) => SoundDirector.Play("growl", at, LocalIsMonster ? .6f : 1, .1f);

        /// <summary>A hand on an ape's head or shoulders catches it.</summary>
        void Grab(PlayerAvatar monster)
        {
            bool Reaches(Vector3 head)
            {
                if ((head - monster.HeadAt).sqrMagnitude > 2.2f * 2.2f) return false;
                return Touch(monster, head, GrabReach) || Touch(monster, head + Vector3.down * .28f, GrabReach);
            }
            foreach (var p in Prey().ToList()) if (Reaches(p.HeadAt)) p.Catch(Kind.Value == 1);
            foreach (var b in bots) if (b.Playing && Reaches(b.HeadAt)) b.Catch();
        }

        void Heard(Vector3 at, float radius, PlayerAvatar source)
        {
            if (Stage.Value != HuntStage.Hunting || Kind.Value == 1 || radius < 1.5f) return;
            var monster = Monster;
            if (monster == null || source == monster) return;
            // It hears much further than an ape would, or the maps would feel empty.
            if (Vector3.Distance(at, monster.HeadAt) > radius * 2.2f) return;
            Glow(at, radius);
        }

        void End(bool monsterWon)
        {
            foreach (var b in bots) b.Halt();
            Left.Value = (byte)(Prey().Count() + bots.Count(b => b.Playing));
            MonsterWon.Value = monsterWon;
            CaughtClientRpc((byte)(preyAtStart - Mathf.Min(preyAtStart, Left.Value)), monsterWon);
            timer = EndSeconds;
            Stage.Value = HuntStage.Over;
        }

        void BackToLobby()
        {
            foreach (var b in bots) b.Leave();
            foreach (var p in PlayerAvatar.All) { p.Caught.Value = false; RoundManager.SendToLobby(p); }
            Stage.Value = HuntStage.Off;
        }

        /// <summary>For tests: ends the current stage now.</summary>
        public void SkipTime() => timer = 0;

        // ---- Everyone

        class Ping { public Transform Body; public float Age = 9, Size; public MaterialPropertyBlock Block = new MaterialPropertyBlock(); }
        readonly List<Ping> pings = new List<Ping>();
        static readonly int ColourId = Shader.PropertyToID("_Colour");
        GameObject guise;
        Animator guiseAnimator;
        PlayerAvatar dressed;
        Vector3 guiseWas;
        float guiseSpeed, growlAt;
        string clip = "";
        bool viewChanged;
        Color ambient, torchColour;
        float torchPower, torchAngle, torchRange, launch, jump, arm;

        [ClientRpc]
        void PingClientRpc(Vector3 at, float radius, ClientRpcParams to = default)
        {
            PingsSeen++;
            var p = pings.FirstOrDefault(q => q.Age > 1.8f);
            if (p == null)
            {
                if (pings.Count >= 16) return;
                var o = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(o.GetComponent<Collider>());
                o.name = "NoisePing";
                o.GetComponent<Renderer>().sharedMaterial = pingMaterial;
                pings.Add(p = new Ping { Body = o.transform });
            }
            p.Body.position = at;
            p.Age = 0;
            p.Size = Mathf.Lerp(.35f, 1.3f, radius / 18);
            p.Body.gameObject.SetActive(true);
        }

        [ClientRpc]
        void CaughtClientRpc(byte caught, bool monsterWon)
        {
            var me = PlayerAvatar.Local;
            if (me == null) return;
            var monster = LocalIsMonster;
            var won = monster ? monsterWon : !me.Caught.Value;
            Finished?.Invoke(monster, won, caught);
        }

        void Changed(HuntStage now)
        {
            var monster = LocalIsMonster;
            var hint = ObjectiveHint.Instance;
            Draw(now == HuntStage.Off ? -1 : Map.Value);
            switch (now)
            {
                case HuntStage.Hiding:
                    SoundDirector.Play("generator_start", RoundManager.Instance.startButton.position, .4f);
                    // The move to the map arrives at the same moment, so the words wait for it.
                    if (hint != null) hint.SayAt(monster ? "YOU ARE " + KindNames[Kind.Value % 2] + "\n" + (Kind.Value == 1 ? "What moves glows red. Grab apes." : "Noises glow red. Grab apes.") + "\nRight trigger: lunge. Left trigger: screech." : "HIDE!\nAnother player is " + KindNames[Kind.Value % 2] + ".\n" + (Kind.Value == 1 ? "It sees you move. Keep still when it is near." : "It sees every noise you make."), .6f);
                    if (monster) MonsterView();
                    break;
                case HuntStage.Hunting:
                    if (monster) { SoundDirector.Scare(); if (hint != null) hint.Say("HUNT THEM"); }
                    else
                    {
                        var them = Monster;
                        if (them != null) SoundDirector.Play("warning_breath", them.HeadAt, 1);
                        if (hint != null) hint.Say("IT IS LOOSE\nStay quiet for " + (int)(HuntSeconds / 60) + " minutes.");
                    }
                    if (PlayerRig.Instance != null && monster) PlayerRig.Instance.Move.Frozen = false;
                    break;
                case HuntStage.Over:
                    if (hint != null) hint.Say(MonsterWon.Value ? "THE MONSTER WINS\nEvery ape was caught." : "THE APES WIN\n" + Left.Value + " survived.");
                    break;
                case HuntStage.Off:
                    Restore();
                    break;
            }
        }

        /// <summary>The player who is the monster: lunge on the right trigger, screech on the left.</summary>
        void Powers()
        {
            var rig = PlayerRig.Instance;
            if (rig == null || Stage.Value != HuntStage.Hunting) { leftPulled = rightPulled = true; return; }
            if (rig.RightTrigger && !rightPulled && Time.time >= lungeReady)
            {
                var way = rig.head.forward;
                way.y = Mathf.Clamp(way.y, .22f, .6f);
                rig.Move.Launch(way.normalized * LungeSpeed);
                lungeReady = Time.time + LungeWait;
                PlayerRig.Buzz(false, 1, .2f);
                Lunges++;
                LungeServerRpc();
            }
            if (rig.LeftTrigger && !leftPulled && Time.time >= screechReady)
            {
                screechReady = Time.time + ScreechWait;
                PlayerRig.Buzz(true, 1, .5f);
                ScreechServerRpc();
            }
            leftPulled = rig.LeftTrigger;
            rightPulled = rig.RightTrigger;
            // A tap in the hand when each is ready again.
            if (lungeReady > 0 && Time.time >= lungeReady) { lungeReady = 0; PlayerRig.Buzz(false, .4f, .08f); }
            if (screechReady > 0 && Time.time >= screechReady) { screechReady = 0; PlayerRig.Buzz(true, .4f, .08f); }
        }

        bool leftPulled, rightPulled;
        float lungeReady, screechReady, heartAt;
        public int Lunges { get; private set; }

        /// <summary>An ape feels the monster coming before it sees it.</summary>
        void Dread()
        {
            var me = PlayerAvatar.Local;
            var monster = Monster;
            if (me == null || monster == null || me.Caught.Value || Stage.Value != HuntStage.Hunting || Time.time < heartAt) return;
            var gap = Vector3.Distance(me.HeadAt, monster.HeadAt);
            if (gap > 10) return;
            var close = Mathf.InverseLerp(10, 2, gap);
            SoundDirector.Heart(.2f + .6f * close);
            PlayerRig.Buzz(true, .1f + .3f * close, .05f);
            PlayerRig.Buzz(false, .1f + .3f * close, .05f);
            heartAt = Time.time + Mathf.Lerp(1.2f, .5f, close);
        }

        void Tick(int seconds)
        {
            if (Stage.Value == HuntStage.Hunting && seconds == (int)RageSeconds)
            {
                if (LocalIsMonster && viewChanged && PlayerRig.Instance != null)
                {
                    PlayerRig.Instance.Move.maxLaunchSpeed = launch * 1.3f;
                    PlayerRig.Instance.Move.jumpMultiplier = jump * 1.18f;
                }
                if (ObjectiveHint.Instance != null) ObjectiveHint.Instance.Say(LocalIsMonster ? "BLOOD RAGE\nYou are faster now. " + Left.Value + " left." : "IT IS ENRAGED\nIt is faster now. Hold on for " + seconds + " seconds.");
            }
            if (Stage.Value != HuntStage.Hunting || ObjectiveHint.Instance == null) return;
            if (seconds == 90 || seconds == 20 || seconds == 10) ObjectiveHint.Instance.Say(seconds + " seconds left. " + Left.Value + (Left.Value == 1 ? " ape" : " apes") + " free.");
        }

        /// <summary>The monster has no torch: a dull red glow close by, stronger arms and a longer reach.</summary>
        void MonsterView()
        {
            var rig = PlayerRig.Instance;
            if (rig == null || viewChanged) return;
            viewChanged = true;
            ambient = RenderSettings.ambientLight;
            RenderSettings.ambientLight = new Color(.21f, .095f, .085f);
            var t = rig.torch;
            torchColour = t.color; torchPower = t.intensity; torchAngle = t.spotAngle; torchRange = t.range;
            t.color = new Color(1, .22f, .14f); t.intensity = 22; t.spotAngle = 110; t.range = 11;
            launch = rig.Move.maxLaunchSpeed; jump = rig.Move.jumpMultiplier; arm = rig.Move.armLength;
            lungeReady = screechReady = 0;
            if (PlayerAvatar.Local != null) PlayerAvatar.Local.MonsterHands(true);
            rig.Move.maxLaunchSpeed = launch * 1.12f; rig.Move.jumpMultiplier = jump * 1.06f; rig.Move.armLength = arm * 1.1f;
        }

        void Restore()
        {
            foreach (var p in pings) if (p.Body != null) { p.Body.gameObject.SetActive(false); p.Age = 9; }
            Undress();
            if (!viewChanged) return;
            viewChanged = false;
            RenderSettings.ambientLight = ambient;
            if (PlayerAvatar.Local != null) PlayerAvatar.Local.MonsterHands(false);
            var rig = PlayerRig.Instance;
            if (rig == null) return;
            var t = rig.torch;
            t.color = torchColour; t.intensity = torchPower; t.spotAngle = torchAngle; t.range = torchRange;
            rig.Move.maxLaunchSpeed = launch; rig.Move.jumpMultiplier = jump; rig.Move.armLength = arm;
            rig.Move.Frozen = false;
        }

        void Undress()
        {
            if (guise != null) Destroy(guise);
            guise = null;
            if (dressed != null) dressed.Disguise(false);
            dressed = null;
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) Host();
            if (Stage.Value == HuntStage.Off) return;
            if (LocalIsMonster) Powers(); else Dread();
            // The monster waits with its hands tied while the others hide.
            if (LocalIsMonster && PlayerRig.Instance != null && Stage.Value == HuntStage.Hiding) PlayerRig.Instance.Move.Frozen = true;
            foreach (var p in pings)
            {
                if (p.Age > 1.8f) continue;
                p.Age += Time.deltaTime;
                var k = Mathf.Clamp01(p.Age / 1.8f);
                p.Body.localScale = Vector3.one * p.Size * Mathf.Lerp(.25f, 1, 1 - (1 - k) * (1 - k));
                p.Block.SetColor(ColourId, new Color(1, .16f, .08f, .75f * (1 - k)));
                p.Body.GetComponent<Renderer>().SetPropertyBlock(p.Block);
                if (k >= 1) p.Body.gameObject.SetActive(false);
            }
            Dress();
        }

        /// <summary>Everyone but the monster itself sees the real monster in place of that player's ape.</summary>
        void Dress()
        {
            var monster = Monster;
            if (monster == null || PlayerView.Instance == null) { Undress(); return; }
            if (monster != dressed)
            {
                Undress();
                dressed = monster;
                if (!monster.IsOwner)
                {
                    monster.Disguise(true);
                    guise = Instantiate(Kind.Value == 1 ? PlayerView.Instance.crawlerPrefab : PlayerView.Instance.monsterPrefab);
                    guise.name = "PlayerMonster";
                    foreach (var c in guise.GetComponentsInChildren<Collider>()) c.enabled = false;
                    guiseAnimator = guise.GetComponent<Animator>();
                    guiseWas = monster.HeadAt;
                    clip = "";
                }
            }
            if (Stage.Value == HuntStage.Hunting && Time.time > growlAt)
            {
                if (growlAt > 0) SoundDirector.Play("growl", monster.HeadAt, monster.IsOwner ? .3f : 1, .12f);
                growlAt = Time.time + UnityEngine.Random.Range(6f, 11f);
            }
            if (guise == null) return;
            var head = monster.head;
            var floor = Physics.Raycast(head.position, Vector3.down, out var hit, 4, ~(1 << HallDoor.Layer), QueryTriggerInteraction.Ignore) ? hit.point.y : head.position.y - .7f;
            // Its feet follow the ground, but it rises with a jump or a climb.
            var feet = Mathf.Max(floor, head.position.y - 1.5f);
            guise.transform.position = new Vector3(head.position.x, feet, head.position.z);
            var way = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (way.sqrMagnitude > .01f) guise.transform.rotation = Quaternion.Slerp(guise.transform.rotation, Quaternion.LookRotation(way), 1 - Mathf.Exp(-10 * Time.deltaTime));
            var moved = Vector3.ProjectOnPlane(head.position - guiseWas, Vector3.up).magnitude;
            guiseWas = head.position;
            guiseSpeed = Mathf.Lerp(guiseSpeed, moved > 1 ? 0 : moved / Mathf.Max(Time.deltaTime, .001f), 1 - Mathf.Exp(-6 * Time.deltaTime));
            var next = guiseSpeed > 2.4f ? "Run" : guiseSpeed > .3f ? "Walk" : "Search";
            if (next != clip) { clip = next; guiseAnimator.CrossFadeInFixedTime(clip, .2f); }
            guiseAnimator.speed = clip == "Run" ? Mathf.Clamp(guiseSpeed / 4.2f, .7f, 1.5f) : clip == "Walk" ? Mathf.Clamp(guiseSpeed / 1.15f, .6f, 2.2f) : 1;
        }
    }
}
