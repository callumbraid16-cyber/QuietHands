using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>
    /// Fills the map with a player-sized body, starting in the lobby, to find blocked ways and things nobody could reach.
    /// The robot in RoundBot jumps between places, so it cannot notice these.
    /// </summary>
    public static class WalkTest
    {
        const float Step = .25f, BodyRadius = .13f, HeadHeight = .62f, Arm = 1.25f;

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
            var round = Object.FindObjectOfType<RoundManager>();
            var report = new StringBuilder();
            var failures = 0;
            void Check(string what, bool ok, string detail = "")
            {
                if (!ok) failures++;
                report.AppendLine((ok ? "PASS " : "FAIL ") + what + (detail == "" ? "" : " (" + detail + ")"));
            }

            // Everything up to the keycard must work with the lower level shut.
            // The swinging doors give way, so they are not in the way here.
            foreach (var d in Object.FindObjectsOfType<HallDoor>()) d.gameObject.SetActive(false);
            var lifts = Object.FindObjectsOfType<LiftCar>();
            Check("There are three lifts", lifts.Length == 3);
            foreach (var l in lifts)
                for (var s = 0; s < 3; s++)
                {
                    var blocks = Physics.OverlapBox(l.Middle(s) + new Vector3(0, 1.1f, -1.75f), new Vector3(.8f, .8f, .7f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                    Check("The way into lift " + l.column + " is clear at " + LiftCar.Names[s], blocks.Length == 0, string.Join(", ", blocks.Select(b => b.name)));
                }
            foreach (var d in lifts.SelectMany(l => l.doors)) d.gameObject.SetActive(false);
            Physics.SyncTransforms();
            var shut = Fill();
            Check("Lower level cannot be entered while locked", !shut.Any(n => n.level == 1), shut.Count(n => n.level == 1) + " places");
            foreach (var (name, at) in round.ItemSpots()) Check("Can reach " + name, Reach(shut, at, .30f), at.ToString("F1"));
            foreach (var b in lifts.SelectMany(l => l.callButtons.Concat(l.floorButtons))) Check("Can reach lift button " + b.name + " at " + b.position.ToString("F0") + Why(shut, b.position), Reach(shut, b.position, .1f));
            Check("Can reach the start button", Reach(shut, round.startButton.position, .18f));
            var hunt = Object.FindObjectOfType<HuntGame>();
            Check("Can reach the monster mode buttons", Reach(shut, hunt.monsterButton.position, .18f) && Reach(shut, hunt.mapButton.position, .18f));
            foreach (var s in Object.FindObjectOfType<Shop>().signs) Check("Can reach shop " + s.name, Reach(shut, s.position + s.forward * .05f, .12f));
            var closet = Object.FindObjectOfType<Shop>();
            for (var i = 1; i <= closet.tryOn.Length; i++) Check("Can reach closet " + closet.tryOn[i - 1].name, Reach(shut, closet.TryPlace(i), .15f));
            Check("Nobody can walk through the mirror", !shut.Any(n => Kind(n) == 'R'));
            Check("Can reach the fuse box", Reach(shut, round.fuseBox.position, .5f));
            Check("Can reach the generator lever", Reach(shut, round.lever.position + Vector3.up * .3f, .3f));
            Check("Can reach the card reader", Reach(shut, round.keyReader.position, .4f));
            foreach (var other in new Object[] { Object.FindObjectOfType<MenuPanel>(), Object.FindObjectOfType<RoomComputer>() })
                Check("Can reach the " + other.name, Reach(shut, ((Component)other).transform.position + new Vector3(0, .8f, .25f), .3f));

            // Lockers: a player must be able to get in, and the monster must not see in from beside or behind.
            int lockers = 0, enter = 0, hidden = 0;
            foreach (var t in Object.FindObjectsOfType<Transform>().Where(t => t.name == "Locker" && t.position.z > -FacilityPlan.BaseRows * FacilityPlan.Cell))
            {
                lockers++;
                var inside = t.position + t.forward * .04f;
                Vector3 low = inside + Vector3.up * .26f, high = inside + Vector3.up * HeadHeight;
                var front = t.position + t.forward * .62f;
                var fits = !Physics.CheckCapsule(low, high, BodyRadius, ~0, QueryTriggerInteraction.Ignore);
                var way = !Physics.CapsuleCast(front + Vector3.up * .26f, front + Vector3.up * HeadHeight, BodyRadius, -t.forward, .56f, ~0, QueryTriggerInteraction.Ignore);
                if (fits && way && shut.Any(n => Vector3.Distance(Floor(n), front) < .3f)) enter++;
                else report.AppendLine("INFO cannot use the locker at " + t.position.ToString("F1") + (fits ? "" : ", no room inside") + (way ? "" : ", blocked in front"));
                if (new[] { t.right, -t.right, -t.forward }.All(d => Physics.Linecast(t.position + d * .9f + Vector3.up * 1.7f, high, ~0, QueryTriggerInteraction.Ignore))) hidden++;
            }
            Check("Lockers can be hidden in", lockers > 0 && enter >= lockers - 2, enter + " of " + lockers);
            Check("Lockers hide you from the side and behind", hidden == lockers, hidden + " of " + lockers);

            round.blastDoor.gameObject.SetActive(false);
            foreach (var g in round.shaftGrates) g.SetActive(false);
            Physics.SyncTransforms();
            var open = Fill();
            Check("Can reach the escape lift", open.Any(n => Vector3.Distance(Floor(n), round.lift.position) < 1));
            foreach (var kind in "LPAGHFCMdvSOXYE")
            {
                int free = 0, reached = 0;
                foreach (var n in Free())
                {
                    if (Kind(n) != kind) continue;
                    free++;
                    if (open.Contains(n)) reached++;
                }
                Check("Squares of kind " + kind + " are connected", free > 0 && reached >= free * .97f, reached + " of " + free + " places");
            }
            report.Insert(0, (failures == 0 ? "ALL PASSED" : failures + " FAILED") + "\n");
            File.WriteAllText("Logs/walk-test.txt", report.ToString());
            Debug.Log("[QH] Walk test: " + (failures == 0 ? "all passed" : failures + " failed"));
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
        }

        static float X((int level, int x, int z) n) => (n.x + .5f) * Step;
        static float Z((int level, int x, int z) n) => -(n.z + .5f) * Step;
        static char Kind((int level, int x, int z) n) => FacilityPlan.At(n.level, Mathf.FloorToInt(X(n) / FacilityPlan.Cell), Mathf.FloorToInt(-Z(n) / FacilityPlan.Cell));

        static Vector3 Floor((int level, int x, int z) n)
        {
            FacilityPlan.Heights(n.level, Kind(n), -Z(n) / FacilityPlan.Cell, out var floor, out _);
            return new Vector3(X(n), floor, Z(n));
        }

        static bool Fits((int level, int x, int z) n)
        {
            if (Kind(n) == '#') return false;
            var f = Floor(n);
            bool Clear(float up) => !Physics.CheckCapsule(f + Vector3.up * (.26f + up), f + Vector3.up * (HeadHeight + up), BodyRadius, ~0, QueryTriggerInteraction.Ignore);
            // At the edge of the water a player pulls up over the 45 cm ledge.
            return Clear(0) || Kind(n) == 'F' && Clear(.46f);
        }

        static IEnumerable<(int level, int x, int z)> Free()
        {
            var per = Mathf.RoundToInt(FacilityPlan.Cell / Step);
            for (var level = 0; level < FacilityPlan.Levels; level++)
            for (var x = 0; x < FacilityPlan.Cols * per; x++)
            for (var z = FacilityPlan.First * per; z < FacilityPlan.BaseRows * per; z++)
                if (Fits((level, x, z))) yield return (level, x, z);
        }

        static HashSet<(int level, int x, int z)> Fill()
        {
            var per = Mathf.RoundToInt(FacilityPlan.Cell / Step);
            var start = (0, 3 * per + 4, 3 * per + 4);
            var seen = new HashSet<(int level, int x, int z)> { start };
            var queue = new Queue<(int level, int x, int z)>(seen);
            while (queue.Count > 0)
            {
                var n = queue.Dequeue();
                var next = new List<(int level, int x, int z)>();
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    FacilityPlan.Neighbour(n.level, n.x / per, n.z / per, 0, dz != 0 && (n.z + dz) / per != n.z / per ? dz : 0, out var level);
                    next.Add((level, n.x + dx, n.z + dz));
                }
                // Dropping down, or climbing up, an open shaft.
                if (Kind(n) == 'O' && !Physics.Linecast(Floor((0, n.x, n.z)) + Vector3.up * .5f, Floor((1, n.x, n.z)) + Vector3.up * .5f)) next.Add((1 - n.level, n.x, n.z));
                // The lift stops at the main floor and the two deep ones.
                if (Kind(n) == 'E') foreach (var stop in LiftCar.Levels) next.Add((stop, n.x, n.z));
                foreach (var m in next) if (m.x >= 0 && m.z >= FacilityPlan.First * per && !seen.Contains(m) && Fits(m)) { seen.Add(m); queue.Enqueue(m); }
            }
            return seen;
        }

        /// <summary>A route with room to swing both arms where possible, for the journey test.</summary>
        public static List<Vector3> Path(Vector3 from, Vector3 to)
        {
            (int level, int x, int z) Node(Vector3 p) => (FacilityPlan.LevelAt(p.y), Mathf.FloorToInt(p.x / Step), Mathf.FloorToInt(-p.z / Step));
            bool Roomy(Vector3 f) => !Physics.CheckCapsule(f + Vector3.up * .48f, f + Vector3.up * .60f, .34f, ~0, QueryTriggerInteraction.Ignore);
            var per = Mathf.RoundToInt(FacilityPlan.Cell / Step);
            var start = Node(from);
            var end = Node(to);
            var came = new Dictionary<(int level, int x, int z), (int level, int x, int z)> { [start] = start };
            var cost = new Dictionary<(int level, int x, int z), float> { [start] = 0 };
            var open = new SortedSet<(float, int, int, int)> { (0, start.level, start.x, start.z) };
            while (open.Count > 0)
            {
                var top = open.Min;
                open.Remove(top);
                var n = (level: top.Item2, x: top.Item3, z: top.Item4);
                if (n.Equals(end))
                {
                    var path = new List<Vector3>();
                    for (; !n.Equals(start); n = came[n]) path.Add(Floor(n));
                    path.Add(Floor(start));
                    path.Reverse();
                    return path;
                }
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    FacilityPlan.Neighbour(n.level, n.x / per, n.z / per, 0, dz != 0 && (n.z + dz) / per != n.z / per ? dz : 0, out var level);
                    var m = (level, x: n.x + dx, z: n.z + dz);
                    if (m.x < 0 || m.z < FacilityPlan.First * per || !Fits(m)) continue;
                    var c = cost[n] + (Roomy(Floor(m)) ? 1 : 6);
                    if (cost.TryGetValue(m, out var old) && old <= c) continue;
                    if (cost.ContainsKey(m)) open.Remove((old, m.level, m.x, m.z));
                    cost[m] = c;
                    came[m] = n;
                    open.Add((c, m.level, m.x, m.z));
                }
            }
            return null;
        }

        /// <summary>True if someone standing in a reached place can put a hand close enough without going through anything.</summary>
        /// <summary>What is between the nearest places to stand and something that cannot be touched.</summary>
        static string Why(HashSet<(int level, int x, int z)> places, Vector3 at)
        {
            if (Reach(places, at, .1f)) return "";
            var near = places.OrderBy(n => (Floor(n) + Vector3.up * HeadHeight - at).sqrMagnitude).Take(3);
            return " from " + string.Join("; ", near.Select(n =>
            {
                var head = Floor(n) + Vector3.up * HeadHeight;
                return head.ToString("F2") + (Physics.SphereCast(head, .05f, (at - head).normalized, out var hit, (at - head).magnitude) ? " blocked by " + hit.collider.name + " at " + hit.point.ToString("F2") : " clear");
            }));
        }

        static bool Reach(HashSet<(int level, int x, int z)> places, Vector3 at, float close)
        {
            foreach (var n in places)
            {
                var head = Floor(n) + Vector3.up * HeadHeight;
                var way = at - head;
                // Climbing or jumping gives a taller reach for things high on a wall.
                if (way.y > 0) { head.y += Mathf.Min(way.y, .7f); way = at - head; }
                var distance = way.magnitude;
                if (distance > Arm + close) continue;
                if (distance <= close) return true;
                if (!Physics.SphereCast(head, .05f, way / distance, out _, distance - close * .9f, ~0, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }
    }
}
