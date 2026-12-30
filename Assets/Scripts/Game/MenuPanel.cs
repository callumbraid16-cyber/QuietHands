using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace QuietHands
{
    /// <summary>The lobby wall panel. Every button is pressed by touching it with either hand.</summary>
    public class MenuPanel : MonoBehaviour
    {
        public static MenuPanel Instance { get; private set; }

        public Material plate, buttonUp, buttonDown;

        public enum Page { Main, Join, Players, Settings }
        public Page Current { get; private set; }

        class Button
        {
            public string Name;
            public Transform Body;
            public Renderer Face;
            public Vector2 Half;
            public Action Press;
            public bool Down;
        }

        const float Width = 1.5f, Height = 1.0f, Reach = .055f;
        readonly List<Button> buttons = new List<Button>();
        Transform page;
        TextMeshPro status, codeText;
        Transform meter;
        string code = "";
        float ignoreUntil;
        int shownPlayers;

        void Awake() => Instance = this;
        void OnDestroy()
        {
            if (GameSession.Instance != null) GameSession.Instance.Changed -= Redraw;
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            var back = Block("Panel", transform, Vector3.zero, new Vector3(Width, Height, .03f), plate);
            back.localPosition = new Vector3(0, 0, -.02f);
            if (GameSession.Instance != null) GameSession.Instance.Changed += Redraw;
            Open(Page.Main);
        }

        static Transform Block(string name, Transform parent, Vector3 at, Vector3 size, Material m)
        {
            var o = GameObject.CreatePrimitive(PrimitiveType.Cube);
            o.name = name;
            Destroy(o.GetComponent<Collider>());
            o.transform.SetParent(parent, false);
            o.transform.localPosition = at;
            o.transform.localScale = size;
            o.GetComponent<Renderer>().sharedMaterial = m;
            return o.transform;
        }

        TextMeshPro Text(Transform parent, string words, Vector3 at, float width, float size, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var t = new GameObject("Text").AddComponent<TextMeshPro>();
            t.transform.SetParent(parent, false);
            t.transform.localPosition = at;
            // Text reads from behind its own forward direction, so turn it to face the room.
            t.transform.localRotation = Quaternion.Euler(0, 180, 0);
            t.rectTransform.sizeDelta = new Vector2(width, .3f);
            t.fontSize = size;
            t.alignment = align;
            t.color = new Color(.86f, .84f, .74f);
            t.enableWordWrapping = true;
            t.text = words;
            return t;
        }

        // The panel faces +Z, so +X is on the reader's left. These helpers measure from the reader's left and top.
        static Vector3 At(float x, float y, float z = .015f) => new Vector3(Width / 2 - x, Height / 2 - y, z);

        void Add(string name, float x, float y, float w, float h, Action press, float size = .42f)
        {
            var root = new GameObject(name).transform;
            root.SetParent(page, false);
            root.localPosition = At(x, y);
            var face = Block("Face", root, Vector3.zero, new Vector3(w, h, .03f), buttonUp);
            Text(root, name, new Vector3(0, 0, .019f), w * .94f, size);
            buttons.Add(new Button { Name = name, Body = root, Face = face.GetComponent<Renderer>(), Half = new Vector2(w / 2, h / 2), Press = press });
        }

        void Title(string words) => Text(page, words, At(Width / 2, .09f), 1.4f, .75f);

        public void Open(Page next)
        {
            Current = next;
            Redraw();
        }

        void Redraw()
        {
            if (this == null) return;
            if (page != null) Destroy(page.gameObject);
            page = new GameObject("Page").transform;
            page.SetParent(transform, false);
            buttons.Clear();
            meter = null;
            codeText = null;
            ignoreUntil = Time.unscaledTime + .3f;
            shownPlayers = PlayerAvatar.All.Count;
            switch (Current)
            {
                case Page.Main: Main(); break;
                case Page.Join: Join(); break;
                case Page.Players: Players(); break;
                case Page.Settings: Settings(); break;
            }
            status = Text(page, "", At(Width / 2, .93f), 1.4f, .34f);
            if (Current != Page.Main) Add("Back", .16f, .09f, .22f, .10f, () => Open(Page.Main));
        }

        void Main()
        {
            Title("QUIET HANDS");
            var s = GameSession.Instance;
            var online = s != null && s.RoomCode != "";
            Text(page, online ? "Room code: <b>" + s.RoomCode + "</b>" : "Playing solo", At(Width / 2, .21f), 1.4f, .5f);
            if (online) Add("Leave room", .40f, .37f, .60f, .14f, () => s.PlaySolo());
            else
            {
                Add("Create private room", .40f, .37f, .60f, .14f, () => s.HostRoom());
                Add("Join with a code", 1.10f, .37f, .60f, .14f, () => { code = ""; Open(Page.Join); });
            }
            Add("Players", .40f, .55f, .60f, .14f, () => Open(Page.Players));
            Add("Settings", 1.10f, .55f, .60f, .14f, () => Open(Page.Settings));
            Text(page, "Push off floors and walls to move. Hold grip to carry things.\nIt cannot see you. It can hear you.", At(Width / 2, .75f), 1.4f, .36f);
        }

        void Join()
        {
            codeText = Text(page, "", At(Width / 2 + .05f, .09f), .8f, .8f);
            const string keys = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
            for (var i = 0; i < keys.Length; i++)
            {
                var k = keys[i].ToString();
                Add(k, .12f + i % 10 * .14f, .25f + i / 10 * .135f, .115f, .11f, () => { if (code.Length < 12) code += k; });
            }
            Add("Delete", 1.03f, .655f, .22f, .11f, () => { if (code.Length > 0) code = code.Substring(0, code.Length - 1); });
            Add("Join", 1.30f, .655f, .24f, .11f, () => GameSession.Instance.JoinRoom(code));
        }

        void Players()
        {
            Title("PLAYERS");
            var others = PlayerAvatar.All.Where(p => p != PlayerAvatar.Local).Take(7).ToList();
            if (others.Count == 0) Text(page, "Nobody else is here.", At(Width / 2, .45f), 1.2f, .45f);
            for (var i = 0; i < others.Count; i++)
            {
                var id = others[i].OwnerClientId;
                var y = .22f + i * .092f;
                var muted = VoiceChat.Instance != null && VoiceChat.Instance.IsMuted(id);
                Text(page, "Player " + (id + 1) + (muted ? "  (muted)" : ""), At(.40f, y), .6f, .40f);
                Add(muted ? "Unmute" : "Mute", .90f, y, .26f, .078f, () => { VoiceChat.Instance.SetMuted(id, !muted); Redraw(); }, .36f);
                Add("Report", 1.24f, y, .26f, .078f, () => Report(id), .36f);
            }
        }

        /// <summary>
        /// There is no moderation service behind this game, so a report mutes the player and
        /// saves a note on this headset that can be given to the game's owner.
        /// </summary>
        void Report(ulong id)
        {
            VoiceChat.Instance.SetMuted(id, true);
            var line = DateTime.UtcNow.ToString("u") + " room " + GameSession.Instance.RoomCode + " player " + (id + 1) + Environment.NewLine;
            File.AppendAllText(Path.Combine(Application.persistentDataPath, "reports.txt"), line);
            Redraw();
            status.text = "Player " + (id + 1) + " is muted. A note was saved on this headset.";
        }

        void Settings()
        {
            Title("SETTINGS");
            Slider(0, "Comfort vignette", () => GameSettings.Vignette, v => GameSettings.Vignette = v);
            Slider(1, "Brightness", () => GameSettings.BrightnessSlider, v => GameSettings.BrightnessSlider = v);
            Slider(2, "Jumpscare volume", () => GameSettings.ScareVolume, v => GameSettings.ScareVolume = v);
            Slider(3, "Voice volume", () => GameSettings.VoiceVolume, v => GameSettings.VoiceVolume = v);
            Add("Flashing: " + (GameSettings.ReducedFlashing ? "reduced" : "full"), .40f, .80f, .62f, .11f, () => { GameSettings.ReducedFlashing = !GameSettings.ReducedFlashing; Redraw(); });
            Add("Microphone: " + (GameSettings.MicrophoneOn ? "on" : "off"), 1.10f, .80f, .62f, .11f, () => { GameSettings.MicrophoneOn = !GameSettings.MicrophoneOn; Redraw(); });
            meter = Block("Meter", page, At(1.10f, .87f), new Vector3(.01f, .012f, .01f), buttonDown);
        }

        void Slider(int row, string name, Func<float> get, Action<float> set)
        {
            var y = .24f + row * .13f;
            Text(page, name, At(.40f, y), .66f, .42f);
            var value = Text(page, Percent(get()), At(1.08f, y), .22f, .42f);
            Add("-", .86f, y, .13f, .10f, () => { set(Mathf.Round(get() * 10 - 1) / 10); value.text = Percent(get()); }, .6f);
            Add("+", 1.30f, y, .13f, .10f, () => { set(Mathf.Round(get() * 10 + 1) / 10); value.text = Percent(get()); }, .6f);
        }

        static string Percent(float v) => Mathf.RoundToInt(v * 100) + "%";

        public IEnumerable<string> ButtonNames => buttons.Select(b => b.Name);
        public string Code => code;
        public Vector3 ButtonPlace(string name, int which = 0) => buttons.Where(b => b.Name == name).ElementAt(which).Body.position + transform.forward * .02f;

        void Update()
        {
            if (Current == Page.Players && shownPlayers != PlayerAvatar.All.Count) Redraw();
            if (codeText != null) codeText.text = code == "" ? "<alpha=#66>ROOM CODE" : code;
            if (GameSession.Instance != null && GameSession.Instance.Status != "" && status != null && !status.text.Contains("muted")) status.text = GameSession.Instance.Status;
            if (meter != null && VoiceChat.Instance != null) meter.localScale = new Vector3(.01f + .55f * VoiceChat.Instance.MyLevel, .012f, .01f);

            var rig = PlayerRig.Instance;
            if (rig == null) return;
            foreach (var b in buttons.ToArray())
            {
                if (b.Body == null) continue;
                var touchLeft = Touches(b, rig.Move.left.position);
                var touchRight = Touches(b, rig.Move.right.position);
                var down = touchLeft || touchRight;
                if (down && !b.Down)
                {
                    b.Down = true;
                    b.Face.sharedMaterial = buttonDown;
                    if (Time.unscaledTime < ignoreUntil) continue;
                    ignoreUntil = Time.unscaledTime + .22f;
                    SoundDirector.Play("button", b.Body.position, .5f);
                    PlayerRig.Buzz(touchLeft, .5f, .04f);
                    b.Press();
                    return;
                }
                if (!down && b.Down) { b.Down = false; b.Face.sharedMaterial = buttonUp; }
            }
        }

        static bool Touches(Button b, Vector3 hand)
        {
            var p = b.Body.InverseTransformPoint(hand);
            return Mathf.Abs(p.x) < b.Half.x + .01f && Mathf.Abs(p.y) < b.Half.y + .01f && p.z > -.06f && p.z < Reach;
        }
    }
}
