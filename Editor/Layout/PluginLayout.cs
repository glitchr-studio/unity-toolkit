#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace GlitchArt.Studio
{
    /// <summary>
    /// A plugin's recommended editor layout: a .wlt file it ships, applied on request or once on the first open, and
    /// saved back from the current arrangement by its maintainer. The toolkit's; a plugin that ships without the toolkit
    /// gets its own copy under its namespace at build time (the "layout" feature of Tools~/embed_features.py), so
    /// nothing here may name the toolkit.
    ///
    /// Unity has no public layout API: UnityEditor.WindowLayout's LoadWindowLayout / SaveWindowLayout are called by
    /// reflection, trying each overload that takes the path and then only bools or flag enums (all false / 0: no
    /// dialogs, no extra saving).
    /// </summary>
    public static class PluginLayout
    {
        /// <summary>Loads <paramref name="path"/> as the editor layout. <paramref name="quiet"/>: no dialog when it
        /// cannot (a first-open path must never stop a fresh install on one). Returns whether it was applied or
        /// scheduled.</summary>
        public static bool Apply(string path, string title, bool quiet = false)
        {
            // NEVER CLOSE TEXTMESH PRO'S IMPORTER. Loading a layout destroys every window, and TMP logs an error when
            // its "Import TMP Essentials" window closes with the resources still missing. While it is open the layout
            // waits for it to close.
            if (TmpImporterOpen())
            {
                Debug.Log($"[{title}] The layout is applied once TextMesh Pro's importer window is closed.");
                void Wait()
                {
                    if (TmpImporterOpen()) return;
                    EditorApplication.update -= Wait;
                    Apply(path, title, quiet);
                }
                EditorApplication.update += Wait;
                return true;
            }
            var full = Path.GetFullPath(path);
            if (!File.Exists(full))
            {
                if (!quiet) EditorUtility.DisplayDialog(title, "Layout file not found:\n" + full, "OK");
                return false;
            }
            if (Invoke("LoadWindowLayout", full)) return true;
            if (!quiet) EditorUtility.DisplayDialog(title, "Could not apply the layout on this Unity version: use Window > Layouts.", "OK");
            return false;
        }

        /// <summary>Writes the current window arrangement to <paramref name="path"/>, after asking.</summary>
        public static bool Save(string path, string title, string question = null)
        {
            var full = Path.GetFullPath(path);
            if (!EditorUtility.DisplayDialog(title, (question ?? "Save the current window arrangement as the layout?") + "\n\n" + full, "Save", "Cancel"))
                return false;
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            if (!Invoke("SaveWindowLayout", full))
            {
                EditorUtility.DisplayDialog(title, "Could not save the layout on this Unity version: use Window > Layouts > Save Layout and copy the file to\n" + full, "OK");
                return false;
            }
            if (path.Replace('\\', '/').StartsWith("Assets/", StringComparison.Ordinal))
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            Debug.Log($"[{title}] Layout saved: {full}");
            return true;
        }

        /// <summary>Applies <paramref name="path"/> once per project, on the first editor tick (not delayCall: an editor
        /// opened in the background runs no delayCall until focused). <paramref name="key"/> marks it done in the
        /// project's user settings. Call from an [InitializeOnLoadMethod].</summary>
        public static void ApplyOnFirstOpen(string path, string title, string key)
        {
            // Import workers and batch runs load editor scripts too, and have no windows to arrange.
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
            if (EditorUserSettings.GetConfigValue(key) == "1" || !File.Exists(path)) return;
            void Once()
            {
                EditorApplication.update -= Once;
                EditorUserSettings.SetConfigValue(key, "1");
                Apply(path, title, quiet: true);
            }
            EditorApplication.update += Once;
        }

        static bool TmpImporterOpen() =>
            Resources.FindObjectsOfTypeAll<EditorWindow>().Any(w => w != null && w.GetType().Name == "TMP_PackageResourceImporterWindow");

        static bool Invoke(string name, string path)
        {
            var methods = Type.GetType("UnityEditor.WindowLayout,UnityEditor")?
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Where(m => m.Name == name)
                .OrderBy(m => m.GetParameters().Length);
            if (methods == null) return false;
            foreach (var m in methods)
            {
                var ps = m.GetParameters();
                if (ps.Length == 0 || ps[0].ParameterType != typeof(string)) continue;
                var args = new object[ps.Length];
                args[0] = path;
                bool ok = true;
                for (int i = 1; i < ps.Length && ok; i++)
                {
                    if (ps[i].ParameterType == typeof(bool)) args[i] = false;
                    else if (ps[i].ParameterType.IsEnum) args[i] = Enum.ToObject(ps[i].ParameterType, 0);
                    else ok = false;
                }
                if (!ok) continue;
                try { m.Invoke(null, args); return true; }
                catch { /* try the next overload */ }
            }
            return false;
        }
    }
}
#endif
