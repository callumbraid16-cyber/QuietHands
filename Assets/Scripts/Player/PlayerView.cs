using System.Collections;
using System.Linq;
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

        void BeginSpectating()
        {
            Spectating = true;
            Watching = null;
            rig.Move.Frozen = true;
        }

        void Return()
        {
            if (scare != null) return;
            Spectating = false;
            Watching = null;
            rig.Move.Frozen = false;
            if (rig.torch != null) rig.torch.enabled = true;
            FadeTo(0, .6f);
        }

        public void WatchNext()
        {
            var alive = RoundManager.Alive().ToList();
            if (alive.Count == 0) { Watching = null; return; }
            Watching = alive[(alive.IndexOf(Watching) + 1) % alive.Count];
            MoveBehind();
        }

        /// <summary>
        /// Watches from a still spot near a living player and blinks to a new one when they move on.
        /// Gliding along behind them would make people feel sick.
        /// </summary>
        void Spectate()
        {
            if (Watching == null || !Watching.IsSpawned || Watching.Caught.Value)
            {
                WatchNext();
                if (Watching == null) { FadeTo(1, .3f); return; }
            }
            if (fadeTo > .5f && fade > .97f) MoveBehind();
            else if (fadeTo < .5f)
            {
                var gap = Watching.HeadAt - rig.head.position;
                var hidden = Physics.Linecast(rig.head.position, Watching.HeadAt, out var hit, ~0, QueryTriggerInteraction.Ignore) && hit.rigidbody == null;
                if (gap.magnitude > 5 || hidden && gap.magnitude > 1.5f) FadeTo(1, .15f);
            }
        }

        void MoveBehind()
        {
            var back = -Vector3.ProjectOnPlane(Watching.HandTurn(true) * Vector3.forward + Watching.HandTurn(false) * Vector3.forward, Vector3.up).normalized;
            if (back.sqrMagnitude < .1f) back = Vector3.back;
            var best = Watching.HeadAt;
            var furthest = 0f;
            for (var i = 0; i < 8; i++)
            {
                var way = Quaternion.Euler(0, i * 45, 0) * back;
                var clear = Physics.SphereCast(Watching.HeadAt, .2f, way, out var hit, 2.2f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : 2.2f;
                if (clear <= furthest + .3f) continue;
                furthest = clear;
                best = Watching.HeadAt + way * Mathf.Max(.4f, clear - .25f);
            }
            var look = Vector3.ProjectOnPlane(Watching.HeadAt - best, Vector3.up);
            rig.transform.rotation = Quaternion.Euler(0, Quaternion.LookRotation(look.sqrMagnitude < .01f ? Vector3.forward : look).eulerAngles.y - rig.head.localEulerAngles.y, 0);
            rig.transform.position += best - rig.head.position;
            rig.Move.Body.position = rig.transform.position;
            rig.Move.ResetHands();
            FadeTo(0, .2f);
        }
    }
}
