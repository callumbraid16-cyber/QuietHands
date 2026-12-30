using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace QuietHands
{
    /// <summary>The lobby computer: poke its keys to type a room code, then join, or open a room of your own.</summary>
    public class RoomComputer : MonoBehaviour
    {
        public static RoomComputer Instance { get; private set; }

        public Material keyMaterial, litMaterial, screenMaterial;

        const int CodeLength = 6;
        const float Pitch = .096f, RowPitch = .092f, Tilt = 25;
        static readonly string[][] Rows =
        {
            "1 2 3 4 5 6 7 8 9 0".Split(' '), "Q W E R T Y U I O P".Split(' '), "A S D F G H J K L DEL".Split(' '),
            "Z X C V B N M JOIN:3".Split(' '), "HOST_ROOM:4 PLAY_SOLO:4 CLEAR:2".Split(' ')
        };

        class Key
        {
            public string Name;
            public Vector2 At, Half;
        }

        // Kept while the facility reloads, so a mistyped code can be corrected.
        static string typed = "";
        public string Typed => typed;
        public string ScreenText => screen.text;

        readonly List<Key> keys = new List<Key>();
        readonly bool[] mustLift = new bool[2];
        Transform deck, lit;
        TextMeshPro screen;
        float litUntil, redrawAt;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => typed = "";

        void Start()
        {
            // The deck's own axes: z points out of the keys, y runs up the slope, and +x is on the reader's left.
            deck = new GameObject("Deck").transform;
            deck.SetParent(transform, false);
            float c = Mathf.Cos(Tilt * Mathf.Deg2Rad), s = Mathf.Sin(Tilt * Mathf.Deg2Rad);
            var outward = new Vector3(0, c, s);
            deck.localPosition = new Vector3(0, .76f, .12f) + outward * .034f;
            deck.localRotation = Quaternion.LookRotation(outward, new Vector3(0, s, -c));

            for (var r = 0; r < Rows.Length; r++)
            {
                var x = 0f;
                foreach (var entry in Rows[r])
                {
                    var bits = entry.Split(':');
                    var wide = bits.Length > 1 ? int.Parse(bits[1]) : 1;
                    keys.Add(new Key
                    {
                        Name = bits[0].Replace('_', ' '),
                        At = new Vector2((5 - x - wide * .5f) * Pitch, (2 - r) * RowPitch),
                        Half = new Vector2(wide * Pitch * .5f, RowPitch * .5f)
                    });
                    x += wide;
                }
            }

            // All keys are one mesh and all their letters another, so the whole keyboard is cheap to draw.
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var shape = cube.GetComponent<MeshFilter>().sharedMesh;
            Combined("Keys", keyMaterial, keys.Select(k => new CombineInstance { mesh = shape, transform = Matrix4x4.TRS(k.At, Quaternion.identity, Size(k, .020f)) }));
            var letters = keys.Select(k => Label(k.Name, deck, new Vector3(k.At.x, k.At.y, .0115f), k.Half.x * 2, k.Name.Length == 1 ? .50f : .27f, TextAlignmentOptions.Center)).ToList();
            foreach (var l in letters) l.ForceMeshUpdate();
            Combined("Letters", letters[0].fontSharedMaterial, letters.Select(l => new CombineInstance { mesh = l.mesh, transform = deck.worldToLocalMatrix * l.transform.localToWorldMatrix }));
            foreach (var l in letters) Destroy(l.gameObject);

            Destroy(cube.GetComponent<Collider>());
            lit = cube.transform;
            lit.name = "PressedKey";
            lit.SetParent(deck, false);
            lit.GetComponent<Renderer>().sharedMaterial = litMaterial;
            cube.SetActive(false);

            var glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(glass.GetComponent<Collider>());
            glass.name = "Screen";
            glass.transform.SetParent(transform, false);
            glass.transform.localPosition = new Vector3(0, 1.22f, -.026f);
            glass.transform.localRotation = Quaternion.Euler(0, 180, 0);
            glass.transform.localScale = new Vector3(.60f, .42f, 1);
            glass.GetComponent<Renderer>().sharedMaterial = screenMaterial;
            screen = Label("", transform, new Vector3(0, 1.22f, -.023f), .54f, .285f, TextAlignmentOptions.TopLeft);
            screen.rectTransform.sizeDelta = new Vector2(.54f, .37f);
            screen.color = new Color(.45f, 1f, .62f);
        }

        static Vector3 Size(Key k, float thick) => new Vector3(k.Half.x * 2 - .010f, k.Half.y * 2 - .010f, thick);

        void Combined(string name, Material material, IEnumerable<CombineInstance> pieces)
        {
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(pieces.ToArray(), true, true);
            var o = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            o.transform.SetParent(deck, false);
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = o.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static TextMeshPro Label(string words, Transform parent, Vector3 at, float width, float size, TextAlignmentOptions align)
        {
            var t = new GameObject("Text").AddComponent<TextMeshPro>();
            t.transform.SetParent(parent, false);
            t.transform.localPosition = at;
            t.transform.localRotation = Quaternion.Euler(0, 180, 0);
            t.rectTransform.sizeDelta = new Vector2(width, .1f);
            t.fontSize = size;
            t.alignment = align;
            t.color = new Color(.90f, .88f, .78f);
            t.text = words;
            return t;
        }

        public IEnumerable<string> KeyNames => keys.Select(k => k.Name);
        public Vector3 Outward => deck.forward;
        public Vector3 KeyPlace(string name) => deck.TransformPoint((Vector3)keys.First(k => k.Name == name).At + Vector3.forward * .015f);

        void Update()
        {
            if (Time.unscaledTime > litUntil && lit.gameObject.activeSelf) lit.gameObject.SetActive(false);
            if (Time.unscaledTime > redrawAt) Redraw();
            var rig = PlayerRig.Instance;
            if (rig == null) return;
            Poke(0, rig.Move.left.position);
            Poke(1, rig.Move.right.position);
        }

        /// <summary>One press per poke: the hand must lift off the keys before it can press again.</summary>
        void Poke(int hand, Vector3 place)
        {
            var p = deck.InverseTransformPoint(place);
            var over = Mathf.Abs(p.x) < Pitch * 5 && Mathf.Abs(p.y) < RowPitch * 2.5f && p.z > -.10f;
            if (!over || p.z > .055f) { mustLift[hand] = false; return; }
            if (mustLift[hand] || p.z > .032f) return;
            var key = keys.FirstOrDefault(k => Mathf.Abs(p.x - k.At.x) <= k.Half.x && Mathf.Abs(p.y - k.At.y) <= k.Half.y);
            if (key == null) return;
            mustLift[hand] = true;
            lit.localPosition = new Vector3(key.At.x, key.At.y, -.0005f);
            lit.localScale = Size(key, .022f);
            lit.gameObject.SetActive(true);
            litUntil = Time.unscaledTime + .16f;
            SoundDirector.Play("button", place, .45f, .12f);
            PlayerRig.Buzz(hand == 0, .5f, .04f);
            Press(key.Name);
        }

        void Press(string name)
        {
            var session = GameSession.Instance;
            if (session == null || session.Busy) return;
            switch (name)
            {
                case "DEL": if (typed.Length > 0) typed = typed.Substring(0, typed.Length - 1); break;
                case "CLEAR": typed = ""; break;
                case "JOIN": session.JoinRoom(typed); break;
                case "HOST ROOM": typed = ""; session.HostRoom(); break;
                case "PLAY SOLO": typed = ""; if (session.RoomCode != "") session.PlaySolo(); break;
                default: if (typed.Length < CodeLength) typed += name; break;
            }
            Redraw();
        }

        void Redraw()
        {
            redrawAt = Time.unscaledTime + .4f;
            var s = GameSession.Instance;
            if (s == null) return;
            var blink = (int)(Time.unscaledTime / .4f) % 2 == 0;
            var words = "<size=80%>STATION 7 - ROOM LINK</size>\n";
            if (s.Busy) words += "\nCONNECTING" + new string('.', (int)(Time.unscaledTime * 2.5f) % 4);
            else if (s.RoomCode != "") words += "\nYOU ARE IN ROOM\n<size=190%>" + s.RoomCode + "</size>\nPLAYERS: " + PlayerAvatar.All.Count + " OF " + GameSession.MaxPlayers;
            else
            {
                var line = typed + (blink && typed.Length < CodeLength ? "_" : typed.Length < CodeLength ? "<alpha=#00>_<alpha=#FF>" : "") + "<alpha=#50>" + new string('-', Mathf.Max(0, CodeLength - 1 - typed.Length)) + "<alpha=#FF>";
                words += "\nTYPE A ROOM CODE\n<size=190%><mspace=.62em>" + line + "</mspace></size>\n" + (typed.Length == CodeLength ? "PRESS JOIN" : "OR PRESS HOST ROOM");
            }
            if (s.Status != "" && !s.Busy) words += "\n<size=72%>" + s.Status + "</size>";
            screen.text = words;
        }
    }
}
