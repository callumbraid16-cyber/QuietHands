using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace QuietHands.EditorTools
{
    /// <summary>
    /// Lets build steps run inside the open Unity window, so they can be watched.
    /// A file in Tools/live/unity named *.cmd holds one line: Namespace.Type.StaticMethod, or "refresh".
    /// </summary>
    [InitializeOnLoad]
    public static class LiveLink
    {
        static readonly string Queue = Path.GetFullPath(Path.Combine(Application.dataPath, "../Tools/live/unity"));
        static double next;

        static LiveLink()
        {
            if (Application.isBatchMode) return;
            Directory.CreateDirectory(Queue);
            File.WriteAllText(Path.Combine(Queue, "ready.txt"), "ready " + Application.unityVersion + " " + DateTime.Now);
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 0.5;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;

            var files = Directory.GetFiles(Queue, "*.cmd");
            if (files.Length == 0) return;
            Array.Sort(files, StringComparer.Ordinal);

            var file = files[0];
            var command = File.ReadAllText(file).Trim();
            File.Delete(file);
            string result;
            try
            {
                if (command == "refresh") AssetDatabase.Refresh();
                else Invoke(command);
                result = "OK " + command;
            }
            catch (Exception e)
            {
                var cause = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                Debug.LogException(cause);
                result = "FAILED " + command + "\n" + cause;
            }
            File.WriteAllText(Path.ChangeExtension(file, ".result.txt"), result);
        }

        static void Invoke(string command)
        {
            var dot = command.LastIndexOf('.');
            if (dot < 0) throw new ArgumentException("Not a method name: " + command);
            var typeName = command.Substring(0, dot);
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType(typeName);
                if (type == null) continue;
                var method = type.GetMethod(command.Substring(dot + 1),
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                if (method == null) break;
                method.Invoke(null, null);
                return;
            }
            throw new MissingMethodException(command);
        }
    }
}
