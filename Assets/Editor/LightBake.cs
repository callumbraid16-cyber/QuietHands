using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Unity.Collections;
using Unity.Jobs;
using UnityEditor;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>
    /// Works out soft shadows and bounced light from every lamp and stores them in the corners of the wall, floor and ceiling meshes.
    /// The lamps themselves stay live for players, monsters and props, and the stored light follows their flickering.
    /// Unity's own light baker needs more memory than this map leaves it, and this needs no textures on the headset.
    /// </summary>
    public static class LightBake
    {
        /// <summary>Walls, floors and ceilings. The live lamps skip this layer, because their light is already stored.</summary>
        public const int Layer = 9;
        const int ShadowRays = 8, BounceRays = 40, PropRays = 20, Batch = 400000;
        const float LampSize = .16f, OpenDistance = 1.3f;

        class Piece
        {
            public MeshFilter Filter;
            public Vector3[] At, Place, Normal;
            public int[] Triangles;
            public Vector3[] Direct, Way, Bounce;
            public float[] Open;
            public float Albedo;
        }

        struct Ask { public Piece Piece; public int Vertex; public Vector3 Light; public Vector3 Way; }

        /// <summary>Bakes the open scene. The game builder calls this before it saves.</summary>
        public static void Run()
        {
            var clock = Stopwatch.StartNew();
            var backs = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            Physics.SyncTransforms();
            Random.InitState(1231);
            var lamps = Object.FindObjectsOfType<Light>().Where(l => l.enabled && l.transform.parent != null && l.transform.parent.name == "LampCage").ToArray();
            var pieces = Object.FindObjectsOfType<MeshFilter>().Where(f => f.gameObject.layer == Layer).Select(Prepare).ToArray();
            var byCollider = pieces.Where(p => p.Filter.GetComponent<Collider>() != null).ToDictionary(p => p.Filter.GetComponent<Collider>().GetInstanceID());
            long rays = 0;

            // Light straight from the lamps. Several rays to different parts of a lamp give shadows soft edges.
            var asks = new List<Ask>();
            var commands = new List<RaycastCommand>();
            void Send(System.Action<Ask, RaycastHit> answer)
            {
                if (commands.Count == 0) return;
                rays += commands.Count;
                using (var list = new NativeArray<RaycastCommand>(commands.ToArray(), Allocator.TempJob))
                using (var hits = new NativeArray<RaycastHit>(commands.Count, Allocator.TempJob))
                {
                    RaycastCommand.ScheduleBatch(list, hits, 256).Complete();
                    for (var i = 0; i < hits.Length; i++) answer(asks[i], hits[i]);
                }
                asks.Clear();
                commands.Clear();
            }
            void Lit(Ask a, RaycastHit hit)
            {
                if (hit.distance > 0) return;
                a.Piece.Direct[a.Vertex] += a.Light;
                a.Piece.Way[a.Vertex] += a.Way * (a.Light.x + a.Light.y + a.Light.z);
            }
            var solid = ~((1 << 2) | (1 << 5));
            foreach (var p in pieces)
            {
                var near = lamps.Where(l => (p.Filter.GetComponent<Renderer>().bounds.ClosestPoint(l.transform.position) - l.transform.position).magnitude < l.range).ToArray();
                for (var v = 0; v < p.At.Length; v++)
                foreach (var l in near)
                {
                    var to = l.transform.position - p.At[v];
                    var far2 = to.sqrMagnitude;
                    var facing = Vector3.Dot(to.normalized, p.Normal[v]);
                    if (facing <= 0 || far2 >= l.range * l.range) continue;
                    // The same fading with distance as the live lamps.
                    var edge = far2 / (l.range * l.range);
                    var fade = Mathf.Clamp01(1 - edge * edge);
                    var c = l.color.linear * (l.intensity * fade * fade * facing / Mathf.Max(far2, .01f) / ShadowRays);
                    for (var s = 0; s < ShadowRays; s++)
                    {
                        var aim = l.transform.position + Random.insideUnitSphere * LampSize - p.At[v];
                        asks.Add(new Ask { Piece = p, Vertex = v, Light = new Vector3(c.r, c.g, c.b), Way = to.normalized });
                        commands.Add(new RaycastCommand(p.At[v], aim.normalized, aim.magnitude - .02f, solid));
                    }
                    if (commands.Count > Batch) Send(Lit);
                }
            }
            Send(Lit);
            var directAt = clock.Elapsed.TotalSeconds;

            // Light that has bounced off another surface, and how closed in each spot is.
            void Bounced(Ask a, RaycastHit hit)
            {
                if (hit.distance <= 0) { a.Piece.Open[a.Vertex] += 1; return; }
                a.Piece.Open[a.Vertex] += Mathf.Clamp01(hit.distance / OpenDistance);
                if (hit.triangleIndex < 0 || !byCollider.TryGetValue(hit.colliderInstanceID, out var from)) return;
                var t = hit.triangleIndex * 3;
                a.Piece.Bounce[a.Vertex] += (from.Direct[from.Triangles[t]] + from.Direct[from.Triangles[t + 1]] + from.Direct[from.Triangles[t + 2]]) * (from.Albedo / 3);
            }
            foreach (var p in pieces)
            {
                for (var v = 0; v < p.At.Length; v++)
                for (var s = 0; s < BounceRays; s++)
                {
                    asks.Add(new Ask { Piece = p, Vertex = v });
                    commands.Add(new RaycastCommand(p.At[v], (p.Normal[v] * 1.001f + Random.onUnitSphere).normalized, 14, solid));
                }
                if (commands.Count > Batch) Send(Bounced);
            }
            Send(Bounced);

            // Furniture is lit live by the lamps, and keeps how much light reaches it off the walls in its spare colour channel.
            var props = Object.FindObjectsOfType<MeshFilter>().Where(f => f.name.StartsWith("Props_")).ToArray();
            foreach (var f in props)
            {
                var p = Prepare(f);
                for (var v = 0; v < p.At.Length; v++)
                {
                    for (var s = 0; s < PropRays; s++)
                    {
                        asks.Add(new Ask { Piece = p, Vertex = v });
                        commands.Add(new RaycastCommand(p.At[v], (p.Normal[v] * 1.001f + Random.onUnitSphere).normalized, 14, solid));
                    }
                    if (commands.Count > Batch) Send(Bounced);
                }
                Send(Bounced);
                var mesh = f.sharedMesh;
                var colours = mesh.colors;
                if (colours.Length != p.At.Length) colours = Enumerable.Repeat(Color.white, p.At.Length).ToArray();
                foreach (var same in Enumerable.Range(0, p.At.Length).GroupBy(v => (Vector3Int.RoundToInt(p.Place[v] * 100), Vector3Int.RoundToInt(p.Normal[v] * 2))))
                {
                    var light = same.Average(v => Mathf.Max(p.Bounce[v].x, p.Bounce[v].y, p.Bounce[v].z)) * 1.5f / PropRays;
                    light *= 1.2f / (1 + light * 1.1f);
                    // White means none, so that everything without stored light needs no change.
                    foreach (var v in same) colours[v].a = 1 - Mathf.Sqrt(Mathf.Clamp01(light));
                }
                mesh.colors = colours;
                EditorUtility.SetDirty(mesh);
            }
            Physics.queriesHitBackfaces = backs;

            // Patches meet at shared points. Averaging what each side found there hides the seams.
            var shared = new Dictionary<(Vector3Int, Vector3Int), List<(Piece, int)>>();
            foreach (var p in pieces)
                for (var v = 0; v < p.At.Length; v++)
                {
                    var key = (Vector3Int.RoundToInt(p.Place[v] * 50), Vector3Int.RoundToInt(p.Normal[v] * 4));
                    if (!shared.TryGetValue(key, out var list)) shared[key] = list = new List<(Piece, int)>();
                    list.Add((p, v));
                }
            foreach (var list in shared.Values.Where(l => l.Count > 1))
            {
                Vector3 direct = Vector3.zero, way = Vector3.zero, bounce = Vector3.zero;
                var open = 0f;
                foreach (var (p, v) in list) { direct += p.Direct[v]; way += p.Way[v]; bounce += p.Bounce[v]; open += p.Open[v]; }
                foreach (var (p, v) in list) { p.Direct[v] = direct / list.Count; p.Way[v] = way / list.Count; p.Bounce[v] = bounce / list.Count; p.Open[v] = open / list.Count; }
            }

            foreach (var p in pieces)
            {
                var light = new List<Vector4>(p.At.Length);
                var way = new List<Vector4>(p.At.Length);
                var mesh = p.Filter.sharedMesh;
                for (var v = 0; v < p.At.Length; v++)
                {
                    // Bounced light keeps bouncing, so one bounce is raised a little to stand for the rest.
                    var bounce = p.Bounce[v] * (1.5f / BounceRays);
                    var all = p.Direct[v] + bounce;
                    // Bright spots level off, as they do to the eye, while dark rooms gain a little.
                    all *= 1.2f / (1 + Mathf.Max(all.x, all.y, all.z) * 1.1f);
                    light.Add(new Vector4(all.x, all.y, all.z, p.Open[v] / BounceRays));
                    var direct = p.Direct[v].x + p.Direct[v].y + p.Direct[v].z;
                    var share = direct / Mathf.Max(.0001f, direct + bounce.x + bounce.y + bounce.z);
                    var d = p.Way[v].normalized;
                    way.Add(new Vector4(d.x, d.y, d.z, share));
                }
                mesh.SetUVs(2, light);
                mesh.SetUVs(3, way);
                EditorUtility.SetDirty(mesh);
            }
            AssetDatabase.SaveAssets();
            var words = "Light stored for " + pieces.Sum(p => p.At.Length) + " points on " + pieces.Length + " pieces from " + lamps.Length + " lamps and on " + props.Length + " groups of furniture, " + rays / 1000000f + " million rays, "
                + clock.Elapsed.TotalSeconds.ToString("F0") + " s (" + directAt.ToString("F0") + " s direct)";
            File.WriteAllText("Logs/light-bake.txt", words);
            UnityEngine.Debug.Log("[QH] " + words);
        }

        static Piece Prepare(MeshFilter f)
        {
            var mesh = f.sharedMesh;
            Vector3[] at = mesh.vertices, normal = mesh.normals;
            var triangles = mesh.triangles;
            var move = f.transform.localToWorldMatrix;
            // Points on the rim of a patch sit exactly in the next wall, so each is nudged towards the middle of its own patch.
            var group = Enumerable.Range(0, at.Length).ToArray();
            int Top(int i) { while (group[i] != i) i = group[i] = group[group[i]]; return i; }
            for (var t = 0; t < triangles.Length; t += 3) { group[Top(triangles[t + 1])] = Top(triangles[t]); group[Top(triangles[t + 2])] = Top(triangles[t]); }
            var middle = new Vector3[at.Length];
            var count = new int[at.Length];
            for (var i = 0; i < at.Length; i++) { middle[Top(i)] += at[i]; count[Top(i)]++; }
            var p = new Piece
            {
                Filter = f, Triangles = triangles, At = new Vector3[at.Length], Place = at.Select(a => move.MultiplyPoint3x4(a)).ToArray(), Normal = normal,
                Direct = new Vector3[at.Length], Way = new Vector3[at.Length], Bounce = new Vector3[at.Length], Open = new float[at.Length],
                Albedo = mesh.name.StartsWith("ConcreteLobby") ? .7f : mesh.name.StartsWith("Snow") ? .7f : mesh.name.StartsWith("Duct") ? .3f : .42f
            };
            for (var i = 0; i < at.Length; i++)
            {
                var m = middle[Top(i)] / count[Top(i)];
                p.At[i] = move.MultiplyPoint3x4(Vector3.MoveTowards(at[i], m, .07f) + normal[i] * .035f);
            }
            return p;
        }
    }
}
