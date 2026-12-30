using System.IO;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>The Quest package asks for eye tracking, which this game never uses. Players should not be asked for it.</summary>
    public class ManifestCleanup : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 100000;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var root = Directory.GetParent(path).FullName;
            foreach (var module in new[] { "unityLibrary/src/main", "launcher/src/main", "unityLibrary/xrmanifest.androidlib" })
            {
                var file = Path.Combine(root, module, "AndroidManifest.xml");
                if (!File.Exists(file)) continue;
                var text = File.ReadAllText(file);
                var clean = Regex.Replace(text, "\\s*<uses-(permission|feature)[^>]*eye_tracking[^>]*/>", "", RegexOptions.IgnoreCase);
                if (clean == text) continue;
                File.WriteAllText(file, clean);
                Debug.Log("[QH] Removed unused eye tracking");
            }
        }
    }
}
