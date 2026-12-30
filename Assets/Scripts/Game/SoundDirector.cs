using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace QuietHands
{
    /// <summary>Plays every sound: 3D effects with echo, the monster's body, the building, and tension when it is near.</summary>
    public class SoundDirector : MonoBehaviour
    {
        public static SoundDirector Instance { get; private set; }

        public AudioClip[] clips;
        readonly Dictionary<string, AudioClip[]> sets = new Dictionary<string, AudioClip[]>();
        readonly List<AudioSource> pool = new List<AudioSource>();
        readonly Dictionary<string, int> last = new Dictionary<string, int>();
        AudioSource ambience, breath, generator, heart, scareSource;
        AudioLowPassFilter breathMuffle;
        MonsterBrain monster;
        RoundManager round;
        float callAt = 25, stepAt, metalAt, dripAt, heartAt, hush = 1, walked;
        int next;
        Vector3 monsterWas;

        /// <summary>Counts what has been played, for tests.</summary>
        public readonly Dictionary<string, int> Played = new Dictionary<string, int>();

        void Awake()
        {
            Instance = this;
            foreach (var g in clips.GroupBy(c => Set(c.name))) sets[g.Key] = g.OrderBy(c => c.name).ToArray();
            for (var i = 0; i < 14; i++) pool.Add(Source("Effect", 1, 1.2f, 22));
            ambience = Source("Ambience", 0, 1, 1);
            Loop(ambience, "ambience_loop", .5f);
            heart = Source("Heart", 0, 1, 1);
            scareSource = Source("Scare", 0, 1, 1);
            scareSource.bypassReverbZones = true;
            breath = Source("MonsterVoice", 1, 1.5f, 20);
            breathMuffle = breath.gameObject.AddComponent<AudioLowPassFilter>();
            generator = Source("Generator", 1, 2, 26);
            var zone = gameObject.AddComponent<AudioReverbZone>();
            zone.minDistance = 500;
            zone.maxDistance = 600;
            zone.reverbPreset = AudioReverbPreset.StoneCorridor;
            metalAt = 12;
            dripAt = 3;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        static string Set(string name)
        {
            var i = name.LastIndexOf('_');
            return i > 0 && int.TryParse(name.Substring(i + 1), out _) ? name.Substring(0, i) : name;
        }

        AudioSource Source(string name, float spatial, float near, float far)
        {
            var s = new GameObject(name).AddComponent<AudioSource>();
            s.transform.SetParent(transform);
            s.playOnAwake = false;
            s.spatialBlend = spatial;
            s.minDistance = near;
            s.maxDistance = far;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.dopplerLevel = 0;
            s.spread = 25;
            return s;
        }

        void Loop(AudioSource s, string set, float volume)
        {
            if (!sets.TryGetValue(set, out var c)) return;
            s.clip = c[0];
            s.loop = true;
            s.volume = volume;
            s.Play();
        }

        AudioClip Pick(string set)
        {
            if (!sets.TryGetValue(set, out var c)) { Debug.LogError("[QH] Missing sound: " + set); return null; }
            last.TryGetValue(set, out var was);
            var i = c.Length == 1 ? 0 : (was + Random.Range(1, c.Length)) % c.Length;
            last[set] = i;
            Played.TryGetValue(set, out var n);
            Played[set] = n + 1;
            return c[i];
        }

        public static void Play(string set, Vector3 at, float volume = 1, float vary = .07f)
        {
            if (Instance == null) return;
            var clip = Instance.Pick(set);
            if (clip == null) return;
            var s = Instance.pool[Instance.next = (Instance.next + 1) % Instance.pool.Count];
            s.transform.position = at;
            s.pitch = Random.Range(1 - vary, 1 + vary);
            s.clip = clip;
            s.volume = volume;
            s.Play();
        }

        /// <summary>A hand hitting something, judged by what it hit.</summary>
        public static void Slap(Vector3 at, float speed, string material)
        {
            var volume = Mathf.Clamp01(.08f + speed * speed * .045f);
            Play("slap_" + material, at, volume, .1f);
        }

        public static string MaterialOf(Collider c, Vector3 at)
        {
            var col = Mathf.FloorToInt(at.x / FacilityPlan.Cell);
            var row = Mathf.FloorToInt(-at.z / FacilityPlan.Cell);
            var level = FacilityPlan.LevelAt(at.y);
            if (at.y < FacilityPlan.FloorOf(level) && FacilityPlan.At(level, col, row) == 'F') return "water";
            if (c == null) return "concrete";
            var n = c.name;
            return n.StartsWith("Concrete") || n.StartsWith("Snow") || n.StartsWith("Night") || n.StartsWith("Tile") || n == "Crate" || n == "Desk" || n == "Rubble" ? "concrete" : "metal";
        }

        /// <summary>A heartbeat in the player's own ears.</summary>
        public static void Heart(float volume) { if (Instance != null) Instance.heart.PlayOneShot(Instance.Pick("heartbeat"), volume); }

        public static void Scare()
        {
            if (Instance == null) return;
            Instance.scareSource.PlayOneShot(Instance.Pick("scream"), GameSettings.ScareVolume);
            Instance.hush = 0;
        }

        void Hook()
        {
            round = RoundManager.Instance;
            monster = round.monster;
            monsterWas = monster.transform.position;
            round.Changed += now =>
            {
                switch (now)
                {
                    case Phase.FindFuses: Play("button", round.startButton.position); break;
                    case Phase.FindKeycard: Play("lever", round.lever.position); Play("generator_start", round.lever.position, 1, 0); break;
                    case Phase.Escape: Play("card_ok", round.keyReader.position, .8f, 0); Play("blast_door", round.blastDoor.position, 1, 0); break;
                    case Phase.Won: Play("lift", round.lift.position, 1, 0); scareSource.PlayOneShot(Pick("won"), .6f); break;
                    case Phase.Lost: scareSource.PlayOneShot(Pick("lost"), .6f); break;
                }
                if (now == Phase.Lobby) generator.Stop();
            };
            round.Fuses.OnValueChanged += (was, n) => { if (n > was) Play("fuse_in", round.fuseBox.position); };
            monster.Changed += Mood;
            Mood(monster.State.Value);
        }

        void Mood(Hunt now)
        {
            if (now == Hunt.Resting) { breath.Stop(); return; }
            if (now == Hunt.Warning)
            {
                // Flicker, one breath from the dark, then every sound drops away.
                breath.Stop();
                var ear = Camera.main != null ? Camera.main.transform.position : monster.transform.position;
                Play("warning_breath", Vector3.MoveTowards(monster.face.position, ear, 2), .9f, .03f);
                foreach (var l in round.lamps.OrderBy(l => (l.transform.position - ear).sqrMagnitude).Take(2)) Play("lamp_flicker", l.transform.position, .5f);
                hush = 0;
                return;
            }
            if (now == Hunt.Listen)
            {
                // The breathing stops and the building goes quiet. That silence is the warning.
                breath.Stop();
                hush = .15f;
                return;
            }
            if (now == Hunt.Chase) { Loop(breath, "monster_chase_loop", 1); Play("growl", monster.face.position, 1); return; }
            if (now == Hunt.Investigate) Play("growl", monster.face.position, .6f);
            if (breath.clip == null || breath.clip.name != "monster_breath_loop" || !breath.isPlaying) Loop(breath, "monster_breath_loop", .7f);
        }

        void Update()
        {
            if (round == null)
            {
                if (RoundManager.Instance == null || !RoundManager.Instance.IsSpawned) return;
                Hook();
            }
            var cam = Camera.main;
            if (cam == null) return;
            var ear = cam.transform.position;
            hush = Mathf.MoveTowards(hush, 1, Time.deltaTime / 3.5f);
            ambience.volume = .5f * hush * hush;

            if (round.Powered && !generator.isPlaying && round.State.Value != Phase.Lobby)
            {
                generator.transform.position = round.lever.position;
                Loop(generator, "generator_loop", .55f);
            }

            var active = monster.State.Value != Hunt.Resting;
            var gap = active ? Vector3.Distance(monster.transform.position, ear) : 99;
            if (active)
            {
                breath.transform.position = monster.face.position;
                var behind = Physics.Linecast(monster.face.position, ear, out var hit, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody == null;
                breathMuffle.cutoffFrequency = Mathf.Lerp(breathMuffle.cutoffFrequency, behind ? 900 : 9000, Time.deltaTime * 5);
                Steps();
                // Now and then it calls out in the dark, so careful listeners can tell where it is.
                if (monster.State.Value == Hunt.Patrol && Time.time > callAt)
                {
                    if (gap > 5) Play("growl", monster.face.position, 1, .12f);
                    callAt = Time.time + Random.Range(22f, 48f);
                }
                if (gap < 9 && Time.time > heartAt)
                {
                    heart.PlayOneShot(Pick("heartbeat"), Mathf.InverseLerp(9, 2, gap) * .8f);
                    heartAt = Time.time + Mathf.Lerp(.62f, 1.15f, Mathf.InverseLerp(1, 9, gap));
                }
            }
            monsterWas = monster.transform.position;

            if (hush < .9f) return;
            if (Time.time > metalAt)
            {
                Play("distant_metal", ear + Random.onUnitSphere * 9, .7f, .12f);
                metalAt = Time.time + Random.Range(14f, 38f);
            }
            if (Time.time > dripAt)
            {
                var side = Random.insideUnitCircle * 6;
                Play("drip", new Vector3(ear.x + side.x, ear.y - 1, ear.z + side.y), .35f, .15f);
                dripAt = Time.time + Random.Range(1.5f, 6f);
            }
        }

        void Steps()
        {
            var moved = Vector3.Distance(monster.transform.position, monsterWas);
            if (moved > 1) return;
            walked += moved;
            var stride = monster.State.Value == Hunt.Chase ? 1.35f : .78f;
            if (walked < stride) return;
            walked = 0;
            Play("monster_step", monster.transform.position, monster.State.Value == Hunt.Chase ? 1 : .6f, .08f);
        }
    }
}
