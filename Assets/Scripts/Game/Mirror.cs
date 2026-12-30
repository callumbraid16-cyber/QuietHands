using System.Collections.Generic;
using UnityEngine;

namespace QuietHands
{
    /// <summary>
    /// The fitting room mirror. Behind the glass is a reversed copy of the room, and this puts a reversed twin of every
    /// ape in it. That looks right to both eyes and costs far less than drawing the room twice.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class Mirror : MonoBehaviour
    {
        public static Mirror Instance { get; private set; }

        class Twin
        {
            public GameObject Root;
            public Transform Head;
            public readonly List<(Transform from, Transform to, Renderer look, Renderer source, int hat)> Parts = new List<(Transform, Transform, Renderer, Renderer, int)>();
        }

        readonly Dictionary<PlayerAvatar, Twin> twins = new Dictionary<PlayerAvatar, Twin>();
        readonly List<PlayerAvatar> gone = new List<PlayerAvatar>();
        MaterialPropertyBlock block;

        void Awake() { Instance = this; block = new MaterialPropertyBlock(); }
        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Where an ape's head shows up in the glass, or null when it is not reflected.</summary>
        public Vector3? Reflection(PlayerAvatar who) => twins.TryGetValue(who, out var t) && t.Root.activeSelf ? t.Head.position : (Vector3?)null;

        /// <summary>Which hat the reflection has on.</summary>
        public int ReflectedHat(PlayerAvatar who)
        {
            if (twins.TryGetValue(who, out var t)) foreach (var p in t.Parts) if (p.hat > 0 && p.look.enabled) return p.hat;
            return 0;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            // Nobody outside can see round the curtain far enough to notice.
            var watched = cam != null && FacilityPlan.FittingRoom(cam.transform.position, 3);
            foreach (var p in PlayerAvatar.All)
            {
                var show = watched && !p.Caught.Value && !p.Disguised && FacilityPlan.FittingRoom(p.HeadAt, 0);
                if (!twins.TryGetValue(p, out var t))
                {
                    if (!show) continue;
                    twins[p] = t = Make(p);
                }
                if (t.Root.activeSelf != show)
                {
                    t.Root.SetActive(show);
                    if (show) Paint(t);
                }
                if (show) Follow(p, t);
            }
            gone.Clear();
            foreach (var p in twins.Keys) if (p == null || !PlayerAvatar.All.Contains(p)) gone.Add(p);
            foreach (var p in gone) { Destroy(twins[p].Root); twins.Remove(p); }
        }

        Twin Make(PlayerAvatar p)
        {
            var t = new Twin { Root = new GameObject("Reflection") };
            t.Root.SetActive(false);
            // Turning one direction round makes everything inside a true mirror image.
            t.Root.transform.position = new Vector3(0, 0, 2 * FacilityPlan.MirrorZ);
            t.Root.transform.localScale = new Vector3(1, 1, -1);
            foreach (var r in p.GetComponentsInChildren<MeshRenderer>(true))
            {
                var o = new GameObject(r.name, typeof(MeshFilter), typeof(MeshRenderer));
                o.transform.SetParent(t.Root.transform, false);
                o.GetComponent<MeshFilter>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
                var look = o.GetComponent<MeshRenderer>();
                look.sharedMaterials = r.sharedMaterials;
                look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                t.Parts.Add((r.transform, o.transform, look, r, r.gameObject == p.headLamp ? -1 : System.Array.IndexOf(p.hats, r.gameObject) + 1));
                if (r.transform == p.head) t.Head = o.transform;
            }
            return t;
        }

        void Paint(Twin t)
        {
            foreach (var part in t.Parts)
                for (var i = 0; i < part.look.sharedMaterials.Length; i++)
                {
                    part.source.GetPropertyBlock(block, i);
                    part.look.SetPropertyBlock(block, i);
                }
        }

        static void Follow(PlayerAvatar p, Twin t)
        {
            foreach (var (from, to, look, _, hat) in t.Parts)
            {
                to.localPosition = from.position;
                to.localRotation = from.rotation;
                to.localScale = from.lossyScale;
                // Your own head is hidden from you, but not from the mirror.
                look.enabled = hat == 0 || hat == p.Hat || hat < 0 && p.Hat == 0;
            }
        }
    }
}
