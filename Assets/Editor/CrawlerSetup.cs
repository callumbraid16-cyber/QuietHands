using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>Imports the second Blender monster and builds its prefab.</summary>
    public static class CrawlerSetup
    {
        const string Model = "Assets/Models/Crawler.fbx";

        public static void Run()
        {
            AssetDatabase.Refresh();
            var normal = (TextureImporter)AssetImporter.GetAtPath("Assets/Textures/CrawlerSkin_n.png");
            if (normal.textureType != TextureImporterType.NormalMap) { normal.textureType = TextureImporterType.NormalMap; normal.SaveAndReimport(); }
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            var take = importer.defaultClipAnimations.First();
            importer.clipAnimations = new[] { ("Idle", 1, 61, true), ("Walk", 101, 141, true), ("Run", 201, 221, true), ("Search", 301, 391, true), ("Grab", 401, 431, false) }
                .Select(c => new ModelImporterClipAnimation { takeName = take.takeName, name = c.Item1, firstFrame = c.Item2, lastFrame = c.Item3, loopTime = c.Item4 }).ToArray();
            var skin = MonsterSetup.Surface("CrawlerSkin", Color.white, .84f, .55f);
            skin.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/CrawlerSkin.png"));
            skin.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/CrawlerSkin_n.png"));
            skin.SetFloat("_BumpScale", 1.2f);
            // The eyes catch what little light there is, so you can count them in the dark.
            var eye = MonsterSetup.Surface("CrawlerEye", new Color(.95f, .9f, .8f), .97f, 1);
            eye.SetColor("_EmissionColor", new Color(.035f, .022f, .008f));
            void Use(string name, Material m) => importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), m);
            Use("CrawlerSkin", skin);
            Use("CrawlerEye", eye);
            Use("CrawlerTooth", MonsterSetup.Surface("CrawlerTooth", new Color(.62f, .54f, .40f), .75f, .45f));
            importer.SaveAndReimport();

            var clips = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__")).ToArray();
            const string path = "Assets/Animation/Crawler.controller";
            AssetDatabase.DeleteAsset(path);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            foreach (var name in new[] { "Idle", "Walk", "Run", "Search", "Grab" }) controller.layers[0].stateMachine.AddState(name).motion = clips.First(c => c.name == name);

            var o = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
            var animator = o.GetComponent<Animator>();
            if (animator == null) animator = o.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            foreach (var r in o.GetComponentsInChildren<SkinnedMeshRenderer>()) { r.updateWhenOffscreen = false; r.localBounds = new Bounds(r.localBounds.center, r.localBounds.size * 1.4f); }
            PrefabUtility.SaveAsPrefabAsset(o, "Assets/Prefabs/CrawlerVisual.prefab");
            var size = o.GetComponentInChildren<SkinnedMeshRenderer>().bounds.size;
            Object.DestroyImmediate(o);
            Debug.Log("[QH] Crawler imported, " + size.ToString("F2") + " m, clips " + string.Join(", ", clips.Select(c => c.name)));
        }
    }
}
