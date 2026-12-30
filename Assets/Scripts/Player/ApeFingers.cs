using System;
using System.Collections.Generic;
using UnityEngine;

namespace QuietHands
{
    /// <summary>How bent a hand is: 0 is straight and 1 is closed. The controller cannot tell the last three fingers apart.</summary>
    public struct FingerPose
    {
        public float Index, Grip, Thumb;

        public FingerPose(float index, float grip, float thumb) { Index = index; Grip = grip; Thumb = thumb; }

        /// <summary>Fifteen bits, so both hands fit in one number.</summary>
        public uint Pack() => Five(Index) | Five(Grip) << 5 | Five(Thumb) << 10;
        public static FingerPose Unpack(uint v) => new FingerPose((v & 31) / 31f, (v >> 5 & 31) / 31f, (v >> 10 & 31) / 31f);
        static uint Five(float v) => (uint)Mathf.RoundToInt(Mathf.Clamp01(v) * 31);

        public static FingerPose Ease(FingerPose a, FingerPose b, float k) => new FingerPose(Mathf.Lerp(a.Index, b.Index, k), Mathf.Lerp(a.Grip, b.Grip, k), Mathf.Lerp(a.Thumb, b.Thumb, k));
        public bool Near(FingerPose o) => Mathf.Abs(Index - o.Index) < .004f && Mathf.Abs(Grip - o.Grip) < .004f && Mathf.Abs(Thumb - o.Thumb) < .004f;
    }

    /// <summary>
    /// Bends the fingers of one hand. It moves the points of the hand's own mesh, and only when a finger has moved,
    /// so a still hand costs nothing and the mirror shows the same shape for free.
    /// </summary>
    [RequireComponent(typeof(MeshFilter))]
    public class ApeFingers : MonoBehaviour
    {
        struct Pull { public int Point, Finger; public float Weight, A, B, C; }

        class Shape
        {
            public Vector3[] Points, Normals;
            public Vector4[] Tangents;
            public Pull[] Pulls;
        }

        static readonly Dictionary<Mesh, Shape> shapes = new Dictionary<Mesh, Shape>();

        Mesh mesh;
        Shape shape;
        Vector3[] points, normals;
        Vector4[] tangents;
        FingerPose shown;
        bool bent;
        // Three joints for each of the five fingers.
        static readonly Matrix4x4[] turns = new Matrix4x4[15];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => shapes.Clear();

