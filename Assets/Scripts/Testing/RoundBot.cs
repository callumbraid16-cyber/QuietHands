#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace QuietHands.Testing
{
    /// <summary>Plays whole rounds in the editor without a headset and records what worked. Not included in builds.</summary>
    public class RoundBot : MonoBehaviour
    {
        const string Flag = "qh.roundbot";
        const string Report = "Logs/round-test.txt";
        readonly StringBuilder report = new StringBuilder();
        readonly List<Hunt> hunts = new List<Hunt>();
        int failures, errors;
        PlayerRig rig;
        RoundManager round;

        /// <summary>Called from the live link: enters play mode with the robot in control.</summary>
        public static void Launch()
        {
            File.Delete(Report);
            SessionState.SetBool(Flag, true);
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (!SessionState.GetBool(Flag, false)) return;
            SessionState.SetBool(Flag, false);
            GameSession.SkipHeadset = true;
            // The Console can be set to pause on errors, which would leave the test waiting for ever.
            EditorApplication.pauseStateChanged += now => { if (now == PauseState.Paused) EditorApplication.isPaused = false; };
            var bot = new GameObject("RoundBot").AddComponent<RoundBot>();
            DontDestroyOnLoad(bot.gameObject);
        }

        int frames, mostBatches, mostTriangles, mostPasses;
        long allBatches, allTriangles;
        readonly Dictionary<string, (int, int, int, Vector3)> busiest = new Dictionary<string, (int, int, int, Vector3)>();

        void LateUpdate()
        {
            if (rig == null || UnityStats.batches == 0) return;
            frames++;
            allBatches += UnityStats.batches;
            allTriangles += UnityStats.triangles;
            var here = Mathf.FloorToInt(rig.head.position.x / 8) + "," + Mathf.FloorToInt(-rig.head.position.z / 8);
            if (!busiest.TryGetValue(here, out var b) || UnityStats.triangles > b.Item2) busiest[here] = (UnityStats.batches, UnityStats.triangles, UnityStats.shadowCasters, rig.head.position);
            mostBatches = Mathf.Max(mostBatches, UnityStats.batches);
            mostTriangles = Mathf.Max(mostTriangles, UnityStats.triangles);
            mostPasses = Mathf.Max(mostPasses, UnityStats.setPassCalls);
        }

        /// <summary>Touches a menu button as a player would, standing in front of the panel.</summary>
        IEnumerator Press(string button, int which = 0)
        {
            var menu = MenuPanel.Instance;
            if (menu.ButtonNames.Count(n => n == button) <= which) { Check("Button " + button + " exists", false); yield break; }
            var at = menu.ButtonPlace(button, which);
            Stand(new Vector3(at.x, 0, at.z + .45f), 180);
            rig.robotRightGrip = false;
            rig.leftHand.position = rig.head.position + new Vector3(0, -.3f, .3f);
            for (var end = Time.time + .4f; Time.time < end;) { rig.rightHand.position = at + Vector3.forward * .3f; yield return null; }
            for (var end = Time.time + .12f; Time.time < end;) { rig.rightHand.position = at; yield return null; }
            for (var end = Time.time + .1f; Time.time < end;) { rig.rightHand.position = at + Vector3.forward * .3f; yield return null; }
        }

        IEnumerator Menu()
        {
            var menu = MenuPanel.Instance;
            Check("Menu is in the lobby", menu != null && menu.Current == MenuPanel.Page.Main);
            if (menu == null) yield break;
            yield return new WaitForSeconds(.5f);
            Stand(menu.transform.position + new Vector3(0, -.95f, 1.15f), 180);
            rig.rightHand.position = rig.leftHand.position = rig.head.position + new Vector3(0, -.6f, .3f);
            yield return new WaitForSeconds(.3f);
            ScreenCapture.CaptureScreenshot("Logs/renders/menu.png");
            yield return new WaitForSeconds(.2f);

            yield return Press("Settings");
            Check("Settings page opens", menu.Current == MenuPanel.Page.Settings);
            if (menu.Current == MenuPanel.Page.Settings)
            {
                float v = GameSettings.Vignette, b = GameSettings.BrightnessSlider, s = GameSettings.ScareVolume, o = GameSettings.VoiceVolume;
                bool f = GameSettings.ReducedFlashing, m = GameSettings.MicrophoneOn;
                yield return Press("Flashing: " + (f ? "reduced" : "full"));
                yield return Press("Microphone: " + (m ? "on" : "off"));
                Check("Flashing and microphone switches work", GameSettings.ReducedFlashing != f && GameSettings.MicrophoneOn != m);
                GameSettings.Vignette = GameSettings.BrightnessSlider = GameSettings.ScareVolume = GameSettings.VoiceVolume = .5f;
                for (var row = 0; row < 4; row++) yield return Press("+", row);
                Check("Vignette, brightness, jumpscare and voice go up", new[] { GameSettings.Vignette, GameSettings.BrightnessSlider, GameSettings.ScareVolume, GameSettings.VoiceVolume }.All(x => Mathf.Abs(x - .6f) < .01f));
                for (var row = 0; row < 4; row++) yield return Press("-", row);
                Check("They go down again", new[] { GameSettings.Vignette, GameSettings.BrightnessSlider, GameSettings.ScareVolume, GameSettings.VoiceVolume }.All(x => Mathf.Abs(x - .5f) < .01f));
                ScreenCapture.CaptureScreenshot("Logs/renders/menu-settings.png");
                yield return null;
                GameSettings.Vignette = v; GameSettings.BrightnessSlider = b; GameSettings.ScareVolume = s; GameSettings.VoiceVolume = o;
                GameSettings.ReducedFlashing = f; GameSettings.MicrophoneOn = m;
            }
            yield return Press("Back");
            yield return Press("Players");
            Check("Players page opens", menu.Current == MenuPanel.Page.Players);
            yield return Press("Back");
            yield return Press("Join with a code");
            Check("Join page has every letter and number", menu.Current == MenuPanel.Page.Join && menu.ButtonNames.Count(n => n.Length == 1) == 36);
            foreach (var k in "QH7") yield return Press(k.ToString());
            yield return Press("Delete");
            Check("Room code can be typed and corrected", menu.Code == "QH", menu.Code);
            yield return Press("Back");
            Check("Back returns to the first page", menu.Current == MenuPanel.Page.Main);
        }

        IEnumerator Poke(string key)
        {
            var pc = RoomComputer.Instance;
            if (!pc.KeyNames.Contains(key)) { Check("Computer key " + key + " exists", false); yield break; }
            var at = pc.KeyPlace(key);
            Stand(new Vector3(at.x, 0, at.z + .42f), 180);
            rig.leftHand.position = rig.head.position + new Vector3(0, -.3f, .4f);
            for (var i = 0; i < 6; i++) { rig.rightHand.position = at + pc.Outward * .16f; yield return null; yield return new WaitForFixedUpdate(); }
            for (var i = 0; i < 6; i++) { rig.rightHand.position = at; yield return null; yield return new WaitForFixedUpdate(); }
            for (var i = 0; i < 4; i++) { rig.rightHand.position = at + pc.Outward * .16f; yield return null; yield return new WaitForFixedUpdate(); }
        }

        IEnumerator Computer()
        {
            var pc = RoomComputer.Instance;
            Check("Room computer is in the lobby with every letter and number", pc != null && pc.KeyNames.Count(n => n.Length == 1) == 36);
            if (pc == null) yield break;
            yield return Poke("CLEAR");
            foreach (var k in "QH7B") yield return Poke(k.ToString());
            Check("Computer types what is pressed", pc.Typed == "QH7B", pc.Typed);
            yield return Poke("DEL");
            Check("Computer deletes", pc.Typed == "QH7", pc.Typed);
            yield return Poke("JOIN");
            Check("Computer refuses a short code", !GameSession.Instance.Busy && pc.ScreenText.Contains("6 letters"));
            foreach (var k in "2WXZ") yield return Poke(k.ToString());
            Check("Computer stops at 6 characters", pc.Typed == "QH72WX", pc.Typed);
            Stand(pc.transform.position + new Vector3(0, .25f, .95f), 180);
            rig.rightHand.position = rig.leftHand.position = rig.head.position + new Vector3(0, -.8f, .3f);
            rig.head.localRotation = Quaternion.Euler(12, rig.head.localEulerAngles.y, 0);
            yield return new WaitForSeconds(.5f);
            ScreenCapture.CaptureScreenshot("Logs/renders/computer.png");
            yield return new WaitForSeconds(.2f);
            rig.head.localRotation = Quaternion.identity;
            yield return Poke("CLEAR");
            Check("Computer clears", pc.Typed == "", pc.Typed);
        }

        /// <summary>Without the online service set up, asking for a room must say so and leave a working solo game.</summary>
        IEnumerator NoService()
        {
            if (!string.IsNullOrEmpty(Application.cloudProjectId)) yield break;
            yield return Poke("HOST ROOM");
            Check("Computer starts opening a room", GameSession.Instance.Busy);
            yield return Until(() => !GameSession.Instance.Busy, 25);
            yield return Until(() => PlayerAvatar.Local != null && RoundManager.Instance != null && RoundManager.Instance.IsSpawned, 8);
            Check("A failed room returns to solo and says why", !GameSession.Instance.Busy && PlayerAvatar.Local != null && GameSession.Instance.Status.Contains("solo"), GameSession.Instance.Status);
        }

        void OnEnable() => Application.logMessageReceived += Log;
        void OnDisable() => Application.logMessageReceived -= Log;

        void Log(string text, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            errors++;
            if (errors <= 8) report.AppendLine("ERROR " + text + " | " + stack.Split('\n').FirstOrDefault(l => l.Contains("QuietHands")));
            // An error in the robot itself ends its script, so there is nothing left to wait for.
            if (type == LogType.Exception && stack.Contains("QuietHands.Testing.RoundBot+<")) Finish();
        }

        void Check(string what, bool ok, string detail = "")
        {
            if (!ok) failures++;
            report.AppendLine((ok ? "PASS " : "FAIL ") + what + (detail == "" ? "" : " (" + detail + ")"));
        }

        IEnumerator Until(System.Func<bool> done, float seconds)
        {
            var end = Time.time + seconds;
            while (!done() && Time.time < end) yield return null;
        }

        void Stand(Vector3 floor, float yaw = 0)
        {
            rig.Move.Frozen = true;
            rig.Move.Teleport(floor, yaw);
            Physics.SyncTransforms();
        }

        /// <summary>Stands within reach of a point and puts the right hand on it.</summary>
        IEnumerator Reach(Vector3 at, bool grip)
        {
            Stand(new Vector3(at.x, at.y - .95f, at.z) + Vector3.back * .35f);
            rig.robotRightGrip = grip;
            rig.leftHand.position = rig.head.position + Vector3.down * .3f;
            rig.rightHand.position = at;
            for (var i = 0; i < 12; i++) { rig.rightHand.position = at; yield return null; }
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;
            yield return Until(() => PlayerAvatar.Local != null && RoundManager.Instance != null && RoundManager.Instance.IsSpawned, 15);
            rig = PlayerRig.Instance;
            round = RoundManager.Instance;
            if (PlayerAvatar.Local == null || round == null) { Check("Solo game starts", false); Finish(); yield break; }
            rig.robot = true;
            round.monster.Changed += h => hunts.Add(h);
            Check("Solo game starts", true);
            yield return new WaitForSeconds(.5f);
            var p = PlayerAvatar.Local;
            var c = FacilityPlan.Corner(1, 1);
            Check("Player begins in the lobby", p.HeadAt.x > c.x && p.HeadAt.x < c.x + 10 && p.HeadAt.z < c.z && p.HeadAt.z > c.z - 10, p.HeadAt.ToString("F1"));

            yield return Menu();
            yield return Computer();
            yield return HatShop();
            yield return MonsterMode();
            yield return FullRound();
            yield return Hunting();
            yield return Lift();
            yield return Crawler();
            if (frames > 0) report.AppendLine("INFO Drawing per frame: average " + allBatches / frames + " batches, " + allTriangles / frames + " triangles; most " + mostBatches + " batches, " + mostTriangles + " triangles, " + mostPasses + " material changes");
            foreach (var b in busiest.Values.OrderByDescending(b => b.Item2).Take(6)) report.AppendLine("INFO Busy view at " + b.Item4.ToString("F1") + ": " + b.Item1 + " batches, " + b.Item2 + " triangles, " + b.Item3 + " shadow casters");
            foreach (var part in PlayerAvatar.Local.GetComponentsInChildren<MeshFilter>(true).GroupBy(m => m.sharedMesh.name)) report.AppendLine("INFO " + part.Key + " x" + part.Count() + ": " + part.First().sharedMesh.triangles.Length / 3 + " triangles");
            yield return NoService();
            Finish();
        }

        /// <summary>Buys, wears and takes off a hat with a test purse, then puts the player's own purse back.</summary>
        IEnumerator HatShop()
        {
            var shop = Shop.Instance;
            Check("The shop is open", shop != null && shop.signs.Length == Wallet.Hats.Length);
            if (shop == null) yield break;
            var mine = Wallet.Snapshot();
            Wallet.Restore(new[] { 60, 0, 0 });
            IEnumerator Tap(int hat)
            {
                yield return Reach(shop.SignPlace(hat) + shop.SignOut(hat) * .2f, false);
                yield return Reach(shop.SignPlace(hat), false);
                yield return Reach(shop.SignPlace(hat) + shop.SignOut(hat) * .2f, false);
            }
            yield return Tap(6);
            Check("A hat that costs too much is refused", Wallet.Tokens == 60 && !Wallet.Owns(6));
            yield return Tap(2);
            Check("A hat can be bought", Wallet.Tokens == 10 && Wallet.Owns(2) && Wallet.Worn == 2, Wallet.Tokens + " tokens left");
            Check("The ape and the statue wear it", PlayerAvatar.Local.Hat == 2 && shop.statueHats[1].activeSelf && !shop.statueLamp.activeSelf && !PlayerAvatar.Local.headLamp.activeSelf);
            Stand(FacilityPlan.Centre(0, 11f, -3.2f), 75);
            rig.rightHand.position = rig.leftHand.position = rig.head.position + new Vector3(0, -.8f, 0);
            yield return new WaitForSeconds(.4f);
            ScreenCapture.CaptureScreenshot("Logs/renders/shop.png");
            yield return new WaitForSeconds(.2f);
            yield return Tap(2);
            Check("Touching it again takes it off for free", Wallet.Tokens == 10 && Wallet.Worn == 0 && PlayerAvatar.Local.Hat == 0);
            yield return Closet(shop);
            Wallet.Restore(mine);
            Stand(FacilityPlan.Centre(0, 3, 3));
        }

        /// <summary>Bends the fingers, first directly and then with a pretend Quest controller.</summary>
        IEnumerator Fingers()
        {
            var me = PlayerAvatar.Local;
            Stand(FacilityPlan.Centre(0, 25.1f, -2.8f));
            float Reaches(System.Func<Vector3, bool> which) => me.rightHand.GetComponent<MeshFilter>().sharedMesh.vertices.Where(which).Max(v => v.z);
            bool Index(Vector3 v) => v.x < -.040f && v.x > -.066f && v.y > -.035f;
            bool Little(Vector3 v) => v.x > .036f && v.y > -.035f;
            rig.robotRightFingers = new FingerPose(0, 0, 0);
            yield return new WaitForSeconds(.4f);
            float index = Reaches(Index), little = Reaches(Little);
            rig.robotRightFingers = new FingerPose(0, 1, 1);
            yield return new WaitForSeconds(.4f);
            Check("Pointing keeps the first finger straight and folds the little one", Reaches(Index) > index - .02f && Reaches(Little) < little - .03f, "little finger " + (Reaches(Little) - little).ToString("F3"));
            var tip = rig.TouchPoint(false) - rig.Move.right.position;
            Check("A pointing finger presses with its tip", tip.magnitude > .11f && tip.magnitude < .17f, tip.ToString("F2"));
            rig.robotRightFingers = null;

            // A stand-in with the names and types of the Quest Touch controller.
            string Part(string name, string kind) => "{\"name\":\"" + name + "\",\"layout\":\"" + kind + "\"}";
            UnityEngine.InputSystem.InputSystem.RegisterLayout("{\"name\":\"PretendTouch\",\"extend\":\"XRController\",\"controls\":[" + string.Join(",",
                Part("trigger", "Axis"), Part("grip", "Axis"), Part("triggerTouched", "Button"), Part("thumbstickTouched", "Button"), Part("primaryTouched", "Button"), Part("secondaryTouched", "Button"), Part("thumbrestTouched", "Button"), Part("primaryButton", "Button")) + "]}");
            var pad = UnityEngine.InputSystem.InputSystem.AddDevice("PretendTouch");
            UnityEngine.InputSystem.InputSystem.SetDeviceUsage(pad, UnityEngine.InputSystem.CommonUsages.RightHand);
            void Press(string control, float value)
            {
                using (UnityEngine.InputSystem.LowLevel.StateEvent.From(pad, out var change))
                {
                    UnityEngine.InputSystem.InputControlExtensions.WriteValueIntoEvent((UnityEngine.InputSystem.InputControl<float>)pad[control], value, change);
                    UnityEngine.InputSystem.InputSystem.QueueEvent(change);
                }
                UnityEngine.InputSystem.InputSystem.Update();
            }
            rig.Move.Frozen = true;
            rig.robot = false;
            yield return new WaitForSeconds(.4f);
            var f = rig.Fingers(false);
            Check("Controller: nothing touched opens the hand", f.Index < .1f && f.Grip < .2f && f.Thumb < .1f, Say(f));
            Press("triggerTouched", 1); Press("thumbstickTouched", 1);
            yield return new WaitForSeconds(.4f);
            f = rig.Fingers(false);
            Check("Controller: resting fingers bend a little", f.Index > .15f && f.Index < .4f && f.Thumb > .6f, Say(f));
            Press("trigger", 1);
            yield return new WaitForSeconds(.4f);
            f = rig.Fingers(false);
            Check("Controller: the trigger closes only the first finger", f.Index > .9f && f.Grip < .2f, Say(f));
            Press("trigger", 0); Press("triggerTouched", 0); Press("grip", 1);
            yield return new WaitForSeconds(.4f);
            f = rig.Fingers(false);
            Check("Controller: the grip closes the other three", f.Index < .1f && f.Grip > .9f && rig.RightGrip, Say(f));
            Check("Controller: the other hand is not affected", rig.Fingers(true).Grip < .2f, Say(rig.Fingers(true)));
            UnityEngine.InputSystem.InputSystem.RemoveDevice(pad);
            rig.robot = true;
            yield return new WaitForSeconds(.3f);
        }

        static string Say(FingerPose f) => f.Index.ToString("F2") + " " + f.Grip.ToString("F2") + " " + f.Thumb.ToString("F2");

        /// <summary>Tries on a hat that is not owned, looks in the mirror, and walks out without it.</summary>
        IEnumerator Closet(Shop shop)
        {
            var me = PlayerAvatar.Local;
            void Face()
            {
                Stand(FacilityPlan.Centre(0, 25.1f, -2.8f));
                rig.leftHand.position = rig.head.position + new Vector3(-.35f, -.35f, .3f);
                rig.rightHand.position = rig.head.position + new Vector3(.35f, -.15f, .35f);
            }
            yield return Fingers();
            Face();
            rig.robotRightFingers = new FingerPose(0, 1, .75f);
            rig.robotLeftFingers = new FingerPose(1, 1, 0);
            yield return new WaitForSeconds(.4f);
            var twin = Mirror.Instance.Reflection(me);
            var want = new Vector3(me.HeadAt.x, me.HeadAt.y, 2 * FacilityPlan.MirrorZ - me.HeadAt.z);
            Check("You can see yourself in the mirror", twin.HasValue && Vector3.Distance(twin.Value, want) < .05f, twin.HasValue ? twin.Value.ToString("F1") : "no reflection");
            var tokens = Wallet.Tokens;
            yield return Reach(shop.TryPlace(9), false);
            Check("Touching a closet hat puts it on for free", me.Hat == 9 && shop.Trying == 9 && !Wallet.Owns(9) && Wallet.Tokens == tokens, "wearing " + me.Hat);
            Face();
            yield return new WaitForSeconds(.4f);
            Check("The mirror shows the hat", Mirror.Instance.ReflectedHat(me) == 9, "hat " + Mirror.Instance.ReflectedHat(me));
            ScreenCapture.CaptureScreenshot("Logs/renders/mirror.png");
            yield return new WaitForSeconds(.3f);
            rig.robotRightFingers = rig.robotLeftFingers = null;
            Stand(FacilityPlan.Centre(0, 25.2f, -2.5f), 90);
            yield return new WaitForSeconds(.3f);
            ScreenCapture.CaptureScreenshot("Logs/renders/closet.png");
            yield return new WaitForSeconds(.3f);
            Stand(FacilityPlan.Centre(0, 11f, -3.2f), 75);
            yield return new WaitForSeconds(.4f);
            Check("Leaving the room puts the hat back", me.Hat == 0 && shop.Trying == 0 && !Mirror.Instance.Reflection(me).HasValue);
        }

        /// <summary>Plays the monster on all three maps: catches everyone on the first, runs out of time on the second.</summary>
        IEnumerator MonsterMode()
        {
            var hunt = HuntGame.Instance;
            Check("Monster mode is ready", hunt != null && hunt.IsSpawned && hunt.bots.Length == 4);
            if (hunt == null) yield break;
            var mine = Wallet.Snapshot();
            int owed = 0, mostCaught = 0;
            hunt.Finished += (monster, won, caught) => { owed += caught * 10 + (won ? 20 : 0); mostCaught = Mathf.Max(mostCaught, caught); };
            for (var map = 0; map < 3; map++)
            {
                var name = HuntGame.MapNames[map];
                for (var tries = 0; tries < 3 && hunt.Map.Value != map; tries++)
                {
                    yield return Reach(hunt.mapButton.position, false);
                    yield return Reach(FacilityPlan.Centre(0, 4, -4) + Vector3.up, false);
                }
                Check("The map button picks " + name, hunt.Map.Value == map && hunt.mapText.text.Contains(name));
                // The last map is played as the other monster.
                if (map == 2)
                {
                    yield return Reach(hunt.kindButton.position, false);
                    yield return Reach(FacilityPlan.Centre(0, 4, -4) + Vector3.up, false);
                    Check("The green button picks the Crawler", hunt.Kind.Value == 1 && hunt.kindText.text.Contains("CRAWLER"));
                    Stand(FacilityPlan.Centre(0, 5.2f, -5.2f), 0);
                    yield return new WaitForSeconds(.3f);
                    ScreenCapture.CaptureScreenshot("Logs/renders/monster-buttons.png");
                    yield return new WaitForSeconds(.2f);
                }
                yield return Reach(hunt.monsterButton.position, false);
                yield return Until(() => hunt.Stage.Value == HuntStage.Hiding, 2);
                yield return new WaitForSeconds(1);
                var area = FacilityPlan.Arena(map);
                bool Inside(Vector3 p) => area.Contains(new Vector2Int(Mathf.FloorToInt(p.x / FacilityPlan.Cell), Mathf.FloorToInt(-p.z / FacilityPlan.Cell)));
                Check(name + ": you become the monster on the right map", hunt.LocalIsMonster && Inside(rig.head.position), rig.head.position.ToString("F1"));
                Check(name + ": 4 computer apes hide there", hunt.bots.All(b => b.Playing && Inside(b.HeadAt)) && hunt.Left.Value == 4);
                Check(name + ": the monster must wait", rig.Move.Frozen);
                Check(name + ": only this map is drawn", hunt.Drawn == map && hunt.maps[map].pieces.Length > 5 && hunt.maps[map].pieces.All(r => r.enabled) && !hunt.main.pieces.Any(r => r.enabled));
                round.StartRound();
                Check(name + ": a normal round cannot start now", round.State.Value == Phase.Lobby);
                yield return new WaitForSeconds(2);
                ScreenCapture.CaptureScreenshot("Logs/renders/hunt-" + (map + 1) + ".png");
                yield return new WaitForSeconds(.2f);
                hunt.SkipTime();
                yield return Until(() => hunt.Stage.Value == HuntStage.Hunting, 2);
                var bot = hunt.bots[0];
                var at = bot.HeadAt;
                var pings = hunt.PingsSeen;
                Stand(bot.transform.position + bot.transform.forward * -1.6f);
                rig.leftHand.position = rig.rightHand.position = rig.head.position;
                yield return Until(() => bot.Running, 3);
                var ran = bot.Running;
                ScreenCapture.CaptureScreenshot("Logs/renders/chase-" + (map + 1) + ".png");
                yield return new WaitForSeconds(2.5f);
                Check(name + ": an ape runs when it is found", ran && Vector3.Distance(at, bot.HeadAt) > 1.5f, Vector3.Distance(at, bot.HeadAt).ToString("F1") + " m");
                Check(name + ": its noise glows for the monster", hunt.PingsSeen > pings, (hunt.PingsSeen - pings) + " glows");
                yield return Powers(hunt, name);
                if (map == 1)
                {
                    hunt.SkipTime();
                    yield return Until(() => hunt.Stage.Value == HuntStage.Over, 2);
                    Check(name + ": apes win when time runs out", hunt.Stage.Value == HuntStage.Over && !hunt.MonsterWon.Value);
                }
                else
                {
                    foreach (var b in hunt.bots)
                        for (var end = Time.time + 4; Time.time < end && b.Playing;)
                        {
                            Stand(new Vector3(b.HeadAt.x, b.transform.position.y, b.HeadAt.z - .5f));
                            rig.leftHand.position = rig.rightHand.position = b.HeadAt;
                            yield return null;
                        }
                    yield return Until(() => hunt.Stage.Value == HuntStage.Over, 2);
                    Check(name + ": catching every ape wins", hunt.Stage.Value == HuntStage.Over && hunt.MonsterWon.Value, hunt.Left.Value + " left");
                }
                yield return Until(() => hunt.Stage.Value == HuntStage.Off, 9);
                yield return new WaitForSeconds(.3f);
                Check(name + ": back to the lobby with a normal view", hunt.Stage.Value == HuntStage.Off && FacilityPlan.Safe(rig.head.position) && rig.torch.range > 12 && hunt.Drawn == -1 && hunt.main.pieces.All(r => r.enabled) && !rig.Move.Frozen && !hunt.bots.Any(b => b.Playing));
            }
            hunt.Kind.Value = 0;
            Check("Playing earns tokens", mostCaught == 4 && owed >= 120 && Wallet.Tokens == mine[0] + owed, (Wallet.Tokens - mine[0]) + " tokens");
            Wallet.Restore(mine);
        }

        /// <summary>The lunge must throw the player forward, and the screech must show everyone nearby.</summary>
        IEnumerator Powers(HuntGame hunt, string name)
        {
            var spot = HuntGame.Spots(hunt.Map.Value).OrderByDescending(s => Enumerable.Range(0, 8).Max(i => Physics.SphereCast(s + Vector3.up * .9f, .25f, Quaternion.Euler(0, i * 45, 0) * Vector3.forward, out var h, 12) ? h.distance : 12)).First();
            var way = Enumerable.Range(0, 8).Select(i => i * 45f).OrderByDescending(a => Physics.SphereCast(spot + Vector3.up * .9f, .25f, Quaternion.Euler(0, a, 0) * Vector3.forward, out var h, 12) ? h.distance : 12).First();
            Stand(spot + Vector3.up * .05f, way);
            rig.leftHand.localPosition = new Vector3(-.25f, .6f, .25f);
            rig.rightHand.localPosition = new Vector3(.25f, .6f, .25f);
            rig.Move.Frozen = false;
            yield return new WaitForSeconds(.3f);
            var from = rig.head.position;
            rig.robotRightTrigger = true;
            yield return null;
            yield return null;
            rig.robotRightTrigger = false;
            yield return new WaitForSeconds(.6f);
            var far = Vector3.ProjectOnPlane(rig.head.position - from, Vector3.up).magnitude;
            Check(name + ": the lunge throws you forward", far > 2 && far < 7, far.ToString("F1") + " m");
            var lunges = hunt.Lunges;
            rig.robotRightTrigger = true;
            yield return null;
            yield return null;
            rig.robotRightTrigger = false;
            Check(name + ": the lunge needs a rest", hunt.Lunges == lunges);

            var near = hunt.bots.Where(b => b.Playing).OrderBy(b => Vector3.Distance(b.HeadAt, rig.head.position)).First();
            Stand(near.transform.position + Vector3.back * .9f);
            var pings = hunt.PingsSeen;
            rig.robotLeftTrigger = true;
            yield return new WaitForSeconds(.4f);
            rig.robotLeftTrigger = false;
            Check(name + ": a screech shows everyone nearby", hunt.PingsSeen > pings, (hunt.PingsSeen - pings) + " glows");
            ScreenCapture.CaptureScreenshot("Logs/renders/screech-" + (hunt.Map.Value + 1) + ".png");
            yield return new WaitForSeconds(.3f);
        }

        IEnumerator FullRound()
        {
            yield return Reach(round.startButton.position, false);
            yield return Until(() => round.State.Value == Phase.FindFuses, 2);
            Check("Lobby button starts the round", round.State.Value == Phase.FindFuses);
            yield return null;
            Check("The goal is shown", ObjectiveHint.Instance != null && ObjectiveHint.Instance.Shown.Contains("3 fuses"));
            round.monster.Rest(); round.crawler.Rest();

            yield return SwingDoors();

            var fuses = round.items.Where(i => i.kind == ItemKind.Fuse).OrderByDescending(i => i.At.y).ToList();
            Check("One fuse is on a deep floor", fuses.Count(x => x.At.y < -8) == 1, fuses.Last().At.ToString("F1"));
            var gaps = from a in fuses from b in fuses where a != b select Vector3.Distance(a.At, b.At);
            Check("Three fuses appear, spread out", fuses.Count == 3 && fuses.All(f => f.Available) && gaps.Min() > 5, "closest pair " + gaps.Min().ToString("F1") + " m");
            Check("Lower level is locked", round.blastDoor.position.y < 1 && round.shaftGrates.All(g => g.activeSelf));

            for (var i = 0; i < fuses.Count; i++)
            {
                yield return Reach(fuses[i].At, true);
                yield return Until(() => fuses[i].Held, 1);
                Check("Pick up fuse " + (i + 1), fuses[i].Held, "at " + fuses[i].At.ToString("F1"));
                if (i == 0)
                {
                    // Let go with the hand pushed under the floor, which must not lose the fuse.
                    rig.rightHand.position = new Vector3(rig.head.position.x, fuses[i].At.y - .5f, rig.head.position.z);
                    for (var f = 0; f < 4; f++) yield return null;
                    rig.robotRightGrip = false;
                    yield return new WaitForSeconds(1.2f);
                    Check("A fuse let go inside the floor is not lost", fuses[i].Available && !fuses[i].Held && fuses[i].At.y > -.6f && FacilityPlan.At(0, Mathf.FloorToInt(fuses[i].At.x / 2), Mathf.FloorToInt(-fuses[i].At.z / 2)) != '#', "at " + fuses[i].At.ToString("F1"));
                    yield return Reach(fuses[i].At, true);
                    yield return Until(() => fuses[i].Held, 1);
                }
                yield return Reach(round.fuseBox.position + Vector3.back * .25f, true);
                yield return Until(() => round.Fuses.Value == i + 1, 1);
                Check("Fuse " + (i + 1) + " fits the box", round.Fuses.Value == i + 1);
            }
            Check("Generator is ready", round.State.Value == Phase.StartGenerator);
            yield return Reach(round.lever.position + Vector3.up * .35f, true);
            yield return Until(() => round.State.Value == Phase.FindKeycard, 2);
            Check("Lever starts the generator", round.State.Value == Phase.FindKeycard && round.Powered);

            var card = round.items.First(i => i.kind == ItemKind.Keycard);
            Check("Keycard appears", card.Available, "at " + card.At.ToString("F1"));
            yield return Reach(card.At, true);
            yield return Until(() => card.Held, 1);
            Check("Pick up the keycard", card.Held);
            yield return Reach(round.keyReader.position + Vector3.forward * .15f, true);
            yield return Until(() => round.State.Value == Phase.Escape, 2);
            Check("Keycard opens the lower level", round.State.Value == Phase.Escape && round.shaftGrates.All(g => !g.activeSelf));
            yield return new WaitForSeconds(3.5f);
            Check("Blast door lifts out of the way", round.blastDoor.position.y > 2.2f, "raised " + round.blastDoor.position.y.ToString("F2") + " m");

            Stand(round.lift.position);
            yield return Until(() => round.State.Value == Phase.Won, 6);
            Check("Standing on the lift wins the round", round.State.Value == Phase.Won);
            yield return Until(() => round.State.Value == Phase.Lobby, 12);
            yield return new WaitForSeconds(.3f);
            Check("Everyone returns to the lobby afterwards", round.State.Value == Phase.Lobby && PlayerAvatar.Local.HeadAt.y > -1 && PlayerAvatar.Local.HeadAt.x < 12 && round.Fuses.Value == 0);
        }

        static HallDoor DoorAt(int col, int row) => FindObjectsOfType<HallDoor>().OrderBy(d => Vector3.Distance(d.transform.position, FacilityPlan.Centre(0, col, row))).First();

        /// <summary>Moves the player through a door at a steady speed and reports the loudest noise the monster could hear.</summary>
        IEnumerator Through(HallDoor door, float speed, System.Action<float> heard)
        {
            var loudest = 0f;
            void Hear(Vector3 at, float radius, PlayerAvatar who) { if (Vector3.Distance(at, door.transform.position) < 2) loudest = Mathf.Max(loudest, radius); }
            Noise.Made += Hear;
            var way = door.transform.forward;
            var widest = 0f;
            rig.leftHand.position = rig.rightHand.position = rig.head.position;
            for (var gone = -1.9f; gone < 1.9f; gone += speed * Time.deltaTime)
            {
                Stand(door.transform.position + way * gone);
                rig.leftHand.position = rig.rightHand.position = rig.head.position;
                yield return null;
                if (Mathf.Abs(gone) < .3f) widest = Mathf.Max(widest, door.Open);
            }
            Noise.Made -= Hear;
            Check("Doors swing wide at " + speed + " m/s", widest > .8f, "opened " + widest.ToString("F2"));
            heard(loudest);
        }

        IEnumerator SwingDoors()
        {
            var all = FindObjectsOfType<HallDoor>();
            var door = DoorAt(5, 7);
            Stand(FacilityPlan.Centre(0, 3, 3));
            rig.leftHand.position = rig.rightHand.position = rig.head.position;
            yield return new WaitForSeconds(2);
            Check("Every door starts shut", all.Length > 40 && all.All(d => d.Open < .01f), all.Length + " doors");
            var middle = door.transform.position + Vector3.up * 1.2f;
            Check("Shut doors block the view", Physics.Linecast(middle - door.transform.forward, middle + door.transform.forward + door.transform.right * .3f));
            float slow = -1, fast = -1;
            yield return Through(door, 1.2f, r => slow = r);
            Check("Easing through a door is quiet", slow == 0, "carries " + slow + " m");
            Stand(FacilityPlan.Centre(0, 3, 3));
            yield return Until(() => door.Open <= 0, 4);
            Check("Doors fall shut again", door.Open <= 0);
            yield return new WaitForSeconds(.3f);
            yield return Through(door, 4.5f, r => fast = r);
            Check("Crashing through a door is loud", fast >= 8, "carries " + fast.ToString("F0") + " m");
            Stand(door.transform.position - door.transform.forward * 2.2f, door.transform.eulerAngles.y);
            yield return new WaitForSeconds(1.8f);
            ScreenCapture.CaptureScreenshot("Logs/renders/door-shut.png");
            yield return null;
            Stand(door.transform.position - door.transform.forward * .8f, door.transform.eulerAngles.y);
            yield return new WaitForSeconds(.5f);
            ScreenCapture.CaptureScreenshot("Logs/renders/door-open.png");
            yield return null;
        }

        /// <summary>A thrown bottle must break, and pull the monster to the noise.</summary>
        IEnumerator Bottle()
        {
            var bottle = round.items.FirstOrDefault(i => i.kind == ItemKind.Bottle && i.Available);
            Check("Bottles are placed", round.items.Count(i => i.kind == ItemKind.Bottle && i.Available) == 6);
            if (bottle == null) yield break;
            yield return Reach(bottle.At, true);
            yield return Until(() => bottle.Held, 1);
            Check("Pick up a bottle", bottle.Held);
            Stand(Beside(round.monster.transform.position, 6, 9));
            var hand = rig.head.position + new Vector3(.2f, .1f, -.2f);
            for (var i = 0; i < 4; i++) { rig.rightHand.position = hand; yield return null; }
            for (var t = 0f; t < .12f; t += Time.deltaTime) { hand += new Vector3(0, .15f, 1) * 5 * Time.deltaTime; rig.rightHand.position = hand; yield return null; }
            hunts.Clear();
            rig.robotRightGrip = false;
            yield return Until(() => !bottle.Available, 3);
            yield return new WaitForSeconds(.1f);
            Check("A thrown bottle breaks", !bottle.Available && SoundDirector.Instance.Played.ContainsKey("glass_break"));
            var monster = round.monster;
            Check("The bottle lures the monster without a chase", monster.State.Value == Hunt.Investigate && !hunts.Contains(Hunt.Warning), monster.State.Value + " " + string.Join(">", hunts));

            // Thrown during a chase, it draws the monster off someone who keeps quiet.
            var me = PlayerAvatar.Local;
            Stand(Beside(monster.transform.position, 5, 8));
            yield return null;
            yield return null;
            me.MakeNoiseServerRpc(me.HeadAt, 18);
            yield return Until(() => monster.State.Value == Hunt.Chase, 6);
            var chasing = monster.State.Value == Hunt.Chase;
            Stand(Beside(monster.transform.position, 14, 20));
            yield return null;
            yield return null;
            var decoy = Beside(monster.transform.position, 6, 9);
            Noise.Emit(decoy, 20, null);
            var before = Vector3.Distance(monster.transform.position, decoy);
            yield return new WaitForSeconds(1.2f);
            var after = Vector3.Distance(monster.transform.position, decoy);
            Check("A bottle draws it off during a chase", chasing && after < before - 1.5f && !me.Caught.Value, before.ToString("F1") + " to " + after.ToString("F1") + " m");
            yield return Until(() => monster.State.Value != Hunt.Chase && monster.State.Value != Hunt.Warning, 12);
        }

        IEnumerator NewRound()
        {
            if (round.State.Value != Phase.Lobby) yield return Until(() => round.State.Value == Phase.Lobby, 15);
            rig.robotRightGrip = false;
            round.StartRound();
            Stand(FacilityPlan.Centre(0, 3, 3));
            Time.timeScale = 4;
            yield return new WaitForSeconds(8.2f);
            Time.timeScale = 1;
        }

        IEnumerator Hunting()
        {
            var monster = round.monster;
            var me = PlayerAvatar.Local;

            yield return Comeback();

            // It patrols by itself.
            yield return NewRound();
            me.Respawns.Value = 0;
            var from = monster.transform.position;
            float walked = 0;
            Time.timeScale = 3;
            for (var t = 0f; t < 12; t += Time.deltaTime) { walked += Vector3.Distance(from, monster.transform.position); from = monster.transform.position; yield return null; }
            Time.timeScale = 1;
            Check("Monster patrols", walked > 5, walked.ToString("F1") + " m in 12 s");

            // It pushes through doors.
            var door = DoorAt(22, 16);
            monster.GetComponent<UnityEngine.AI.NavMeshAgent>().Warp(FacilityPlan.Centre(0, 20, 16.6f));
            var visits = door.MonsterVisits;
            var widest = 0f;
            Noise.Emit(FacilityPlan.Centre(0, 24.6f, 16.2f) + Vector3.up, 30, null);
            for (var end = Time.time + 9; Time.time < end && widest < .95f;) { widest = Mathf.Max(widest, door.Open); yield return null; }
            Check("The monster pushes through doors", door.MonsterVisits > visits && widest > .8f, "opened " + widest.ToString("F2"));
            yield return Until(() => monster.State.Value == Hunt.Patrol, 40);

            // It listens: silent, still, and hearing further than usual.
            Stand(FacilityPlan.Centre(0, 3, 3));
            monster.ListenNow();
            yield return null;
            yield return null;
            var quiet = monster.transform.position;
            Check("It stops to listen", monster.State.Value == Hunt.Listen);
            yield return new WaitForSeconds(1);
            Check("It stands still while it listens", Vector3.Distance(quiet, monster.transform.position) < .6f);
            var faint = Beside(monster.transform.position, 8, 12);
            var ears = monster.transform.position + Vector3.up * 1.9f;
            var span = Vector3.Distance(ears, faint);
            var wall = Physics.Linecast(ears, faint + (ears - faint).normalized * .25f, ~0, QueryTriggerInteraction.Ignore) ? .62f : 1;
            // Too faint to hear on patrol, but not while it listens.
            Noise.Emit(faint, span / wall / 1.3f, null);
            yield return null;
            Check("It hears further while it listens", monster.State.Value == Hunt.Investigate, monster.State.Value + ", " + span.ToString("F1") + " m");
            yield return Until(() => monster.State.Value == Hunt.Patrol, 40);

            // Noise in the lobby is safe.
            hunts.Clear();
            me.MakeNoiseServerRpc(me.HeadAt, 18);
            yield return new WaitForSeconds(.3f);
            Check("Lobby noise is ignored", !hunts.Contains(Hunt.Warning) && !hunts.Contains(Hunt.Investigate));

            // Staying silent nearby is survivable.
            var spot = Beside(monster.transform.position, 3.5f, 5f);
            Stand(spot);
            hunts.Clear();
            yield return new WaitForSeconds(.8f);
            Check("A silent player a few metres away is not noticed", !hunts.Contains(Hunt.Warning) && !hunts.Contains(Hunt.Chase) && !me.Caught.Value, Vector3.Distance(spot, monster.transform.position).ToString("F1") + " m away");

            // A distant dropped item draws it, without a chase.
            Stand(FacilityPlan.Centre(0, 3, 3));
            hunts.Clear();
            var far = Beside(monster.transform.position, 7, 11);
            Noise.Emit(far, 25, null);
            yield return new WaitForSeconds(.2f);
            Check("A dropped item makes it investigate", hunts.Contains(Hunt.Investigate) && !hunts.Contains(Hunt.Warning), string.Join(">", hunts));
            var before = Vector3.Distance(monster.transform.position, far);
            yield return new WaitForSeconds(2);
            Check("It walks towards the noise", Vector3.Distance(monster.transform.position, far) < before - 1 || before < 2, before.ToString("F1") + " to " + Vector3.Distance(monster.transform.position, far).ToString("F1") + " m");

            yield return Bottle();

            // A hard slap close by: warning, then chase, then caught, then the round is lost.
            spot = Beside(monster.transform.position, 4, 7);
            Stand(spot);
            yield return null;
            yield return null;
            hunts.Clear();
            var scared = false;
            me.JumpScared += () => scared = true;
            var heard = Time.time;
            me.MakeNoiseServerRpc(me.HeadAt, Noise.SlapRadius(4.5f));
            yield return Until(() => hunts.Contains(Hunt.Chase) || me.Caught.Value, 6);
            var warned = Time.time - heard;
            Check("A hard slap gives a warning before the chase", hunts.Count >= 2 && hunts[0] == Hunt.Warning && hunts[1] == Hunt.Chase, string.Join(">", hunts) + ", " + warned.ToString("F1") + " s");
            for (var t = 0f; t < 14 && !me.Caught.Value; t += .5f)
            {
                me.MakeNoiseServerRpc(me.HeadAt, 12);
                yield return new WaitForSeconds(.5f);
            }
            yield return null;
            Check("It catches a player who keeps making noise", me.Caught.Value && scared, string.Join(">", hunts));
            var sound = SoundDirector.Instance;
            var wanted = new[] { "button", "grab", "fuse_in", "lever", "generator_start", "card_ok", "blast_door", "lift", "monster_step", "warning_breath", "lamp_flicker", "growl", "scream", "heartbeat", "drip", "door_creak", "door_slam" };
            var silent = sound == null ? wanted : wanted.Where(w => !sound.Played.ContainsKey(w)).ToArray();
            Check("Every event has its sound", silent.Length == 0, silent.Length == 0 ? wanted.Length + " kinds heard" : "missing " + string.Join(", ", silent));
            var lunging = FindObjectsOfType<Animator>().Where(a => a.gameObject.name.StartsWith("MonsterVisual(Clone)")).ToArray();
            var gap = lunging.Length == 0 ? 99 : lunging.Min(a => Vector3.Distance(a.GetComponentsInChildren<Transform>().First(t => t.name == "head").position, rig.head.position));
            Check("The monster lunges into view", gap < 2, gap.ToString("F2") + " m from the eyes");
            yield return new WaitForSeconds(.45f);
            ScreenCapture.CaptureScreenshot("Logs/renders/jumpscare.png");
            yield return Until(() => round.State.Value == Phase.Lost, 2);
            Check("Losing every player ends the round", round.State.Value == Phase.Lost);
            yield return Until(() => round.State.Value == Phase.Lobby, 12);
            yield return new WaitForSeconds(.2f);
            Check("Caught players are back in the lobby", round.State.Value == Phase.Lobby && !me.Caught.Value);
            yield return new WaitForSeconds(1);
            Check("The round is summed up in the lobby", ObjectiveHint.Instance.Shown.Contains("You lasted"), ObjectiveHint.Instance.Shown.Replace('\n', ' '));
        }

        void Grips(bool on) => rig.robotLeftGrip = rig.robotRightGrip = on;

        /// <summary>Hiding in a locker the monster looks into, waiting without anyone to watch, and coming back.</summary>
        IEnumerator Comeback()
        {
            var monster = round.monster;
            var me = PlayerAvatar.Local;
            yield return NewRound();
            Check("A round gives two respawns", me.Respawns.Value == 2);
            var at = rig.head.position;
            rig.Move.Frozen = true;
            yield return new WaitForSeconds(2);
            Check("Being held still does not sink you into the floor", Vector3.Distance(at, rig.head.position) < .005f, Vector3.Distance(at, rig.head.position).ToString("F3") + " m");

            Check("The monster knows the lockers", round.lockers.Length > 20 && round.lockers.Length == round.lockerMiddles.Length, round.lockers.Length + " lockers");
            var which = Enumerable.Range(0, round.lockers.Length).Where(i => round.lockers[i].y > -1 && UnityEngine.AI.NavMesh.SamplePosition(round.lockers[i], out var h, .4f, 1)).OrderBy(i => Vector3.Distance(round.lockers[i], monster.transform.position)).First();
            var front = round.lockers[which];
            var inside = round.lockerMiddles[which];
            Stand(inside, Quaternion.LookRotation(front - inside).eulerAngles.y);
            rig.leftHand.position = rig.rightHand.position = rig.head.position + Vector3.down * .3f;
            var before = monster.LockersChecked;
            Time.timeScale = 2;
            monster.SearchLockers(front);
            yield return Until(() => me.Caught.Value, 40);
            Time.timeScale = 1;
            Check("It opens a locker and finds who is inside", me.Caught.Value && monster.LockersChecked > before, (monster.LockersChecked - before) + " looked into");
            if (!me.Caught.Value) me.Catch();
            var view = PlayerView.Instance;
            yield return Until(() => view.Spectating, 5);
            yield return new WaitForSeconds(1);
            Check("With nobody to watch you wait in the lobby, not in the dark", view.Spectating && view.Waiting && FacilityPlan.Safe(rig.head.position) && round.State.Value == Phase.FindFuses, rig.head.position.ToString("F1"));
            Check("You are told what is going on", view.Told.Contains("EVERYONE HAS BEEN CAUGHT") && view.Told.Contains("respawn"), view.Told.Replace('\n', ' '));
            Grips(true);
            yield return new WaitForSeconds(.5f);
            Check("You cannot come back at once", me.Caught.Value);
            Grips(false);
            yield return Until(() => view.Told.Contains("HOLD BOTH GRIPS"), 8);
            Check("The round waits for you", round.Closing.Value > 5 && round.State.Value == Phase.FindFuses, round.Closing.Value + " s");
            ScreenCapture.CaptureScreenshot("Logs/renders/respawn.png");
            yield return new WaitForSeconds(.3f);
            Grips(true);
            yield return Until(() => !me.Caught.Value, 3);
            Grips(false);
            yield return new WaitForSeconds(.8f);
            Check("Holding both grips brings you back", !me.Caught.Value && !view.Spectating && !rig.Move.Frozen && me.Respawns.Value == 1 && FacilityPlan.Safe(rig.head.position) && round.State.Value == Phase.FindFuses, me.Respawns.Value + " left");
            Check("Your body is solid again", rig.GetComponentsInChildren<Collider>().All(c => c.enabled) && round.Closing.Value == 0);
            me.Respawns.Value = 0;
            me.Catch();
            yield return Until(() => round.State.Value == Phase.Lost, 2);
            Check("With no respawns left the round is lost", round.State.Value == Phase.Lost);
            yield return Until(() => round.State.Value == Phase.Lobby, 12);
            yield return new WaitForSeconds(.5f);
        }

        IEnumerator Push(Vector3 at, Vector3 from)
        {
            Stand(from);
            rig.leftHand.position = rig.head.position + Vector3.down * .3f;
            for (var end = Time.time + .35f; Time.time < end;) { rig.rightHand.position = at; yield return null; }
            rig.rightHand.position = rig.head.position + Vector3.down * .3f;
        }

        /// <summary>Rides from the main floor to the wards, the nest and back, with a bottle on the floor of the car.</summary>
        IEnumerator Lift()
        {
            Check("There are three lifts", LiftCar.All.Count == 3);
            foreach (var l in LiftCar.All.ToList())
            {
                report.AppendLine("INFO Lift at column " + l.column);
                yield return Ride(l);
                Check("The other lifts stay where they were", LiftCar.All.Where(o => o != l).All(o => o.Stage.Value == LiftStage.Open));
            }
        }

        IEnumerator Ride(LiftCar lift)
        {
            Check("The lift is working", lift != null && lift.IsSpawned && lift.floorButtons.Length == 9);
            if (lift == null) yield break;
            yield return Until(() => lift.Stage.Value == LiftStage.Open, 9);
            var bottle = round.items.First(i => i.kind == ItemKind.Bottle);
            bottle.Place(lift.Middle(lift.Stop.Value) + new Vector3(-.5f, .06f, .5f));
            foreach (var to in new[] { 1, 2, 0 })
            {
                var was = lift.Stop.Value;
                yield return new WaitForSeconds(.8f);
                yield return Push(lift.floorButtons[was * 3 + to].position, lift.Middle(was) + new Vector3(.2f, .02f, -.1f));
                yield return Until(() => lift.Stage.Value == LiftStage.Moving, 4);
                yield return new WaitForSeconds(.3f);
                var door = lift.Middle(was) + new Vector3(0, 1.2f, 0);
                Check("Lift doors shut before it leaves " + LiftCar.Names[was], Physics.Linecast(door, door + Vector3.back * 1.6f));
                yield return Until(() => lift.Stage.Value == LiftStage.Open, 9);
                Check("Only that floor is drawn", HuntGame.Instance.Drawn == (to == 0 ? -1 : to + 2));
                Check("The lift takes you to " + LiftCar.Names[to], lift.Stop.Value == to && lift.Inside(rig.head.position, to), rig.head.position.ToString("F1"));
                Check("A bottle on the floor comes too", lift.Inside(bottle.At, to), bottle.At.ToString("F1"));
                door = lift.Middle(to) + new Vector3(0, 1.2f, 0);
                Check("Its doors open at " + LiftCar.Names[to], !Physics.Linecast(door, door + Vector3.back * 1.6f));
                if (to == 1) { Stand(lift.Middle(1) + new Vector3(-.4f, 0, .4f), 160); yield return new WaitForSeconds(.3f); ScreenCapture.CaptureScreenshot("Logs/renders/lift-inside.png"); yield return null; }
            }
            yield return new WaitForSeconds(.8f);
            yield return Push(lift.callButtons[2].position, lift.Middle(2) + new Vector3(1.3f, 0, -1.5f));
            yield return Until(() => lift.Stage.Value == LiftStage.Open && lift.Stop.Value == 2, 12);
            Check("The call button fetches the lift", lift.Stop.Value == 2);
            bottle.Remove();
            Stand(FacilityPlan.Centre(0, 3, 3));
        }

        /// <summary>The second monster must miss someone still, forgive someone who freezes, and catch someone who runs.</summary>
        IEnumerator Crawler()
        {
            yield return NewRound();
            round.monster.Rest();
            var it = round.crawler;
            var me = PlayerAvatar.Local;
            var seen = new List<Hunt>();
            it.Changed += h => seen.Add(h);
            me.Respawns.Value = 0;
            Check("The second monster is on a deep floor", FacilityPlan.LevelAt(it.transform.position.y) >= 2 && it.State.Value == Hunt.Patrol, it.transform.position.ToString("F1"));
            var from = it.transform.position;
            float walked = 0;
            Time.timeScale = 3;
            for (var t = 0f; t < 12; t += Time.deltaTime) { walked += Vector3.Distance(from, it.transform.position); from = it.transform.position; yield return null; }
            Time.timeScale = 1;
            Check("It prowls", walked > 5, walked.ToString("F1") + " m in 12 s");

            void Hands() => rig.leftHand.position = rig.rightHand.position = rig.head.position + Vector3.down * .3f;
            // Out of its way, in the lobby, while it climbs.
            var climbed = false;
            for (var end = Time.time + 25; Time.time < end && !climbed;) { it.Climb(true); climbed = it.OnCeiling && it.face.position.y - it.transform.position.y > 1.2f; yield return null; }
            yield return new WaitForSeconds(.8f);
            Check("It crawls along the ceiling", climbed, (it.face.position.y - it.transform.position.y).ToString("F1") + " m up");
            if (UnityEngine.AI.NavMesh.SamplePosition(it.transform.position + it.transform.forward * 2.6f, out var under, 2, 1))
            {
                Stand(under.position, Quaternion.LookRotation(Vector3.ProjectOnPlane(it.transform.position - under.position, Vector3.up)).eulerAngles.y);
                Hands();
                rig.head.localRotation = Quaternion.Euler(-38, rig.head.localEulerAngles.y, 0);
                yield return new WaitForSeconds(.25f);
                ScreenCapture.CaptureScreenshot("Logs/renders/crawler-ceiling.png");
                yield return new WaitForSeconds(.15f);
                rig.head.localRotation = Quaternion.identity;
                Stand(FacilityPlan.Centre(0, 3, 3));
            }
            it.Climb(false);
            yield return Until(() => !it.OnCeiling, 2);
            // In front of it, in plain view, but still.
            Vector3 Ahead()
            {
                var eye = it.transform.position + Vector3.up * .95f;
                for (var d = 5f; d > 2.4f; d -= .4f)
                    foreach (var turn in new[] { 0, 15, -15, 30, -30, 45, -45, 60, -60 })
                    {
                        var at = it.transform.position + Quaternion.Euler(0, turn, 0) * it.transform.forward * d;
                        if (!UnityEngine.AI.NavMesh.SamplePosition(at, out var hit, .5f, 1) || Physics.Linecast(eye, hit.position + Vector3.up * .95f) || Physics.CheckSphere(hit.position + Vector3.up * .8f, .3f)) continue;
                        return hit.position;
                    }
                return Beside(it.transform.position, 3, 5);
            }
            Stand(Ahead());
            Hands();
            yield return new WaitForSeconds(.4f);
            me.MakeNoiseServerRpc(me.HeadAt, 18);
            seen.Clear();
            yield return new WaitForSeconds(.7f);
            Check("It is deaf, and misses someone who keeps still", !seen.Contains(Hunt.Warning) && !me.Caught.Value, Vector3.Distance(me.HeadAt, it.transform.position).ToString("F1") + " m away");

            IEnumerator Wave(float seconds, System.Func<bool> done)
            {
                var middle = rig.transform.position;
                for (var t = 0f; t < seconds && !done(); t += Time.deltaTime)
                {
                    rig.transform.position = middle + Vector3.right * Mathf.Sin(t * 9) * .22f;
                    Hands();
                    yield return null;
                }
                rig.transform.position = middle;
                Hands();
            }
            IEnumerator Notice()
            {
                for (var tries = 0; tries < 6 && it.State.Value != Hunt.Warning; tries++)
                {
                    yield return Until(() => it.State.Value == Hunt.Patrol || it.State.Value == Hunt.Search, 15);
                    Stand(Ahead());
                    Hands();
                    yield return new WaitForSeconds(.2f);
                    yield return Wave(1.6f, () => it.State.Value == Hunt.Warning);
                }
            }
            yield return new WaitForSeconds(1);
            seen.Clear();
            yield return Notice();
            Check("It notices movement and stops to stare", seen.Contains(Hunt.Warning) && !me.Caught.Value, string.Join(">", seen));
            var view = Vector3.ProjectOnPlane(it.transform.position - rig.head.position, Vector3.up);
            Stand(rig.head.position + Vector3.down * rig.head.localPosition.y, Quaternion.LookRotation(view).eulerAngles.y);
            Hands();
            yield return new WaitForSeconds(.5f);
            ScreenCapture.CaptureScreenshot("Logs/renders/crawler-stare.png");
            yield return Until(() => it.State.Value != Hunt.Warning, 4);
            Check("Freezing while it stares saves you", it.State.Value == Hunt.Patrol && !seen.Contains(Hunt.Chase) && !me.Caught.Value, string.Join(">", seen));

            Stand(FacilityPlan.Centre(0, 3, 3));
            yield return new WaitForSeconds(2);
            seen.Clear();
            yield return Notice();
            yield return Wave(9, () => me.Caught.Value);
            yield return null;
            Check("Moving while it stares sets it off, and it catches you", me.Caught.Value && seen.Contains(Hunt.Chase) && me.ByCrawler, string.Join(">", seen));
            yield return new WaitForSeconds(.5f);
            var lunge = FindObjectsOfType<Animator>().Any(a => a.gameObject.name.StartsWith("CrawlerVisual(Clone)"));
            Check("The second monster has its own jumpscare", lunge);
            ScreenCapture.CaptureScreenshot("Logs/renders/crawler-scare.png");
            var heard = SoundDirector.Instance.Played;
            Check("It clicks, shrieks and patters", new[] { "crawler_click", "crawler_shriek", "crawler_step" }.All(heard.ContainsKey));
            yield return Until(() => round.State.Value == Phase.Lobby, 15);
            yield return new WaitForSeconds(.5f);
        }

        /// <summary>A floor spot the monster can walk to, within a range of distances and in its line of sight if possible.</summary>
        static Vector3 Beside(Vector3 near, float min, float max)
        {
            var level = FacilityPlan.LevelAt(near.y);
            var best = near + Vector3.right * min;
            var bestScore = float.MaxValue;
            for (var row = 0; row < FacilityPlan.BaseRows; row++)
            for (var col = 0; col < FacilityPlan.Cols; col++)
            {
                if (!FacilityPlan.MonsterAllowed(FacilityPlan.At(level, col, row)) || "dB".IndexOf(FacilityPlan.At(level, col, row)) >= 0) continue;
                var at = FacilityPlan.Centre(level, col, row);
                if (Physics.CheckSphere(at + Vector3.up * .8f, .35f, ~0, QueryTriggerInteraction.Ignore)) continue;
                var d = Vector3.Distance(at, near);
                var score = Mathf.Max(0, min - d) + Mathf.Max(0, d - max) + (Physics.Linecast(near + Vector3.up * 1.7f, at + Vector3.up) ? 3 : 0);
                if (score < bestScore) { bestScore = score; best = at; }
            }
            return best;
        }

        void Finish()
        {
            Time.timeScale = 1;
            Check("No errors while playing", errors == 0, errors + " error(s)");
            report.Insert(0, (failures == 0 ? "ALL PASSED" : failures + " FAILED") + "\n");
            File.WriteAllText(Report, report.ToString());
            Debug.Log("[QH] Round test\n" + report);
            EditorApplication.isPlaying = false;
        }
    }
}
#endif
