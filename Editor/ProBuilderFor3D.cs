// ProBuilderFor3D.cs
//
// Every 3D project gets ProBuilder (com.unity.probuilder): a project whose editor default mode is 3D (Project Settings
// > Editor > Default Behaviour Mode) and has no ProBuilder in Packages/manifest.json gets it added, once. 2D projects
// are left alone. Removing ProBuilder afterwards keeps it removed: the check is made once per project (kept with the
// project's user settings).
//
// The version is the one this editor recommends (Unity ships it with the editor, so it installs offline).

using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

static class ProBuilderFor3D
{
    const string Package = "com.unity.probuilder";
    const string CheckedKey = "GlitchArtStudio.ProBuilderChecked";

    [InitializeOnLoadMethod]
    static void AddToA3DProject()
    {
        if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
        if (EditorUserSettings.GetConfigValue(CheckedKey) == "1") return;
        EditorUserSettings.SetConfigValue(CheckedKey, "1");
        if (EditorSettings.defaultBehaviorMode != EditorBehaviorMode.Mode3D) return;
        if (File.ReadAllText("Packages/manifest.json").Contains("\"" + Package + "\"")) return;
        Debug.Log("[Glitch Art Studio] A 3D project: adding ProBuilder (" + Package + ").");
        Client.Add(Package);
    }
}