        void Awake() => Setup();
        void OnDestroy() { if (mesh != null) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); } }

        void Setup()
        {
            if (mesh != null) return;
            var filter = GetComponent<MeshFilter>();
            var source = filter.sharedMesh;
            if (!shapes.TryGetValue(source, out shape)) shapes[source] = shape = Learn(source);
            mesh = Instantiate(source);
            mesh.name = source.name + " (moving)";
            mesh.MarkDynamic();
            // Big enough for every pose, so it never needs working out again.
            mesh.bounds = new Bounds(new Vector3(0, -.02f, .02f), new Vector3(.26f, .24f, .30f));
            filter.sharedMesh = mesh;
            points = (Vector3[])shape.Points.Clone();
            normals = (Vector3[])shape.Normals.Clone();
            tangents = (Vector4[])shape.Tangents.Clone();
        }

        /// <summary>Works out which finger and which joints move each point.</summary>
        static Shape Learn(Mesh source)
        {
            var s = new Shape { Points = source.vertices, Normals = source.normals, Tangents = source.tangents };
            var pulls = new List<Pull>();
            var away = new float[5];
            for (var i = 0; i < s.Points.Length; i++)
            {
                var p = s.Points[i];
                var least = float.MaxValue;
                for (var f = 0; f < 5; f++)
                {
                    var j = HandJoints.Fingers[f];
                    away[f] = Mathf.Min(ToLine(p, j[0], j[1]), Mathf.Min(ToLine(p, j[1], j[2]), ToLine(p, j[2], j[3])));
                    least = Mathf.Min(least, away[f]);
                }
                float total = 0;
                for (var f = 0; f < 5; f++) total += Share(away[f] - least);
                for (var f = 0; f < 5; f++)
                {
                    // Points far from the bone belong to the palm. Between two fingers, the skin is shared.
                    var wide = HandJoints.Thickness[f];
                    var weight = Share(away[f] - least) / total * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(wide * 1.45f, wide * 2.1f, away[f])));
                    if (weight < .01f) continue;
                    var j = HandJoints.Fingers[f];
                    var pull = new Pull { Point = i, Finger = f, Weight = weight, A = Past(p, j[0], j[1] - j[0], .010f), B = Past(p, j[1], j[2] - j[0], .006f), C = Past(p, j[2], j[3] - j[1], .005f) };
                    if (pull.A > 0) pulls.Add(pull);
                }
            }
            s.Pulls = pulls.ToArray();
            return s;
        }

        static float Share(float extra) => Mathf.Exp(-extra / .0016f);
        static float Past(Vector3 p, Vector3 joint, Vector3 along, float soft) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-soft, soft, Vector3.Dot(p - joint, along.normalized)));

        static float ToLine(Vector3 p, Vector3 a, Vector3 b)
        {
            var line = b - a;
            return Vector3.Distance(p, a + line * Mathf.Clamp01(Vector3.Dot(p - a, line) / line.sqrMagnitude));
        }

        /// <summary>How far each joint turns, in degrees, when its finger is closed.</summary>
        static readonly Vector3 FingerTurn = new Vector3(70, 85, 50), ThumbTurn = new Vector3(30, 30, 40);
        /// <summary>The way the thumb folds: across the palm and under it.</summary>
        static readonly Vector3 ThumbFold = new Vector3(.75f, -.60f, .25f);

        /// <summary>The little finger closes first and the middle one last, as when a real hand takes hold.</summary>
        static float Bend(FingerPose pose, int finger)
        {
            switch (finger)
            {
                case 0: return pose.Index;
                case 4: return pose.Thumb;
                default: return Mathf.SmoothStep(0, 1, Mathf.Clamp01(pose.Grip * 1.3f - (3 - finger) * .15f));
            }
        }

        static void Turn(FingerPose pose)
        {
            for (var f = 0; f < 5; f++)
            {
                var j = HandJoints.Fingers[f];
                var bend = Bend(pose, f);
                var most = f == 4 ? ThumbTurn : FingerTurn;
                var all = Matrix4x4.identity;
                for (var i = 0; i < 3; i++)
                {
                    var axis = Vector3.Cross(j[i + 1] - j[i], f == 4 ? ThumbFold : Vector3.down).normalized;
                    var turn = Quaternion.AngleAxis(most[i] * bend, axis);
                    all *= Matrix4x4.TRS(j[i] - turn * j[i], turn, Vector3.one);
                    turns[f * 3 + i] = all;
                }
            }
        }

        /// <summary>Where a fingertip is, in the space of the right hand. The left hand is its mirror image.</summary>
        public static Vector3 Tip(FingerPose pose, int finger)
        {
            Turn(pose);
            return turns[finger * 3 + 2].MultiplyPoint3x4(HandJoints.Fingers[finger][3]);
        }

        public FingerPose Shown => shown;

        public void Show(FingerPose pose)
        {
            Setup();
            if (bent && pose.Near(shown)) return;
            shown = pose;
            bent = true;
            Turn(pose);
            var last = -1;
            foreach (var u in shape.Pulls)
            {
                Vector3 p = shape.Points[u.Point], n = shape.Normals[u.Point], t = shape.Tangents[u.Point];
                if (u.Point != last)
                {
                    last = u.Point;
                    points[last] = p;
                    normals[last] = n;
                    tangents[last] = shape.Tangents[last];
                }
                var k = u.Finger * 3;
                Vector3 q = p, m = n, g = t;
                Blend(ref turns[k], p, n, t, u.A, ref q, ref m, ref g);
                Blend(ref turns[k + 1], p, n, t, u.B, ref q, ref m, ref g);
                Blend(ref turns[k + 2], p, n, t, u.C, ref q, ref m, ref g);
                points[last] += (q - p) * u.Weight;
                normals[last] += (m - n) * u.Weight;
                Vector3 h = (g - t) * u.Weight;
                tangents[last] += new Vector4(h.x, h.y, h.z, 0);
            }
            mesh.vertices = points;
            mesh.normals = normals;
            mesh.tangents = tangents;
        }

        static void Blend(ref Matrix4x4 turn, Vector3 p, Vector3 n, Vector3 t, float k, ref Vector3 q, ref Vector3 m, ref Vector3 g)
        {
            if (k <= 0) return;
            q += (turn.MultiplyPoint3x4(p) - q) * k;
            m += (turn.MultiplyVector(n) - m) * k;
            g += (turn.MultiplyVector(t) - g) * k;
        }
    }
}
