using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>
    /// Shows the finished map going together piece by piece in the Scene window, with the camera following.
    /// It only changes what the Scene window shows, never the scene itself.
    /// </summary>
    public static class LiveShow
    {
        const double Seconds = 50;
        static List<GameObject> pieces;
        static int shown;
        static double began;
        static SceneView view;
        static Vector3 look;

        [MenuItem("Quiet Hands/Watch the map being built")]
        public static void Run()
        {
            if (EditorApplication.isPlaying) return;
            Stop();
            if (EditorSceneManager.GetActiveScene().name != "Facility") EditorSceneManager.OpenScene("Assets/Scenes/Facility.unity");
            // A search left in the object list would grey out everything in the Scene window.
            foreach (var w in Resources.FindObjectsOfTypeAll<SearchableEditorWindow>().Where(w => w.GetType().Name == "SceneHierarchyWindow"))
                typeof(SearchableEditorWindow).GetMethod("ClearSearchFilter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)?.Invoke(w, null);
            view = EditorWindow.GetWindow<SceneView>();
            view.Focus();
            view.maximized = true;
            view = SceneView.lastActiveSceneView;
            view.sceneLighting = false;
            view.sceneViewState.showFog = false;
            view.in2DMode = false;
            view.orthographic = false;

            // Walls and floors first, then what stands in them, then doors and everything that moves. Each pass starts at the lobby.
            int Pass(Renderer r) => r.name.StartsWith("Props_") ? 1 : r.GetComponentInParent<HallDoor>() != null ? 2 : r.transform.root.name == "Facility" ? 0 : 3;
            pieces = Object.FindObjectsOfType<Renderer>()
                .OrderBy(Pass).ThenBy(r => Mathf.Round((r.bounds.center.x - r.bounds.center.z) / 8)).ThenBy(r => r.bounds.center.x)
                .Select(r => r.gameObject).ToList();
            foreach (var p in pieces) SceneVisibilityManager.instance.Hide(p, false);
            shown = 0;
            look = new Vector3(8, 0, 4);
            began = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (view == null || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) { Stop(); return; }
            var t = Mathf.Clamp01((float)((EditorApplication.timeSinceStartup - began) / Seconds));
            var want = Mathf.CeilToInt(t * pieces.Count);
            for (; shown < want; shown++)
            {
                var p = pieces[shown];
                if (p == null) continue;
                SceneVisibilityManager.instance.Show(p, false);
                var at = p.GetComponent<Renderer>().bounds.center;
                look = Vector3.Lerp(look, new Vector3(at.x, 0, at.z), .035f);
            }
            var end = Mathf.InverseLerp(.93f, 1, t);
            var centre = new Vector3(FacilityPlan.Cols, 0, -FacilityPlan.Rows);
            view.LookAt(Vector3.Lerp(look, centre, end), Quaternion.Euler(Mathf.Lerp(52, 72, end), Mathf.Lerp(-25, 0, end) + t * 20 * (1 - end), 0), Mathf.Lerp(17, 62, end), false, true);
            view.Repaint();
            if (t < 1) return;
            Stop();
            Debug.Log("[QH] Showed " + shown + " pieces of the map going together");
        }

        static void Stop()
        {
            EditorApplication.update -= Tick;
            if (pieces != null) SceneVisibilityManager.instance.ShowAll();
            pieces = null;
            if (view != null && view.maximized) view.maximized = false;
        }
    }
}
