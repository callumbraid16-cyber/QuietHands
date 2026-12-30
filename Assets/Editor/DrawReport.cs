using System.Linq;
using System.Text;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>Lists what each deep floor and monster map draws, by kind and by material.</summary>
    public static class DrawReport
    {
        public static void Run()
        {
            var hunt = Object.FindObjectOfType<HuntGame>();
            var s = new StringBuilder();
            for (var i = 0; i < hunt.maps.Length; i++)
            {
                var all = hunt.maps[i].pieces.Where(r => r != null).ToList();
                s.AppendLine("SET " + i + ": " + all.Count + " renderers, " + all.Sum(r => r.sharedMaterials.Length) + " draws, " + all.Count(r => r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) + " cast shadows");
                foreach (var g in all.GroupBy(r => r.name.Split('_', ' ', '(')[0]).OrderByDescending(g => g.Count()).Take(12)) s.AppendLine("   " + g.Key + " x" + g.Count() + ", " + g.Sum(r => { var f = r.GetComponent<MeshFilter>(); return f == null || f.sharedMesh == null ? 0 : f.sharedMesh.triangles.Length / 3; }) + " triangles");
                foreach (var g in all.Where(r => r.name.StartsWith("Props_")).GroupBy(r => r.sharedMaterial.name).OrderByDescending(g => g.Count()).Take(20)) s.AppendLine("      prop " + g.Key + " x" + g.Count());
            }
            var loose = Object.FindObjectsOfType<Renderer>().Where(r => r.enabled && FacilityPlan.LevelAt(r.transform.position.y) >= 2 && !hunt.maps.Any(m => m.pieces.Contains(r))).GroupBy(r => r.name).OrderByDescending(g => g.Count()).Take(12);
            foreach (var g in loose) s.AppendLine("LOOSE " + g.Key + " x" + g.Count());
            System.IO.File.WriteAllText("Logs/draw-report.txt", s.ToString());
        }
    }
}