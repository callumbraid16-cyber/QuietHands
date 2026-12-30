using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>
    /// Skipping rooms hidden behind walls must never hide something a player can see. This looks around from
    /// all over the map with that feature on and off, and reports every view that differs.
    /// </summary>
    public static class HoleTest
    {
        const int Size = 72;

        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
            // Flat bright light, so that a missing piece shows up even in the dark rooms.
            RenderSettings.fog = false;
            RenderSettings.ambientLight = Color.white;
            foreach (var l in Object.FindObjectsOfType<Light>()) l.enabled = false;
            foreach (var d in Object.FindObjectsOfType<HallDoor>()) d.gameObject.SetActive(false);
            Physics.SyncTransforms();
            var cam = new GameObject("HoleCamera") { hideFlags = HideFlags.DontSave }.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.magenta;
            cam.nearClipPlane = .04f;
            cam.farClipPlane = 45;
            cam.fieldOfView = 95;
            var target = new RenderTexture(Size, Size, 24);
            var sheet = new Texture2D(Size, Size, TextureFormat.RGB24, false);
            cam.targetTexture = target;

            // On the deep floors and monster maps, compares what the game draws there with everything there is.
            var hunt = Object.FindObjectOfType<HuntGame>();
            var place = -1;
            void Only(int which)
            {
                for (var i = 0; i < hunt.maps.Length; i++) foreach (var r in hunt.maps[i].pieces) r.enabled = which == -2 || i == which;
                foreach (var r in hunt.main.pieces) r.enabled = which < 0;
            }

            Color32[] Shot(bool skip)
            {
                cam.useOcclusionCulling = skip && place < 0;
                cam.Render();
                RenderTexture.active = target;
                sheet.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                return sheet.GetPixels32();
            }

            int views = 0, bad = 0;
            var worst = new List<(float, string)>();
            var kinds = new Dictionary<char, int>();
            for (var level = 0; level < FacilityPlan.Levels; level++)
            for (var row = FacilityPlan.First; row < FacilityPlan.Rows; row++)
            for (var col = 0; col < FacilityPlan.Cols; col++)
            {
                var kind = FacilityPlan.At(level, col, row);
                if (kind == '#' || kind == 'O' || (col + row & 1) == 1 && kind != 'N') continue;
                var at = FacilityPlan.Centre(level, col, row) + Vector3.up * (kind == 'v' ? .6f : 1);
                if (Physics.CheckSphere(at, .15f)) continue;
                place = FacilityPlan.SceneryAt(at);
                var shots = new Color32[2][][];
                for (var pass = 0; pass < 2; pass++)
                {
                    Only(pass == 0 ? place : -2);
                    shots[pass] = new Color32[4][];
                    for (var turn = 0; turn < 4; turn++)
                    {
                        cam.transform.SetPositionAndRotation(at, Quaternion.Euler(12, turn * 90 + 20, 0));
                        shots[pass][turn] = Shot(pass == 0);
                    }
                }
                for (var turn = 0; turn < 4; turn++)
                {
                    Color32[] on = shots[0][turn], off = shots[1][turn];
                    var differ = 0;
                    for (var i = 0; i < on.Length; i++) if (Mathf.Abs(on[i].r - off[i].r) + Mathf.Abs(on[i].g - off[i].g) + Mathf.Abs(on[i].b - off[i].b) > 40) differ++;
                    views++;
                    var part = differ / (float)on.Length;
                    if (part < .01f) continue;
                    bad++;
                    kinds[kind] = kinds.TryGetValue(kind, out var n) ? n + 1 : 1;
                    worst.Add((part, kind + "@" + level + ":" + col + "," + row + " turned " + (turn * 90 + 20) + ", " + (part * 100).ToString("F0") + "% missing"));
                }
            }
            cam.targetTexture = null;
            RenderTexture.active = null;
            Object.DestroyImmediate(cam.gameObject);
            Object.DestroyImmediate(target);
            var report = new StringBuilder((bad == 0 ? "ALL PASSED" : bad + " FAILED") + "\n" + views + " views checked\n");
            foreach (var k in kinds.OrderByDescending(k => k.Value)) report.AppendLine("INFO kind " + k.Key + ": " + k.Value + " views with holes");
            foreach (var w in worst.OrderByDescending(w => w.Item1).Take(12)) report.AppendLine("FAIL " + w.Item2);
            File.WriteAllText("Logs/hole-test.txt", report.ToString());
            Debug.Log("[QH] Hole test: " + bad + " of " + views + " views have holes");
            EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
        }
    }
}
