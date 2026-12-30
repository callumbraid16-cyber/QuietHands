using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;

namespace QuietHands
{
    /// <summary>What the local player sees: comfort vignette, fades, the jumpscare, and watching others once caught.</summary>
    [RequireComponent(typeof(PlayerRig))]
    public class PlayerView : MonoBehaviour
    {
        public static PlayerView Instance { get; private set; }

        public Renderer overlay;
        public GameObject monsterPrefab, crawlerPrefab;

        public bool Scaring => scare != null;
        public bool Spectating { get; private set; }
        public PlayerAvatar Watching { get; private set; }

        PlayerRig rig;
        Material sheet;
        PlayerAvatar hooked;
        float fade = 1, fadeTo, fadeSpeed = 1.5f, tunnel, outFor;
        TextMeshPro words;
        Coroutine scare;
        static readonly int FadeId = Shader.PropertyToID("_Fade"), TunnelId = Shader.PropertyToID("_Tunnel");

        void Awake()
        {
            Instance = this;
            rig = GetComponent<PlayerRig>();
            sheet = overlay.material;
        }

        void OnDestroy()
        {
            if (sheet != null) Destroy(sheet);
            if (Instance == this) Instance = null;
        }

        public void FadeTo(float amount, float seconds)
        {
            fadeTo = amount;
            fadeSpeed = 1 / Mathf.Max(.01f, seconds);
        }

        void Update()
        {
            var me = PlayerAvatar.Local;
            if (me != hooked)
            {
                hooked = me;
                if (me != null)
                {
                    me.JumpScared += () => { if (scare == null) scare = StartCoroutine(JumpScare()); };
                    me.Caught.OnValueChanged += (_, caught) => { if (!caught) Return(); };
                    if (me.Caught.Value) BeginSpectating();
                }
            }

            // Someone who joins mid-round is out without ever being caught, so no jumpscare starts the watching for them.
            outFor = me != null && me.Caught.Value && scare == null && !Spectating ? outFor + Time.deltaTime : 0;
            if (outFor > .5f) BeginSpectating();

            // Pushing your head into a wall shows black, never the far side.
            var blocked = !Spectating && scare == null && rig.Move.HeadInsideWall();
            fade = Mathf.MoveTowards(fade, blocked ? 1 : fadeTo, Time.deltaTime * (blocked ? 12 : fadeSpeed));

            var speed = rig.Move.Frozen ? 0 : rig.Move.Body.velocity.magnitude;
            var wanted = GameSettings.Vignette * Mathf.InverseLerp(1.2f, 5.5f, speed);
            tunnel = Mathf.Lerp(tunnel, wanted, 1 - Mathf.Exp(-9 * Time.deltaTime));
            sheet.SetFloat(FadeId, fade);
            sheet.SetFloat(TunnelId, tunnel < .01f ? 0 : tunnel);
            overlay.enabled = fade > .003f || tunnel >= .01f;

            if (Spectating) Spectate();
            Words();
        }

