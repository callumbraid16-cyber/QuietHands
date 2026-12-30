#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace QuietHands.Testing
{
    /// <summary>
    /// Two copies of a test build play together: "-qhnet host" and "-qhnet client", with "-qhout file" for the results.
    /// Left out of release builds.
    /// </summary>
    public class NetBot : MonoBehaviour
    {
        // The "late" pair can run beside the first pair.
        ushort Port => (ushort)(role.StartsWith("late") ? 7792 : role.StartsWith("crowd") ? 7793 : 7791);
        readonly StringBuilder report = new StringBuilder();
        string role, output;
        int failures, errors;
        PlayerRig rig;

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            var role = Arg("-qhnet");
            if (role == null) return;
            GameSession.SkipHeadset = true;
            GameSession.SkipAutoStart = true;
            var bot = new GameObject("NetBot").AddComponent<NetBot>();
            bot.role = role;
            bot.output = Arg("-qhout");
            DontDestroyOnLoad(bot.gameObject);
        }

        void OnEnable() => Application.logMessageReceived += Log;
        void OnDisable() => Application.logMessageReceived -= Log;

        void Log(string text, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            if (text.Contains("Shader")) return; // No graphics card in this test.
            if (text.Contains("Failed to connect to server")) return; // Joining a missing room is part of the test.
            if (++errors <= 6) report.AppendLine("ERROR " + text.Split('\n')[0] + " | " + stack.Split('\n').FirstOrDefault(l => l.Contains("QuietHands")));
            Save();
        }

        void Check(string what, bool ok, string detail = "")
        {
            if (!ok) failures++;
            report.AppendLine((ok ? "PASS " : "FAIL ") + role + ": " + what + (detail == "" ? "" : " (" + detail + ")"));
            Save();
        }

        void Save() { if (output != null) File.WriteAllText(output, report.ToString()); }

        IEnumerator Until(Func<bool> done, float seconds)
        {
            var end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
        }

        IEnumerator Until(string what, Func<bool> done, float seconds, Func<string> detail = null)
        {
            yield return Until(done, seconds);
            Check(what, done(), detail == null ? "" : detail());
        }

        static RoundManager Round => RoundManager.Instance;
        static PlayerAvatar Other => PlayerAvatar.All.FirstOrDefault(p => p != PlayerAvatar.Local);

        static HallDoor LobbyDoor => FindObjectsOfType<HallDoor>().OrderBy(d => (d.transform.position - FacilityPlan.Centre(0, 3, 6)).sqrMagnitude).First();

        IEnumerator Reach(Vector3 at, bool grip)
        {
            rig = PlayerRig.Instance;
            rig.robot = true;
            rig.Move.Frozen = true;
            rig.Move.Teleport(new Vector3(at.x, at.y - .95f, at.z - .35f), 0);
            rig.robotRightGrip = grip;
            rig.leftHand.position = rig.head.position + Vector3.down * .3f;
            for (var i = 0; i < 30; i++) { rig.rightHand.position = at; yield return null; }
        }

        IEnumerator Talk(float seconds, float loud)
        {
            var frame = new float[VoiceChat.Frame];
            var phase = 0;
            for (var t = 0f; t < seconds; t += .04f)
            {
                for (var i = 0; i < frame.Length; i++) frame[i] = loud * Mathf.Sin(2 * Mathf.PI * 220 * phase++ / VoiceChat.Rate);
                VoiceChat.Instance.Speak(frame);
                yield return new WaitForSecondsRealtime(.04f);
            }
        }

        IEnumerator Start()
        {
            Application.targetFrameRate = 72;
            yield return null;
            yield return null;
            if (role.StartsWith("crowd")) Application.targetFrameRate = 36;
            if (role == "host") yield return Host();
            else if (role == "crowdhost") yield return CrowdHost();
            else if (role.StartsWith("crowd")) yield return CrowdGuest();
            else if (role == "onlinehost") yield return OnlineHost();
            else if (role == "onlineclient") yield return OnlineClient();
            else if (role == "latehost") yield return LateHost();
            else if (role == "lateclient") yield return LateClient();
            else yield return Client();
            Check("No errors", errors == 0, errors + " error(s)");
            report.AppendLine("DONE " + failures + " failed");
            Save();
            Application.Quit();
        }

        IEnumerator Host()
        {
            GameSession.Instance.HostDirect(Port);
            yield return Until("Room opens", () => PlayerAvatar.Local != null && Round != null && Round.IsSpawned, 12);
            yield return Until("Second player arrives", () => PlayerAvatar.All.Count == 2, 60);
            if (Other == null) yield break;
            yield return Until("Their movement arrives", () => (Other.HeadAt - PlayerAvatar.Local.HeadAt).magnitude > .3f && Other.HeadAt.y > .2f, 8, () => Other.HeadAt.ToString("F1"));
            yield return Until("Sees their fingers point", () => Other.Fingers(false).Index < .1f && Other.Fingers(false).Grip > .9f && Other.rightFingers.Shown.Grip > .85f && Other.rightFingers.Shown.Index < .15f, 5, () => Other.rightFingers.Shown.Index.ToString("F2") + " " + Other.rightFingers.Shown.Grip.ToString("F2"));
            yield return new WaitForSecondsRealtime(1);

            // Monster mode first: the guest hunts the host.
            var hunt = HuntGame.Instance;
            hunt.Begin(Other);
            yield return Until("Is moved to the monster map", () => PlayerAvatar.Local.HeadAt.z < -FacilityPlan.BaseRows * FacilityPlan.Cell, 4, () => PlayerAvatar.Local.HeadAt.ToString("F1"));
            Check("Computer apes fill the empty places", hunt.Left.Value == 4 && hunt.bots.Count(b => b.Playing) == 3);
            yield return Until("Sees the monster in place of the other player", () => Other.Disguised && GameObject.Find("PlayerMonster") != null, 4);
            yield return new WaitForSecondsRealtime(2);
            hunt.SkipTime();
            yield return Until("Is grabbed by the other player", () => PlayerAvatar.Local.Caught.Value, 12);
            PlayerAvatar.Local.Respawns.Value = 1;
            yield return Until("Can come back into the hunt", () => PlayerView.Instance.Told.Contains("HOLD BOTH GRIPS"), 9, () => PlayerView.Instance.Told.Replace('\n', ' '));
            Check("Watches the monster while waiting", PlayerView.Instance.Watching == Other && PlayerView.Instance.Told.Contains("THE MONSTER"));
            PlayerRig.Instance.robotLeftGrip = PlayerRig.Instance.robotRightGrip = true;
            PlayerRig.Instance.robot = true;
            yield return Until("Is back in the hunt, far from the monster", () => !PlayerAvatar.Local.Caught.Value && Vector3.Distance(PlayerAvatar.Local.HeadAt, Other.HeadAt) > 5, 4, () => Vector3.Distance(PlayerAvatar.Local.HeadAt, Other.HeadAt).ToString("F1") + " m");
            PlayerRig.Instance.robotLeftGrip = PlayerRig.Instance.robotRightGrip = false;
            yield return new WaitForSecondsRealtime(.5f);
            PlayerAvatar.Local.Catch();
            yield return new WaitForSecondsRealtime(.2f);
            Check("The hunt goes on for the others", hunt.Stage.Value == HuntStage.Hunting && hunt.Left.Value <= 4);
            foreach (var b in hunt.bots) if (b.Playing) b.Catch();
            yield return Until("The monster player wins", () => hunt.Stage.Value == HuntStage.Over && hunt.MonsterWon.Value, 4);
            yield return Until("Is free in the lobby again", () => hunt.Stage.Value == HuntStage.Off && !PlayerAvatar.Local.Caught.Value && !Other.Disguised && FacilityPlan.Safe(PlayerAvatar.Local.HeadAt), 12);
            yield return new WaitForSecondsRealtime(3);
            Check("Sees the other player's hat", Other.Hat == 6);

            Round.StartRound();
            Round.monster.Rest(); Round.crawler.Rest();
            yield return Until("Sees the other player open a door", () => LobbyDoor.Open > .7f, 14, () => LobbyDoor.Open.ToString("F2"));
            var fuse = Round.items.First(i => i.kind == ItemKind.Fuse);
            yield return Until("Sees the other player pick up a fuse", () => fuse.Held, 12);
            yield return Until("Sees them fit the fuse", () => Round.Fuses.Value == 1, 10);
            yield return Until("Sees them ride the lift down", () => LiftCar.Instance.Stop.Value == 1 && Other.HeadAt.y < -8, 20, () => Other.HeadAt.ToString("F1"));
            Check("Stays behind on the main floor", PlayerAvatar.Local.HeadAt.y > -1);

            var heard = 0f;
            Noise.Made += (_, radius, from) => { if (from != null && from == Other) heard = Mathf.Max(heard, radius); };
            yield return Until("Hears their voice", () => VoiceChat.Instance.FramesHeard > 20, 12, () => VoiceChat.Instance.FramesHeard + " pieces");
            Check("The monster can hear their voice", heard > 5, "carries " + heard.ToString("F0") + " m");
            yield return Talk(2, .2f);

            Other.Catch();
            yield return new WaitForSecondsRealtime(1);
            Check("The round goes on while someone is alive", Round.State.Value == Phase.FindFuses && !PlayerAvatar.Local.Caught.Value);
            yield return Until("Sees them respawn", () => !Other.Caught.Value && Other.Respawns.Value == 1, 16);
            yield return Until("They are back in the lobby", () => FacilityPlan.Safe(Other.HeadAt), 3, () => Other.HeadAt.ToString("F1"));
            yield return new WaitForSecondsRealtime(4);
            // Leave without warning, as if the headset had been switched off.
        }

        /// <summary>Players fill the room, and one more is turned away. The room is made smaller here so that a PC can run every copy.</summary>
        const int Crowd = 3;

        IEnumerator CrowdHost()
        {
            GameSession.Limit = Crowd;
            GameSession.Instance.HostDirect(Port);
            yield return Until("Room opens", () => PlayerAvatar.Local != null && Round != null && Round.IsSpawned, 12);
            yield return Until("The room fills up", () => PlayerAvatar.All.Count == Crowd, 60, () => PlayerAvatar.All.Count + " players");
            yield return new WaitForSecondsRealtime(6);
            Check("One more is not let in", PlayerAvatar.All.Count == Crowd, PlayerAvatar.All.Count + " players");
            Check("Everyone has their own colour", PlayerAvatar.All.Select(p => p.ColourIndex).Distinct().Count() == Crowd);
            var closest = (from a in PlayerAvatar.All from b in PlayerAvatar.All where a != b select Vector3.Distance(a.HeadAt, b.HeadAt)).Min();
            Check("Nobody starts inside anyone else", closest > .4f, "closest " + closest.ToString("F2") + " m");
            Round.StartRound();
            Round.monster.Rest(); Round.crawler.Rest();
            yield return new WaitForSecondsRealtime(2);
            foreach (var p in PlayerAvatar.All.Where(p => p != PlayerAvatar.Local).ToList()) { p.Catch(); yield return new WaitForSecondsRealtime(7); }
            Check("The round goes on for the last one alive", Round.State.Value == Phase.FindFuses);
        }

        IEnumerator CrowdGuest()
        {
            yield return new WaitForSecondsRealtime(6 + int.Parse(role.Substring(5)) * .4f);
            GameSession.Instance.JoinDirect("127.0.0.1", Port);
            yield return Until(() => PlayerAvatar.All.Count == Crowd || GameSession.Instance.Status.Contains("full") && !GameSession.Instance.Busy, 60);
            if (GameSession.Instance.Status.Contains("full"))
            {
                Check("Is told the room is full and gets a solo game", NetworkManager.Singleton.IsHost && PlayerAvatar.Local != null, GameSession.Instance.Status);
                yield break;
            }
            Check("Sees everyone in the room", PlayerAvatar.All.Count == Crowd, PlayerAvatar.All.Count + " players");
            yield return Until(() => PlayerAvatar.Local != null && PlayerAvatar.Local.Caught.Value && PlayerView.Instance.Spectating && PlayerView.Instance.Watching != null, 40);
            if (RoundManager.Alive().Count() == 2)
            {
                yield return new WaitForSecondsRealtime(.6f);
                var first = PlayerView.Instance.Watching;
                PlayerRig.Instance.robot = PlayerRig.Instance.robotRightTrigger = true;
                yield return Until("The trigger switches to someone else", () => PlayerView.Instance.Watching != null && PlayerView.Instance.Watching != first, 2);
                PlayerRig.Instance.robotRightTrigger = false;
            }
            yield return Until("Is caught and watches the last one alive", () => PlayerAvatar.Local != null && PlayerAvatar.Local.Caught.Value && PlayerView.Instance.Spectating && PlayerView.Instance.Watching != null && !PlayerView.Instance.Watching.Caught.Value, 40);
        }

        /// <summary>The same two copies, but meeting through the real online service with a room code.</summary>
        string CodeFile => Path.Combine(Path.GetDirectoryName(output), "net-code.txt");

        IEnumerator OnlineHost()
        {
            GameSession.Profile = "testhost";
            GameSession.Instance.HostRoom();
            yield return Until("Opens an online room", () => !GameSession.Instance.Busy && GameSession.Instance.RoomCode.Length == 6 && PlayerAvatar.Local != null && Round != null && Round.IsSpawned, 30, () => GameSession.Instance.Status);
            if (GameSession.Instance.RoomCode.Length != 6) yield break;
            File.WriteAllText(CodeFile, GameSession.Instance.RoomCode);
            yield return Until("A friend joins with the code", () => PlayerAvatar.All.Count == 2, 50);
            if (Other == null) yield break;
            yield return Until("Their movement arrives", () => (Other.HeadAt - PlayerAvatar.Local.HeadAt).magnitude > .3f && Other.HeadAt.y > .2f, 8, () => Other.HeadAt.ToString("F1"));
            Round.StartRound();
            Round.monster.Rest(); Round.crawler.Rest();
            var fuse = Round.items.First(i => i.kind == ItemKind.Fuse);
            yield return Until("Sees them pick up a fuse", () => fuse.Held, 15);
            yield return Until("Hears their voice", () => VoiceChat.Instance.FramesHeard > 20, 12, () => VoiceChat.Instance.FramesHeard + " pieces");
            yield return Talk(3, .2f);
            yield return new WaitForSecondsRealtime(2);
        }

        IEnumerator OnlineClient()
        {
            GameSession.Profile = "testguest";
            yield return Until(() => File.Exists(CodeFile), 50);
            if (!File.Exists(CodeFile)) { Check("Gets a code from the host", false); yield break; }
            GameSession.Instance.JoinRoom("222222");
            yield return null;
            yield return Until("A wrong code says so and leads back to solo", () => !GameSession.Instance.Busy && NetworkManager.Singleton.IsHost && PlayerAvatar.Local != null && GameSession.Instance.Status.Contains("No room has that code"), 25, () => GameSession.Instance.Status);
            GameSession.Instance.JoinRoom(File.ReadAllText(CodeFile).ToLowerInvariant());
            yield return Until("Joins with the right code", () => PlayerAvatar.All.Count == 2 && PlayerAvatar.Local != null && Round != null && Round.IsSpawned, 30, () => GameSession.Instance.Status);
            if (Other == null) yield break;
            yield return Reach(FacilityPlan.Centre(0, 4, 4) + Vector3.up, false);
            yield return Until("Sees the round begin", () => Round.State.Value == Phase.FindFuses, 15);
            yield return new WaitForSecondsRealtime(.5f);
            var fuse = Round.items.First(i => i.kind == ItemKind.Fuse);
            yield return Reach(fuse.At, true);
            yield return Until("Picks up a fuse", () => fuse.Held, 5);
            yield return Talk(3, .25f);
            yield return Until("Hears the host's voice", () => VoiceChat.Instance.FramesHeard > 20, 12, () => VoiceChat.Instance.FramesHeard + " pieces");
            yield return Until("Returns to solo when the host leaves", () => NetworkManager.Singleton.IsHost && PlayerAvatar.All.Count == 1 && !GameSession.Instance.Busy, 45, () => GameSession.Instance.Status);
        }

        /// <summary>A round is already running when a friend arrives.</summary>
        IEnumerator LateHost()
        {
            GameSession.Instance.HostDirect(Port);
            yield return Until("Room opens", () => PlayerAvatar.Local != null && Round != null && Round.IsSpawned, 12);
            yield return new WaitForSecondsRealtime(1);
            Round.StartRound();
            Round.monster.Rest(); Round.crawler.Rest();
            yield return Until("A friend arrives mid-round", () => PlayerAvatar.All.Count == 2, 40);
            if (Other == null) yield break;
            yield return new WaitForSecondsRealtime(.5f);
            Check("They wait for the next round", Other.Caught.Value && Round.State.Value == Phase.FindFuses);
            yield return new WaitForSecondsRealtime(5);
            Check("They could also join in now", Other.Respawns.Value == RoundManager.RoundRespawns);
            Other.Respawns.Value = PlayerAvatar.Local.Respawns.Value = 0;
            PlayerAvatar.Local.Catch();
            yield return Until("The round ends", () => Round.State.Value == Phase.Lost, 4);
            yield return Until("Everyone is free in the lobby", () => Round.State.Value == Phase.Lobby && PlayerAvatar.All.All(p => !p.Caught.Value), 12);
            yield return new WaitForSecondsRealtime(5);
        }

        IEnumerator LateClient()
        {
            yield return new WaitForSecondsRealtime(7);
            GameSession.Instance.JoinDirect("127.0.0.1", Port);
            yield return Until("Joins mid-round", () => PlayerAvatar.All.Count == 2 && PlayerAvatar.Local != null && Round != null && Round.IsSpawned, 25);
            if (Other == null) yield break;
            yield return Until("Watches until the round ends", () => PlayerAvatar.Local.Caught.Value && PlayerView.Instance.Spectating && PlayerView.Instance.Watching == Other, 6);
            yield return Until("Then plays in the lobby", () => Round.State.Value == Phase.Lobby && !PlayerAvatar.Local.Caught.Value && !PlayerView.Instance.Spectating && !PlayerRig.Instance.Move.Frozen, 30);
            yield return new WaitForSecondsRealtime(1.5f);
            var at = PlayerRig.Instance.head.position;
            Check("Stands in the lobby", at.x > 2 && at.x < 12 && at.z < -2 && at.z > -12 && at.y > 0 && at.y < 2, at.ToString("F1"));
        }

        IEnumerator Client()
        {
            yield return new WaitForSecondsRealtime(3);
            GameSession.Instance.JoinDirect("127.0.0.1", 7799);
            yield return Until("A room that does not answer leads back to solo", () => !GameSession.Instance.Busy && NetworkManager.Singleton.IsHost && PlayerAvatar.Local != null && GameSession.Instance.Status.Contains("Could not reach"), 40, () => GameSession.Instance.Status);
            GameSession.Instance.JoinDirect("127.0.0.1", Port);
            yield return Until("Joins the room", () => PlayerAvatar.All.Count == 2 && PlayerAvatar.Local != null && Round != null && Round.IsSpawned, 25);
            if (Other == null) yield break;
            yield return Reach(FacilityPlan.Centre(0, 4, 4) + Vector3.up, false);
            PlayerRig.Instance.robotRightFingers = new FingerPose(0, 1, 1);
            var hunt = HuntGame.Instance;
            bool finished = false, asMonster = false, won = false;
            hunt.Finished += (monster, win, caught) => { finished = true; asMonster = monster; won = win; };
            yield return Until("Is made the monster", () => hunt.Stage.Value == HuntStage.Hiding && hunt.LocalIsMonster, 20);
            PlayerRig.Instance.robotRightFingers = null;
            yield return Until("The hunt begins", () => hunt.Stage.Value == HuntStage.Hunting, 16);
            for (var end = Time.realtimeSinceStartup + 10; Time.realtimeSinceStartup < end && !Other.Caught.Value;) yield return Reach(Other.HeadAt, false);
            Check("Grabs the other player", Other.Caught.Value);
            yield return Until("Is told they won as the monster", () => finished && asMonster && won, 25);
            yield return Until("The lobby comes back", () => hunt.Stage.Value == HuntStage.Off && FacilityPlan.Safe(PlayerRig.Instance.head.position), 12);
            // After the hunt: earning tokens puts the player's own hat back on.
            PlayerAvatar.Local.WearHat(6);
            yield return Reach(FacilityPlan.Centre(0, 4, 4) + Vector3.up, false);
            yield return Until("Sees the round begin", () => Round.State.Value == Phase.FindFuses, 15);
            yield return new WaitForSecondsRealtime(.5f);
            var fuse = Round.items.First(i => i.kind == ItemKind.Fuse);
            Check("Sees the fuses", Round.items.Count(i => i.kind == ItemKind.Fuse && i.Available) == 3, fuse.At.ToString("F1"));
            yield return Reach(FacilityPlan.Centre(0, 3, 6) + Vector3.up * .95f, false);
            yield return Until("Opens the lobby door", () => LobbyDoor.Open > .7f, 3);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Reach(fuse.At, true);
            yield return Until("Picks up a fuse", () => fuse.Held, 4);
            yield return Reach(Round.fuseBox.position + Vector3.back * .25f, true);
            yield return Until("Fits it in the box", () => Round.Fuses.Value == 1, 4);

            // Ride the lift from the main floor to the wards.
            var lift = LiftCar.Instance;
            rig.Move.Teleport(lift.Middle(0) + new Vector3(.2f, .02f, -.1f), 0);
            rig.robotRightGrip = false;
            for (var end = Time.realtimeSinceStartup + 4; Time.realtimeSinceStartup < end && lift.Stage.Value == LiftStage.Open;) { rig.rightHand.position = lift.floorButtons[1].position; yield return null; }
            rig.rightHand.position = rig.head.position + Vector3.down * .3f;
            yield return Until("Rides the lift down", () => lift.Stage.Value == LiftStage.Open && lift.Inside(rig.head.position, 1), 14, () => rig.head.position.ToString("F1"));

            var before = VoiceChat.Instance.FramesHeard;
            yield return Talk(3, .25f);
            yield return Until("Hears the host's voice", () => VoiceChat.Instance.FramesHeard > before + 20, 10, () => VoiceChat.Instance.FramesHeard - before + " pieces");

            yield return Until("Is caught", () => PlayerAvatar.Local.Caught.Value, 10);
            yield return Until("Then watches the other player", () => PlayerView.Instance.Spectating && PlayerView.Instance.Watching == Other, 5);
            yield return new WaitForSecondsRealtime(.5f);
            var gap = Vector3.Distance(PlayerRig.Instance.head.position, Other.HeadAt);
            Check("The view is close to them", gap < 5.5f, gap.ToString("F1") + " m");
            yield return Until("Is offered a respawn", () => PlayerView.Instance.Told.Contains("HOLD BOTH GRIPS"), 8, () => PlayerView.Instance.Told.Replace('\n', ' '));
            rig.robotLeftGrip = rig.robotRightGrip = true;
            yield return Until("Comes back by holding both grips", () => !PlayerAvatar.Local.Caught.Value && !PlayerView.Instance.Spectating, 4);
            rig.robotLeftGrip = rig.robotRightGrip = false;
            yield return new WaitForSecondsRealtime(1.5f);
            Check("Is in the lobby and stays there", FacilityPlan.Safe(rig.head.position) && !rig.Move.Frozen, rig.head.position.ToString("F1"));

            yield return Until("Returns to solo when the host leaves", () => NetworkManager.Singleton.IsHost && PlayerAvatar.All.Count == 1 && Round != null && Round.IsSpawned && Round.State.Value == Phase.Lobby && !GameSession.Instance.Busy, 40, () => GameSession.Instance.Status);
        }
    }
}
#endif
