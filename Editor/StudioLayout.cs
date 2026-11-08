// StudioLayout.cs
//
// The Glitch Art Studio editor layout:
//   Hierarchy | MCP for Unity    Scene | Game                     Inspector
//   Project | Project Settings | Console | Animation              (full height)
//
// A project that keeps a layout of its own in ProjectSettings/GlitchArtStudioLayout.wlt (the template does, so a clone
// of it starts in it) gets it applied once, the first time the editor opens. Any other project keeps its arrangement:
// Tools ▸ Glitch Art Studio ▸ Apply Studio Layout loads the project's layout, or the package's when it has none, and
// Save Current Layout writes the project's. Window ▸ Layouts gives any other arrangement back.
//
// Unity has no public layout API: UnityEditor.WindowLayout's LoadWindowLayout / SaveWindowLayout are called by
// reflection, trying each overload that takes a path.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

static class StudioLayout
{
    const string LayoutPath = "ProjectSettings/GlitchArtStudioLayout.wlt";
    const string PackageLayoutPath = "Packages/io.glitchr.toolkit/Editor/Layouts/GlitchArtStudio.wlt";
    const string AppliedKey = "GlitchArtStudio.LayoutApplied";

    [InitializeOnLoadMethod]
    static void ApplyOnFirstOpen()
    {
        // Import workers and batch runs load editor scripts too, and have no windows to arrange.
        if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
        if (EditorUserSettings.GetConfigValue(AppliedKey) == "1" || !File.Exists(LayoutPath)) return;
        // Loading a layout destroys every window, so it waits for the first editor tick. Not delayCall: an editor
        // opened in the background runs no delayCall until it is focused, while update ticks.
        EditorApplication.update += ApplyOnce;
    }

    static void ApplyOnce()
    {
        EditorApplication.update -= ApplyOnce;
        EditorUserSettings.SetConfigValue(AppliedKey, "1");
        Apply(quiet: true);
    }

    [MenuItem("Tools/Glitch Art Studio/Apply Studio Layout", false, 10)]
    static void ApplyMenu() => Apply(quiet: false);

    [MenuItem("Tools/Glitch Art Studio/Save Current Layout as Studio Layout", false, 11)]
    static void SaveMenu()
    {
        var path = Path.GetFullPath(LayoutPath);
        if (!EditorUtility.DisplayDialog("Glitch Art Studio",
                "Save the current window arrangement as this project's layout?\n\n" + path, "Save", "Cancel"))
            return;
        if (!Invoke("SaveWindowLayout", path))
            EditorUtility.DisplayDialog("Glitch Art Studio", "Could not save the layout on this Unity version.", "OK");
    }

    static void Apply(bool quiet)
    {
        var path = Path.GetFullPath(File.Exists(LayoutPath) ? LayoutPath : PackageLayoutPath);
        if (!File.Exists(path))
        {
            if (!quiet) EditorUtility.DisplayDialog("Glitch Art Studio", "Layout file not found:\n" + path, "OK");
            return;
        }
        if (!Invoke("LoadWindowLayout", path) && !quiet)
            EditorUtility.DisplayDialog("Glitch Art Studio", "Could not apply the layout on this Unity version.", "OK");
    }

    // Calls the first overload of UnityEditor.WindowLayout.<name> that takes the path, then only bools or flag
    // enums (all false / 0: no dialogs, no extra saving).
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
