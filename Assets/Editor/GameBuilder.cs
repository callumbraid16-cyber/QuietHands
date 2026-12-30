using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.AI;

namespace QuietHands.EditorTools
{
    /// <summary>Puts the player, monster, items and round rules into the finished facility.</summary>
    public static class GameBuilder
    {
        const string AvatarPath = "Assets/Prefabs/PlayerAvatar.prefab";

        [MenuItem("Quiet Hands/4. Build whole game")]
        public static void Run()
        {
            FacilityBuilder.Run();
            var scene = EditorSceneManager.GetActiveScene();
            var avatar = Avatar();
            Network(avatar);
            Player();
            Round();
            Doors();
            Lift();
            Sound();
            Menu();
            Monsters();
            HatShop();
            LightBake.Run();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            // Rooms behind walls are skipped when drawing.
            StaticOcclusionCulling.smallestOccluder = 1;
            StaticOcclusionCulling.smallestHole = .3f;
            StaticOcclusionCulling.backfaceThreshold = 100;
            if (!StaticOcclusionCulling.Compute()) Debug.LogError("[QH] Could not work out which rooms hide each other");
            EditorSceneManager.SaveScene(scene);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scene.path, true) };
            PlayerSettings.runInBackground = true;
            // On PC the game starts the headset itself, so that tests can run without one.
            var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            xr.InitManagerOnStart = false;
            EditorUtility.SetDirty(xr);
            AssetDatabase.SaveAssets();
            FacilityBuilder.Pictures();
            Debug.Log("[QH] Game built");
        }

        static GameObject Piece(string part, Transform parent, string name = null)
        {
            var o = new GameObject(name ?? part, typeof(MeshFilter), typeof(MeshRenderer));
            o.transform.SetParent(parent, false);
            o.GetComponent<MeshFilter>().sharedMesh = FacilityBuilder.MeshOf(part);
            o.GetComponent<MeshRenderer>().sharedMaterials = FacilityBuilder.MaterialsOf(part);
            return o;
        }

        static GameObject Avatar()
        {
            var root = new GameObject("PlayerAvatar", typeof(NetworkObject), typeof(PlayerAvatar));
            var a = root.GetComponent<PlayerAvatar>();
            a.head = Piece("ScoutHead", root.transform).transform;
            a.headLamp = Piece("ScoutLamp", a.head);
            a.torso = Piece("ScoutTorso", root.transform).transform;
            a.rightHand = Piece("ApeFingerHand", root.transform, "RightHand").transform;
            a.leftHand = Piece("ApeFingerHand", root.transform, "LeftHand").transform;
            a.leftHand.localScale = new Vector3(-1, 1, 1);
            a.leftFingers = a.leftHand.gameObject.AddComponent<ApeFingers>();
            a.rightFingers = a.rightHand.gameObject.AddComponent<ApeFingers>();
            Transform Limb(string part, string name) => Piece(part, root.transform, name).transform;
            a.leftUpper = Limb("ScoutUpperArm", "LeftUpperArm");
            a.rightUpper = Limb("ScoutUpperArm", "RightUpperArm");
            a.leftFore = Limb("ScoutForearm", "LeftForearm");
            a.rightFore = Limb("ScoutForearm", "RightForearm");
            a.tinted = root.GetComponentsInChildren<Renderer>().Where(r => r.sharedMaterials.Any(m => m.name == PlayerAvatar.FurName)).ToArray();
            a.hats = Hats(a.head);
            a.hiddenFromSelf = new[] { a.head.gameObject, a.torso.gameObject, a.leftUpper.gameObject, a.rightUpper.gameObject };
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, AvatarPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Where each hat sits on the gorilla: up and forward, in metres.</summary>
        static readonly Dictionary<string, Vector3> Seat = new Dictionary<string, Vector3>
        {
            ["HatHard"] = new Vector3(0, .032f, 0), ["HatBeanie"] = new Vector3(0, .040f, -.004f), ["HatViking"] = new Vector3(0, .046f, 0), ["HatAntlers"] = new Vector3(0, -.006f, -.012f), ["HatParty"] = new Vector3(0, -.012f, 0)
        };

        static GameObject[] Hats(Transform head) => Wallet.Hats.Select(h =>
        {
            var o = Piece(h.Part, head);
            if (Seat.TryGetValue(h.Part, out var at)) o.transform.localPosition = at;
            o.SetActive(false);
            return o;
        }).ToArray();

        static TMPro.TextMeshPro Words(string text, Transform parent, Vector3 at, float width, float height, float size)
        {
            var t = new GameObject("Words").AddComponent<TMPro.TextMeshPro>();
            t.transform.SetParent(parent, false);
            t.transform.localPosition = at;
            t.transform.localRotation = Quaternion.Euler(0, 180, 0);
            t.rectTransform.sizeDelta = new Vector2(width, height);
            t.enableAutoSizing = true;
            t.fontSizeMin = .2f;
            t.fontSizeMax = size * 2.2f;
            t.alignment = TMPro.TextAlignmentOptions.Center;
            t.color = new Color(.92f, .90f, .80f);
            t.text = text;
            return t;
        }

        static GameObject Plate(string name, Transform parent, Vector3 at, Vector3 size, Material m)
        {
            var o = GameObject.CreatePrimitive(PrimitiveType.Cube);
            o.name = name;
            Object.DestroyImmediate(o.GetComponent<Collider>());
            o.transform.SetParent(parent, false);
            o.transform.localPosition = at;
            o.transform.localScale = size;
            o.GetComponent<Renderer>().sharedMaterial = m;
            return o;
        }

        /// <summary>The mode where a player is the monster: its buttons in the lobby, its rules and its computer apes.</summary>
        static void Monsters()
        {
            var hunt = new GameObject("HuntGame", typeof(NetworkObject), typeof(HuntGame)).GetComponent<HuntGame>();
            Transform Knob(string name, float col, string mat)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                b.name = name;
                Object.DestroyImmediate(b.GetComponent<Collider>());
                b.transform.position = FacilityPlan.Centre(0, col, -6.42f) + Vector3.up * 1.1f;
                b.transform.rotation = Quaternion.Euler(90, 0, 0);
                b.transform.localScale = new Vector3(.26f, .05f, .26f);
                b.GetComponent<Renderer>().sharedMaterial = FacilityBuilder.MaterialNamed(mat);
                return b.transform;
            }
            // The game shows and hides these maps itself. Working out hidden rooms goes wrong in them and leaves holes.
            var scenery = new[] { "Facility", "Doors" }.SelectMany(n => GameObject.Find(n).GetComponentsInChildren<MeshRenderer>()).ToLookup(r => FacilityPlan.SceneryAt(r.bounds.center));
            hunt.maps = Enumerable.Range(0, 5).Select(i => new HuntGame.Scenery { pieces = scenery[i].ToArray() }).ToArray();
            hunt.main = new HuntGame.Scenery { pieces = scenery[-1].ToArray() };
            foreach (var r in hunt.maps.SelectMany(m => m.pieces)) GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
            hunt.monsterButton = Knob("MonsterButton", 4, "Red");
            hunt.mapButton = Knob("MapButton", 5.2f, "Yellow");
            var board = new GameObject("MapBoard").transform;
            board.SetPositionAndRotation(FacilityPlan.Centre(0, 5.2f, -6.47f) + Vector3.up * 1.62f, Quaternion.Euler(0, 180, 0));
            Plate("Back", board, Vector3.zero, new Vector3(1.15f, .42f, .03f), Unlit("MenuPlate", new Color(.035f, .04f, .04f)));
            hunt.mapText = Words("", board, new Vector3(0, 0, .02f), 1.1f, .4f, .75f);
            hunt.kindButton = Knob("KindButton", 6.4f, "Green");
            var kinds = new GameObject("KindBoard").transform;
            kinds.SetPositionAndRotation(FacilityPlan.Centre(0, 6.4f, -6.47f) + Vector3.up * 1.62f, Quaternion.Euler(0, 180, 0));
            Plate("Back", kinds, Vector3.zero, new Vector3(1.15f, .42f, .03f), Unlit("MenuPlate", new Color(.035f, .04f, .04f)));
            hunt.kindText = Words("", kinds, new Vector3(0, 0, .02f), 1.1f, .4f, .75f);

            const string path = "Assets/Materials/NoisePing.mat";
            var ping = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (ping == null) AssetDatabase.CreateAsset(ping = new Material(Shader.Find("QuietHands/NoisePing")), path);
            hunt.pingMaterial = ping;

            hunt.bots = Enumerable.Range(0, 4).Select(i =>
            {
                var root = new GameObject("PreyBot " + (i + 1), typeof(NetworkObject), typeof(NavMeshAgent), typeof(PreyBot));
                root.transform.position = new Vector3(0, -60, 0);
                var agent = root.GetComponent<NavMeshAgent>();
                agent.radius = .3f;
                agent.height = 1;
                agent.acceleration = 12;
                agent.updateRotation = false;
                agent.areaMask = 1;
                agent.enabled = false;
                var b = root.GetComponent<PreyBot>();
                b.head = Piece("ScoutHead", root.transform).transform;
                var hatName = new[] { "HatSanta", "HatAntlers", "HatParty", "HatTop" }[i];
                if (Seat.TryGetValue(hatName, out var seat)) Piece(hatName, b.head).transform.localPosition = seat;
                else Piece(hatName, b.head);
                b.torso = Piece("ScoutTorso", root.transform).transform;
                b.rightHand = Piece("ApeFingerHand", root.transform, "RightHand").transform;
                b.leftHand = Piece("ApeFingerHand", root.transform, "LeftHand").transform;
                b.leftHand.localScale = new Vector3(-1, 1, 1);
                b.leftUpper = Piece("ScoutUpperArm", root.transform, "LeftUpperArm").transform;
                b.rightUpper = Piece("ScoutUpperArm", root.transform, "RightUpperArm").transform;
                b.leftFore = Piece("ScoutForearm", root.transform, "LeftForearm").transform;
                b.rightFore = Piece("ScoutForearm", root.transform, "RightForearm").transform;
                foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return b;
            }).ToArray();
        }

        /// <summary>Hats on stands, a sign to touch under each, and an ape statue that shows what you wear.</summary>
        static void HatShop()
        {
            var shop = new GameObject("Shop").AddComponent<Shop>();
            shop.signUp = Unlit("MenuButton", new Color(.12f, .17f, .17f));
            shop.signDown = Unlit("MenuButtonDown", new Color(.5f, .26f, .08f));
            var plate = Unlit("MenuPlate", new Color(.035f, .04f, .04f));
            shop.signs = Wallet.Hats.Select((h, i) =>
            {
                // Six along the back wall and six on show in the middle, all facing the same way.
                var at = i < 6 ? FacilityPlan.Centre(0, 13.1f + i * 1.4f, -5.9f) : FacilityPlan.Centre(0, 13.4f + (i - 6) * 1.25f, -3.75f);
                var stand = Piece("Pedestal", shop.transform);
                stand.transform.position = at;
                var box = stand.AddComponent<BoxCollider>();
                box.center = new Vector3(0, .45f, 0);
                box.size = new Vector3(.46f, .9f, .46f);
                var hat = Piece(h.Part, shop.transform, "Shown" + h.Part);
                hat.transform.SetPositionAndRotation(at + Vector3.up * .82f, Quaternion.Euler(0, 180, 0));
                var sign = new GameObject("Sign " + h.Name).transform;
                sign.SetParent(shop.transform);
                sign.SetPositionAndRotation(at + new Vector3(0, .62f, -.27f), Quaternion.Euler(0, 180, 0));
                Plate("Face", sign, Vector3.zero, new Vector3(.48f, .24f, .03f), shop.signUp);
                Words("", sign, new Vector3(0, 0, .018f), .46f, .22f, .42f);
                return sign;
            }).ToArray();

            var board = new GameObject("Board").transform;
            board.SetParent(shop.transform);
            board.SetPositionAndRotation(FacilityPlan.Centre(0, 16.6f, -6.47f) + Vector3.up * 2.45f, Quaternion.Euler(0, 180, 0));
            board.localScale = Vector3.one * 1.45f;
            Plate("Back", board, Vector3.zero, new Vector3(1.9f, .75f, .03f), plate);
            shop.board = Words("", board, new Vector3(0, 0, .02f), 1.8f, .7f, 1.2f);

            // The statue faces the way in.
            var statue = new GameObject("Statue").transform;
            statue.SetParent(shop.transform);
            statue.SetPositionAndRotation(FacilityPlan.Centre(0, 21.4f, -3.6f), Quaternion.Euler(0, 270, 0));
            Plate("Plinth", statue, new Vector3(0, .1f, 0), new Vector3(1, .2f, 1), FacilityBuilder.MaterialNamed("Wood"));
            var solid = statue.gameObject.AddComponent<BoxCollider>();
            solid.center = new Vector3(0, .5f, 0);
            solid.size = new Vector3(.9f, 1, .9f);
            Transform Bit(string part, Vector3 at) { var o = Piece(part, statue).transform; o.localPosition = at; return o; }
            var head = Bit("ScoutHead", new Vector3(0, .98f, 0));
            shop.statueLamp = Piece("ScoutLamp", head);
            var torso = Bit("ScoutTorso", new Vector3(0, .815f, -.05f));
            var right = Bit("ApeFingerHand", new Vector3(.26f, .26f, .18f));
            var left = Bit("ApeFingerHand", new Vector3(-.26f, .26f, .18f));
            left.localScale = new Vector3(-1, 1, 1);
            PlayerAvatar.Arm(torso, Bit("ScoutUpperArm", Vector3.zero), Bit("ScoutForearm", Vector3.zero), left, -1);
            PlayerAvatar.Arm(torso, Bit("ScoutUpperArm", Vector3.zero), Bit("ScoutForearm", Vector3.zero), right, 1);
            shop.statueHats = Hats(head);
            Closet(shop);
            foreach (var r in shop.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>A wardrobe with every hat to try on, a curtain and a mirror. The reversed room behind the glass gets reversed copies.</summary>
        static void Closet(Shop shop)
        {
            Material wood = FacilityBuilder.MaterialNamed("Wood"), red = FacilityBuilder.MaterialNamed("Red"), dark = FacilityBuilder.MaterialNamed("Dark"), yellow = FacilityBuilder.MaterialNamed("Yellow");
            var room = new GameObject("FittingRoom").transform;
            room.SetParent(shop.transform);
            var closet = Child("Closet", room, new Vector3(53.75f, 0, 4));
            closet.localRotation = Quaternion.Euler(0, 270, 0);
            void Board(string name, Vector3 at, Vector3 size, Material m) => Plate(name, closet, at, size, m).AddComponent<BoxCollider>();
            Board("Back", new Vector3(0, 1.1f, -.21f), new Vector3(3.44f, 2.2f, .04f), dark);
            Board("Base", new Vector3(0, .31f, 0), new Vector3(3.4f, .62f, .44f), wood);
            Board("Shelf", new Vector3(0, 1.2f, 0), new Vector3(3.4f, .04f, .44f), wood);
            Board("Top", new Vector3(0, 2.0f, 0), new Vector3(3.5f, .06f, .5f), wood);
            foreach (var side in new[] { -1, 1 })
            {
                Board("Side", new Vector3(side * 1.72f, 1, 0), new Vector3(.04f, 2, .44f), wood);
                // The closet doors stand wide open.
                Board("Door", new Vector3(side * 1.76f, 1, .48f), new Vector3(.035f, 1.94f, .52f), wood);
                Plate("Handle", closet, new Vector3(side * 1.73f, 1, .68f), new Vector3(.03f, .16f, .03f), yellow);
            }
            shop.tryOn = Wallet.Hats.Select((h, i) =>
            {
                var at = new Vector3(-1.3f + i % 6 * .52f, i < 6 ? 1.22f : .62f, .02f);
                var hat = Piece(h.Part, closet, "Try" + h.Part).transform;
                hat.localPosition = at + Vector3.down * .085f;
                Words(h.Name, closet, at + new Vector3(0, -.045f, .205f), .46f, .07f, .22f).enableWordWrapping = false;
                return hat;
            }).ToArray();
            Plate("Header", closet, new Vector3(0, 2.22f, .2f), new Vector3(3, .36f, .03f), Unlit("MenuPlate", new Color(.035f, .04f, .04f)));
            var words = Words("", closet, new Vector3(0, 2.22f, .22f), 2.9f, .32f, .9f);
            words.name = "ClosetWords";

            for (var i = 0; i < 8; i++) Plate("Curtain", room, new Vector3(48.05f + i % 2 * .03f, 1.2f, 2.125f + i * .25f), new Vector3(.025f, 2.36f, .27f), red);
            Plate("CurtainRail", room, new Vector3(48.07f, 2.42f, 3), new Vector3(.1f, .1f, 2.2f), yellow);

            var copy = Object.Instantiate(room.gameObject, shop.transform).transform;
            copy.name = "FittingRoomReversed";
            copy.localPosition = new Vector3(0, 0, 2 * FacilityPlan.MirrorZ);
            copy.localScale = new Vector3(1, 1, -1);
            foreach (var c in copy.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            shop.closetWords = new[] { words, copy.GetComponentsInChildren<TMPro.TextMeshPro>().First(t => t.name == "ClosetWords") };

            var glass = new GameObject("Mirror", typeof(BoxCollider), typeof(Mirror));
            glass.transform.position = new Vector3(51, 1.3f, FacilityPlan.MirrorZ);
            glass.GetComponent<BoxCollider>().size = new Vector3(6, 2.6f, .05f);
        }

        static void Network(GameObject avatar)
        {
            var o = new GameObject("Network", typeof(NetworkManager), typeof(UnityTransport), typeof(GameSession));
            var net = o.GetComponent<NetworkManager>();
            net.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = o.GetComponent<UnityTransport>(), PlayerPrefab = avatar, TickRate = 36, ConnectionApproval = false, EnableSceneManagement = true
            };
            EditorUtility.SetDirty(net);
        }

        static void Sound()
        {
            var clips = new List<AudioClip>();
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (AudioImporter)AssetImporter.GetAtPath(path);
                var s = importer.defaultSampleSettings;
                var longOne = path.EndsWith("ambience_loop.wav");
                var load = longOne ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                if (s.loadType != load || s.quality != .6f || !importer.forceToMono)
                {
                    s.loadType = load;
                    s.compressionFormat = AudioCompressionFormat.Vorbis;
                    s.quality = .6f;
                    importer.defaultSampleSettings = s;
                    importer.forceToMono = true;
                    importer.SaveAndReimport();
                }
                clips.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(path));
            }
            if (clips.Count == 0) throw new System.InvalidOperationException("No sounds in Assets/Audio");
            new GameObject("Sound").AddComponent<SoundDirector>().clips = clips.ToArray();
            new GameObject("Voice", typeof(VoiceChat));
        }

        /// <summary>Adds the font that all in-game text uses. Run once, before building the game.</summary>
        public static void ImportText()
        {
            if (AssetDatabase.IsValidFolder("Assets/TextMesh Pro")) return;
            AssetDatabase.ImportPackage("Packages/com.unity.textmeshpro/Package Resources/TMP Essential Resources.unitypackage", false);
        }

        /// <summary>Ignores the head torch, which would wash out the words at arm's length.</summary>
        static Material Unlit(string name, Color colour)
        {
            var path = "Assets/Materials/" + name + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) AssetDatabase.CreateAsset(m = new Material(shader), path);
            m.shader = shader;
            m.SetColor("_BaseColor", colour);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Menu()
        {
            if (!AssetDatabase.IsValidFolder("Assets/TextMesh Pro")) throw new System.InvalidOperationException("Run ImportText first");
            // On the wall beside the lobby door, which is the way players face when they arrive.
            var menu = new GameObject("Menu").AddComponent<MenuPanel>();
            menu.transform.position = new Vector3(9.6f, .95f, -11.93f);
            menu.plate = Unlit("MenuPlate", new Color(.035f, .04f, .04f));
            menu.buttonUp = Unlit("MenuButton", new Color(.12f, .17f, .17f));
            menu.buttonDown = Unlit("MenuButtonDown", new Color(.5f, .26f, .08f));

            // The computer for room codes, on the other side of the door.
            var desk = Piece("Terminal", null, "RoomComputer");
            desk.transform.position = new Vector3(5f, 0, -11.40f);
            void Block(Vector3 centre, Vector3 size) { var c = desk.AddComponent<BoxCollider>(); c.center = centre; c.size = size; }
            Block(new Vector3(0, .33f, -.10f), new Vector3(1.16f, .66f, .52f));
            Block(new Vector3(0, .74f, -.24f), new Vector3(1.14f, .20f, .26f));
            Block(new Vector3(0, 1.22f, -.30f), new Vector3(.80f, .62f, .48f));
            var computer = desk.AddComponent<RoomComputer>();
            computer.keyMaterial = Unlit("ComputerKeys", new Color(.10f, .10f, .085f));
            computer.litMaterial = Unlit("ComputerKeyLit", new Color(.20f, .55f, .28f));
            computer.screenMaterial = Unlit("ComputerScreen", new Color(.006f, .030f, .016f));
            new GameObject("ObjectiveHint").AddComponent<ObjectiveHint>();
        }

        static Transform Child(string name, Transform parent, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            return t;
        }

        static void Player()
        {
            var root = new GameObject("PlayerRig", typeof(Rigidbody), typeof(ApeLocomotion), typeof(PlayerRig), typeof(PlayerView));
            root.transform.position = FacilityPlan.Centre(0, 3, 3);
            var rig = root.GetComponent<PlayerRig>();
            var move = root.GetComponent<ApeLocomotion>();
            rig.head = Child("Head", root.transform, new Vector3(0, .95f, 0));
            rig.head.gameObject.AddComponent<SphereCollider>().radius = .13f;
            var cam = rig.head.gameObject.AddComponent<Camera>();
            rig.head.gameObject.AddComponent<AudioListener>();
            rig.head.tag = "MainCamera";
            cam.nearClipPlane = .04f;
            cam.farClipPlane = 45;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            rig.torso = Child("Torso", root.transform, new Vector3(0, .62f, 0));
            var capsule = rig.torso.gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = .13f;
            capsule.height = .55f;
            const string slick = "Assets/Settings/PlayerBody.physicMaterial";
            var pm = AssetDatabase.LoadAssetAtPath<PhysicMaterial>(slick);
            if (pm == null) AssetDatabase.CreateAsset(pm = new PhysicMaterial { dynamicFriction = .4f, staticFriction = .4f, frictionCombine = PhysicMaterialCombine.Minimum }, slick);
            capsule.sharedMaterial = pm;
            rig.leftHand = Child("LeftController", root.transform, new Vector3(-.25f, .6f, .25f));
            rig.rightHand = Child("RightController", root.transform, new Vector3(.25f, .6f, .25f));
            move.head = rig.head;
            move.left.controller = rig.leftHand;
            move.right.controller = rig.rightHand;

            var torch = Child("HeadTorch", rig.head, new Vector3(.09f, .08f, .02f)).gameObject.AddComponent<Light>();
            torch.type = LightType.Spot;
            torch.range = 13;
            torch.spotAngle = 54;
            torch.innerSpotAngle = 14;
            torch.intensity = 22;
            torch.color = new Color(.95f, .96f, 1);
            torch.shadows = LightShadows.Hard;
            torch.shadowNearPlane = .2f;
            rig.torch = torch;

            var sheet = GameObject.CreatePrimitive(PrimitiveType.Quad);
            sheet.name = "ViewOverlay";
            Object.DestroyImmediate(sheet.GetComponent<Collider>());
            sheet.transform.SetParent(rig.head, false);
            sheet.transform.localPosition = new Vector3(0, 0, .2f);
            sheet.transform.localScale = Vector3.one * 1.6f;
            const string path = "Assets/Materials/ViewOverlay.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) AssetDatabase.CreateAsset(m = new Material(Shader.Find("QuietHands/ViewOverlay")), path);
            var r = sheet.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var view = root.GetComponent<PlayerView>();
            view.overlay = r;
            view.monsterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MonsterVisual.prefab");
            view.crawlerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/CrawlerVisual.prefab");
        }

        /// <summary>A pair of swinging doors in every doorway.</summary>
        static void Doors()
        {
            var all = new GameObject("Doors").transform;
            for (var level = 0; level < FacilityPlan.Levels; level++)
            for (var row = FacilityPlan.First; row < FacilityPlan.Rows; row++)
            for (var col = 0; col < FacilityPlan.Cols; col++)
            {
                if (FacilityPlan.At(level, col, row) != 'd' && FacilityPlan.At(level, col, row) != 'D') continue;
                var northSouth = FacilityPlan.At(level, col, row - 1) != '#' && FacilityPlan.At(level, col, row + 1) != '#';
                var o = new GameObject("HallDoor " + level + ":" + col + "," + row);
                o.transform.SetParent(all);
                o.transform.SetPositionAndRotation(FacilityPlan.Centre(level, col, row), Quaternion.Euler(0, northSouth ? 0 : 90, 0));
                var door = o.AddComponent<HallDoor>();
                door.left = Half(-1);
                door.right = Half(1);

                // Each half hangs just inside the frame. The model may point either way along X, so check.
                Transform Half(int side)
                {
                    var hinge = Child(side < 0 ? "Left" : "Right", o.transform, new Vector3(side * .885f, 0, 0));
                    var panel = Piece("HallDoor", hinge, "Panel");
                    var mesh = panel.GetComponent<MeshFilter>().sharedMesh;
                    panel.transform.localRotation = Quaternion.Euler(0, Mathf.Sign(mesh.bounds.center.x) == side ? 180 : 0, 0);
                    panel.transform.localScale = new Vector3(.9f, 1, 1);
                    panel.layer = HallDoor.Layer;
                    var box = panel.AddComponent<BoxCollider>();
                    box.center = mesh.bounds.center;
                    box.size = new Vector3(mesh.bounds.size.x, mesh.bounds.size.y, .055f);
                    return hinge;
                }
            }
        }

        /// <summary>A car behind sliding doors at each stop, with a button for every floor inside and a call button outside.</summary>
        static void Lift() { foreach (var column in FacilityPlan.LiftCols) Lift(column); }

        static void Lift(int column)
        {
            var lift = new GameObject("Lift " + column, typeof(NetworkObject), typeof(LiftCar)).GetComponent<LiftCar>();
            lift.column = column;
            var stops = new List<Transform>();
            var doors = new List<Transform>();
            var inside = new List<Transform>();
            var calls = new List<Transform>();
            Transform Knob(string name, Vector3 at, Vector3 outward, string mat)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                b.name = name;
                Object.DestroyImmediate(b.GetComponent<Collider>());
                b.transform.SetPositionAndRotation(at, Quaternion.FromToRotation(Vector3.up, outward));
                b.transform.localScale = new Vector3(.12f, .022f, .12f);
                b.GetComponent<Renderer>().sharedMaterial = FacilityBuilder.MaterialNamed(mat);
                b.transform.SetParent(stops[stops.Count - 1], true);
                return b.transform;
            }
            for (var s = 0; s < 3; s++)
            {
                var m = lift.Middle(s);
                var stop = Child("Stop " + LiftCar.Names[s], lift.transform, m);
                stops.Add(stop);
                foreach (var side in new[] { -1, 1 })
                {
                    var door = Plate(side < 0 ? "LiftDoorLeft" : "LiftDoorRight", stop, new Vector3(side * .5f, 1.2f, -.93f), new Vector3(1.0f, 2.4f, .06f), FacilityBuilder.MaterialNamed("Metal"));
                    door.AddComponent<BoxCollider>();
                    foreach (var y in new[] { -.32f, 0f, .32f }) Plate("Rib", door.transform, new Vector3(0, y, 0), new Vector3(.94f, .03f, 1.5f), FacilityBuilder.MaterialNamed("Dark"));
                    Plate("Edge", door.transform, new Vector3(-side * .47f, 0, 0), new Vector3(.05f, 1, 1.4f), FacilityBuilder.MaterialNamed("Yellow"));
                    doors.Add(door.transform);
                }
                // Hand rails, and the panel on the right as you walk in.
                foreach (var side in new[] { -1, 1 }) Plate("Rail", stop, new Vector3(side * .95f, .8f, .25f), new Vector3(.04f, .05f, 1.2f), FacilityBuilder.MaterialNamed("Yellow"));
                Plate("Rail", stop, new Vector3(0, .8f, .95f), new Vector3(1.6f, .05f, .04f), FacilityBuilder.MaterialNamed("Yellow"));
                var panel = Child("Panel", stop, new Vector3(.975f, 1.08f, -.55f));
                panel.localRotation = Quaternion.Euler(0, 270, 0);
                Plate("Back", panel, Vector3.zero, new Vector3(.52f, .66f, .03f), Unlit("MenuPlate", new Color(.035f, .04f, .04f)));
                for (var to = 0; to < 3; to++)
                {
                    var up = .2f - to * .2f;
                    inside.Add(Knob("Floor " + LiftCar.Names[to], m + new Vector3(.945f, 1.08f + up, -.73f), Vector3.left, to == s ? "GlowGreen" : "Red"));
                    Words((to + 1) + "  " + LiftCar.Names[to], panel, new Vector3(-.07f, up, .02f), .31f, .10f, .3f).enableWordWrapping = false;
                }
                Plate("CallPlate", stop, new Vector3(s == 0 ? -1.45f : 1.35f, 1.05f, -1.02f), new Vector3(.2f, .28f, .03f), FacilityBuilder.MaterialNamed("Dark"));
                calls.Add(Knob("Call", m + new Vector3(s == 0 ? -1.45f : 1.35f, 1.05f, -1.05f), Vector3.back, "GlowGreen"));
            }
            lift.stops = stops.ToArray();
            lift.doors = doors.ToArray();
            lift.floorButtons = inside.ToArray();
            lift.callButtons = calls.ToArray();
        }

        static GameObject Item(string part, ItemKind kind, Transform parent)
        {
            var o = Piece(part, parent);
            o.AddComponent<NetworkObject>();
            o.AddComponent<CarryItem>().kind = kind;
            return o;
        }

        static void Round()
        {
            var root = new GameObject("Round", typeof(NetworkObject), typeof(RoundManager));
            var round = root.GetComponent<RoundManager>();
            Vector3 At(float c, float r, int level = 0) => FacilityPlan.Centre(level, c, r);

            var button = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            button.name = "StartButton";
            Object.DestroyImmediate(button.GetComponent<Collider>());
            button.transform.position = At(5.42f, 2) + Vector3.up * 1.1f;
            button.transform.rotation = Quaternion.Euler(0, 0, 90);
            button.transform.localScale = new Vector3(.22f, .05f, .22f);
            button.GetComponent<Renderer>().sharedMaterial = FacilityBuilder.MaterialNamed("Red");
            round.startButton = button.transform;

            round.fuseBox = GameObject.Find("Facility/FuseBox").transform;
            round.fittedFuses = new[] { -.28f, 0, .28f }.Select(x =>
            {
                var f = Piece("Fuse", null, "FittedFuse");
                f.transform.position = round.fuseBox.position + new Vector3(x, 0, -.13f);
                return f;
            }).ToArray();
            round.lever = Piece("Lever", null).transform;
            round.lever.position = At(24.02f, 2.88f) + Vector3.up * .26f;

            round.keyReader = Piece("KeyReader", null).transform;
            round.keyReader.position = At(15.9f, 8.48f) + Vector3.up * 1.2f;
            var door = Piece("BlastDoor", null);
            door.transform.position = At(17, 9);
            var box = door.AddComponent<BoxCollider>();
            box.center = new Vector3(0, 1.24f, 0);
            box.size = new Vector3(2, 2.48f, .34f);
            var obstacle = door.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = box.center;
            obstacle.size = new Vector3(2.4f, 2.4f, .6f);
            obstacle.carving = true;
            round.blastDoor = door.transform;

            var lift = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lift.name = "EscapeLift";
            Object.DestroyImmediate(lift.GetComponent<Collider>());
            lift.transform.position = At(14, 20.5f, 1) + Vector3.up * .03f;
            lift.transform.localScale = new Vector3(4.4f, .03f, 4.4f);
            lift.GetComponent<Renderer>().sharedMaterial = FacilityBuilder.MaterialNamed("Yellow");
            round.lift = lift.transform;

            var grates = new List<GameObject>();
            foreach (var c in new[] { 3, 24 })
            {
                var g = Piece("VentGrate", null, "ShaftGrate");
                g.transform.position = At(c, 17) + Vector3.up * .02f;
                g.transform.rotation = Quaternion.Euler(90, 0, 0);
                g.transform.localScale = new Vector3(2, 2, 1.4f);
                g.AddComponent<BoxCollider>().size = new Vector3(1, 1, .08f);
                grates.Add(g);
            }
            round.shaftGrates = grates.ToArray();
            round.lamps = Object.FindObjectsOfType<Light>().Where(l => l.transform.parent != null && l.transform.parent.name == "LampCage").OrderBy(l => l.transform.position.x * 100 + l.transform.position.z).ToArray();
            var closets = GameObject.Find("Facility").GetComponentsInChildren<Transform>().Where(t => t.name == "Locker").ToArray();
            round.lockers = closets.Select(t => t.position + t.forward * .82f).ToArray();
            round.lockerMiddles = closets.Select(t => t.position).ToArray();
            round.lampMaterial = FacilityBuilder.MaterialNamed("Lamp");
            round.navMesh = AssetDatabase.LoadAssetAtPath<NavMeshData>("Assets/Models/FacilityNavMesh.asset");

            round.items = new[] { Item("Fuse", ItemKind.Fuse, null), Item("Fuse", ItemKind.Fuse, null), Item("Fuse", ItemKind.Fuse, null), Item("Keycard", ItemKind.Keycard, null), Item("Bottle", ItemKind.Bottle, null), Item("Bottle", ItemKind.Bottle, null), Item("Bottle", ItemKind.Bottle, null), Item("Bottle", ItemKind.Bottle, null), Item("Bottle", ItemKind.Bottle, null), Item("Bottle", ItemKind.Bottle, null) }
                .Select(o => o.GetComponent<CarryItem>()).ToArray();

            var monster = new GameObject("Monster", typeof(NetworkObject), typeof(NavMeshAgent), typeof(MonsterBrain));
            monster.transform.position = new Vector3(0, -60, 0);
            var agent = monster.GetComponent<NavMeshAgent>();
            agent.radius = .38f;
            agent.height = 2;
            agent.acceleration = 14;
            agent.angularSpeed = 400;
            agent.stoppingDistance = .15f;
            agent.areaMask = 1;
            agent.enabled = false;
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/MonsterVisual.prefab"));
            visual.transform.SetParent(monster.transform, false);
            var brain = monster.GetComponent<MonsterBrain>();
            brain.animator = visual.GetComponent<Animator>();
            brain.face = visual.GetComponentsInChildren<Transform>().First(t => t.name == "head");
            round.monster = brain;

            // The deep floors have their own monster.
            var second = new GameObject("Crawler", typeof(NetworkObject), typeof(NavMeshAgent), typeof(CrawlerBrain));
            second.transform.position = new Vector3(0, -60, 0);
            var legs = second.GetComponent<NavMeshAgent>();
            legs.radius = .38f;
            legs.height = 1.4f;
            legs.acceleration = 18;
            legs.stoppingDistance = .15f;
            legs.areaMask = 1;
            legs.enabled = false;
            var look = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/CrawlerVisual.prefab"));
            look.transform.SetParent(second.transform, false);
            var mind = second.GetComponent<CrawlerBrain>();
            mind.animator = look.GetComponent<Animator>();
            mind.face = look.GetComponentsInChildren<Transform>().First(t => t.name == "head");
            round.crawler = mind;
        }

        /// <summary>Rebuilds nothing, just plays the round test in the open window.</summary>
        public static void PlayTest()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
            Testing.RoundBot.Launch();
        }
    }
}
