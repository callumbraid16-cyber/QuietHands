using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace QuietHands.EditorTools
{
    /// <summary>Imports the Blender monster, splits its animations, and builds its prefab and a viewing room.</summary>
    public static class MonsterSetup
    {
        const string Model = "Assets/Models/Monster.fbx";
        const string Materials = "Assets/Materials";

        [MenuItem("Quiet Hands/2. Import monster")]
        public static void Run()
        {
            Directory.CreateDirectory(Materials);
            Directory.CreateDirectory("Assets/Prefabs");
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory("Assets/Animation");
            AssetDatabase.Refresh();

            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            var take = importer.defaultClipAnimations.First();
            importer.clipAnimations = new[]
            {
                Clip(take, "Idle", 1, 61, true), Clip(take, "Walk", 101, 141, true), Clip(take, "Run", 201, 221, true),
                Clip(take, "Search", 301, 391, true), Clip(take, "Grab", 401, 431, false)
            };
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "MonsterSkin"), Skin());
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "MonsterEye"), Surface("MonsterEye", new Color(.55f, .56f, .5f), .95f, .8f));
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "MonsterTooth"), Surface("MonsterTooth", new Color(.47f, .41f, .3f), .7f, .4f));
            importer.SaveAndReimport();

            var clips = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).ToArray();
            const string controllerPath = "Assets/Animation/Monster.controller";
            AssetDatabase.DeleteAsset(controllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            foreach (var name in new[] { "Idle", "Walk", "Run", "Search", "Grab" })
                controller.layers[0].stateMachine.AddState(name).motion = clips.First(c => c.name == name);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            var animator = instance.GetComponent<Animator>();
            if (animator == null) animator = instance.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            var prefab = PrefabUtility.SaveAsPrefabAsset(instance, "Assets/Prefabs/MonsterVisual.prefab");
            Object.DestroyImmediate(instance);

            ViewingRoom(prefab);
            Debug.Log("[QH] Monster imported with clips: " + string.Join(", ", clips.Select(c => c.name + " " + c.length.ToString("0.0") + "s")));
        }

        static ModelImporterClipAnimation Clip(ModelImporterClipAnimation take, string name, int from, int to, bool loop)
        {
            return new ModelImporterClipAnimation { takeName = take.takeName, name = name, firstFrame = from, lastFrame = to, loopTime = loop };
        }

        static Material Skin()
        {
            // Baked from the dense Blender sculpt.
            var m = Surface("MonsterSkin", Color.white, .80f, .5f);
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/MonsterSkin.png"));
            m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/MonsterSkin_n.png"));
            m.SetTextureScale("_BaseMap", Vector2.one);
            m.SetFloat("_BumpScale", 1.15f);
            return m;
        }

        public static Material Surface(string name, Color colour, float wetness, float shine)
        {
            var path = Materials + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("QuietHands/WetSurface"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Smoothness", wetness);
            m.SetFloat("_Shine", shine);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void ViewingRoom(GameObject prefab)
        {
            if (EditorSceneManager.GetActiveScene().isDirty && !string.IsNullOrEmpty(EditorSceneManager.GetActiveScene().path))
                EditorSceneManager.SaveOpenScenes();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.018f, .022f, .026f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .06f;
            RenderSettings.fogColor = new Color(.012f, .016f, .018f);
            RenderSettings.skybox = null;

            var wall = Surface("ViewingConcrete", new Color(.23f, .24f, .23f), .55f, .2f);
            Box("Floor", new Vector3(0, -.05f, 0), new Vector3(8, .1f, 12), wall);
            Box("Back", new Vector3(0, 1.6f, -4), new Vector3(8, 3.4f, .1f), wall);
            Box("Left", new Vector3(-3, 1.6f, 0), new Vector3(.1f, 3.4f, 12), wall);
            Box("Right", new Vector3(3, 1.6f, 0), new Vector3(.1f, 3.4f, 12), wall);
            Box("Ceiling", new Vector3(0, 3.3f, 0), new Vector3(8, .1f, 12), wall);

            var names = new[] { "Idle", "Walk", "Grab" };
            for (var i = 0; i < names.Length; i++)
            {
                var m = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                m.name = "Monster " + names[i];
                m.transform.position = new Vector3((i - 1) * 1.7f, 0, -1.5f + (i == 1 ? .8f : 0));
                var clip = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().First(c => c.name == names[i]);
                clip.SampleAnimation(m, names[i] == "Idle" ? 0 : .33f);
            }

            Lamp("Overhead", new Vector3(.6f, 3.0f, .6f), new Vector3(100, 0, 0), new Color(1, .82f, .6f), 14, 95);
            Lamp("Torch", new Vector3(-.9f, 1.3f, 4.2f), new Vector3(0, 169, 0), new Color(.8f, .9f, 1), 16, 55);

            var cam = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            cam.transform.position = new Vector3(0, 1.5f, 4.4f);
            cam.transform.rotation = Quaternion.Euler(2, 180, 0);
            var c2 = cam.GetComponent<Camera>();
            c2.clearFlags = CameraClearFlags.SolidColor;
            c2.backgroundColor = Color.black;
            c2.fieldOfView = 58;
            EditorSceneManager.SaveScene(scene, "Assets/Scenes/MonsterViewer.unity");
            Shot(c2, "Logs/renders/unity_monster.png");
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.AlignViewToObject(cam.transform);
                SceneView.lastActiveSceneView.Repaint();
            }
        }

        static void Box(string name, Vector3 at, Vector3 size, Material material)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            b.transform.position = at;
            b.transform.localScale = size;
            b.GetComponent<Renderer>().sharedMaterial = material;
        }

        static void Lamp(string name, Vector3 at, Vector3 euler, Color colour, float power, float angle)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.type = LightType.Spot;
            l.transform.position = at;
            l.transform.rotation = Quaternion.Euler(euler);
            l.color = colour;
            l.intensity = power;
            l.range = 11;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * .4f;
            l.shadows = LightShadows.Hard;
        }

        public static void Shot(Camera camera, string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var rt = new RenderTexture(1280, 720, 24);
            camera.targetTexture = rt;
            camera.Render();
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            t.Apply();
            File.WriteAllBytes(file, t.EncodeToPNG());
            camera.targetTexture = null;
            RenderTexture.active = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(t);
        }
    }
}
