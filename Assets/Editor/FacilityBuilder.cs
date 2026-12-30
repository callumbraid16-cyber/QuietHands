using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace QuietHands.EditorTools
{
    /// <summary>Builds the whole facility from the floor plan and the Blender models.</summary>
    public static class FacilityBuilder
    {
        const string ScenePath = "Assets/Scenes/Facility.unity";
        const string MeshPath = "Assets/Models/FacilityMeshes.asset";
        const int Chunk = 4;

        class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<int> T = new List<int>();

            /// <summary>A four-cornered patch, clockwise seen from the front, split into half-metre pieces so that light and shadow can vary.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float dirtA, float dirtB, float dirtC, float dirtD)
            {
                var normal = Vector3.Cross(b - a, d - a).normalized;
                var nu = Mathf.Max(1, Mathf.RoundToInt(((d - a).magnitude + (c - b).magnitude)));
                var nv = Mathf.Max(1, Mathf.RoundToInt(((b - a).magnitude + (c - d).magnitude)));
                var start = V.Count;
                for (var j = 0; j <= nv; j++)
                for (var i = 0; i <= nu; i++)
                {
                    float s = i / (float)nu, t = j / (float)nv;
                    var p = Vector3.Lerp(Vector3.Lerp(a, d, s), Vector3.Lerp(b, c, s), t);
                    V.Add(p);
                    N.Add(normal);
                    U.Add((Mathf.Abs(normal.y) > .7f ? new Vector2(p.x, p.z) : Mathf.Abs(normal.x) > .5f ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y)) * .42f);
                    var g = Mathf.Lerp(Mathf.Lerp(dirtA, dirtD, s), Mathf.Lerp(dirtB, dirtC, s), t);
                    g *= .82f + .3f * Mathf.PerlinNoise(p.x * .45f + p.y * .3f + 50, p.z * .45f + p.y * .5f + 50);
                    C.Add(new Color(g, g, g * .98f, 1));
                }
                for (var j = 0; j < nv; j++)
                for (var i = 0; i < nu; i++)
                {
                    var k = start + j * (nu + 1) + i;
                    T.AddRange(new[] { k, k + nu + 1, k + 1, k + 1, k + nu + 1, k + nu + 2 });
                }
            }
        }

        static readonly List<GameObject> placed = new List<GameObject>();
        static Transform root;
        static Dictionary<string, Mesh> parts;
        static Dictionary<string, Material> mats;

        [MenuItem("Quiet Hands/3. Build facility")]
        public static void Run()
        {
            Textures();
            LoadParts();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.050f, .058f, .064f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .048f;
            RenderSettings.fogColor = new Color(.016f, .020f, .021f);
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0;

            root = new GameObject("Facility").transform;
            Shell();
            placed.Clear();
            Furnish();
            Dress();
            Lamps();
            Merge();
            var nav = Navigation();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Check(nav);
        }

        static void Textures()
        {
            foreach (var file in Directory.GetFiles("Assets/Textures", "*.png"))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(file.Replace('\\', '/'));
                if (importer == null) { AssetDatabase.ImportAsset(file.Replace('\\', '/')); importer = (TextureImporter)AssetImporter.GetAtPath(file.Replace('\\', '/')); }
                var normal = file.EndsWith("_n.png");
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                var android = importer.GetPlatformTextureSettings("Android");
                if (importer.textureType == type && android.overridden && importer.anisoLevel == 4) continue;
                importer.textureType = type;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.anisoLevel = 4;
                importer.mipmapEnabled = true;
                android.overridden = true;
                android.maxTextureSize = file.Contains("MonsterSkin") || file.Contains("CrawlerSkin") || file.Contains("Scout") ? 2048 : 1024;
                android.format = TextureImporterFormat.ASTC_6x6;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
            }
        }

        static Material Mat(string name, Color colour, string texture, float wet, float shine, float bump = 1, Color? glow = null)
        {
            var m = MonsterSetup.Surface(name, colour, wet, shine);
            if (texture != null)
            {
                m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/" + texture + ".png"));
                m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/" + texture + "_n.png"));
            }
            m.SetFloat("_BumpScale", bump);
            m.SetColor("_EmissionColor", glow ?? Color.black);
            return m;
        }

        static void LoadParts()
        {
            var white = Color.white;
            mats = new Dictionary<string, Material>
            {
                ["Concrete"] = Mat("Concrete", white, "Concrete", .82f, .42f),
                ["ConcreteWall"] = Mat("ConcreteWall", white, "ConcreteWall", .82f, .42f),
                ["Tile"] = Mat("Tile", white, "Tile", .88f, .45f, .8f),
                ["Duct"] = Mat("Duct", new Color(.8f, .8f, .8f), "RustMetal", .6f, .3f),
                ["Water"] = Mat("Water", new Color(.10f, .15f, .125f), "Concrete", .97f, .9f, .22f),
                ["Metal"] = Mat("PropMetal", new Color(1.1f, 1.15f, 1.1f), "RustMetal", .62f, .35f),
                ["Rust"] = Mat("PropRust", new Color(.92f, .80f, .70f), "RustMetal", .35f, .2f),
                ["Dark"] = Mat("PropDark", new Color(.05f, .05f, .055f), null, .5f, .25f),
                ["Glass"] = Mat("PropGlass", new Color(.12f, .18f, .155f), "Concrete", .95f, .8f, .25f),
                ["Yellow"] = Mat("PropYellow", new Color(1f, .68f, .12f), "Concrete", .4f, .2f),
                ["Red"] = Mat("PropRed", new Color(.75f, .09f, .06f), "Concrete", .5f, .3f, .4f),
                ["White"] = Mat("PropWhite", new Color(1.25f, 1.25f, 1.15f), "Concrete", .6f, .3f, .5f),
                ["Copper"] = Mat("PropCopper", new Color(1.25f, .62f, .32f), "RustMetal", .75f, .55f, .4f),
                ["Lamp"] = Mat("PropLamp", new Color(.9f, .8f, .6f), null, .5f, .1f, 1, new Color(1.0f, .78f, .48f)),
                ["Wood"] = Mat("PropWood", new Color(.80f, .74f, .66f), "Wood", .3f, .14f),
                ["Paper"] = Mat("PropPaper", new Color(1.2f, 1.1f, .85f), "Concrete", .15f, .05f, .3f),
                ["Green"] = Mat("PropGreen", new Color(.10f, .42f, .16f), "Concrete", .35f, .2f, .5f),
                ["GlowRed"] = Mat("GlowRed", new Color(.6f, .05f, .03f), null, .4f, .1f, 1, new Color(1.6f, .10f, .05f)),
                ["GlowGreen"] = Mat("GlowGreen", new Color(.05f, .5f, .1f), null, .4f, .1f, 1, new Color(.08f, 1.3f, .22f)),
                ["ConcreteLobby"] = Mat("ConcreteLobby", new Color(2.3f, 2.25f, 2.1f), "Concrete", .5f, .25f, .5f, new Color(.045f, .042f, .036f)),
                ["ConcreteLobbyWall"] = Mat("ConcreteLobbyWall", new Color(2.5f, 2.45f, 2.3f), "ConcreteWall", .5f, .25f, .5f, new Color(.055f, .051f, .044f)),
                ["Snow"] = Mat("Snow", new Color(1.7f, 1.85f, 2.1f), "Concrete", .25f, .12f, .35f),
                ["Night"] = Mat("Night", new Color(.05f, .06f, .09f), null, .1f, .05f),
                ["Fur"] = Mat("ApeFur", new Color(.36f, .30f, .27f), "Fur", .25f, .12f),
                ["Hide"] = Mat("ApeHide", new Color(.52f, .42f, .37f), "Hide", .5f, .25f),
                // The fur texture is only light and dark, so that each player can have a colour of their own.
                ["ScoutFur"] = Mat("ScoutFur", new Color(.68f, .46f, .28f), "Scout", .25f, .10f),
                ["ScoutSkin"] = Mat("ScoutSkin", Color.white, "Scout", .5f, .22f),
            };
            mats["Tile"].mainTextureScale = Vector2.one * 1.6f;
            mats["Concrete"].mainTextureScale = Vector2.one * .72f;
            mats["ConcreteLobby"].mainTextureScale = Vector2.one * .72f;
            mats["ConcreteLobbyWall"].mainTextureScale = Vector2.one / .84f;
            mats["ConcreteWall"].mainTextureScale = Vector2.one / .84f; // One pour every 2 m, matching the squares.
            foreach (var file in new[] { "Assets/Models/Props.fbx", "Assets/Models/Ape.fbx", "Assets/Models/Hands.fbx", "Assets/Models/Scout.fbx", "Assets/Models/Doors.fbx", "Assets/Models/Festive.fbx" })
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(file);
                if (importer.importTangents != ModelImporterTangents.CalculateMikk || !importer.isReadable)
                {
                    importer.importTangents = ModelImporterTangents.CalculateMikk;
                    importer.isReadable = true;
                    importer.importAnimation = false;
                    importer.SaveAndReimport();
                }
            }
            parts = new[] { "Assets/Models/Props.fbx", "Assets/Models/Ape.fbx", "Assets/Models/Hands.fbx", "Assets/Models/Scout.fbx", "Assets/Models/Doors.fbx", "Assets/Models/Festive.fbx" }
                .SelectMany(AssetDatabase.LoadAllAssetsAtPath).OfType<Mesh>().GroupBy(m => m.name).ToDictionary(g => g.Key, g => g.First());
        }

        static string SurfaceOf(char c) => c == 'A' || c == 'Y' || c == 'Q' ? "Tile" : c == 'N' ? "Snow" : c == 'L' || c == 'P' || c == 'R' ? "ConcreteLobby" : c == 'v' || c == 'E' ? "Duct" : "Concrete";

        /// <summary>The same material, but lit by the light stored in the mesh.</summary>
        static Material Stored(Material from)
        {
            var path = "Assets/Materials/" + from.name + "_Stored.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(from); AssetDatabase.CreateAsset(m, path); }
            m.CopyPropertiesFromMaterial(from);
            m.EnableKeyword("_STORED_LIGHT");
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Shell()
        {
            AssetDatabase.DeleteAsset(MeshPath);
            var builders = new Dictionary<(int, int, int, string, char), Builder>();
            Builder For(int level, int col, int row, string mat)
            {
                // Rooms are kept apart, so that lamps on the far side of a wall do not use up a floor's share of lights.
                var room = FacilityPlan.At(level, col, row);
                // The deep floors and monster maps are always drawn whole, so bigger pieces are cheaper there.
                var whole = FacilityPlan.SceneryAt(FacilityPlan.Centre(level, col, row) + Vector3.up);
                var key = whole >= 0 ? (level, col / (Chunk * 3), Mathf.FloorToInt(row / (Chunk * 3f)), mat, (char)('0' + whole)) : (level, col / Chunk, Mathf.FloorToInt(row / (float)Chunk), mat, room == 'D' ? 'Q' : room == 'd' || room == 'O' || room == 'B' ? 'H' : room);
                if (!builders.TryGetValue(key, out var b)) builders[key] = b = new Builder();
                return b;
            }

            const float s = FacilityPlan.Cell;
            const float low = .48f, mid = .95f, high = .62f;
            for (var level = 0; level < FacilityPlan.Levels; level++)
            for (var row = FacilityPlan.First; row < FacilityPlan.Rows; row++)
            for (var col = 0; col < FacilityPlan.Cols; col++)
            {
                var kind = FacilityPlan.At(level, col, row);
                if (kind == '#') continue;
                var b = For(level, col, row, SurfaceOf(kind));
                var o = FacilityPlan.Corner(col, row);
                FacilityPlan.Heights(level, kind, row, out var fN, out var cN);
                FacilityPlan.Heights(level, kind, row + 1, out var fS, out var cS);
                Vector3 nw = o, ne = o + Vector3.right * s, sw = o + Vector3.back * s, se = o + new Vector3(s, 0, -s);
                Vector3 Up(Vector3 p, float y) => new Vector3(p.x, y, p.z);

                var openShaft = kind == 'O';
                if (!(openShaft && level == 0)) b.Quad(Up(sw, fS), Up(nw, fN), Up(ne, fN), Up(se, fS), mid, mid, mid, mid);
                if (!(openShaft && level == 1)) (kind == 'N' ? For(level, col, row, "Night") : b).Quad(Up(nw, cN), Up(sw, cS), Up(se, cS), Up(ne, cN), high, high, high, high);
                var wet = FacilityPlan.FloorOf(level) - .12f;
                if (kind == 'F') For(level, col, row, "Water").Quad(Up(sw, wet), Up(nw, wet), Up(ne, wet), Up(se, wet), 1, 1, 1, 1);

                foreach (var (dc, dr, left, right, lRow, rRow) in new[]
                {
                    (0, -1, nw, ne, row, row), (0, 1, se, sw, row + 1, row + 1), (-1, 0, sw, nw, row + 1, row), (1, 0, ne, se, row, row + 1)
                })
                {
                    FacilityPlan.Heights(level, kind, lRow, out var fl, out var cl);
                    FacilityPlan.Heights(level, kind, rRow, out var fr, out var cr);
                    var next = FacilityPlan.Neighbour(level, col, row, dc, dr, out var nl);
                    float nfl = 0, ncl = 0, nfr = 0, ncr = 0;
                    var open = next != '#';
                    if (open)
                    {
                        FacilityPlan.Heights(nl, next, lRow, out nfl, out ncl);
                        FacilityPlan.Heights(nl, next, rRow, out nfr, out ncr);
                        open = Mathf.Min(cl, ncl) - Mathf.Max(fl, nfl) > .5f;
                    }
                    void Wall(float bl, float tl, float br, float tr)
                    {
                        if (tl - bl < .01f && tr - br < .01f) return;
                        float D(float y) => y - fl < .2f ? low : y > cl - .2f ? high : mid;
                        (kind == 'L' || kind == 'P' || kind == 'R' ? For(level, col, row, "ConcreteLobbyWall") : b == For(level, col, row, "Concrete") && kind != 'v' ? For(level, col, row, "ConcreteWall") : b).Quad(Up(left, bl), Up(left, tl), Up(right, tr), Up(right, br), D(bl), D(tl), D(tr), D(br));
                    }
                    if (!open)
                    {
                        Wall(fl, cl, fr, cr);
                        if ("LAGHCXYOMPRWQ".IndexOf(kind) >= 0 && !(openShaft && level == 0))
                        {
                            // Skirting at the floor, a rail in the labs, and a painted guide line in the halls.
                            var inward = new Vector3(-dc, 0, dr);
                            void Strip(string mat, float from, float to, float deep, bool top)
                            {
                                Vector3 l = left + inward * deep, r2 = right + inward * deep;
                                var t = For(level, col, row, mat);
                                t.Quad(Up(l, fl + from), Up(l, fl + to), Up(r2, fr + to), Up(r2, fr + from), .7f, .9f, .9f, .7f);
                                if (top) t.Quad(Up(l, fl + to), Up(left, fl + to), Up(right, fr + to), Up(r2, fr + to), .9f, .7f, .7f, .9f);
                            }
                            Strip("Dark", 0, .15f, .028f, true);
                            if (kind == 'A' || kind == 'Y' || kind == 'Q') Strip("Metal", 1.16f, 1.24f, .035f, true);
                            else if (kind == 'L' || kind == 'P' || kind == 'R') Strip("Green", 1.22f, 1.32f, .004f, false);
                            else if (kind == 'H' || kind == 'W') Strip("Yellow", 1.22f, 1.32f, .004f, false);
                            else if (kind == 'X' || kind == 'O') Strip("Red", 1.22f, 1.32f, .004f, false);
                        }
                    }
                    else
                    {
                        Wall(fl, Mathf.Clamp(nfl, fl, cl), fr, Mathf.Clamp(nfr, fr, cr));
                        Wall(Mathf.Clamp(ncl, fl, cl), cl, Mathf.Clamp(ncr, fr, cr), cr);
                    }
                    if (openShaft && level == 0)
                    {
                        FacilityPlan.Heights(1, 'O', row, out _, out var below);
                        b.Quad(Up(left, below), Up(left, 0), Up(right, 0), Up(right, below), low, mid, mid, low);
                    }
                }
            }

            Mesh first = null;
            foreach (var pair in builders.OrderBy(p => p.Key.ToString()))
            {
                var (level, cc, cr, mat, room) = pair.Key;
                var d = pair.Value;
                if (d.T.Count == 0) continue;
                var mesh = new Mesh { name = mat + "_" + room + "_" + level + "_" + cc + "_" + cr };
                if (d.V.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(d.V);
                mesh.SetNormals(d.N);
                mesh.SetUVs(0, d.U);
                mesh.SetColors(d.C);
                mesh.SetTriangles(d.T, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                if (first == null) { AssetDatabase.CreateAsset(mesh, MeshPath); first = mesh; }
                else AssetDatabase.AddObjectToAsset(mesh, MeshPath);

                var o = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                o.transform.SetParent(root);
                o.GetComponent<MeshFilter>().sharedMesh = mesh;
                o.GetComponent<MeshRenderer>().sharedMaterial = mat == "Water" ? mats[mat] : Stored(mats[mat]);
                if (mat != "Water" && mat != "Dark" && mat != "Metal" && mat != "Yellow" && mat != "Red" && mat != "Green") o.AddComponent<MeshCollider>().sharedMesh = mesh;
                var flags = StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic;
                if (mat != "Water")
                {
                    o.layer = LightBake.Layer;
                    // Painted lines and skirting are too thin to cast shadows on the wall they lie on.
                    if (o.GetComponent<MeshCollider>() == null) o.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
                GameObjectUtility.SetStaticEditorFlags(o, flags);
            }
        }

        /// <summary>Places a Blender part. Squares can be fractions, and yaw 0 faces south.</summary>
        static GameObject Put(string part, int level, float col, float row, float yaw, float up = 0, bool solid = true, Vector3? tilt = null)
        {
            var mesh = parts[part];
            var o = new GameObject(part, typeof(MeshFilter), typeof(MeshRenderer));
            o.transform.SetParent(root);
            o.transform.position = FacilityPlan.Centre(level, col, row) + Vector3.up * up;
            // Furniture is modelled facing north, so turn it to make yaw 0 face south.
            if (part == "Locker" || part == "Shelf" || part == "Desk" || part == "Monitor" || part == "Chair" || part == "LabBench" || part == "Generator") yaw += 180;
            o.transform.rotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(tilt ?? Vector3.zero);
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            o.GetComponent<MeshRenderer>().sharedMaterials = MaterialsOf(part);
            placed.Add(o);
            if (solid && part == "Locker")
            {
                // Hollow, so that a player can back in and hide. The open side faces the room.
                void Side(Vector3 centre, Vector3 size) { var s = o.AddComponent<BoxCollider>(); s.center = centre; s.size = size; }
                Side(new Vector3(0, .97f, -.23f), new Vector3(.62f, 1.94f, .04f));
                Side(new Vector3(-.30f, .97f, 0), new Vector3(.03f, 1.94f, .48f));
                Side(new Vector3(.30f, .97f, 0), new Vector3(.03f, 1.94f, .48f));
                Side(new Vector3(0, 1.93f, 0), new Vector3(.62f, .04f, .48f));
            }
            else if (solid)
            {
                var c = o.AddComponent<BoxCollider>();
                c.center = mesh.bounds.center;
                c.size = mesh.bounds.size;
                // Things standing on a worktop should not make the whole worktop taller.
                var top = part == "Desk" ? .79f : part == "LabBench" ? .94f : 0;
                if (top > 0)
                {
                    c.center = new Vector3(c.center.x, top / 2, c.center.z);
                    c.size = new Vector3(c.size.x, top, c.size.z);
                }
            }
            GameObjectUtility.SetStaticEditorFlags(o, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic);
            return o;
        }

        /// <summary>A plain solid block for big structures. Size is in metres, "up" is the middle of the block.</summary>
        static GameObject Slab(string name, int level, float col, float row, float up, Vector3 size, string mat, float pitch = 0)
        {
            var b = new Builder();
            foreach (var n in new[] { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
            {
                var v = Mathf.Abs(n.y) > .5f ? Vector3.forward : Vector3.up;
                var u = Vector3.Cross(n, v);
                Vector3 c = Vector3.Scale(n, size) / 2, hv = Vector3.Scale(v, size) / 2, hu = Vector3.Scale(u, size) / 2;
                var under = n.y < -.5f ? .5f : .95f;
                b.Quad(c - hu - hv, c - hu + hv, c + hu + hv, c + hu - hv, n.y == 0 ? .6f : under, under, under, n.y == 0 ? .6f : under);
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(b.V);
            mesh.SetNormals(b.N);
            mesh.SetUVs(0, b.U);
            mesh.SetColors(b.C);
            mesh.SetTriangles(b.T, 0);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            var o = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            o.transform.SetParent(root);
            o.transform.position = FacilityPlan.Centre(level, col, row) + Vector3.up * up;
            o.transform.rotation = Quaternion.Euler(pitch, 0, 0);
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            o.GetComponent<MeshRenderer>().sharedMaterial = mats[mat];
            o.AddComponent<BoxCollider>().size = size;
            placed.Add(o);
            return o;
        }

        /// <summary>The atrium with its raised walkway, the cargo bay, and the two rooms beside it.</summary>
        static void OpenSpaces()
        {
            // Atrium: thick pillars, and a walkway that the monster can climb too, so it is a way round and not a safe spot.
            foreach (var (c, r) in new[] { (11.1f, 10.5f), (12.9f, 10.5f), (11.1f, 13.2f), (12.9f, 13.2f) }) Slab("Pillar", 0, c, r, 2.6f, new Vector3(.55f, 5.2f, .55f), "Concrete");
            Slab("Walkway", 0, 14.09f, 9.98f, 2.53f, new Vector3(1.62f, .14f, 5.68f), "Metal");
            Slab("Walkway", 0, 11.6f, 9.1f, 2.53f, new Vector3(8.36f, .14f, 1.62f), "Metal").name = "WalkwayBridge";
            const float run = 4.6f, rise = 2.6f;
            var slope = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            Slab("Walkway", 0, 14.09f, 11.4f + run / 4, rise / 2 - .08f, new Vector3(1.62f, .14f, Mathf.Sqrt(run * run + rise * rise) + .06f), "Metal", -slope).name = "WalkwayRamp";
            foreach (var (c, r) in new[] { (13.72f, 9.6f), (13.72f, 11.3f), (9.72f, 9.45f), (11.6f, 9.45f) }) Slab("Post", 0, c, r, 1.23f, new Vector3(.12f, 2.46f, .12f), "Rust");
            Put("Crate", 0, 10.0f, 13.9f, 8); Put("Crate", 0, 10.45f, 14.1f, 30); Put("Crate", 0, 10.05f, 13.95f, 35, .8f); Put("Barrel", 0, 9.85f, 9.95f, 20);
            Put("Desk", 0, 12f, 11.8f, 0); Put("Monitor", 0, 11.9f, 11.8f, 170, .78f); Put("Chair", 0, 12.2f, 12.5f, 150); Put("Rubble", 0, 13.1f, 8.4f, 80, 0, false);

            // Cargo bay: shipping containers to climb, dodge round and lose it behind.
            Slab("Container", 0, 10.5f, 19.2f, 1.1f, new Vector3(4.8f, 2.2f, 2.1f), "Rust");
            Slab("Container", 0, 13.6f, 18.5f, 1.1f, new Vector3(2.1f, 2.2f, 4.4f), "Metal");
            foreach (var r in new[] { 17f, 20.4f }) Slab("Pillar", 0, 12f, r, 2.6f, new Vector3(.55f, 5.2f, .55f), "Concrete");
            Put("Crate", 0, 9.0f, 18.35f, 8); Put("Crate", 0, 12.75f, 19.9f, 20); Put("Crate", 0, 14.6f, 21.1f, 5); Put("Crate", 0, 14.62f, 21.1f, 40, .8f); Put("Crate", 0, 14.1f, 21.15f, 14);
            Put("Shelf", 0, 11f, 21.22f, 180); Put("Shelf", 0, 9.2f, 21.22f, 180); Put("Barrel", 0, 15.2f, 16f, 30); Put("Barrel", 0, 14.85f, 15.85f, 80); Put("Barrel", 0, 8f, 21.1f, 60);

            // Quarters.
            Put("Cot", 0, .72f, 19.6f, 0); Put("Cot", 0, .72f, 20.9f, 0); Put("Desk", 0, 2.9f, 19.1f, 0); Put("Monitor", 0, 2.75f, 19.1f, 180, .78f); Put("Chair", 0, 3f, 19.8f, 200);
            Put("Locker", 0, 3f, 21.24f, 180); Put("Locker", 0, 3.35f, 21.24f, 180); Put("Crate", 0, 6f, 19f, 12); Put("Barrel", 0, 5.9f, 21.1f, 0);

            // Workshop.
            Put("LabBench", 0, 22f, 20.2f, 0); Put("LabBench", 0, 24.4f, 20.2f, 180); Put("Shelf", 0, 18f, 18.78f, 0); Put("Shelf", 0, 22.2f, 18.78f, 0);
            Put("Locker", 0, 23.3f, 18.76f, 0); Put("Locker", 0, 23.65f, 18.76f, 0); Put("Barrel", 0, 26.1f, 21.1f, 0); Put("Crate", 0, 17.1f, 21.1f, 8); Put("Crate", 0, 17.1f, 21.1f, 35, .8f); Put("Crate", 0, 17.55f, 21.15f, -6);
        }

        /// <summary>Control room, supply store, reactor, archive and clinic.</summary>
        static void EastWing()
        {
            // Control room.
            Put("Desk", 0, 30f, 1.2f, 0); Put("Desk", 0, 31.1f, 1.2f, 0); Put("Monitor", 0, 29.8f, 1.2f, 180, .78f); Put("Monitor", 0, 30.95f, 1.2f, 170, .78f); Put("Chair", 0, 30.1f, 1.9f, 200); Put("Chair", 0, 31.2f, 2f, 150);
            Put("LabBench", 0, 30.4f, 3.4f, 0); Put("Tank", 0, 28f, 4.95f, 20); Put("Shelf", 0, 28.5f, .78f, 0); Put("Locker", 0, 32.24f, 4.6f, 90); Put("Locker", 0, 32.24f, 4.95f, 90);
            // Supply store.
            foreach (var (c, r) in new[] { (35.6f, 1.9f), (37.2f, 1.9f), (37.2f, 3.5f) }) Put("Shelf", 0, c, r, 90);
            Put("Crate", 0, 38f, 5f, 8); Put("Crate", 0, 38f, 4.98f, 35, .8f); Put("Crate", 0, 37.55f, 5.03f, -6); Put("Barrel", 0, 34.1f, 1f, 10); Put("Locker", 0, 34.6f, .76f, 0);
            // The hall outside them.
            Put("Crate", 0, 28.6f, 8.12f, 5); Put("Locker", 0, 28.6f, 6.76f, 0); Put("Barrel", 0, 38.1f, 7f, 20); Put("Rubble", 0, 32f, 7.6f, 40, 0, false);
            // Reactor: a tall core to dodge round, ringed by coolant tanks.
            Slab("Container", 0, 34f, 12f, 1.7f, new Vector3(2.6f, 3.4f, 2.6f), "Rust");
            Slab("Post", 0, 34f, 12f, 4.3f, new Vector3(1.3f, 1.8f, 1.3f), "Metal");
            foreach (var (c, r) in new[] { (32.4f, 11f), (35.6f, 11f), (32.4f, 13f), (35.6f, 13f) }) Put("Tank", 0, c, r, c * 40);
            foreach (var (c, r) in new[] { (30.3f, 11.2f), (30.3f, 13f), (37.4f, 11.2f), (37.4f, 13f) }) Slab("Pillar", 0, c, r, 2.6f, new Vector3(.55f, 5.2f, .55f), "Concrete");
            Put("Crate", 0, 34f, 12.88f, 0); Put("Crate", 0, 38f, 14f, 8); Put("Crate", 0, 38f, 14f, 30, .8f); Put("Desk", 0, 35.6f, 14.1f, 180); Put("Monitor", 0, 35.5f, 14.1f, 0, .78f); Put("Chair", 0, 35.4f, 13.65f, 20);
            Put("Locker", 0, 33.4f, 9.76f, 0); Put("Locker", 0, 33.75f, 9.76f, 0); Put("Barrel", 0, 29.1f, 14.1f, 0); Put("Barrel", 0, 29.45f, 14.2f, 50); Put("Rubble", 0, 31f, 13.6f, 10, 0, false);
            // The hall south of the reactor.
            Put("Crate", 0, 28.2f, 17.12f, 10); Put("Locker", 0, 30.6f, 15.76f, 0); Put("Barrel", 0, 38.1f, 16f, 30); Put("Crate", 0, 35.2f, 15.86f, 4); Put("Rubble", 0, 36f, 17f, 100, 0, false);
            // Archive.
            foreach (var c in new[] { 28.9f, 31.4f }) { Put("Shelf", 0, c, 18.78f, 0); Put("Shelf", 0, c, 21.22f, 180); }
            Put("Locker", 0, 32.1f, 18.76f, 0);
            // Clinic.
            Put("Cot", 0, 38.28f, 19.55f, 0); Put("Cot", 0, 38.28f, 20.9f, 0); Put("LabBench", 0, 36.2f, 20.1f, 0); Put("Tank", 0, 34.05f, 18.9f, 0); Put("Tank", 0, 34.05f, 21.1f, 80); Put("Locker", 0, 35f, 18.76f, 0); Put("Locker", 0, 35.33f, 18.76f, 0);
        }

        /// <summary>The long south hall, pump hall, canteen, cold store and morgue.</summary>
        static void SouthWing()
        {
            foreach (var c in new[] { 2.2f, 10.8f, 11.15f, 24f, 28.6f }) Put("Locker", 0, c, 22.76f, 0);
            foreach (var (c, r, y) in new[] { (7.4f, 22.86f, 0f), (15.7f, 24.13f, 8f), (23.4f, 24.12f, 12f), (31.6f, 22.88f, 5f), (38f, 24.1f, 10f) }) Put("Crate", 0, c, r, y);
            foreach (var (c, r) in new[] { (1f, 23f), (19f, 24.15f), (34.2f, 24.15f) }) Put("Barrel", 0, c, r, c * 70);
            foreach (var (c, r) in new[] { (6.6f, 23.8f), (12f, 24f), (28.4f, 23.7f) }) Put("Rubble", 0, c, r, c * 40, 0, false);
            // Pump hall: another flooded room.
            foreach (var (c, r, y) in new[] { (1.1f, 26.2f, 0f), (9.9f, 29.9f, 30f), (7.6f, 26.1f, 60f), (4.1f, 30.1f, 15f) }) Put("Barrel", 0, c, r, y);
            Put("Crate", 0, 10f, 26.1f, 40); Put("Crate", 0, 1.1f, 30f, 14); Put("Crate", 0, 7.8f, 30f, 5);
            // Canteen: rows of tables to weave between.
            foreach (var r in new[] { 27.2f, 29f })
                foreach (var c in new[] { 14.4f, 17f, 19.6f }) { Put("Desk", 0, c, r, 0); Put("Chair", 0, c + .1f, r + .42f, 200 - c * 6); Put("Chair", 0, c - .2f, r - .45f, c * 9); }
            foreach (var c in new[] { 15.7f, 18.3f }) Slab("Pillar", 0, c, 28.1f, 2.6f, new Vector3(.55f, 5.2f, .55f), "Concrete");
            Slab("Container", 0, 17f, 30.1f, .5f, new Vector3(6, 1, .7f), "Metal");
            Put("Shelf", 0, 16.4f, 25.78f, 0); Put("Shelf", 0, 17.6f, 25.78f, 0); Put("Locker", 0, 22.24f, 29.4f, 90); Put("Locker", 0, 22.24f, 29.75f, 90);
            Put("Crate", 0, 12.1f, 30f, 8); Put("Crate", 0, 12.1f, 30f, 35, .8f); Put("Barrel", 0, 22.1f, 26f, 0);
            // Cold store.
            foreach (var c in new[] { 25.2f, 28.9f }) foreach (var r in new[] { 26.8f, 29.6f }) Put("Shelf", 0, c, r, 90);
            Put("Crate", 0, 27f, 30.05f, 8); Put("Crate", 0, 27f, 30.05f, 30, .8f); Put("Crate", 0, 27.5f, 30.07f, -6); Put("Locker", 0, 30.1f, 25.76f, 0); Put("Locker", 0, 24.1f, 25.76f, 0);
            // Morgue.
            Put("Tank", 0, 32.05f, 30f, 0); Put("Tank", 0, 38f, 26f, 50); Put("Tank", 0, 38f, 30f, 90); Put("LabBench", 0, 34.5f, 29.1f, 0); Put("LabBench", 0, 36.4f, 27.3f, 180);
            Put("Cot", 0, 38.28f, 28f, 0); Put("Locker", 0, 33f, 25.76f, 0); Put("Locker", 0, 33.35f, 25.76f, 0); Put("Chair", 0, 35.7f, 28.4f, 80);
        }

        /// <summary>The wards and the nest, under everything else. The second monster lives here.</summary>
        static void DeepFloors()
        {
            // Wards: a ward, a specimen hall and a store round a loop of corridors.
            foreach (var r in new[] { 10.3f, 12.6f }) Put("Cot", 2, 8.72f, r, 0);
            Put("LabBench", 2, 11.6f, 11.8f, 0); Put("Locker", 2, 14.24f, 12.7f, 90); Put("Locker", 2, 14.24f, 13.05f, 90); Put("Tank", 2, 9f, 13.1f, 0); Put("Chair", 2, 12.6f, 12.6f, 40); Put("Locker", 2, 13.4f, 9.76f, 0);
            foreach (var c in new[] { 17.4f, 19.2f, 24f, 25.6f }) foreach (var r in new[] { 10f, 12.9f }) Put("Tank", 2, c, r, c * 40);
            foreach (var c in new[] { 18.6f, 24.4f }) Slab("Pillar", 2, c, 11.6f, 2.2f, new Vector3(.55f, 4.4f, .55f), "Concrete");
            Put("Desk", 2, 19.6f, 13.05f, 180); Put("Monitor", 2, 19.5f, 13.05f, 0, .78f); Put("Rubble", 2, 23f, 11.8f, 60, 0, false);
            Put("Shelf", 2, 29f, 12.7f, 90); Put("Shelf", 2, 32.6f, 10.8f, 90); Put("Crate", 2, 33f, 13.05f, 8); Put("Crate", 2, 33f, 13.05f, 30, .8f); Put("Crate", 2, 28f, 10f, 12); Put("Barrel", 2, 28.1f, 13.1f, 0); Put("Locker", 2, 32f, 9.76f, 0);
            foreach (var c in new[] { 10f, 15.4f, 24.2f, 24.55f, 28.4f }) Put("Locker", 2, c, 6.76f, 0);
            Put("Crate", 2, 16.9f, 8.1f, 6); Put("Crate", 2, 24.6f, 8.1f, 20); Put("Barrel", 2, 33.1f, 8.1f, 0); Put("Barrel", 2, 9f, 8.1f, 40); Put("Rubble", 2, 29f, 7.4f, 30, 0, false); Put("Rubble", 2, 14f, 7.6f, 110, 0, false);
            Put("Locker", 2, 24f, 14.76f, 0); Put("Locker", 2, 28.4f, 14.76f, 0); Put("Crate", 2, 33f, 16.1f, 9); Put("Crate", 2, 26f, 16.12f, 4); Put("Barrel", 2, 10f, 16.1f, 0); Put("Barrel", 2, 17f, 14.95f, 50); Put("Crate", 2, 14.4f, 16.1f, 14);
            // Nest: low tiled rooms round a hatchery, and a flooded cavern behind.
            foreach (var c in new[] { 15f, 16.2f, 25f }) Put("Locker", 3, c, 6.76f, 0);
            Put("Crate", 3, 12.1f, 8.1f, 6); Put("Crate", 3, 28f, 8.1f, 15); Put("Barrel", 3, 33.1f, 8.1f, 0); Put("Rubble", 3, 17.6f, 7.6f, 20, 0, false); Put("Rubble", 3, 23.4f, 7.5f, 80, 0, false);
            Put("Tank", 3, 10.1f, 13.05f, 0); Put("Tank", 3, 15f, 13f, 60); Put("LabBench", 3, 12.6f, 11.9f, 0); Put("Locker", 3, 14.6f, 9.76f, 0); Put("Cot", 3, 9.72f, 10.8f, 0);
            foreach (var c in new[] { 18.3f, 21.7f }) Slab("Pillar", 3, c, 11.7f, 2.2f, new Vector3(.55f, 4.4f, .55f), "Concrete");
            foreach (var (c, r) in new[] { (17.1f, 13.05f), (22.9f, 13.05f), (17.1f, 10f), (22.9f, 10f) }) Put("Tank", 3, c, r, c * 30);
            Put("LabBench", 3, 28f, 11.9f, 0); Put("Tank", 3, 31f, 10.1f, 20); Put("Tank", 3, 31f, 13f, 80); Put("Locker", 3, 29.4f, 9.76f, 0); Put("Crate", 3, 25.2f, 13f, 10);
            foreach (var c in new[] { 15f, 25.4f }) Slab("Pillar", 3, c, 16f, 1.3f, new Vector3(.6f, 3.2f, .6f), "Concrete");
            Put("Barrel", 3, 10.1f, 17f, 0); Put("Barrel", 3, 31f, 15f, 30); Put("Crate", 3, 18f, 17.1f, 14); Put("Crate", 3, 23.2f, 17.1f, 40); Put("Crate", 3, 30.8f, 17.1f, 8);

            foreach (var level in new[] { 2, 3 })
            {
                Run(level, level == 2 ? 9f : 12f, 33f, 8.28f, 2.8f);
                foreach (var c in new[] { 14f, 17f, 23f, 28f }) foreach (var r in new[] { 7f, 8f }) if (FacilityPlan.At(level, (int)c, (int)r) == 'H') Put("Beam", level, c, r, 90, 3.2f);
                for (var c = 9; c <= 33; c++) if (FacilityPlan.At(level, c, 7) == 'H') Put("CableTray", level, c, 7.12f, 0, 2.90f, false);
                foreach (var (c, r) in new[] { (13f, 7.6f), (22f, 11.4f), (27.6f, 11.4f), (12f, 10.6f), (25.4f, 7.8f) }) { Put("Papers", level, c, r, c * 53, .003f, false); Put("Shards", level, c + .5f, r + .3f, c * 71, .002f, false); }
                foreach (var c in new[] { 16f, 22.6f }) Put("Drain", level, c, 7.5f, 0, .002f, false);
            }
            foreach (var (c, r) in new[] { (12f, 6.51f), (22.8f, 6.51f), (29.6f, 6.51f) }) Put("Wreath", 2, c, r, 180, 1.75f, false);
            foreach (var (words, level, c, r) in new[] { ("WARD", 2, 11.85f, 8.49f), ("SPECIMENS", 2, 22.85f, 8.49f), ("COLD STORE 2", 2, 30.85f, 8.49f), ("HATCHERY", 3, 20.85f, 8.49f), ("LAB 3", 3, 13.85f, 8.49f), ("LAB 4", 3, 27.85f, 8.49f) }) Sign(words, level, c, r, 0f, 1.8f, Vector3.one, 1.35f);
            foreach (var (words, level) in new[] { ("LIFT\n1  MAIN FLOOR", 0), ("LIFT\n2  WARDS", 2), ("LIFT\n3  THE NEST", 3) }) foreach (var column in FacilityPlan.LiftCols) Sign(words, level, column + (level > 0 ? column == 32 ? 1.1f : 1.25f : column == 20 ? -.95f : 1), 6.51f, 180f, 1.95f, new Vector3(1, 1.5f, 1), 1.3f);
        }

        /// <summary>A decoration with a slim solid middle, so that branches do not feel like walls.</summary>
        static void Stand(string part, float c, float r, float yaw, float width)
        {
            var o = Put(part, 0, c, r, yaw, 0, false);
            var box = o.AddComponent<BoxCollider>();
            var tall = parts[part].bounds.size.y;
            box.center = Vector3.up * tall / 2;
            box.size = new Vector3(width, tall, width);
        }

        static void Lights(float c, float r, float yaw, float up = 2.35f) => Put("FairyLights", 0, c, r, yaw, up, false);

        /// <summary>The big bright hall that players arrive in, and the room for the shop.</summary>
        static void LobbyHall()
        {
            foreach (var r in new[] { -5f, -3f, -1f }) for (var c = 1; c <= 9; c++) Put("Beam", 0, c, r, 0, 4.2f);
            foreach (var (c, r) in new[] { (5f, -3.6f), (5f, -1.4f) }) Slab("Pillar", 0, c, r, 2.1f, new Vector3(.5f, 4.2f, .5f), "Concrete");
            // Things to climb and mess about on while waiting for friends.
            Put("Crate", 0, 8.9f, -.9f, 8); Put("Crate", 0, 8.45f, -.85f, -6); Put("Crate", 0, 8.9f, -.9f, 30, .8f);
            Slab("Platform", 0, 1.3f, -3f, .45f, new Vector3(1.5f, .9f, 4f), "Wood"); Slab("Platform", 0, .95f, -3f, 1.25f, new Vector3(.8f, .7f, 2.4f), "Wood");
            Put("Desk", 0, 7.2f, -2.6f, 0); Put("Chair", 0, 7.3f, -2.1f, 200); Put("Chair", 0, 7f, -3.1f, 20);
            Put("Shelf", 0, 8.4f, -6.22f, 0); Put("Locker", 0, 9.24f, -5.2f, 90); Put("Locker", 0, 9.24f, -4.86f, 90);
            Stand("XmasTree", 7f, -5f, 0, .7f); Put("Presents", 0, 6.35f, -4.8f, 180, 0, false); Put("Presents", 0, 7.6f, -4.7f, 150, 0, false);
            Stand("Snowman", 2.2f, -5.4f, 200, .6f);
            foreach (var c in new[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f }) Lights(c, -6.495f, 180, 3.1f);
            foreach (var r in new[] { -6f, -5f, -4f, -3f, -2f, -1f }) Lights(.505f, r, 90, 3.1f);
            foreach (var c in new[] { 6f, 7f, 8f, 9f }) Lights(c, -.505f, 0, 3.1f);
            foreach (var c in new[] { 1f, 2f, 3f, 4f, 5f }) Lights(c, 5.495f, 0, 3.1f);
            Put("Wreath", 0, 3f, 5.49f, 0, 2.85f, false); Put("Wreath", 0, 9.49f, -3.5f, 270, 3.55f, false);
            Stand("CandyCane", 2.2f, 5.2f, 180, .12f); Stand("CandyCane", 3.72f, 5.05f, 0, .12f);
            Sign("HAT SHOP", 0, 9.49f, -4.95f, 270, 1.9f, new Vector3(1.2f, 1.2f, 1), 1.6f);
            Sign("BE THE MONSTER", 0, 4f, -6.49f, 180, 1.80f, new Vector3(2f, 1.8f, 1), 2.6f);
            Sign("<b>MONSTER MODE</b>\nPick a map, then press the red button.\nYou hunt the other apes. They get 12 seconds to hide.\nYou see their noise as red glows.\nGrab every ape in 3 minutes to win.", 0, 2.6f, -6.49f, 180, 1.45f, new Vector3(1.6f, 3.2f, 1), .95f);
            // The shop.
            for (var c = 11; c <= 22; c++) { Lights(c, -6.495f, 180, 3.3f); Lights(c, -.505f, 0, 3.3f); }
            foreach (var r in new[] { -6f, -5f, -4f, -3f, -2f, -1f }) Lights(22.495f, r, 270, 3.3f);
            foreach (var r in new[] { -5f, -2f }) for (var c = 11; c <= 22; c++) Put("Beam", 0, c, r, 0, 4.2f);
            foreach (var c in new[] { 13.2f, 19.8f }) Slab("Pillar", 0, c, -1.7f, 2.1f, new Vector3(.5f, 4.2f, .5f), "White");
            foreach (var (r, wide) in new[] { (-5.45f, 1.7f), (-3.3f, 1.9f) }) Slab("Rug", 0, 16.55f, r, .006f, new Vector3(18.5f, .012f, wide), "Red");
            // A till by the way in, stock along the south wall, and boxes to climb.
            Put("Desk", 0, 11.6f, -.95f, 0); Put("Monitor", 0, 11.6f, -.95f, 0, .78f); Put("Chair", 0, 12.3f, -1.1f, 160);
            foreach (var c in new[] { 14.6f, 16f, 17.4f }) Put("Shelf", 0, c, -.78f, 180);
            Slab("Platform", 0, 21.6f, -.98f, .45f, new Vector3(2.4f, .9f, 1.7f), "Wood"); Put("Crate", 0, 21.9f, -.9f, 12, .9f);
            Stand("XmasTree", 11.2f, -5.8f, 40, .7f); Stand("XmasTree", 22f, -5.8f, 10, .7f); Stand("Snowman", 18.6f, -1.05f, 180, .6f);
            foreach (var (c, r, y) in new[] { (11.9f, -5.7f, 0f), (21.2f, -5.7f, 40f), (19.3f, -.95f, 180f), (12.6f, -6.05f, 25f) }) Put("Presents", 0, c, r, y, 0, false);
            Stand("CandyCane", 10.7f, -4.42f, 0, .12f); Stand("CandyCane", 10.7f, -2.58f, 0, .12f);
            Put("Wreath", 0, 22.49f, -3.6f, 270, 2.4f, false);
            // The fitting room. Everything by the glass sits exactly on the line, so that both sides match.
            Slab("Lintel", 0, 23f, -2f, 3.3f, new Vector3(2, 1.8f, 2), "ConcreteLobbyWall");
            Sign("FITTING ROOM", 0, 22.49f, -2f, 270, 2.72f, new Vector3(1.4f, 1.2f, 1), 1.5f);
            Slab("MirrorTop", 0, 25f, -3.5f, 3.4f, new Vector3(6, 1.6f, .12f), "Dark");
            foreach (var up in new[] { .04f, 2.58f }) Slab("MirrorFrame", 0, 25f, -3.5f, up, new Vector3(6, .08f, .16f), "Yellow");
            foreach (var c in new[] { 23.52f, 26.48f }) Slab("MirrorFrame", 0, c, -3.5f, 1.3f, new Vector3(.08f, 2.6f, .16f), "Yellow");
        }

        /// <summary>Monster map 1: rows of containers to run between and climb over.</summary>
        static void FreightYard()
        {
            const float y = FacilityPlan.BaseRows;
            foreach (var (c, r, along) in new[] { (3.4f, 2f, true), (8.6f, 1.6f, true), (5.8f, 4.4f, false), (10.6f, 4.8f, false), (2.6f, 6.2f, false), (8f, 6.6f, true), (4.8f, 9.4f, true), (10f, 9.2f, false) })
                Slab("Container", 0, c, y + r, 1.1f, along ? new Vector3(4.8f, 2.2f, 2.1f) : new Vector3(2.1f, 2.2f, 4.8f), c > 6 ? "Rust" : "Metal");
            Slab("Container", 0, 8.6f, y + 1.6f, 3.2f, new Vector3(4.2f, 2f, 1.9f), "Metal"); Slab("Container", 0, 4.8f, y + 9.4f, 3.2f, new Vector3(4.4f, 2f, 1.9f), "Rust");
            foreach (var (c, r) in new[] { (6f, 7.9f), (12f, 7.4f), (1f, 4f), (7.2f, 10.9f), (12f, 1f), (4.4f, 4.2f), (8.2f, 3.6f) }) { Put("Crate", 0, c, y + r, c * 30); if (r > 4) Put("Crate", 0, c + .02f, y + r, c * 50, .8f); }
            foreach (var (c, r) in new[] { (1f, .2f), (12.1f, 11f), (6.6f, .1f), (1f, 9f) }) Put("Barrel", 0, c, y + r, c * 70);
            Put("Locker", 0, 5.2f, y - .24f, 0); Put("Locker", 0, 12.24f, y + 9f, 90); Put("Locker", 0, 2f, y + 11.24f, 180);
            Stand("XmasTree", 7.1f, y + 5.2f, 0, .6f); Put("Presents", 0, 6.9f, y + 5.8f, 180, 0, false);
            for (var c = 1; c <= 12; c++) Lights(c, y - .495f, 180, 3.4f);
        }

        /// <summary>Monster map 2: hospital rooms joined by swinging doors.</summary>
        static void Ward()
        {
            const float y = FacilityPlan.BaseRows;
            foreach (var (c, r) in new[] { (13.72f, .4f), (13.72f, 1.7f), (17f, .1f), (13.72f, 7.4f), (13.72f, 8.8f), (17.1f, 10.7f), (25.28f, .5f), (25.28f, 7.6f), (25.28f, 9.4f) }) Put("Cot", 0, c, y + r, 0);
            foreach (var (c, r, yaw) in new[] { (15.6f, -.24f, 0f), (17.24f, 9.6f, 90f), (23.4f, -.24f, 0f), (23.4f, 11.24f, 180f), (25.24f, 2.1f, 90f), (13.76f, 4.6f, 270f), (25.24f, 5.2f, 90f), (19.1f, -.24f, 0f), (20.9f, 11.24f, 180f) }) Put("Locker", 0, c, y + r, yaw);
            Put("LabBench", 0, 15.4f, y + 10f, 0); Put("Desk", 0, 20f, y + 2f, 0); Put("Monitor", 0, 19.9f, y + 2f, 180, .78f); Put("Desk", 0, 20f, y + 8.4f, 180); Put("Chair", 0, 20.4f, y + 9f, 30);
            Put("Tank", 0, 24f, y + 10.6f, 0); Put("Tank", 0, 19f, y + 11f, 60); Put("Shelf", 0, 23.9f, y + 6.78f, 0); Put("Crate", 0, 17.2f, y + 4f, 10); Put("Crate", 0, 22.6f, y + 5.1f, 30);
            Stand("XmasTree", 20f, y + 4.5f, 0, .6f);
            foreach (var c in new[] { 14f, 16f, 17f, 22f, 23f, 25f }) Lights(c, y + 3.495f, 180);
            Put("Wreath", 0, 18f, y + 3.49f, 180, 1.8f, false); Put("Wreath", 0, 22.2f, y + 5.51f, 0, 1.8f, false);
            foreach (var (c, r) in new[] { (15f, 5f), (21f, 1f), (24f, 8.4f) }) Put("Papers", 0, c, y + r, c * 40, .003f, false);
        }

        /// <summary>Monster map 3: cabins and pines under a black sky. Each cabin has two ways out.</summary>
        static void Village()
        {
            const float y = FacilityPlan.BaseRows;
            foreach (var (c, r) in new[] { (30f, 2.4f), (36f, 3.4f), (30.4f, 8.6f), (36f, 8.8f) })
            {
                // 5 by 4 metres, with the doorways in the middle of the long sides.
                foreach (var s in new[] { -1, 1 })
                {
                    Slab("Cabin", 0, c + s * 1.25f, y + r, 1.15f, new Vector3(.14f, 2.3f, 4f), "Wood");
                    foreach (var e in new[] { -1, 1 }) Slab("Cabin", 0, c + e * .8f, y + r + s * .97f, 1.15f, new Vector3(1.8f, 2.3f, .14f), "Wood");
                    Lights(c, y + r + s * 1.02f, s > 0 ? 180 : 0, 2.25f);
                    Put("Wreath", 0, c + .8f, y + r + s * 1.02f, s > 0 ? 180 : 0, 1.6f, false);
                }
                Slab("Container", 0, c, y + r, 2.42f, new Vector3(5.5f, .22f, 4.6f), "Snow");
                Put("Desk", 0, c - .7f, y + r - .2f, 90); Put("Crate", 0, c + .85f, y + r + .55f, 12);
                Put("Presents", 0, c + .8f, y + r - .6f, 180, 0, false);
            }
            foreach (var (c, r) in new[] { (33f, 1f), (28f, 5.4f), (33.2f, 7.4f), (37.9f, 6.2f), (33f, 10.4f), (28.2f, 10f), (32.4f, 3.8f), (38f, 1.2f), (34f, 5.6f) }) Stand("Pine", c, y + r, c * 50, .5f);
            foreach (var (c, r, a) in new[] { (33.4f, 2.3f, 30f), (28.2f, 6.8f, 120f), (37.8f, 10f, 220f) }) Stand("Snowman", c, y + r, a, .6f);
            foreach (var (c, r) in new[] { (30f, 5.8f), (34.6f, 6.6f), (31.8f, 6.4f), (35.4f, 11f) }) Slab("SnowBank", 0, c, y + r, .3f, new Vector3(2f, .6f, 1f), "Snow");
            Stand("XmasTree", 32f, y + 5.4f, 0, .6f);
        }

        /// <summary>Decorations through the main map. Nobody has taken them down.</summary>
        static void Christmas()
        {
            foreach (var hall in new[] { 7, 23 })
                for (var c = 1; c <= 38; c++)
                    if (FacilityPlan.At(0, c, hall) == 'H' && FacilityPlan.At(0, c, hall - 1) == '#') Lights(c, hall - .495f, 180);
            foreach (var (c, r) in new[] { (5.6f, 6.51f), (17.7f, 6.51f), (29.6f, 6.51f), (3.2f, 22.51f), (12.9f, 22.51f), (20.6f, 22.51f), (28f, 22.51f), (34f, 22.51f), (2f, 15.51f), (18.6f, 15.51f), (28.9f, 15.51f), (35f, 15.51f) }) Put("Wreath", 0, c, r, 180, 1.75f, false);
            Stand("XmasTree", 12f, 9.85f, 20, .6f); Put("Presents", 0, 12.45f, 9.9f, 160, 0, false);
            Stand("XmasTree", 8.4f, 16.5f, 70, .6f); Put("Presents", 0, 8.8f, 16.1f, 200, 0, false);
            Stand("XmasTree", 21.5f, 27f, 10, .6f); Put("Presents", 0, 21.1f, 26.6f, 150, 0, false);
            Stand("Snowman", 30.2f, 10.2f, 160, .6f); Stand("Snowman", 21.8f, 14.05f, 0, .5f);
            foreach (var c in new[] { 12f, 14f, 16f, 18f, 20f, 22f }) Lights(c, 25.505f, 180, 3f);
        }

        static readonly Dictionary<string, Material[]> materialCache = new Dictionary<string, Material[]>();

        public static Mesh MeshOf(string part) => parts[part];
        public static Material MaterialNamed(string name) => mats[name];

        public static Material[] MaterialsOf(string part)
        {
            if (materialCache.TryGetValue(part, out var known) && known.All(m => m != null)) return known;
            foreach (var file in new[] { "Assets/Models/Props.fbx", "Assets/Models/Ape.fbx", "Assets/Models/Hands.fbx", "Assets/Models/Scout.fbx", "Assets/Models/Doors.fbx", "Assets/Models/Festive.fbx" })
            foreach (var r in AssetDatabase.LoadAssetAtPath<GameObject>(file).GetComponentsInChildren<MeshRenderer>())
                materialCache[r.GetComponent<MeshFilter>().sharedMesh.name] = r.sharedMaterials.Select(m => mats[m.name.Split('.', ' ')[0]]).ToArray();
            return materialCache[part];
        }

        static void Furnish()
        {
            for (var level = 0; level < FacilityPlan.Levels; level++)
            for (var row = FacilityPlan.First; row < FacilityPlan.Rows; row++)
            for (var col = 0; col < FacilityPlan.Cols; col++)
            {
                var k = FacilityPlan.At(level, col, row);
                var northSouth = FacilityPlan.At(level, col, row - 1) != '#' && FacilityPlan.At(level, col, row + 1) != '#';
                if (k == 'd' || k == 'B' || k == 'D')
                    foreach (var side in new[] { -.42f, .42f })
                    {
                        var f = Put("DoorFrame", level, northSouth ? col : col + side, northSouth ? row + side : row, northSouth ? 0 : 90, 0, false);
                        f.transform.localScale = new Vector3(.86f, .955f, .5f);
                    }
            }

            // Lobby: a lived-in safe room.
            Put("Desk", 0, 1.4f, 1.2f, 0); Put("Monitor", 0, 1.2f, 1.2f, 180, .78f); Put("Chair", 0, 1.5f, 1.9f, 200);
            Put("Shelf", 0, .78f, -.3f, 270); Put("Locker", 0, 1f, 4.9f, 180); Put("Locker", 0, 1.35f, 4.9f, 180); Put("Crate", 0, 5.1f, 4.9f, 12); Put("Crate", 0, 4.95f, 4.95f, 30, .8f);
            // Labs.
            foreach (var (c0, flip) in new[] { (7f, 1), (14f, -1) })
            {
                Put("LabBench", 0, c0 + 1.2f, 2f, 0); Put("LabBench", 0, c0 + 3.6f, 2f, 180); Put("LabBench", 0, c0 + 1.2f, 4f, 180);
                Put("Tank", 0, c0 + 5f, 1.1f, 0); Put("Tank", 0, c0 + 5f, 4.9f, 70); Put("Tank", 0, c0 + (flip > 0 ? 2.5f : 0f), flip > 0 ? 4.8f : .9f, 140);
                Put("Shelf", 0, c0 + 2.2f, .75f, 0); Put("Chair", 0, c0 + 2f, 2.7f, 40); Put("Monitor", 0, c0 + 3.7f, 2f, 160, .93f);
                Put("Locker", 0, c0 - .25f, 4.9f, 270); Put("Locker", 0, c0 - .25f, 5.22f, 270);
            }
            // Generator room, with things to climb.
            Put("Generator", 0, 23.4f, 2.6f, 0); Put("FuseBox", 0, 25.2f, .68f, 180, 1.35f); Put("Barrel", 0, 21.1f, 5.1f, 0); Put("Barrel", 0, 21.5f, 5.0f, 40);
            Put("Barrel", 0, 26.1f, 5f, 10); Put("Crate", 0, 26f, 1.1f, 20); Put("Crate", 0, 25.95f, 1.15f, 48, .8f); Put("Shelf", 0, 21.6f, .78f, 0);
            OpenSpaces();
            EastWing();
            SouthWing();
            LobbyHall();
            FreightYard();
            Ward();
            Village();
            Christmas();
            DeepFloors();
            // Halls.
            foreach (var (c, r, y) in new[] { (7.4f, 6.85f, 0f), (18.9f, 8.15f, 70f), (24.8f, 8.1f, 5f), (6f, 16.1f, 10f), (19.1f, 15.95f, 8f) }) Put("Crate", 0, c, r, y);
            foreach (var (c, r, y) in new[] { (2.2f, 6.76f, 0f), (9.85f, 6.76f, 0f), (10.2f, 6.76f, 0f), (8.4f, 15.76f, 0f), (25.2f, 15.76f, 0f) }) Put("Locker", 0, c, r, y);
            foreach (var (c, r) in new[] { (3.9f, 8.1f), (16.6f, 7.2f), (23.4f, 7.9f), (10f, 17f), (20f, 17f) }) Put("Rubble", 0, c, r, c * 40, 0, false);
            foreach (var (c, r) in new[] { (6.1f, 8.2f), (1f, 17.1f), (26f, 7f) }) Put("Barrel", 0, c, r, c * 70);
            // Storage.
            foreach (var c0 in new[] { 20f })
            {
                var wide = c0 > 15 ? 6.2f : 4.1f;
                Put("Shelf", 0, c0 + .9f, 11.9f, 90); Put("Shelf", 0, c0 + .9f, 12.95f, 90); Put("Shelf", 0, c0 + wide - .9f, 12.2f, 90); Put("Shelf", 0, c0 + wide - .9f, 13.2f, 90);
                Put("Crate", 0, c0 + .1f, 14f, 8); Put("Crate", 0, c0 + .1f, 13.95f, 35, .8f); Put("Crate", 0, c0 + .5f, 14f, -6); Put("Locker", 0, c0 + wide - .1f, 9.8f, 0);
            }
            // Flooded tunnels: half-sunk barrels, pipes and dry ledges to climb along.
            foreach (var (c, r, y) in new[] { (1.1f, 12.2f, 0f), (7.9f, 13.1f, 30f), (3.4f, 14.1f, 60f), (6.1f, 10f, 15f) }) Put("Barrel", 0, c, r, y);
            Put("Crate", 0, 1.1f, 14f, 14); Put("Crate", 0, 8f, 10f, 40); Put("Crate", 0, 3.2f, 10f, 5);
            // Lower level.
            foreach (var c0 in new[] { 1f, 20f })
            {
                Put("Tank", 1, c0 + .3f, 19f, 0); Put("Tank", 1, c0 + .3f, 21.8f, 60); Put("LabBench", 1, c0 + 3f, 20.2f, 0); Put("LabBench", 1, c0 + 3f, 21.4f, 180); Put("Tank", 1, c0 + 5.9f, 21.8f, 20);
                Put("Locker", 1, c0 + 5.9f, 18.76f, 0); Put("Chair", 1, c0 + 4.6f, 21f, 80); Put("Rubble", 1, c0 + 5f, 19.4f, 0, 0, false);
            }
            foreach (var (c, r) in new[] { (9.3f, 19.1f), (9.3f, 22f), (18f, 22f) }) Put("Tank", 1, c, r, c * 30);
            Put("Desk", 1, 12.2f, 21.6f, 180); Put("Monitor", 1, 12.1f, 21.6f, 0, .78f); Put("Crate", 1, 16.8f, 21.9f, 20); Put("Crate", 1, 14.9f, 19f, 5);
            foreach (var (c, y) in new[] { (7f, 0f), (18.4f, 4f), (22.4f, -5f) }) Put("Crate", 1, c, 16.76f, y);

            // Pipes along the ceilings, low enough to swing from.
            Run(0, 1f, 26f, 6.72f, 2.72f); Run(0, 1f, 26f, 8.28f, 2.86f); Run(0, 1f, 15f, 15.72f, 2.75f); Run(0, 1f, 26f, 17.28f, 2.8f); Run(1, 1f, 26f, 17.28f, 2.5f); Run(0, 1f, 8f, 9.72f, 2.6f); Run(0, 1f, 8f, 14.28f, 2.6f);
            Run(0, 28f, 38f, 6.72f, 2.72f); Run(0, 28f, 38f, 8.28f, 2.86f); Run(0, 28f, 38f, 15.72f, 2.75f); Run(0, 1f, 38f, 22.72f, 2.72f); Run(0, 1f, 38f, 24.28f, 2.86f); Run(0, 1f, 10f, 25.72f, 2.6f); Run(0, 1f, 10f, 30.28f, 2.6f);
            foreach (var (c, r) in new[] { (5f, 6.70f), (17.6f, 6.70f), (6f, 15.70f) }) Put("Valve", 0, c, r - .1f, 0, 1.5f, false);

            // Rungs up both shafts.
            foreach (var c in new[] { 3, 24 })
                for (var i = 0; i < 11; i++)
                {
                    var rung = Put("Pipe", 1, c - .36f, 16.62f, 90, .5f + i * .47f, true, new Vector3(90, 0, 0));
                    rung.name = "Rung";
                    rung.transform.localScale = new Vector3(.4f, .4f, .72f);
                }
            foreach (var (c, r) in new[] { (13f, 3f), (27f, 3f), (8f, 9f), (23f, 9f) })
            {
                var acrossX = r == 3f;
                var g = Put("VentGrate", 0, acrossX ? c - .62f : c + .55f, acrossX ? r + .4f : r - .62f, acrossX ? 60 : 24, .5f, false);
                g.name = "OpenVentGrate";
            }
        }

        /// <summary>Structure, wiring, signs and mess that make the rooms look used. The yaw here is 0 for facing north.</summary>
        static void Dress()
        {
            // Pillars, clear of every door, with beams across the ceiling between them.
            foreach (var (row, yaw, cols) in new[]
            {
                (6.55f, 180f, new[] { 4.5f, 6.5f, 22f }), (8.45f, 0f, new[] { 3.5f, 6.5f, 20.5f, 22f }),
                (15.55f, 180f, new[] { 5.4f, 20.5f }), (17.45f, 0f, new[] { 6.4f, 18.5f }),
                (6.55f, 180f, new[] { 29.1f, 37.7f }), (8.45f, 0f, new[] { 29.5f, 35.6f }), (15.55f, 180f, new[] { 29.5f, 36.5f }), (17.45f, 0f, new[] { 31.6f, 34.6f }),
                (22.55f, 180f, new[] { 3.5f, 12.1f, 19.5f, 27.6f }), (24.45f, 0f, new[] { 2.5f, 12.8f, 22.4f, 29.5f, 36.8f })
            }) foreach (var c in cols) Put("Column", 0, c, row, yaw);
            foreach (var c in new[] { 1.6f, 3.5f, 6.5f, 8.4f, 16.5f, 18.5f, 20.4f, 22.6f, 25.4f })
                foreach (var r in new[] { 7f, 8f }) Put("Beam", 0, c, r, 90, 3.2f);
            foreach (var c in new[] { 1.6f, 5.4f, 19.4f, 20.8f, 25.4f })
                foreach (var r in new[] { 16f, 17f }) Put("Beam", 0, c, r, 90, 3.2f);
            foreach (var c in new[] { 1.5f, 5f, 8f, 12f, 15.4f, 19f, 22.5f, 26f }) Put("Beam", 1, c, 17f, 90, 2.9f);
            foreach (var c in new[] { 12f, 15.4f }) Put("Beam", 1, c, 16f, 90, 2.9f);
            foreach (var r in new[] { 2f, 4f }) for (var c = 1; c <= 5; c++) Put("Beam", 0, c, r, 0, 4.2f);
            foreach (var r in new[] { 8f, 10f, 12f, 14f }) for (var c = 10; c <= 14; c++) Put("Beam", 0, c, r, 0, 5.2f);
            foreach (var r in new[] { 16.4f, 18.4f, 20.4f }) for (var c = 8; c <= 15; c++) Put("Beam", 0, c, r, 0, 5.2f);

            foreach (var r in new[] { 11f, 13f }) for (var c = 29; c <= 38; c++) Put("Beam", 0, c, r, 0, 5.2f);
            foreach (var r in new[] { 27f, 29f }) for (var c = 12; c <= 22; c++) Put("Beam", 0, c, r, 0, 5.2f);
            foreach (var c in new[] { 29f, 32f, 36f, 38f }) foreach (var r in new[] { 7f, 8f, 16f, 17f }) Put("Beam", 0, c, r, 90, 3.2f);
            foreach (var c in new[] { 2f, 6f, 11f, 15f, 19f, 24f, 29f, 32f, 36f }) foreach (var r in new[] { 23f, 24f }) Put("Beam", 0, c, r, 90, 3.2f);

            // Wiring overhead.
            for (var c = 1; c <= 38; c++) if (FacilityPlan.At(0, c, 23) == 'H') Put("CableTray", 0, c, 23.12f, 0, 2.90f, false);
            for (var c = 1; c <= 38; c++) if (FacilityPlan.At(0, c, 7) == 'H') Put("CableTray", 0, c, 7.12f, 0, 2.90f, false);
            for (var c = 2; c <= 6; c++) Put("CableTray", 0, c, 16.15f, 0, 2.90f, false);
            foreach (var c in new[] { 3f, 6f, 7f, 8f, 18f, 19f, 21f, 22f }) Put("CableTray", 1, c, 16.72f, 0, 2.60f, false);
            foreach (var (level, c, r, yaw) in new[]
            {
                (0, 7.6f, 6.57f, 180f), (0, 18.6f, 6.57f, 180f), (0, 7.1f, 8.43f, 0f), (0, 23.4f, .57f, 180f), (0, 8.8f, 5.43f, 0f), (0, 12f, 15.57f, 180f), (0, 7.2f, 17.43f, 0f), (0, 21.6f, 18.57f, 180f), (1, 11f, 18.57f, 180f), (1, 17f, 22.43f, 0f), (0, 32.2f, .57f, 180f), (0, 32.1f, 9.57f, 180f), (0, 28.5f, 15.57f, 180f), (0, 8.4f, 22.57f, 180f), (0, 16.4f, 22.57f, 180f), (0, 22.6f, 22.57f, 180f), (0, 21.6f, 25.57f, 180f), (0, 36.8f, 25.57f, 180f)
            }) Put("WallBox", level, c, r, yaw, 1.45f, false);

            // Air units hanging from the ceilings.
            foreach (var (level, c, r, yaw) in new[] { (0, 10f, 4.4f, 180f), (0, 17f, 4.4f, 180f), (0, 23f, 14f, 180f), (0, 4f, 21f, 180f), (0, 31f, 21f, 180f), (0, 25.6f, 30f, 180f), (0, 35f, 30f, 180f), (0, 31.6f, 4.4f, 180f), (1, 4f, 21.2f, 180f), (1, 13.5f, 19.2f, 0f), (1, 23f, 21.2f, 180f) })
                Put("AirUnit", level, c, r, yaw, level == 0 ? 2.58f : 2.98f);

            // The lobby: a bed, a plan on the wall, and an extinguisher by the door.
            Put("Cot", 0, .72f, 3.1f, 0); Put("Whiteboard", 0, .53f, 1.4f, 90, 1.75f, false); Put("Extinguisher", 0, 3.63f, 5.44f, 0, .8f, false); Put("Papers", 0, 2.6f, 1.5f, 20, .003f, false);
            foreach (var (level, c, r, yaw) in new[] { (0, 11.6f, .53f, 180f), (0, 17.2f, .53f, 180f), (1, 17.7f, 18.53f, 180f), (0, 37.5f, 18.53f, 180f), (0, 37.4f, 25.53f, 180f) }) Put("Whiteboard", level, c, r, yaw, 1.6f, false);
            foreach (var (level, c, r, yaw) in new[] { (0, 15.2f, 6.55f, 180f), (0, 22.2f, 5.44f, 0f), (0, 9.1f, 15.56f, 180f), (1, 8f, 16.56f, 180f), (0, 31.8f, 5.44f, 0f), (0, 25f, 22.56f, 180f), (0, 13.1f, 25.56f, 180f) }) Put("Extinguisher", level, c, r, yaw, .8f, false);

            // Mess.
            foreach (var (level, c, r) in new[] { (0, 9.4f, 3.1f), (0, 16.1f, 3.0f), (0, 7.8f, 7.8f), (0, 18.2f, 7.4f), (0, 12.2f, 11.6f), (0, 22.8f, 12.4f), (0, 4.8f, 16.7f), (0, 19.4f, 20.2f), (0, 3.9f, 20.2f), (0, 12.4f, 18.9f), (1, 12.9f, 20.8f), (1, 4.2f, 20.8f), (0, 29.4f, 2.6f), (0, 30.4f, 20.4f), (0, 31.2f, 19.6f), (0, 36.6f, 13.6f), (0, 20f, 23.6f), (0, 16.2f, 26.6f), (0, 34f, 27.4f) }) Put("Papers", level, c, r, c * 53, .003f, false);
            foreach (var (level, c, r) in new[] { (0, 11.3f, 1.6f), (0, 18.4f, 4.3f), (0, 14.9f, 1.6f), (0, 10.4f, 7.5f), (0, 16.4f, 16.9f), (1, 1.9f, 19.6f), (1, 9.9f, 21.4f), (1, 20.9f, 21.3f), (1, 17.4f, 21.2f), (0, 31.6f, 4.2f), (0, 35.2f, 19.4f), (0, 30.8f, 10.6f), (0, 14f, 23.6f), (0, 20.6f, 28f), (0, 33.6f, 28.2f) }) Put("Shards", level, c, r, c * 71, .002f, false);
            foreach (var (level, c, r) in new[] { (0, 5.6f, 7.5f), (0, 13.2f, 7.6f), (0, 20.3f, 7.5f), (0, 8f, 16.5f), (0, 21f, 16.6f), (0, 9.6f, 2.9f), (0, 16.9f, 3.1f), (1, 10f, 17f), (1, 18f, 17f), (1, 4.2f, 21.4f), (1, 13f, 20f), (0, 31f, 7.5f), (0, 30f, 16.5f), (0, 4f, 23.5f), (0, 22f, 23.5f), (0, 27f, 28f), (0, 35.4f, 27.9f) }) Put("Drain", level, c, r, 0, .002f, false);

            foreach (var (words, level, c, r, yaw) in new[]
            {
                ("LOBBY", 0, 3.85f, 6.51f, 180f), ("LAB 1", 0, 11.85f, 6.51f, 180f), ("LAB 2", 0, 16.85f, 6.51f, 180f), ("GENERATOR", 0, 23.85f, 6.51f, 180f),
                ("TUNNELS", 0, 2.85f, 8.49f, 0f), ("ATRIUM", 0, 8.49f, 7f, 270f), ("ATRIUM", 0, 15.51f, 8f, 90f), ("CARGO BAY", 0, 11.6f, 14.49f, 0f), ("QUARTERS", 0, 5.85f, 17.49f, 0f), ("WORKSHOP", 0, 20.85f, 17.49f, 0f), ("QUARTERS", 0, 7.51f, 19.2f, 90f), ("WORKSHOP", 0, 15.49f, 19.2f, 270f), ("LOWER LEVEL", 0, 18.1f, 8.49f, 0f), ("STORAGE 2", 0, 25.85f, 8.49f, 0f),
                ("TUNNELS", 0, 4.85f, 15.51f, 180f), ("ATRIUM", 0, 11.6f, 15.51f, 180f), ("STORAGE 2", 0, 23.85f, 15.51f, 180f), ("ESCAPE LIFT", 1, 10.9f, 17.49f, 0f),
                ("EAST WING", 0, 26.49f, 7f, 270f), ("EAST WING", 0, 26.49f, 17f, 270f), ("CONTROL ROOM", 0, 30.85f, 6.51f, 180f), ("SUPPLIES", 0, 36.85f, 6.51f, 180f), ("REACTOR", 0, 31.85f, 8.49f, 0f), ("REACTOR", 0, 36.2f, 8.49f, 0f),
                ("REACTOR", 0, 32.85f, 15.51f, 180f), ("ARCHIVE", 0, 30.85f, 17.49f, 0f), ("CLINIC", 0, 36.85f, 17.49f, 0f),
                ("QUARTERS", 0, 5.85f, 22.51f, 180f), ("CARGO BAY", 0, 13.85f, 22.51f, 180f), ("WORKSHOP", 0, 21.85f, 22.51f, 180f), ("ARCHIVE", 0, 30.85f, 22.51f, 180f), ("CLINIC", 0, 36.85f, 22.51f, 180f),
                ("PUMP HALL", 0, 4.85f, 24.49f, 0f), ("CANTEEN", 0, 14.85f, 24.49f, 0f), ("CANTEEN", 0, 20.85f, 24.49f, 0f), ("COLD STORE", 0, 27.85f, 24.49f, 0f), ("MORGUE", 0, 35.85f, 24.49f, 0f),
                ("SOUTH HALL", 0, 11.85f, 21.49f, 0f), ("SOUTH HALL", 0, 19.85f, 21.49f, 0f)
            })
            {
                Sign(words, level, c, r, yaw, 1.80f, Vector3.one, 1.35f);
            }

            // What a new player needs to know, on the wall they face when they press the start button.
            Sign("PRESS TO BEGIN", 0, 5.475f, 2f, 270, 1.50f, new Vector3(.8f, .7f, 1), .8f);
            Sign("<b>HOW TO SURVIVE</b>\nIt is almost blind. It hunts by sound.\nSlap softly. Whisper.\nIf the lights fail, hide in a locker and keep quiet.\nThrow bottles to draw it away.\nIt cannot fit in the vents.\n\n3 fuses  >  generator lever  >  keycard  >  lift", 0, 5.475f, 3.95f, 270, 1.35f, new Vector3(1.6f, 4f, 1), .95f);
        }

        /// <summary>A metal plate with words on it. The words use the plate's size without being stretched by it.</summary>
        static void Sign(string words, int level, float c, float r, float yaw, float up, Vector3 size, float largest)
        {
            {
                var plate = Put("SignPlate", level, c, r, yaw, up, false);
                plate.transform.localScale = size;
                var t = new GameObject("SignText").AddComponent<TMPro.TextMeshPro>();
                t.transform.SetParent(root);
                t.transform.position = plate.transform.position + plate.transform.forward * .020f;
                t.transform.rotation = Quaternion.Euler(0, yaw + 180, 0);
                t.rectTransform.sizeDelta = new Vector2(.90f * size.x, .24f * size.y);
                t.enableAutoSizing = true;
                t.fontSizeMin = .3f;
                t.fontSizeMax = largest;
                t.enableWordWrapping = false;
                t.alignment = TMPro.TextAlignmentOptions.Center;
                t.color = new Color(.50f, .47f, .36f);
                t.text = words;
            }
        }

        /// <summary>
        /// Joins everything that never moves into one mesh per material and 8 m block. The original objects
        /// stay behind for touching and for their positions. This is what keeps the detail affordable on a headset.
        /// </summary>
        static void Merge()
        {
            var groups = new Dictionary<string, List<CombineInstance>>();
            var materials = new Dictionary<string, Material>();
            foreach (var o in placed)
            {
                var filter = o.GetComponent<MeshFilter>();
                var renderer = o.GetComponent<MeshRenderer>();
                var at = o.transform.position;
                var block = FacilityPlan.Cell * Chunk;
                var key = FacilityPlan.LevelAt(at.y) + "_" + Mathf.FloorToInt(at.x / block) + "_" + Mathf.FloorToInt(-at.z / block);
                if (FacilityPlan.ArenaAt(at) >= 0) key += "_map" + FacilityPlan.ArenaAt(at);
                for (var i = 0; i < filter.sharedMesh.subMeshCount; i++)
                {
                    var m = renderer.sharedMaterials[i];
                    var full = "Props_" + m.name + "_" + key;
                    if (!groups.TryGetValue(full, out var list)) groups[full] = list = new List<CombineInstance>();
                    materials[full] = m;
                    list.Add(new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = i, transform = o.transform.localToWorldMatrix });
                }
                Object.DestroyImmediate(renderer);
                Object.DestroyImmediate(filter);
            }
            foreach (var g in groups.OrderBy(g => g.Key))
            {
                var size = g.Value.Sum(k => k.mesh.vertexCount);
                var mesh = new Mesh { name = g.Key, indexFormat = size < 65000 ? IndexFormat.UInt16 : IndexFormat.UInt32 };
                mesh.CombineMeshes(g.Value.ToArray(), true, true);
                mesh.Optimize();
                AssetDatabase.AddObjectToAsset(mesh, MeshPath);
                var o = new GameObject(g.Key, typeof(MeshFilter), typeof(MeshRenderer));
                o.transform.SetParent(root);
                o.GetComponent<MeshFilter>().sharedMesh = mesh;
                var look = o.GetComponent<MeshRenderer>();
                look.sharedMaterial = materials[g.Key];
                // Tiny bulbs and paper cast no shadow worth drawing them twice for.
                if (new[] { "GlowRed", "GlowGreen", "PropLamp", "PropPaper", "PropGreen" }.Contains(materials[g.Key].name)) look.shadowCastingMode = ShadowCastingMode.Off;
                // Props throw stored shadows on the walls and floor, but are lit live themselves.
                look.lightProbeUsage = LightProbeUsage.Off;
                GameObjectUtility.SetStaticEditorFlags(o, StaticEditorFlags.OccludeeStatic);
            }
        }

        static void Run(int level, float from, float to, float row, float up)
        {
            for (var c = from; c < to; c += 1f)
            {
                var kind = FacilityPlan.At(level, Mathf.RoundToInt(c), Mathf.RoundToInt(row));
                if (kind == '#' || kind == 'O') continue;
                var o = Put("Pipe", level, c - .5f, row, 90, up, true, new Vector3(0, 0, 0));
                o.transform.rotation = Quaternion.FromToRotation(Vector3.up, Vector3.right);
                if (kind == 'F') o.transform.position += Vector3.up * .45f;
            }
        }

        static void Lamps()
        {
            var warm = new Color(1f, .74f, .46f);
            var white = new Color(1f, .90f, .76f);
            var cold = new Color(.62f, .82f, 1f);
            var sick = new Color(.62f, .9f, .62f);
            var red = new Color(1f, .16f, .09f);
            foreach (var (level, c, r, colour, power) in new[]
            {
                (0, 2f, 2f, white, 28f), (0, 4f, 4f, white, 28f), (0, 2.6f, -3.8f, white, 62f), (0, 7.2f, -3.8f, white, 62f), (0, 13.6f, -3.5f, white, 56f), (0, 19.6f, -3.5f, white, 56f),
                (0, 3.2f, 35.8f, warm, 32f), (0, 9.2f, 35.2f, cold, 34f), (0, 4f, 40.4f, sick, 32f), (0, 9f, 41f, warm, 34f),
                (0, 15.5f, 33f, cold, 7f), (0, 20f, 33f, sick, 7f), (0, 24f, 33f, red, 7f), (0, 16.5f, 36.5f, cold, 7f), (0, 23f, 36.5f, sick, 7f), (0, 15.5f, 41f, sick, 7f), (0, 20f, 41f, cold, 7f), (0, 24f, 41f, cold, 7f),
                (0, 30f, 34.4f, warm, 9f), (0, 36f, 35.4f, warm, 9f), (0, 30.4f, 40.6f, warm, 9f), (0, 36f, 40.8f, warm, 9f), (0, 33f, 37.6f, cold, 30f), (0, 8.5f, 3f, cold, 8f), (0, 18f, 2f, cold, 7f), (0, 23.5f, 3.6f, red, 10f), (0, 3f, 7.5f, warm, 8f), (0, 7f, 7.5f, cold, 6f), (0, 12f, 8.2f, cold, 14f), (0, 12f, 12f, warm, 15f),
                (0, 19f, 7.5f, warm, 7f), (0, 24.5f, 7.5f, cold, 6f), (0, 2f, 11f, sick, 10f), (0, 7f, 14f, sick, 9f), (0, 24f, 11f, warm, 7f), (0, 5f, 16.5f, cold, 6f), (0, 10f, 17.4f, cold, 14f), (0, 14.4f, 20.2f, warm, 14f), (0, 20.5f, 16.5f, warm, 6f), (0, 25f, 16.5f, red, 7f), (0, 3.5f, 20f, sick, 7f), (0, 19.5f, 20f, cold, 7f), (0, 24.5f, 20f, warm, 7f),
                (0, 30f, 2.6f, cold, 8f), (0, 36.3f, 3.2f, warm, 7f), (0, 30f, 7.5f, warm, 7f), (0, 36.6f, 7.5f, cold, 6f), (0, 31f, 12f, sick, 14f), (0, 36.8f, 12f, red, 14f),
                (0, 30f, 16.5f, cold, 6f), (0, 36.5f, 16.5f, warm, 6f), (0, 30f, 20f, warm, 7f), (0, 35.4f, 20.6f, cold, 7f),
                (0, 4f, 23.5f, cold, 6f), (0, 13f, 23.5f, warm, 7f), (0, 21f, 23.5f, sick, 6f), (0, 29.4f, 23.5f, red, 6f), (0, 36.4f, 23.5f, warm, 6f),
                (0, 2.6f, 28f, sick, 10f), (0, 8.6f, 28f, sick, 9f), (0, 14f, 28.1f, warm, 14f), (0, 20.4f, 28.1f, cold, 14f), (0, 27f, 28f, warm, 7f), (0, 35f, 28f, cold, 8f),
                (1, 6f, 17f, red, 6f), (1, 14f, 17f, red, 6f), (1, 22.6f, 17f, red, 6f), (1, 4f, 20.5f, sick, 7f), (1, 14f, 20.5f, cold, 9f), (1, 23f, 20.5f, sick, 7f),
                (0, 20f, 6f, white, 4f), (2, 20f, 6f, white, 4f), (3, 20f, 6f, white, 4f), (0, 13f, 6f, white, 4f), (2, 13f, 6f, white, 4f), (3, 13f, 6f, white, 4f), (0, 32f, 6f, white, 4f), (2, 32f, 6f, white, 4f), (3, 32f, 6f, white, 4f),
                (3, 31f, 7.5f, red, 6f), (0, 25f, -2.6f, white, 34f), (0, 25f, -4.4f, white, 34f),
                (2, 12f, 7.5f, cold, 6f), (2, 23f, 7.5f, warm, 6f), (2, 30f, 7.5f, red, 6f), (2, 11.6f, 11.6f, sick, 7f), (2, 21.4f, 11.6f, cold, 11f), (2, 30.4f, 11.6f, warm, 6f), (2, 14f, 15.6f, sick, 8f), (2, 24f, 15.6f, red, 6f), (2, 31f, 15.6f, cold, 6f),
                (3, 14.6f, 7.5f, red, 6f), (3, 25f, 7.5f, red, 6f), (3, 12.6f, 11.6f, sick, 7f), (3, 20f, 11.6f, red, 11f), (3, 28f, 11.6f, cold, 7f), (3, 12.6f, 16f, sick, 8f), (3, 20.4f, 16f, cold, 7f), (3, 28.6f, 16f, sick, 8f)
            })
            {
                FacilityPlan.Heights(level, FacilityPlan.At(level, Mathf.RoundToInt(c), Mathf.RoundToInt(r)), r, out var floor, out var ceiling);
                var o = Put("LampCage", level, c, r, 0, ceiling - floor - .02f, false);
                GameObjectUtility.SetStaticEditorFlags(o, 0);
                var l = new GameObject("Light").AddComponent<Light>();
                l.transform.SetParent(o.transform, false);
                l.transform.localPosition = Vector3.down * .55f;
                l.transform.rotation = Quaternion.Euler(90, 0, 0);
                l.type = LightType.Point;
                l.color = colour;
                l.intensity = power * .62f;
                l.range = power >= 30 ? 12.5f : 9.5f;
                l.shadows = LightShadows.None;
                l.cullingMask = ~(1 << LightBake.Layer);
                Haze(o.transform, colour, ceiling - floor, power >= 28);
            }
        }

        /// <summary>A soft cone of lit dust under a lamp.</summary>
        static void Haze(Transform lamp, Color colour, float tall, bool bright)
        {
            const int sides = 14;
            var high = Mathf.Min(tall - .7f, 2.3f);
            if (high < .8f) return;
            var mesh = new Mesh { name = "Haze" };
            var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            for (var j = 0; j < 4; j++)
            for (var i = 0; i <= sides; i++)
            {
                var a = i * Mathf.PI * 2 / sides;
                var k = j / 3f;
                var out2 = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(out2 * Mathf.Lerp(.16f, 1.15f, k) + Vector3.down * (.22f + high * k));
                n.Add((out2 + Vector3.up * .35f).normalized);
                c.Add(new Color(colour.r, colour.g, colour.b, (1 - k) * (1 - k) * (bright ? .4f : 1)));
            }
            for (var j = 0; j < 3; j++)
            for (var i = 0; i < sides; i++)
            {
                var q = j * (sides + 1) + i;
                t.AddRange(new[] { q, q + 1, q + sides + 1, q + 1, q + sides + 2, q + sides + 1 });
            }
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            AssetDatabase.AddObjectToAsset(mesh, MeshPath);
            const string path = "Assets/Materials/LampHaze.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("QuietHands/LampHaze")); AssetDatabase.CreateAsset(m, path); }
            m.SetFloat("_Strength", .11f);
            var o = new GameObject("Haze", typeof(MeshFilter), typeof(MeshRenderer));
            o.transform.SetParent(root, false);
            o.transform.position = lamp.position;
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = o.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            GameObjectUtility.SetStaticEditorFlags(o, StaticEditorFlags.OccludeeStatic);
        }

        static NavMeshData Navigation()
        {
            var sources = new List<NavMeshBuildSource>();
            Physics.SyncTransforms();
            // The tops of the containers cannot be walked to, so the monster must not aim for them.
            var tops = root.GetComponentsInChildren<Transform>().Where(t => t.name == "Container").Select(t => new NavMeshBuildMarkup { root = t, overrideArea = true, area = 1 }).ToList();
            NavMeshBuilder.CollectSources(root, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, tops, sources);
            // Keep the monster out of the lobby.
            var a = FacilityPlan.Corner(1, 1);
            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.ModifierBox, area = 1, size = new Vector3(12.6f, 6, 13f),
                transform = Matrix4x4.TRS(a + new Vector3(5.4f, 1, -5.6f), Quaternion.identity, Vector3.one)
            });
            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.ModifierBox, area = 1, size = new Vector3(60, 10, 17),
                transform = Matrix4x4.TRS(new Vector3(29, 1, 7), Quaternion.identity, Vector3.one)
            });
            // Neither monster may step into the lift.
            foreach (var column in FacilityPlan.LiftCols)
            foreach (var stop in LiftCar.Levels)
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.ModifierBox, area = 1, size = new Vector3(2.2f, 2, 2.1f),
                    transform = Matrix4x4.TRS(FacilityPlan.Centre(stop, column, FacilityPlan.LiftRow) + Vector3.up * .8f, Quaternion.identity, Vector3.one)
                });
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = .38f;
            settings.agentHeight = 2.0f;
            settings.agentClimb = .5f;
            settings.agentSlope = 40;
            settings.overrideVoxelSize = true;
            settings.voxelSize = .1f;
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, new Bounds(new Vector3(40, -6, -38), new Vector3(88, 28, 110)), Vector3.zero, Quaternion.identity);
            const string path = "Assets/Models/FacilityNavMesh.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(data, path);
            return data;
        }

        static void Check(NavMeshData data)
        {
            var report = new StringBuilder("[QH] Facility check\n");
            var bad = 0;
            foreach (var (name, _, exits, squares) in FacilityPlan.Rooms())
            {
                if (exits < 2) bad++;
                report.AppendLine((exits >= 2 ? "PASS " : "FAIL ") + "room " + name + ": " + exits + " exits, " + squares * 4 + " m2");
            }

            var handle = NavMesh.AddNavMeshData(data);
            var start = FacilityPlan.Centre(0, 16, 7);
            int reach = 0, wanted = 0, lobby = 0;
            var missed = new List<string>();
            for (var level = 0; level < FacilityPlan.Levels; level++)
            for (var row = FacilityPlan.First; row < FacilityPlan.BaseRows; row++)
            for (var col = 0; col < FacilityPlan.Cols; col++)
            {
                var k = FacilityPlan.At(level, col, row);
                if (k == '#' || k == 'O' || k == 'v' || k == 'P' || k == 'R' || k == 'E') continue;
                var path = new NavMeshPath();
                var ok = NavMesh.SamplePosition(FacilityPlan.Centre(level, col, row), out var hit, 1.3f, 1) && NavMesh.CalculatePath(level < 2 ? start : FacilityPlan.Centre(level, 22, 7.5f), hit.position, 1, path) && path.status == NavMeshPathStatus.PathComplete;
                if (k == 'L') { if (ok && FacilityPlan.Corner(6, 6).x - hit.position.x > .8f && hit.position.z > FacilityPlan.Corner(6, 6).z + .5f) lobby++; continue; }
                if (hit.hit && FacilityPlan.Safe(hit.position + Vector3.up) && FacilityPlan.Corner(6, 6).x - hit.position.x > .8f && hit.position.z > FacilityPlan.Corner(6, 6).z + .5f) lobby++;
                wanted++;
                if (ok) reach++; else missed.Add(k + "@" + level + ":" + col + "," + row);
            }
            var climbs = new[] { (14.09f, 9.6f), (10.4f, 9.1f) }.All(w =>
            {
                var path = new NavMeshPath();
                return NavMesh.SamplePosition(FacilityPlan.Centre(0, w.Item1, w.Item2) + Vector3.up * 2.6f, out var hit, .5f, 1) && NavMesh.CalculatePath(start, hit.position, 1, path) && path.status == NavMeshPathStatus.PathComplete;
            });
            if (!climbs) bad++;
            report.AppendLine((climbs ? "PASS " : "FAIL ") + "monster can climb to both ends of the atrium walkway");
            for (var map = 0; map < 3; map++)
            {
                var spots = HuntGame.Spots(map);
                var joined = spots.Count(s => { var way = new NavMeshPath(); return NavMesh.CalculatePath(spots[0], s, 1, way) && way.status == NavMeshPathStatus.PathComplete; });
                var good = spots.Count >= 40 && joined == spots.Count;
                if (!good) bad++;
                report.AppendLine((good ? "PASS " : "FAIL ") + "monster map " + (map + 1) + " is all connected: " + joined + " of " + spots.Count + " places");
            }
            handle.Remove();
            var most = missed.Count <= wanted * .04f;
            if (!most) bad++;
            if (lobby > 0) bad++;
            report.AppendLine((most ? "PASS " : "FAIL ") + "monster can reach " + reach + " of " + wanted + " squares; missed " + string.Join(" ", missed.Take(20)));
            report.AppendLine((lobby == 0 ? "PASS " : "FAIL ") + "monster cannot enter the lobby (" + lobby + " squares reachable)");
            var renderers = root.GetComponentsInChildren<MeshFilter>();
            var hollow = renderers.Where(m => m.GetComponent<TMPro.TMP_Text>() == null).Where(m => m.sharedMesh == null || m.sharedMesh.triangles.Length == 0).Select(m => m.name).ToArray();
            if (hollow.Length > 0) bad++;
            report.AppendLine((hollow.Length == 0 ? "PASS " : "FAIL ") + "every piece of the map has a shape (" + hollow.Length + " empty) " + string.Join(" ", hollow.GroupBy(n => n).Select(g => g.Key + "x" + g.Count())));
            report.AppendLine("INFO " + renderers.Length + " objects, " + renderers.Where(r => r.sharedMesh != null).Sum(r => r.sharedMesh.triangles.Length / 3) + " triangles in the whole map");
            File.WriteAllText("Logs/facility-check.txt", report.ToString());
            Debug.Log(report.ToString());
            if (bad > 0) Debug.LogError("[QH] " + bad + " facility check(s) failed");
        }

        public static void Pictures()
        {
            var o = new GameObject("PictureCamera", typeof(Camera)) { hideFlags = HideFlags.DontSave };
            var cam = o.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.nearClipPlane = .05f;
            cam.farClipPlane = 60;
            cam.fieldOfView = 78;
            var torch = new GameObject("PictureTorch").AddComponent<Light>();
            torch.transform.SetParent(o.transform, false);
            torch.transform.localPosition = new Vector3(.25f, -.2f, 0);
            torch.type = LightType.Spot;
            torch.range = 14;
            torch.spotAngle = 52;
            torch.innerSpotAngle = 16;
            torch.intensity = 26;
            torch.color = new Color(.95f, .97f, 1);
            torch.shadows = LightShadows.Hard;
            foreach (var (name, level, c, r, yaw, pitch) in new[]
            {
                ("lift", 0, 19.2f, 8.1f, 32f, 0f), ("wards_hall", 2, 9.4f, 7.6f, 88f, 2f), ("wards_ward", 2, 9.3f, 11.4f, 70f, 6f), ("wards_specimens", 2, 16.6f, 12.4f, 62f, 0f), ("wards_store", 2, 28f, 11.6f, 95f, 4f), ("nest_hall", 3, 12.4f, 7.6f, 88f, 2f), ("nest_hatchery", 3, 17.4f, 12.4f, 55f, 0f), ("nest_cavern", 3, 10.6f, 15.4f, 105f, 6f), ("lobby", 0, 4.4f, 3.9f, -62f, 6f), ("lobby_east", 0, 3.6f, 3f, 90f, 2f), ("lobby_door", 0, 3f, 2.2f, 180f, 8f), ("hall_mid", 0, 16.6f, 7.9f, 75f, 2f), ("atrium", 0, 11.2f, 14.1f, 22f, -8f), ("atrium_walkway", 0, 10.1f, 7.2f, 125f, -8f), ("cargo", 0, 9.9f, 16f, 130f, 0f), ("cargo_south", 0, 8.2f, 20.3f, 68f, -4f), ("workshop", 0, 17.2f, 19.2f, 100f, 6f), ("quarters", 0, 6.1f, 20.4f, -75f, 8f), ("lower_hall", 1, 10f, 16.2f, 110f, 4f), ("lab", 0, 7.2f, 5f, 38f, 8f), ("hall", 0, 2f, 7.6f, 90f, 4f), ("generator", 0, 21.2f, 4.8f, 42f, 4f), ("flooded", 0, 1.2f, 10f, 150f, 10f), ("lower", 1, 10f, 21.9f, 50f, 4f),
                ("lobby_new", 0, 3f, 2.4f, 0f, 2f), ("lobby_hall", 0, 1.6f, -.8f, 42f, 2f), ("shop", 0, 10.6f, -2.2f, 72f, 5f), ("shop_far", 0, 21.6f, -2.2f, 292f, 5f), ("shop_door", 0, 19.4f, -3f, 108f, 0f), ("fitting", 0, 23.8f, -1.8f, 48f, 2f), ("lift_atrium", 0, 11.4f, 8f, 48f, 0f), ("lift_east", 0, 30.6f, 8f, 50f, 0f), ("lift_nest", 3, 30.6f, 8f, 50f, 0f), ("yard", 0, 1.2f, 42.6f, 40f, 2f), ("ward", 0, 14.4f, 37f, 80f, 2f), ("village", 0, 28.4f, 38.6f, 50f, 2f),
                ("reactor", 0, 29.4f, 10.2f, 118f, -2f), ("control", 0, 28.4f, 4f, 35f, 6f), ("canteen", 0, 12.6f, 26.4f, 118f, 2f), ("pump", 0, 1.4f, 27.2f, 105f, 8f), ("cold_store", 0, 24.4f, 27.6f, 100f, 4f), ("morgue", 0, 32.6f, 26.6f, 125f, 6f), ("south_hall", 0, 1.6f, 23.7f, 92f, 3f), ("east_hall", 0, 28.2f, 7.8f, 88f, 3f), ("clinic", 0, 34.3f, 20f, 85f, 6f)
            })
            {
                o.transform.position = FacilityPlan.Centre(level, c, r) + Vector3.up * 1.35f;
                o.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
                MonsterSetup.Shot(cam, "Logs/renders/map_" + name + ".png");
                MonsterSetup.Shot(cam, "Logs/renders/map_" + name + ".png");
            }
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.sceneLighting = true;
                o.transform.position = FacilityPlan.Centre(0, 2, 7.6f) + Vector3.up * 1.4f;
                o.transform.rotation = Quaternion.Euler(4, 90, 0);
                SceneView.lastActiveSceneView.AlignViewToObject(o.transform);
                SceneView.lastActiveSceneView.Repaint();
            }
            Object.DestroyImmediate(o);
        }
    }
}