        IEnumerator JumpScare()
        {
            rig.Move.Frozen = true;
            var calm = GameSettings.ReducedFlashing;
            var forward = Vector3.ProjectOnPlane(rig.head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            var crawler = PlayerAvatar.Local != null && PlayerAvatar.Local.ByCrawler;
            var monster = Instantiate(crawler ? crawlerPrefab : monsterPrefab);
            foreach (var c in monster.GetComponentsInChildren<Collider>()) c.enabled = false;
            var animator = monster.GetComponent<Animator>();
            animator.Play("Grab", 0, .33f);
            animator.Update(0);
            var face = monster.GetComponentsInChildren<Transform>().First(t => t.name == "head");
            var glow = new GameObject("ScareLight").AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = 4;
            glow.color = new Color(.78f, .86f, 1);
            if (rig.torch != null) rig.torch.enabled = false;
            SoundDirector.Scare();
            PlayerRig.Buzz(true, 1, .7f);
            PlayerRig.Buzz(false, 1, .7f);

            const float seconds = 1.35f;
            for (var t = 0f; t < seconds; t += Time.deltaTime)
            {
                // It rushes from arm's length to your face and stays there.
                var gap = Mathf.Lerp(1.9f, crawler ? .92f : .58f, 1 - Mathf.Pow(1 - Mathf.Clamp01(t / .16f), 3));
                monster.transform.rotation = Quaternion.LookRotation(-forward);
                var faceAt = rig.head.position + forward * gap + Vector3.down * .03f;
                if (!calm) faceAt += Random.insideUnitSphere * .012f;
                monster.transform.position += faceAt - (face.position + monster.transform.up * .02f);
                // Lit from low on one side, so half the face stays in shadow.
                glow.transform.position = rig.head.position + Vector3.Cross(Vector3.up, forward) * .5f + Vector3.down * .4f;
                glow.intensity = (crawler ? 2.2f : 1) * (calm ? .3f : .42f) * (calm ? 1 : Mathf.PerlinNoise(t * 22, 3) > .38f ? 1 : .25f);
                if (t > seconds - .2f && fadeTo < 1) FadeTo(1, .16f);
                yield return null;
            }
            Destroy(monster);
            Destroy(glow.gameObject);
            yield return new WaitForSeconds(.7f);
            scare = null;
            if (PlayerAvatar.Local != null && PlayerAvatar.Local.Caught.Value) BeginSpectating();
            else Return();
        }

        // ---- Watching others

        const float HoldSeconds = 1;
        float still, hiddenFor, held, askAgain;
        bool pulled, asked;
        Vector3 going, headWas;

        /// <summary>True while a caught player waits in the lobby because there is nobody to watch.</summary>
        public bool Waiting { get; private set; }
        /// <summary>What the caught player is being told, for tests.</summary>
        public string Told => words != null && words.gameObject.activeSelf ? words.text : "";

        void BeginSpectating()
        {
            if (Spectating) return;
            Spectating = true;
            Waiting = false;
            Watching = null;
            rig.Move.Frozen = true;
            rig.Solid(false);
            held = 0;
            // Grips squeezed in fright must not count: let go first.
            asked = true;
            pulled = true;
        }

        void Return()
        {
            if (scare != null) return;
            var was = Spectating;
            Spectating = Waiting = false;
            Watching = null;
            rig.Solid(true);
            rig.Move.Frozen = false;
            if (rig.torch != null) rig.torch.enabled = true;
            FadeTo(0, .6f);
            var round = RoundManager.Instance;
            if (was && round != null && (round.Playing || HuntGame.Active) && ObjectiveHint.Instance != null)
            {
                var left = PlayerAvatar.Local != null ? PlayerAvatar.Local.Respawns.Value : 0;
                ObjectiveHint.Instance.SayAt("YOU ARE BACK\n" + (left == 0 ? "This is your last chance." : left + (left == 1 ? " respawn left." : " respawns left.")), .5f);
            }
        }

        /// <summary>The host has just put this player somewhere. The view must not wander off before word arrives that they are free.</summary>
        public void Arrived() => still = Time.time + 1.2f;

        public void WatchNext()
        {
            var alive = RoundManager.Alive().Where(p => p != PlayerAvatar.Local).ToList();
            if (alive.Count == 0) { Watching = null; return; }
            var next = alive[(alive.IndexOf(Watching) + 1) % alive.Count];
            if (next == Watching && !Waiting) return;
            Watching = next;
            Waiting = false;
            headWas = Watching.HeadAt;
            going = Vector3.zero;
            MoveNear();
        }

        /// <summary>
        /// Watches from a still spot near a living player, and blinks to a new one when they have moved on.
        /// Gliding along behind them would make people feel sick.
        /// </summary>
        void Spectate()
        {
            Ask();
            if (Time.time < still) { if (fadeTo > 0) FadeTo(0, .3f); return; }
            if (Watching == null || !Watching.IsSpawned || Watching.Caught.Value)
            {
                Watching = null;
                WatchNext();
                if (Watching == null) { WaitInLobby(); return; }
            }
            var dt = Mathf.Max(Time.deltaTime, .001f);
            var step = Watching.HeadAt - headWas;
            headWas = Watching.HeadAt;
            going = step.magnitude > 1.5f ? Vector3.zero : Vector3.Lerp(going, Vector3.ProjectOnPlane(step, Vector3.up) / dt, 1 - Mathf.Exp(-4 * dt));

            if (fadeTo > .5f) { if (fade > .97f) MoveNear(); return; }
            var gap = Watching.HeadAt - rig.head.position;
            var hidden = gap.magnitude > 1 && Physics.Linecast(rig.head.position, Watching.HeadAt, out var hit, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody == null;
            hiddenFor = hidden ? hiddenFor + dt : 0;
            // Lost them completely (a lift or a new map), or they have simply moved on.
            if (gap.magnitude > 14 || Time.time > lookAgain && (gap.magnitude > 7 || hiddenFor > .6f)) FadeTo(1, .12f);
        }

        float lookAgain;

        /// <summary>Everyone else is out too. A dark screen is no place to wait.</summary>
        void WaitInLobby()
        {
            if (Waiting) { if (fadeTo > 0) FadeTo(0, .3f); return; }
            Waiting = true;
            rig.Move.Teleport(RoundManager.WaitingPlace, 0);
            FadeTo(0, .4f);
        }

        /// <summary>Picks a clear spot around the player, ahead of them when they are running, so that they stay in view longer.</summary>
        void MoveNear()
        {
            var face = Vector3.ProjectOnPlane(Watching.head.forward, Vector3.up).normalized;
            if (face.sqrMagnitude < .1f) face = Vector3.forward;
            var way = going.magnitude > .8f ? going.normalized : -face;
            var best = Watching.HeadAt;
            var bestScore = float.MinValue;
            for (var i = 0; i < 12; i++)
            foreach (var rise in new[] { .28f, 0 })
            {
                var dir = (Quaternion.Euler(0, i * 30, 0) * way + Vector3.up * rise).normalized;
                var clear = Physics.SphereCast(Watching.HeadAt, .2f, dir, out var hit, 3.4f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 3.4f;
                var score = Mathf.Min(clear, 2.8f) + .7f * Mathf.Cos(i * 30 * Mathf.Deg2Rad) + rise;
                if (score <= bestScore) continue;
                bestScore = score;
                best = Watching.HeadAt + dir * Mathf.Max(.3f, clear - .3f);
            }
            var look = Vector3.ProjectOnPlane(Watching.HeadAt - best, Vector3.up);
            rig.transform.rotation = Quaternion.Euler(0, Quaternion.LookRotation(look.sqrMagnitude < .01f ? face : look).eulerAngles.y - rig.head.localEulerAngles.y, 0);
            rig.transform.position += best - rig.head.position;
            rig.Move.Body.position = rig.transform.position;
            rig.Move.ResetHands();
            hiddenFor = 0;
            lookAgain = Time.time + 1.1f;
            FadeTo(0, .2f);
        }

        /// <summary>Trigger: watch someone else. Both grips held for a second: come back.</summary>
        void Ask()
        {
            var pull = rig.LeftTrigger || rig.RightTrigger;
            if (pull && !pulled) WatchNext();
            pulled = pull;

            var me = PlayerAvatar.Local;
            var grips = rig.LeftGrip && rig.RightGrip;
            if (!grips) { asked = false; held = 0; return; }
            if (asked || me == null || me.Respawns.Value == 0 || Remaining(me) > 0 || Time.time < askAgain) return;
            held += Time.deltaTime;
            PlayerRig.Buzz(true, .15f + .4f * held, .03f);
            PlayerRig.Buzz(false, .15f + .4f * held, .03f);
            if (held < HoldSeconds) return;
            held = 0;
            asked = true;
            askAgain = Time.time + 1.5f;
            me.RespawnServerRpc();
        }

        static float Remaining(PlayerAvatar me) => RoundManager.RespawnSeconds - (Time.time - me.CaughtAt);

        /// <summary>Tells a caught player who they are watching and what they can do. It drifts after the view instead of sticking to it.</summary>
        void Words()
        {
            var me = PlayerAvatar.Local;
            var round = RoundManager.Instance;
            var hunt = HuntGame.Instance;
            var hunting = HuntGame.Active && hunt.Stage.Value != HuntStage.Over;
            var on = Spectating && me != null && round != null && (round.Playing || hunting);
            if (words == null)
            {
                if (!on) return;
                words = new GameObject("SpectatorWords").AddComponent<TextMeshPro>();
                words.rectTransform.sizeDelta = new Vector2(1.5f, .5f);
                words.fontSize = .62f;
                words.alignment = TextAlignmentOptions.Center;
                words.color = new Color(.92f, .88f, .74f);
                words.transform.localScale = Vector3.one * .5f;
                // Pale walls and floors would swallow the letters.
                var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(back.GetComponent<Collider>());
                back.name = "Back";
                back.transform.SetParent(words.transform, false);
                back.transform.localPosition = new Vector3(0, 0, .012f);
                back.transform.localScale = new Vector3(1.5f, .44f, 1);
                if (MenuPanel.Instance != null) back.GetComponent<Renderer>().sharedMaterial = MenuPanel.Instance.plate;
            }
            if (words.gameObject.activeSelf != on) { words.gameObject.SetActive(on); if (on) Place(1); }
            if (!on) return;

            var others = RoundManager.Alive().Count(p => p != me);
            var top = Watching == null ? "EVERYONE HAS BEEN CAUGHT" : "WATCHING " + (HuntGame.Active && Watching.OwnerClientId == hunt.MonsterId.Value ? "THE MONSTER" : Watching.ColourName);
            if (others > 1) top += "\n<size=75%>Trigger: watch someone else</size>";
            var wait = Mathf.CeilToInt(Remaining(me));
            var how = me.Respawns.Value == 0 ? "No respawns left. You return when the round ends."
                : wait > 0 ? "You can respawn in " + wait
                : held > 0 ? "<color=#8fe08f>RESPAWNING...</color>"
                : "<color=#8fe08f>HOLD BOTH GRIPS TO RESPAWN</color>\n<size=75%>" + me.Respawns.Value + " left</size>";
            if (round.Closing.Value > 0) how += "\n<size=75%>The round ends in " + round.Closing.Value + "</size>";
            var all = top + "\n" + how;
            if (words.text != all) words.text = all;

            var off = Vector3.Angle(Vector3.ProjectOnPlane(words.transform.position - rig.head.position, Vector3.up), Vector3.ProjectOnPlane(rig.head.forward, Vector3.up));
            var far = Vector3.Distance(words.transform.position, rig.head.position);
            if (far > 1.6f) Place(1);
            else if (off > 18 || far > .95f || far < .6f) Place(1 - Mathf.Exp(-5 * Time.deltaTime));
        }

        void Place(float k)
        {
            var ahead = Vector3.ProjectOnPlane(rig.head.forward, Vector3.up).normalized;
            if (ahead.sqrMagnitude < .1f) ahead = rig.transform.forward;
            words.transform.position = Vector3.Lerp(words.transform.position, rig.head.position + ahead * .75f + Vector3.down * .2f, k);
            words.transform.rotation = Quaternion.LookRotation(words.transform.position - rig.head.position);
        }
    }
}
