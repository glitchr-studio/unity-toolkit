// AssetStoreToolsInstaller.cs
//
// Every project gets Unity's Asset Store Publishing Tools (com.unity.asset-store-tools), which the Asset Store uploader
// (Editor/AssetStore/AssetStorePublisher.cs) is built on: a project without them gets them added, once. They are not on
// Unity's registry and a package.json cannot depend on a git URL, so they are added to the project's manifest from here,
// from Unity's GitHub repository, pinned to 12.0.0's commit (the uploader uses their internal API, checked against that
// version). Removing them afterwards keeps them removed: the check is made once per project (kept with the project's
// user settings). A project that has them another way (embedded under Packages/, the old Assets/AssetStoreTools) is
// left alone. Batch mode never adds them: a build script that needs them names them in its manifest.
//
// Not from Unity 6000.5: 12.0.0, the latest release, does not compile there (GetInstanceID and the int overloads of
// AssetDatabase.GetAssetPath / AssetPreview.IsLoadingAssetPreview are errors, which the API Updater does not rewrite),
// and a package that does not compile stops the whole project compiling. 6000.0 to 6000.4 build it (6000.4 after the API
// Updater's rewrite of UnityEngine.GUID).

using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

static class AssetStoreToolsInstaller
{
    const string Package = "com.unity.asset-store-tools";
    const string GitUrl = "https://github.com/Unity-Technologies/com.unity.asset-store-tools.git" +
                          "?path=/com.unity.asset-store-tools#944773fcec4d9e1551bc8058523e5ccb649ab87e";
    const string CheckedKey = "GlitchArtStudio.AssetStoreToolsChecked";

    static AddRequest s_Request;

#if !UNITY_6000_5_OR_NEWER
    [InitializeOnLoadMethod]
#endif
    static void AddOnce()
    {
        if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
        if (EditorUserSettings.GetConfigValue(CheckedKey) == "1") return;
        EditorUserSettings.SetConfigValue(CheckedKey, "1");
        if (File.ReadAllText("Packages/manifest.json").Contains("\"" + Package + "\"")) return;
        if (Directory.Exists("Packages/" + Package) || Directory.Exists("Assets/AssetStoreTools")) return;
        Debug.Log("[Glitch Art Studio] Adding the Asset Store Publishing Tools (" + Package + " 12.0.0, from GitHub).");
        s_Request = Client.Add(GitUrl);
        EditorApplication.update += Watch;
    }

    // A failed add (no network, git missing, another Package Manager operation) is tried again at the next load.
    static void Watch()
    {
        if (s_Request == null || !s_Request.IsCompleted) return;
        EditorApplication.update -= Watch;
        if (s_Request.Status == StatusCode.Failure)
        {
            EditorUserSettings.SetConfigValue(CheckedKey, "");
            Debug.LogWarning("[Glitch Art Studio] The Asset Store Publishing Tools were not added (tried again at the next " +
                             "load): " + s_Request.Error?.message);
        }
        s_Request = null;
    }
}
