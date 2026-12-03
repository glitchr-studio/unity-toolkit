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

    // ---- No update window; the versions and the upgrade on the Welcome page instead --------------------------------

    // The tools look for a newer copy of themselves at every editor start and open "Asset Store Tools Update Check"
    // over the editor when one is out. Their own preference for it (AST_CheckForUpdates, in the project's PlayerPrefs)
    // is turned off here at every load, before their check runs on the editor's first update. Their preferences, once
    // read, are held in memory, so the copy held there (if any yet) is turned off too. The toolkit's Welcome page says
    // which version is installed and which is out, and upgrades with one button (ToolkitWelcome, "Asset Store Tools").
    const string UpdateCheckPref = "AST_CheckForUpdates";
    const string LatestUrl = "https://api.assetstore.unity3d.com/package/latest-version/115";
    const string LatestKey = "GlitchArtStudio.AssetStoreToolsLatest";
    const string StorePage = "https://assetstore.unity.com/packages/tools/utilities/asset-store-publishing-tools-115";

    [InitializeOnLoadMethod]
    static void NoUpdateWindow()
    {
        if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
        if (PlayerPrefs.GetInt(UpdateCheckPref, 1) != 0) { PlayerPrefs.SetInt(UpdateCheckPref, 0); PlayerPrefs.Save(); }
        var type = Type.GetType("AssetStoreTools.Utility.ASToolsPreferences, asset-store-tools-editor");
        var held = type?.GetField("s_instance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null);
        if (held != null) type.GetField("CheckForUpdates")?.SetValue(held, false);
    }

    /// <summary>The installed version of the tools, or null when they are not in the project.</summary>
    public static string Installed =>
        UnityEditor.PackageManager.PackageInfo.FindForPackageName(Package)?.version ??
        (Directory.Exists("Assets/AssetStoreTools") ? "legacy (Assets/AssetStoreTools)" : null);

    static UnityEngine.Networking.UnityWebRequest s_Latest;

    /// <summary>
    /// The newest version on the Asset Store, asked once per editor session (the tools' own address); null until the
    /// answer is in or when it could not be had.
    /// </summary>
    public static string Latest
    {
        get
        {
            string known = SessionState.GetString(LatestKey, "");
            if (known != "") return known == "?" ? null : known;
            if (s_Latest == null)
            {
                s_Latest = UnityEngine.Networking.UnityWebRequest.Get(LatestUrl);
                s_Latest.timeout = 15;
                s_Latest.SendWebRequest().completed += _ =>
                {
                    string found = "?";
                    if (s_Latest.result == UnityEngine.Networking.UnityWebRequest.Result.Success)
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(s_Latest.downloadHandler.text, "\"version\"\\s*:\\s*\"([^\"]+)\"");
                        if (m.Success) found = m.Groups[1].Value;
                    }
                    SessionState.SetString(LatestKey, found);
                    s_Latest.Dispose();
                    UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                };
            }
            return null;
        }
    }

    /// <summary>Whether the Asset Store has a newer version than the one installed.</summary>
    public static bool Outdated =>
        Version.TryParse(Installed ?? "", out var have) && Version.TryParse(Latest ?? "", out var newest) && newest > have;

    static string s_DownloadedFile, s_DownloadedVersion;
    static DateTime s_DownloadedTime;

    /// <summary>
    /// The version of the copy downloaded from the Asset Store on this machine (My Assets > Download), read from its
    /// package.json inside the .unitypackage; null when there is none. Read again when the file changes.
    /// </summary>
    public static string Downloaded
    {
        get
        {
            string file = StoreCopy();
            if (file == null) return null;
            var time = File.GetLastWriteTimeUtc(file);
            if (file != s_DownloadedFile || time != s_DownloadedTime)
            {
                s_DownloadedFile = file; s_DownloadedTime = time;
                s_DownloadedVersion = VersionInside(file);
            }
            return s_DownloadedVersion;
        }
    }

    /// <summary>Whether the downloaded copy is newer than the one installed (it can be installed without a download).</summary>
    public static bool DownloadIsNewer =>
        Version.TryParse(Installed ?? "", out var have) && Version.TryParse(Downloaded ?? "", out var got) && got > have;

    const long StoreId = 115; // the tools' product on the Asset Store
    const string UpgradingKey = "GlitchArtStudio.AssetStoreToolsUpgrading";
    static string s_Problem;
    static double s_Asked;

    /// <summary>Whether an upgrade is under way: the newest copy being downloaded, to be installed when it is in.</summary>
    public static bool Upgrading => SessionState.GetBool(UpgradingKey, false);

    /// <summary>How far the download is, 0 to 1; 0 when none is under way.</summary>
    public static float Progress { get; private set; }

    /// <summary>Why the last upgrade did not go through; null when it did or none was asked for.</summary>
    public static string Problem => s_Problem;

    /// <summary>
    /// Upgrades the tools, with no window in between. The downloaded copy, when newer than the installed one, is
    /// installed at once. Otherwise the newest is downloaded from the Asset Store by the Package Manager's own
    /// downloader (the account signed in to the editor; its window is not opened) and installed when it is in. Only
    /// when that downloader cannot be had is the Package Manager opened on My Assets, searched for the tools. The
    /// tools are an embedded package (the .unitypackage puts them in Packages/), which the Package Manager's In
    /// Project list cannot update.
    /// </summary>
    public static void Upgrade()
    {
        s_Problem = null;
        if (DownloadIsNewer || (Installed == null && Downloaded != null)) { Install(); return; }
        if (Upgrading) return;
        if (!StartDownload(out string problem))
        {
            if (problem != null) { s_Problem = problem; return; }
            OpenMyAssets();
            return;
        }
        SessionState.SetBool(UpgradingKey, true);
        s_Asked = EditorApplication.timeSinceStartup;
        EditorApplication.update += WatchDownload;
    }

    // A download outlives a reload of the scripts; the watch on it is taken up again.
    [InitializeOnLoadMethod]
    static void WatchAgain()
    {
        if (!Upgrading) return;
        s_Asked = EditorApplication.timeSinceStartup;
        EditorApplication.update += WatchDownload;
    }

    static void Install()
    {
        string file = StoreCopy();
        if (file == null) return;
        Debug.Log("[Forge Toolkit] Installing the Asset Store Publishing Tools " + Downloaded + " (" + file + ").");
        AssetDatabase.ImportPackage(file, false);
    }

    static void WatchDownload()
    {
        object operation = Downloader(out _) is object manager ? Call(manager, "GetDownloadOperation", (long?)StoreId) : null;
        bool running = operation != null && (Get(operation, "isInProgress") is bool busy && busy);
        if (running)
        {
            Progress = Get(operation, "progressPercentage") is float done ? Mathf.Clamp01(done) : 0f;
            s_Asked = EditorApplication.timeSinceStartup;
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            return;
        }
        string error = operation != null ? Get(operation, "errorMessage") as string : null;
        bool ready = DownloadIsNewer || (Installed == null && Downloaded != null);
        // Between the asking and the download's first sign there is nothing to see: waited for, not for ever.
        if (!ready && string.IsNullOrEmpty(error) && EditorApplication.timeSinceStartup - s_Asked < 20.0) return;
        EditorApplication.update -= WatchDownload;
        SessionState.SetBool(UpgradingKey, false);
        Progress = 0f;
        if (ready) Install();
        else s_Problem = string.IsNullOrEmpty(error) ? "The Asset Store did not send the tools." : error;
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }

    // The Package Manager's downloader of Asset Store packages (internal: ServicesContainer > IAssetStoreDownloadManager),
    // which signs the request with the editor's account and puts the file where My Assets > Download puts it.
    static object Downloader(out Type contract)
    {
        contract = null;
        try
        {
            var assembly = typeof(UnityEditor.PackageManager.UI.Window).Assembly;
            var container = assembly.GetType("UnityEditor.PackageManager.UI.Internal.ServicesContainer");
            contract = assembly.GetType("UnityEditor.PackageManager.UI.Internal.IAssetStoreDownloadManager");
            if (container == null || contract == null) return null;
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                                                       System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.FlattenHierarchy;
            object services = container.GetProperty("instance", Any)?.GetValue(null);
            var resolve = container.GetMethod("Resolve", Any);
            return services == null || resolve == null ? null : resolve.MakeGenericMethod(contract).Invoke(services, null);
        }
        catch (Exception) { return null; }
    }

    // False with no problem: the downloader is not there (another Unity), and My Assets is opened instead.
    static bool StartDownload(out string problem)
    {
        problem = null;
        object manager = Downloader(out Type contract);
        var download = contract?.GetMethod("Download", new[] { typeof(System.Collections.Generic.IEnumerable<long>) });
        if (manager == null || download == null) return false;
        if (string.IsNullOrEmpty(CloudProjectSettings.accessToken)) { problem = "Sign in to Unity (the account button of the editor) to download the tools."; return false; }
        try
        {
            if (download.Invoke(manager, new object[] { new[] { StoreId } }) is bool started && !started) { problem = "The Asset Store did not start the download."; return false; }
            return true;
        }
        catch (Exception) { return false; }
    }

    static object Call(object target, string method, params object[] arguments)
    {
        try { return target.GetType().GetMethod(method, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(target, arguments); }
        catch (Exception) { return null; }
    }

    static object Get(object target, string property)
    {
        try { return target.GetType().GetProperty(property, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(target); }
        catch (Exception) { return null; }
    }

    static void OpenMyAssets()
    {
        try
        {
            var window = typeof(UnityEditor.PackageManager.UI.Window).Assembly.GetType("UnityEditor.PackageManager.UI.PackageManagerWindow");
            var open = window?.GetMethod("OpenAndSelectPage", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                null, new[] { typeof(string), typeof(string) }, null);
            if (open != null) { open.Invoke(null, new object[] { "MyAssets", "Asset Store Publishing Tools" }); return; }
        }
        catch (Exception) { }
        Application.OpenURL(StorePage);
    }

    // The "version" in Packages/com.unity.asset-store-tools/package.json inside a .unitypackage (a gzipped tar of
    // <guid>/pathname and <guid>/asset files).
    static string VersionInside(string unitypackage)
    {
        try
        {
            var pathnames = new System.Collections.Generic.Dictionary<string, string>();
            var assets = new System.Collections.Generic.Dictionary<string, byte[]>();
            using var gz = new System.IO.Compression.GZipStream(File.OpenRead(unitypackage), System.IO.Compression.CompressionMode.Decompress);
            var header = new byte[512];
            while (ReadFull(gz, header) == 512)
            {
                string name = System.Text.Encoding.ASCII.GetString(header, 0, 100).TrimEnd('\0');
                if (name.Length == 0) break;
                long size = Convert.ToInt64(System.Text.Encoding.ASCII.GetString(header, 124, 12).Trim('\0', ' ').PadLeft(1, '0'), 8);
                long padded = (size + 511) / 512 * 512;
                bool wanted = (name.EndsWith("/pathname") || name.EndsWith("/asset")) && size < 1 << 20;
                var body = new byte[wanted ? padded : 0];
                if (wanted) ReadFull(gz, body); else Skip(gz, padded);
                if (!wanted) continue;
                string guid = name.Substring(0, name.IndexOf('/') < 0 ? 0 : name.LastIndexOf('/')).TrimStart('.', '/');
                if (name.EndsWith("/pathname")) pathnames[guid] = System.Text.Encoding.UTF8.GetString(body, 0, (int)size).Split('\n')[0].Trim();
                else assets[guid] = body.Take((int)size).ToArray();
            }
            foreach (var (guid, path) in pathnames.Select(p => (p.Key, p.Value)))
                if (path.EndsWith(Package + "/package.json") && assets.TryGetValue(guid, out var json))
                {
                    var m = System.Text.RegularExpressions.Regex.Match(System.Text.Encoding.UTF8.GetString(json), "\"version\"\\s*:\\s*\"([^\"]+)\"");
                    if (m.Success) return m.Groups[1].Value;
                }
        }
        catch (Exception) { }
        return null;
    }

    static int ReadFull(Stream s, byte[] buffer)
    {
        int got = 0, n;
        while (got < buffer.Length && (n = s.Read(buffer, got, buffer.Length - got)) > 0) got += n;
        return got;
    }

    static void Skip(Stream s, long count)
    {
        var scratch = new byte[81920];
        while (count > 0) { int n = s.Read(scratch, 0, (int)Math.Min(scratch.Length, count)); if (n <= 0) break; count -= n; }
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
            Debug.Log("[Forge Toolkit] Adding the Asset Store Publishing Tools from the Asset Store's copy (" + cached + ").");
            AssetDatabase.ImportPackage(cached, false);
            return;
        }
#if UNITY_6000_5_OR_NEWER
        if (SessionState.GetBool(CheckedKey, false)) return;
        SessionState.SetBool(CheckedKey, true);
        Debug.Log("[Forge Toolkit] The Asset Store Publishing Tools are not added: download them once in Package Manager > " +
                  "My Assets > Asset Store Publishing Tools (12.0.0, the last release on GitHub, does not compile on Unity 6000.5).");
#else
        EditorUserSettings.SetConfigValue(CheckedKey, "1");
        Debug.Log("[Forge Toolkit] Adding the Asset Store Publishing Tools (" + Package + " 12.0.0, from GitHub; newer ones " +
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
            Debug.LogWarning("[Forge Toolkit] The Asset Store Publishing Tools were not added (tried again at the next " +
                             "load): " + s_Request.Error?.message);
        }
        s_Request = null;
    }
}
