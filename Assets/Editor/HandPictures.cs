using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>Close-up pictures of the hands in every pose. The scene is not changed.</summary>
    public static class HandPictures
    {
        public static void Run()
        {
            var game = EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
            var floor = FacilityPlan.Centre(0, 3, 3.2f) + Vector3.up * 1.0f;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PlayerAvatar.prefab").GetComponent<PlayerAvatar>();
            var items = Object.FindObjectsOfType<CarryItem>(true);
            var poses = new (FingerPose pose, ItemKind? item, bool palm)[]
            {
                (new FingerPose(.05f, .05f, 0), null, false), (new FingerPose(.25f, .10f, .75f), null, false), (new FingerPose(0, 1, .75f), null, false), (new FingerPose(1, 1, .75f), null, false), (new FingerPose(1, 1, 0), null, false),
                (new FingerPose(0, 0, 0), null, true), (new FingerPose(1, 1, 1), null, true), (new FingerPose(.50f, .56f, .55f), ItemKind.Fuse, false), (new FingerPose(.50f, .56f, .55f), ItemKind.Bottle, true), (new FingerPose(.62f, .62f, .9f), ItemKind.Keycard, false)
            };
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.nearClipPlane = .02f;
            camera.fieldOfView = 34;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.05f, .06f, .07f);
            var light = new GameObject("Light").AddComponent<Light>();
            light.type = LightType.Spot; light.range = 5; light.spotAngle = 70; light.intensity = 1.6f;
            const int W = 400, H = 340;
            var target = new RenderTexture(W, H, 24) { antiAliasing = 4 };
            camera.targetTexture = target;
            var sheet = new Texture2D(W * 5, H * 2, TextureFormat.RGB24, false);
            for (var i = 0; i < poses.Length; i++)
            {
                var root = new GameObject("Pose");
                // Left hands in every other picture, to check the mirrored side too.
                var left = i % 2 == 1;
                var hand = Object.Instantiate((left ? prefab.leftHand : prefab.rightHand).gameObject, root.transform).transform;
                hand.position = floor;
                hand.rotation = Quaternion.identity;
                hand.GetComponent<ApeFingers>().Show(poses[i].pose);
                if (poses[i].item != null)
                {
                    var thing = Object.Instantiate(items.First(x => x.kind == poses[i].item).gameObject, root.transform);
                    thing.SetActive(true);
                    foreach (var r in thing.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
                    CarryItem.InHand(hand, left, poses[i].item == ItemKind.Keycard, out var at, out var turn);
                    thing.transform.SetPositionAndRotation(at, turn);
                }
                var from = poses[i].palm ? new Vector3(left ? .22f : -.22f, -.30f, .38f) : new Vector3(left ? .30f : -.30f, .22f, .42f);
                camera.transform.position = floor + from;
                camera.transform.LookAt(floor + new Vector3(0, -.02f, .05f));
                light.transform.SetPositionAndRotation(camera.transform.position + Vector3.up * .12f, camera.transform.rotation);
                camera.Render();
                RenderTexture.active = target;
                sheet.ReadPixels(new Rect(0, 0, W, H), i % 5 * W, (1 - i / 5) * H);
                Object.DestroyImmediate(root);
            }
            RenderTexture.active = null;
            camera.targetTexture = null;
            File.WriteAllBytes("Logs/renders/hands-game.png", sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            Object.DestroyImmediate(target);
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
        }
    }
}