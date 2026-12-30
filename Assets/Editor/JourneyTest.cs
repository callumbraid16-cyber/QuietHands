using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>
    /// Runs through the real map with simulated arm swings and real physics, the way a player would travel.
    /// It finds places where the body snags even though there is room to pass.
    /// </summary>
    public static class JourneyTest
    {
        const float Dt = 1f / 72f;

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
            var round = Object.FindObjectOfType<RoundManager>();
            var move = Object.FindObjectOfType<ApeLocomotion>();
            var report = new StringBuilder();
            var failures = 0;
            var auto = Physics.autoSimulation;
            Physics.autoSimulation = false;
            try
            {
                round.blastDoor.gameObject.SetActive(false);
                foreach (var g in round.shaftGrates) g.SetActive(false);
                foreach (var d in Object.FindObjectsOfType<HallDoor>()) d.gameObject.SetActive(false);
                Physics.SyncTransforms();
                move.Setup();
                Vector3 At(int level, float c, float r) => FacilityPlan.Centre(level, c, r);
                foreach (var (name, from, to) in new[]
                {
                    ("Lobby to lab 1", At(0, 3, 3), At(0, 8.6f, 1.4f)),
                    ("Lab 1 to lab 2 through the vent", At(0, 11, 3), At(0, 15, 3)),
                    ("Lab 2 to the generator", At(0, 17, 3), At(0, 22, 4)),
                    ("Lobby along the main hall", At(0, 3, 3), At(0, 25, 7)),
                    ("Hall to the tunnels", At(0, 2, 7), At(0, 7, 11.6f)),
                    ("Tunnels to the atrium", At(0, 7, 11), At(0, 12, 10.6f)),
                    ("Atrium to the cargo bay", At(0, 12, 8), At(0, 15, 20)),
                    ("Cargo bay to the workshop", At(0, 9, 17), At(0, 25.6f, 21)),
                    ("South hall to the quarters", At(0, 5, 16.8f), At(0, 4.2f, 20.6f)),
                    ("Tunnels to the south hall", At(0, 4, 14), At(0, 13, 16)),
                    ("Storage 2 to the south hall", At(0, 23, 11), At(0, 20, 17)),
                    ("Hall down the ramp", At(0, 17, 8), At(1, 17, 17)),
                    ("Lower hall to the lift", At(1, 17, 17), At(1, 14, 20.5f)),
                    ("Wards, all the way round", At(2, 20, 7.5f), At(2, 24, 15.6f)), ("Nest, to the cavern", At(3, 20, 7.5f), At(3, 28, 15.8f)),
                    ("Nest hall, lift to lift", At(3, 13, 7.5f), At(3, 32, 7.5f)), ("Wards hall, lift to lift", At(2, 13, 7.5f), At(2, 32, 7.5f)), ("Lobby to the fitting room", At(0, 4, -3), At(0, 25, -2)),
                    ("Lower rooms, side to side", At(1, 3, 19.4f), At(1, 22, 19.4f)),
                    ("Generator to the control room by vent", At(0, 25.4f, 3), At(0, 29, 3)),
                    ("Main hall to the control room", At(0, 25, 7.8f), At(0, 30, 4.6f)),
                    ("Control room to the supplies", At(0, 32, 3), At(0, 36.4f, 4.4f)),
                    ("Supplies through the reactor", At(0, 36, 5), At(0, 32, 16.6f)),
                    ("East hall end to end", At(0, 29, 16.4f), At(0, 37, 16.6f)),
                    ("Workshop, archive and clinic", At(0, 26, 20), At(0, 34.8f, 20.2f)),
                    ("South hall end to end", At(0, 37, 23.4f), At(0, 2, 23.8f)),
                    ("Pump hall to the canteen", At(0, 4, 24), At(0, 13, 28)),
                    ("Canteen to the morgue", At(0, 21.6f, 28), At(0, 33, 27.6f))
                })
                {
                    var (ok, detail) = Travel(move, from, to);
                    if (!ok) failures++;
                    report.AppendLine((ok ? "PASS " : "FAIL ") + name + " (" + detail + ")");
                }
            }
            finally { Physics.autoSimulation = auto; }
            report.Insert(0, (failures == 0 ? "ALL PASSED" : failures + " FAILED") + "\n");
            File.WriteAllText("Logs/journey-test.txt", report.ToString());
            Debug.Log("[QH] Journey test: " + (failures == 0 ? "all passed" : failures + " failed"));
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
        }

        static (bool, string) Travel(ApeLocomotion move, Vector3 from, Vector3 to)
        {
            var path = WalkTest.Path(from, to);
            if (path == null) return (false, "no clear path");
            var length = 0f;
            for (var i = 1; i < path.Count; i++) length += Vector3.Distance(path[i - 1], path[i]);

            var rig = move.transform;
            Transform l = move.left.controller, r = move.right.controller;
            l.localPosition = new Vector3(-.25f, .6f, .25f);
            r.localPosition = new Vector3(.25f, .6f, .25f);
            move.Teleport(path[0], 0);
            Physics.SyncTransforms();

            void Step()
            {
                Physics.SyncTransforms();
                move.Step(Dt);
                Physics.Simulate(Dt);
            }
            for (var i = 0; i < 40; i++) Step();

            var next = 0;
            var time = 0f;
            var limit = length / 1.2f + 6;
            for (var swing = 0; time < limit; swing++)
            {
                var here = Flat(move.head.position);
                while (next < path.Count - 1 && Vector3.Distance(here, Flat(path[next])) < .9f) next++;
                if (Vector3.Distance(here, Flat(path[path.Count - 1])) < .8f && Mathf.Abs(rig.position.y - path[path.Count - 1].y) < 1.5f)
                    return (true, length.ToString("F0") + " m in " + time.ToString("F0") + " s");
                // Turn between swings, as a player turns their body.
                var way = Flat(path[next]) - here;
                if (way.sqrMagnitude > .001f)
                {
                    var head = move.head.position;
                    rig.rotation = Quaternion.LookRotation(way);
                    rig.position += head - move.head.position;
                    move.Body.position = rig.position;
                    move.Body.rotation = rig.rotation;
                    move.ResetHands();
                }
                var leftTurn = swing % 2 == 0;
                var steps = Mathf.RoundToInt(.28f / Dt);
                for (var i = 1; i <= steps; i++, time += Dt)
                {
                    var t = i / (float)steps;
                    var x = leftTurn ? -.22f : .22f;
                    var push = new Vector3(x, Mathf.Lerp(.30f, .02f, Mathf.Min(1, t * 3)), Mathf.Lerp(.42f, -.42f, t));
                    var back = new Vector3(-x, .6f, Mathf.Lerp(-.42f, .42f, t));
                    (leftTurn ? l : r).localPosition = push;
                    (leftTurn ? r : l).localPosition = back;
                    Step();
                }
            }
            return (false, "stuck near " + move.head.position.ToString("F1") + ", square " + (move.head.position.x / FacilityPlan.Cell - .5f).ToString("F1") + "," + (-move.head.position.z / FacilityPlan.Cell - .5f).ToString("F1") + " after " + time.ToString("F0") + " s of " + length.ToString("F0") + " m");
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
    }
}
