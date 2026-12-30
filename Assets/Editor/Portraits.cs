using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>Pictures of things that players see up close, in the game's own light. The scene is not changed.</summary>
    public static class Portraits
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
            var floor = FacilityPlan.Centre(0, 3, 3.2f);
            var ape = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PlayerAvatar.prefab"));
            var a = ape.GetComponent<PlayerAvatar>();
            var head = floor + Vector3.up * .62f;
            var face = Quaternion.Euler(0, 180, 0);
            a.head.SetPositionAndRotation(head, face);
            a.torso.SetPositionAndRotation(head + Vector3.down * .165f + Vector3.forward * .05f, face);
            a.leftHand.SetPositionAndRotation(floor + new Vector3(.34f, .08f, -.22f), face);
            a.rightHand.SetPositionAndRotation(floor + new Vector3(-.30f, .45f, -.34f), face * Quaternion.Euler(-50, 0, 0));
            Join(a.leftUpper, a.leftFore, head + new Vector3(.20f, -.245f, .05f), a.leftHand.position, new Vector3(.12f, .05f, .1f));
            Join(a.rightUpper, a.rightFore, head + new Vector3(-.20f, -.245f, .05f), a.rightHand.position, new Vector3(-.12f, -.12f, .1f));

            foreach (var item in Object.FindObjectsOfType<CarryItem>())
                if (item.kind == ItemKind.Bottle) { item.transform.SetPositionAndRotation(floor + new Vector3(-.30f, .56f, -.40f), Quaternion.Euler(8, 0, 12)); break; }

            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.nearClipPlane = .04f;
            camera.backgroundColor = Color.black;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.fieldOfView = 52;
            camera.transform.position = floor + new Vector3(-.25f, .72f, -1.35f);
            camera.transform.LookAt(floor + new Vector3(0, .42f, 0));
            var torch = new GameObject("Torch").AddComponent<Light>();
            torch.type = LightType.Spot;
            torch.range = 13;
            torch.spotAngle = 60;
            torch.intensity = 5;
            torch.transform.SetPositionAndRotation(camera.transform.position + Vector3.up * .1f, camera.transform.rotation);

            var target = new RenderTexture(1100, 800, 24) { antiAliasing = 4 };
            camera.targetTexture = target;
            camera.Render();
            camera.Render();
            RenderTexture.active = target;
            var picture = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            File.WriteAllBytes("Logs/renders/portrait.png", picture.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
            Object.DestroyImmediate(picture);
            Object.DestroyImmediate(target);
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
        }

        static void Join(Transform upper, Transform fore, Vector3 shoulder, Vector3 wrist, Vector3 bend)
        {
            var elbow = (shoulder + wrist) / 2 + bend;
            foreach (var (t, from, to) in new[] { (upper, shoulder, elbow), (fore, elbow, wrist) })
            {
                t.position = from;
                t.rotation = Quaternion.FromToRotation(Vector3.up, to - from);
                t.localScale = new Vector3(1, (to - from).magnitude, 1);
            }
        }
    }
}
