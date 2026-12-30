using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>Makes the Quest app. The result and any errors are written to Logs/build.txt.</summary>
    public static class BuildGame
    {
        [MenuItem("Quiet Hands/5. Build Quest APK")]
        public static void Quest() => Build(BuildOptions.CompressWithLz4);

        /// <summary>Slower to run but quicker to diagnose.</summary>
        public static void QuestTest() => Build(BuildOptions.Development | BuildOptions.CompressWithLz4);

        /// <summary>A Windows copy used to test two players on one PC.</summary>
        public static void WindowsTest()
        {
            var report = Make(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = "Builds/WindowsTest/QuietHands.exe",
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.Development
            });
            Debug.Log("[QH] Windows test build: " + report.summary.result + ", " + report.summary.totalErrors + " errors");
            if (report.summary.result != BuildResult.Succeeded) throw new System.Exception("Windows test build failed");
        }

        /// <summary>
        /// Unity copies the account's organisation name, often a real name, into every build.
        /// The game does not need it, so it is blank while building. Online rooms only use the project ID.
        /// </summary>
        static BuildReport Make(BuildPlayerOptions options)
        {
            var owner = SetOwner("");
            try { return BuildPipeline.BuildPlayer(options); }
            finally { SetOwner(owner); }
        }

        static string SetOwner(string name)
        {
            var settings = new SerializedObject(Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings"));
            var field = settings.FindProperty("organizationId");
            var before = field.stringValue;
            field.stringValue = name;
            settings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return before;
        }

        static void Build(BuildOptions options)
        {
            Directory.CreateDirectory("Builds");
            const string log = "Logs/build.txt";
            File.Delete(log);
            var text = new StringBuilder();
            try
            {
                var report = Make(new BuildPlayerOptions
                {
                    scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                    locationPathName = "Builds/QuietHands.apk",
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = options
                });
                var s = report.summary;
                text.AppendLine(s.result + " in " + s.totalTime.TotalSeconds.ToString("0") + " s, " + s.totalErrors + " errors, " + s.totalWarnings + " warnings");
                foreach (var m in report.steps.SelectMany(x => x.messages).Where(m => m.type == LogType.Error || m.type == LogType.Exception).Take(12)) text.AppendLine(m.content);
            }
            catch (System.Exception e) { text.AppendLine("Exception: " + e); }
            File.WriteAllText(log, text.ToString());
            Debug.Log("[QH] Build: " + text);
        }
    }
}
