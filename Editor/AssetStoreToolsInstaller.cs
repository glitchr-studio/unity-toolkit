// AssetStoreToolsInstaller.cs
//
// Every project gets Unity's Asset Store Publishing Tools (com.unity.asset-store-tools), which the Asset Store uploader
// (Editor/AssetStore/AssetStorePublisher.cs) is built on: a project without them gets them added, once. They are not on
// Unity's registry and a package.json cannot depend on them, so they are added from here, the newest copy first:
//
//   1. the Asset Store's own, when this machine has downloaded it (Package Manager > My Assets > Asset Store Publishing
//      Tools > Download; 12.0.5 compiles on Unity 6000.0 to 6000.5): imported as My Assets imports it, into
//      Packages/com.unity.asset-store-tools
//   2. otherwise, before Unity 6000.5, 12.0.0 from Unity's GitHub repository (the last release published there), pinned
//      by commit. 12.0.0 does not compile on 6000.5 (GetInstanceID is an error there), and a package that does not
//      compile stops the whole project compiling
//   3. otherwise nothing: the Console says to download them, and the check is made again at the next load
//
// Removing them afterwards keeps them removed: once added, the check is not made again in that project (kept with the
// project's user settings). A project that has them already (the manifest, Packages/, the old Assets/AssetStoreTools)
// is left alone. Batch mode never adds them: a build script that needs them names them in its manifest.

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

static class AssetStoreToolsInstaller
{
    const string Package = "com.unity.asset-store-tools";
    const string GitUrl = "https://github.com/Unity-Technologies/com.unity.asset-store-tools.git" +
                          "?path=/com.unity.asset-store-tools#944773fcec4d9e1551bc8058523e5ccb649ab87e";
    const string StoreFile = "Asset Store Publishing Tools.unitypackage";
    const string CheckedKey = "GlitchArtStudio.AssetStoreToolsChecked";

    static AddRequest s_Request;

    [InitializeOnLoadMethod]
    static void AddOnce()
    {
        if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
        if (EditorUserSettings.GetConfigValue(CheckedKey) == "1") return;
        if (Present()) { EditorUserSettings.SetConfigValue(CheckedKey, "1"); return; }
        EditorApplication.delayCall += Add;
    }

    static bool Present() =>
        File.ReadAllText("Packages/manifest.json").Contains("\"" + Package + "\"") ||
        Directory.Exists("Packages/" + Package) || Directory.Exists("Assets/AssetStoreTools");

    static void Add()
    {
        string cached = StoreCopy();
        if (cached != null)
        {
            EditorUserSettings.SetConfigValue(CheckedKey, "1");
            Debug.Log("[Glitch Art Studio] Adding the Asset Store Publishing Tools from the Asset Store's copy (" + cached + ").");
            AssetDatabase.ImportPackage(cached, false);
            return;
        }
#if UNITY_6000_5_OR_NEWER
        if (SessionState.GetBool(CheckedKey, false)) return;
        SessionState.SetBool(CheckedKey, true);
        Debug.Log("[Glitch Art Studio] The Asset Store Publishing Tools are not added: download them once in Package Manager > " +
                  "My Assets > Asset Store Publishing Tools (12.0.0, the last release on GitHub, does not compile on Unity 6000.5).");
#else
        EditorUserSettings.SetConfigValue(CheckedKey, "1");
        Debug.Log("[Glitch Art Studio] Adding the Asset Store Publishing Tools (" + Package + " 12.0.0, from GitHub; newer ones " +
                  "come from Package Manager > My Assets).");
        s_Request = Client.Add(GitUrl);
        EditorApplication.update += Watch;
#endif
    }

    // The Asset Store's download of the tools: <cache>/Unity Technologies/<category>/Asset Store Publishing Tools.unitypackage,
    // the cache being Unity's default one for this system.
    static string StoreCopy()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
        string cache = Application.platform switch
        {
            RuntimePlatform.OSXEditor => Path.Combine(home, "Library/Unity/Asset Store-5.x"),
            RuntimePlatform.WindowsEditor => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Unity", "Asset Store-5.x"),
            _ => Path.Combine(home, ".local/share/unity3d/Asset Store-5.x"),
        };
        string publisher = Path.Combine(cache, "Unity Technologies");
        if (!Directory.Exists(publisher)) return null;
        return Directory.GetFiles(publisher, StoreFile, SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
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
