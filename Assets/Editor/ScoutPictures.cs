using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>The players' gorilla in every colour, and with every hat on. The scene is not changed.</summary>
    public static class ScoutPictures
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
            var floor = FacilityPlan.Centre(0, 3, 3.2f);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PlayerAvatar.prefab");
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.nearClipPlane = .04f;
            camera.fieldOfView = 34;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.05f, .06f, .07f);
            var light = new GameObject("Light").AddComponent<Light>();
            light.type = LightType.Spot; light.range = 6; light.spotAngle = 75; light.intensity = 2.2f;
            const int W = 400;
            var target = new RenderTexture(W, W, 24) { antiAliasing = 4 };
            camera.targetTexture = target;
            var block = new MaterialPropertyBlock();
            Texture2D colours = new Texture2D(W * 4, W * 2, TextureFormat.RGB24, false), hats = new Texture2D(W * 6, W * 2, TextureFormat.RGB24, false);
            for (var i = 0; i < 20; i++)
            {
                var a = Object.Instantiate(prefab).GetComponent<PlayerAvatar>();
                var face = Quaternion.Euler(0, 180 + (i % 2 == 0 ? 22 : -22), 0);
                var head = floor + Vector3.up * .95f;
                a.head.SetPositionAndRotation(head, face);
                a.torso.SetPositionAndRotation(head + Vector3.down * .165f - face * Vector3.forward * .05f, face);
                a.leftHand.SetPositionAndRotation(head + face * new Vector3(-.36f, -.55f, .28f), face);
                a.rightHand.SetPositionAndRotation(head + face * new Vector3(.36f, -.20f, .36f), face * Quaternion.Euler(-80, 0, 0));
                PlayerAvatar.Arm(a.torso, a.leftUpper, a.leftFore, a.leftHand, -1);
                PlayerAvatar.Arm(a.torso, a.rightUpper, a.rightFore, a.rightHand, 1);
                foreach (var r in a.tinted)
                    for (var m = 0; m < r.sharedMaterials.Length; m++)
                    {
                        if (r.sharedMaterials[m].name != PlayerAvatar.FurName) continue;
                        block.SetColor("_BaseColor", PlayerAvatar.Colours[i < 8 ? i : 0]);
                        r.SetPropertyBlock(block, m);
                    }
                for (var h = 0; h < a.hats.Length; h++) a.hats[h].SetActive(h == i - 8);
                a.headLamp.SetActive(i < 8);
                camera.transform.position = i < 8 ? head + new Vector3(0, .02f, -1.9f) : head + new Vector3(0, .12f, -.95f);
                camera.transform.LookAt(i < 8 ? head + Vector3.down * .22f : head + Vector3.up * .07f);
                light.transform.SetPositionAndRotation(camera.transform.position + new Vector3(-.4f, .35f, 0), Quaternion.LookRotation(head - camera.transform.position - new Vector3(-.4f, .45f, 0)));
                camera.Render();
                RenderTexture.active = target;
                if (i < 8) colours.ReadPixels(new Rect(0, 0, W, W), i % 4 * W, (1 - i / 4) * W);
                else hats.ReadPixels(new Rect(0, 0, W, W), (i - 8) % 6 * W, (1 - (i - 8) / 6) * W);
                Object.DestroyImmediate(a.gameObject);
            }
            RenderTexture.active = null;
            camera.targetTexture = null;
            File.WriteAllBytes("Logs/renders/scout-colours.png", colours.EncodeToPNG());
            File.WriteAllBytes("Logs/renders/scout-hats.png", hats.EncodeToPNG());
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
        }
    }
}
