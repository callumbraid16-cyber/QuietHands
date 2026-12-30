using System;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace QuietHands.EditorTools
{
    /// <summary>Drives the arm movement with simulated hands in a separate physics scene. No headset needed.</summary>
    public static class MovementTests
    {
        const float Dt = 1f / 72f;

        class Lab : IDisposable
        {
            readonly Scene scene;
            public readonly ApeLocomotion Ape;
            public readonly Transform Rig, Head, L, R;
            public int Slaps;
            public float Loudest;

            public Lab()
            {
                scene = EditorSceneManager.NewPreviewScene();
                // Preview scenes have their own physics, but casts use the default one, so the lab sits far away in the open scene.
                EditorSceneManager.ClosePreviewScene(scene);
                scene = SceneManager.GetActiveScene();
                Rig = Make("LabRig", null, Origin);
                var body = Rig.gameObject.AddComponent<Rigidbody>();
                body.mass = 1;
                Head = Make("Head", Rig, Origin + Vector3.up * 0.95f);
                Head.gameObject.AddComponent<SphereCollider>().radius = 0.13f;
                var torso = Make("Torso", Rig, Origin + Vector3.up * 0.62f);
                var capsule = torso.gameObject.AddComponent<CapsuleCollider>();
                capsule.radius = 0.13f;
                capsule.height = 0.55f;
                var slick = new PhysicMaterial { dynamicFriction = 0.4f, staticFriction = 0.4f, bounciness = 0, frictionCombine = PhysicMaterialCombine.Minimum };
                capsule.sharedMaterial = slick;
                L = Make("L", Rig, Origin + new Vector3(-0.25f, 0.6f, 0.25f));
                R = Make("R", Rig, Origin + new Vector3(0.25f, 0.6f, 0.25f));
                Ape = Rig.gameObject.AddComponent<ApeLocomotion>();
                Ape.head = Head;
                Ape.left.controller = L;
                Ape.right.controller = R;
                Ape.Setup();
                Ape.Slapped += (_, __, speed, ___) => { Slaps++; Loudest = Mathf.Max(Loudest, speed); };
                Physics.SyncTransforms();
            }

            public static readonly Vector3 Origin = new Vector3(500, 0, 500);
            static readonly System.Collections.Generic.List<GameObject> made = new System.Collections.Generic.List<GameObject>();

            static Transform Make(string name, Transform parent, Vector3 at)
            {
                var o = new GameObject(name) { hideFlags = HideFlags.DontSave };
                o.transform.SetParent(parent);
                o.transform.position = at;
                made.Add(o);
                return o.transform;
            }

            public void Block(Vector3 centre, Vector3 size)
            {
                Make("Block", null, Origin + centre).gameObject.AddComponent<BoxCollider>().size = size;
                Physics.SyncTransforms();
            }

            /// <summary>Moves both hands (rig space) along a path, t from 0 to 1.</summary>
            public void Move(float seconds, Func<float, Vector3> leftPath, Func<float, Vector3> rightPath, Action each = null)
            {
                var steps = Mathf.Max(1, Mathf.RoundToInt(seconds / Dt));
                for (var i = 1; i <= steps; i++)
                {
                    var t = i / (float)steps;
                    if (leftPath != null) L.localPosition = leftPath(t);
                    if (rightPath != null) R.localPosition = rightPath(t);
                    Physics.SyncTransforms();
                    Ape.Step(Dt);
                    Physics.Simulate(Dt);
                    each?.Invoke();
                }
            }

            public Vector3 At => Rig.position - Origin;

            public void Dispose()
            {
                foreach (var o in made) if (o != null) UnityEngine.Object.DestroyImmediate(o);
                made.Clear();
            }
        }

        static StringBuilder report;
        static int failures;

        static void Check(string what, bool ok, string measured)
        {
            if (!ok) failures++;
            report.AppendLine((ok ? "PASS " : "FAIL ") + what + " (" + measured + ")");
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static Func<float, Vector3> Line(Vector3 a, Vector3 b) => t => Vector3.Lerp(a, b, t);

        public static void Run()
        {
            report = new StringBuilder("[QH] Movement tests\n");
            failures = 0;
            var auto = Physics.autoSimulation;
            Physics.autoSimulation = false;
            try { Standing(); Running(); Jumping(); Climbing(); Walls(); Slaps(); }
            finally { Physics.autoSimulation = auto; }
            System.IO.File.WriteAllText("Logs/movement-tests.txt", report.ToString());
            Debug.Log(report.ToString());
            if (failures > 0) throw new Exception(failures + " movement test(s) failed\n" + report);
        }

        static void Standing()
        {
            using (var lab = new Lab())
            {
                lab.Block(V(0, -0.5f, 0), V(40, 1, 40));
                lab.Move(1.5f, null, null);
                var settled = lab.At;
                lab.Move(2f, null, null);
                Check("Stands still when hands are still", (lab.At - settled).magnitude < 0.01f, "drift " + (lab.At - settled).magnitude.ToString("F3") + " m");
            }
        }

        static void Running()
        {
            using (var lab = new Lab())
            {
                lab.Block(V(0, -0.5f, 0), V(60, 1, 60));
                lab.Move(1f, null, null);
                var start = lab.At;
                for (var i = 0; i < 8; i++)
                {
                    var leftTurn = i % 2 == 0;
                    var x = leftTurn ? -0.25f : 0.25f;
                    Func<float, Vector3> push = t => V(x, Mathf.Lerp(0.30f, 0.02f, Mathf.Min(1, t * 3)), Mathf.Lerp(0.45f, -0.45f, t));
                    Func<float, Vector3> back = t => V(-x, 0.6f, Mathf.Lerp(-0.45f, 0.45f, t));
                    lab.Move(0.28f, leftTurn ? push : back, leftTurn ? back : push);
                }
                var d = lab.At - start;
                Check("Alternating hands run forward", d.z > 3f && Mathf.Abs(d.x) < 1f, "forward " + d.z.ToString("F2") + " m, sideways " + d.x.ToString("F2") + " m in 2.2 s");
            }
        }

        static void Jumping()
        {
            using (var lab = new Lab())
            {
                lab.Block(V(0, -0.5f, 0), V(40, 1, 40));
                lab.Move(1f, null, null);
                var ground = lab.At.y;
                var top = ground;
                lab.Move(0.15f, Line(V(-.25f, .6f, .2f), V(-.25f, .1f, .2f)), Line(V(.25f, .6f, .2f), V(.25f, .1f, .2f)));
                lab.Move(0.14f, Line(V(-.25f, .1f, .2f), V(-.25f, -.38f, .2f)), Line(V(.25f, .1f, .2f), V(.25f, -.38f, .2f)), () => top = Mathf.Max(top, lab.At.y));
                lab.Move(0.1f, Line(V(-.25f, -.38f, .2f), V(-.25f, .5f, .2f)), Line(V(.25f, -.38f, .2f), V(.25f, .5f, .2f)), () => top = Mathf.Max(top, lab.At.y));
                lab.Move(1.5f, null, null, () => top = Mathf.Max(top, lab.At.y));
                Check("Pushing down hard jumps", top - ground > 0.6f && top - ground < 3f, "height " + (top - ground).ToString("F2") + " m");
                Check("Lands back on the floor", Mathf.Abs(lab.At.y - ground) < 0.05f, "height after " + (lab.At.y - ground).ToString("F3") + " m");
            }
        }

        static void Climbing()
        {
            using (var lab = new Lab())
            {
                lab.Block(V(0, -0.5f, 0), V(40, 1, 40));
                lab.Block(V(0, 5, 0.75f), V(6, 12, 0.5f));
                lab.Move(1f, null, null);
                var start = lab.At.y;
                for (var i = 0; i < 8; i++)
                {
                    var leftTurn = i % 2 == 0;
                    var x = leftTurn ? -0.22f : 0.22f;
                    Func<float, Vector3> pull = t => V(x, Mathf.Lerp(1.35f, 0.65f, t), 0.62f);
                    Func<float, Vector3> reach = t => t < 0.8f ? V(-x, Mathf.Lerp(0.65f, 1.35f, t / 0.8f), 0.30f) : V(-x, 1.35f, Mathf.Lerp(0.30f, 0.62f, (t - 0.8f) / 0.2f));
                    lab.Move(0.3f, leftTurn ? pull : reach, leftTurn ? reach : pull);
                }
                var top = lab.At.y;
                // Pull the hands gently off the wall: they must let go and not drag the body after them.
                Func<float, Vector3> off(float x) => t => V(x, 1f, Mathf.Lerp(.62f, .36f, t));
                lab.Move(.1f, t => V(-.22f, 1f, .62f), t => V(.22f, 1f, .62f));
                var held = lab.At.z;
                var pulled = 0f;
                lab.Move(.4f, off(-.22f), off(.22f), () => pulled = Mathf.Max(pulled, lab.At.z - held));
                Check("Hands come off a wall without sticking", pulled < .03f && !lab.Ape.AnyHandPlanted, "pulled " + pulled.ToString("F3") + " m");
                Check("Hand over hand climbs a wall", top - start > 2f, "climbed " + (top - start).ToString("F2") + " m in 2.4 s");
            }
        }

        static void Walls()
        {
            using (var lab = new Lab())
            {
                lab.Block(V(0, -0.5f, 0), V(40, 1, 40));
                lab.Block(V(0, 2, 2.05f), V(10, 5, 0.1f));
                lab.Move(1f, null, null);
                var furthest = 0f;
                for (var i = 0; i < 10; i++)
                {
                    lab.Move(0.12f, t => V(-.25f, Mathf.Lerp(.3f, -.05f, Mathf.Min(1, t * 3)), Mathf.Lerp(.4f, -.7f, t)), t => V(.25f, Mathf.Lerp(.3f, -.05f, Mathf.Min(1, t * 3)), Mathf.Lerp(.4f, -.7f, t)),
                        () => furthest = Mathf.Max(furthest, lab.Head.position.z - Lab.Origin.z));
                    lab.Move(0.12f, t => V(-.25f, .5f, Mathf.Lerp(-.7f, .4f, t)), t => V(.25f, .5f, Mathf.Lerp(-.7f, .4f, t)),
                        () => furthest = Mathf.Max(furthest, lab.Head.position.z - Lab.Origin.z));
                }
                Check("Head cannot go through a thin wall at speed", furthest < 2f, "wall at 2.00 m, head reached " + furthest.ToString("F2") + " m");
            }
        }

        static void Slaps()
        {
            float soft, hard;
            using (var lab = new Lab())
            {
                lab.Block(V(0, -0.5f, 0), V(40, 1, 40));
                lab.Move(1f, null, null);
                lab.Slaps = 0; lab.Loudest = 0;
                lab.Move(1.4f, Line(V(-.25f, .6f, .25f), V(-.25f, .03f, .25f)), null);
                soft = lab.Loudest;
            }
            using (var lab = new Lab())
            {
                lab.Block(V(0, -0.5f, 0), V(40, 1, 40));
                lab.Move(1f, null, null);
                lab.Slaps = 0; lab.Loudest = 0;
                lab.Move(0.12f, Line(V(-.25f, .6f, .25f), V(-.25f, .03f, .25f)), null);
                hard = lab.Loudest;
                Check("One slap counts once", lab.Slaps == 1, lab.Slaps + " slap(s)");
            }
            Check("Hard slaps are much louder than gentle touches", hard > soft * 4 && hard > 2.5f, "gentle " + soft.ToString("F2") + ", hard " + hard.ToString("F2") + " m/s");
        }
    }
}
