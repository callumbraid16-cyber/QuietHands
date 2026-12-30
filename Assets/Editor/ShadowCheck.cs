using System.Linq;
using UnityEditor;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>Renders the viewing room lamp by lamp, with our shader and Unity's, to track down shadow faults.</summary>
    public static class ShadowCheck
    {
        public static void Run()
        {
            var cam = Camera.main;
            var lamps = Object.FindObjectsOfType<Light>();
            var walls = Object.FindObjectsOfType<Renderer>().Where(r => r.sharedMaterial != null && r.sharedMaterial.name == "ViewingConcrete").ToArray();
            var ours = walls[0].sharedMaterial;
            var unitys = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
            unitys.SetColor("_BaseColor", ours.GetColor("_BaseColor"));

            foreach (var lamp in lamps)
            {
                foreach (var l in lamps) l.enabled = l == lamp;
                foreach (var mat in new[] { ours, unitys })
                {
                    foreach (var w in walls) w.sharedMaterial = mat;
                    MonsterSetup.Shot(cam, "Logs/renders/shadow_" + lamp.name + (mat == ours ? "_ours" : "_unity") + ".png");
                }
            }
            foreach (var l in lamps) l.enabled = true;
            foreach (var w in walls) w.sharedMaterial = ours;
            MonsterSetup.Shot(cam, "Logs/renders/shadow_both.png");
            Object.DestroyImmediate(unitys);

            foreach (var r in Object.FindObjectsOfType<Renderer>())
                Debug.Log("[QH] " + r.name + " bounds " + r.bounds.min.ToString("F2") + " to " + r.bounds.max.ToString("F2"));
        }
    }
}
