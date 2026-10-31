// EditorDockIcon.cs - each editor's macOS Dock tile shows its own project's icon, set per project in Project Settings
// > Dock Icon. DEV-ENVIRONMENT ONLY: editor code, never part of a build or package.
#if UNITY_EDITOR_OSX
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>
/// Replaces the Unity Editor's Dock icon with this project's icon, so several
/// editors open at once can be told apart at a glance. The image comes from
/// DockIconSettings if one is set (Tools > Dock Icon Settings), otherwise from
/// the largest Standalone player icon.
///
/// Unity has no API for this — all editor instances share one Unity.app and
/// therefore one Dock icon (a long-standing feature request). The Dock tile is
/// an AppKit property, so this reaches it through the Objective-C runtime:
///     [NSApp setApplicationIconImage:[[NSImage alloc] initWithContentsOfFile:path]]
///
/// Setting it once is not enough: Unity paints its own compile-progress
/// indicator onto the Dock tile, which resets the icon behind our back. So we
/// re-apply when Unity comes out of a compile or an import — the moments it
/// paints — watched as two bools on a 1s timer, not a reload of the image.
/// Asking AppKit which image the tile shows does not work: applicationIconImage
/// returns a new copy on every call, so comparing it with ours (or with the copy
/// of a second ago) never matched, and the icon was set again, the full image
/// redrawn on the main thread, every second, idle or not (measured 2026-09-24).
///
/// NO CLICK NEEDED, EVER. Unity also paints the tile while it starts, while
/// any background task shows progress (Progress API: imports, conversions,
/// bakes) and when it comes back to the front, and nothing tells us. So the
/// icon also goes back when the last progress item ends, when the editor
/// regains focus, several times during the first minute after each load, and
/// on a slow 30 s safety tick - one setApplicationIconImage each, never a
/// reload of the image. A project with no icon anywhere (no settings, no
/// Standalone player icon) gets a settings asset pointing at the best image
/// found in it (.icns, .ico, then a texture named *icon* or *logo*), once.
///
/// The change is per-process and purely cosmetic: it lasts until the editor
/// quits, touches nothing on disk beyond that one-time settings asset, and
/// leaves Unity.app itself untouched.
/// </summary>
[InitializeOnLoad]
internal static class EditorDockIcon
{
    const string Objc = "/usr/lib/libobjc.dylib";
    const double PollSeconds = 1.0;
    const double RetrySeconds = 5.0;
    /// <summary>Failed attempts before giving up for the session (~1 min of retries).</summary>
    const int MaxFailures = 12;
    /// <summary>Seconds after a load (editor start, domain reload) at which the icon is put back anyway: Unity
    /// finishes starting - main window, layout, start-up import - after our first apply and repaints the tile.</summary>
    static readonly double[] SettleSeconds = { 2, 5, 10, 20, 40, 60 };
    /// <summary>A safety re-apply while idle: one AppKit call, the image already loaded.</summary>
    const double SafetySeconds = 30.0;

    [DllImport(Objc, EntryPoint = "objc_getClass")]
    static extern IntPtr GetClass(string name);

    [DllImport(Objc, EntryPoint = "sel_registerName")]
    static extern IntPtr Sel(string name);

    // objc_msgSend is variadic in C, but arm64 passes arguments differently per
    // signature — so each arity needs its own strongly typed declaration.
    [DllImport(Objc, EntryPoint = "objc_msgSend")]
    static extern IntPtr Send(IntPtr target, IntPtr selector);

    [DllImport(Objc, EntryPoint = "objc_msgSend")]
    static extern IntPtr Send(IntPtr target, IntPtr selector, IntPtr arg);

    /// <summary>The NSImage we installed, retained for the editor's lifetime.</summary>
    static IntPtr _icon;
    /// <summary>File the current NSImage was built from; re-read to pick up edits.</summary>
    static string _loadedPath;
    /// <summary>Its timestamp when loaded, so regenerating the file in place is noticed.</summary>
    static System.DateTime _loadedStamp;
    static double _nextPoll;
    /// <summary>Unity compiling or importing at the last poll: it paints the Dock tile meanwhile.</summary>
    static bool _wasBusy;
    /// <summary>
    /// Consecutive failures. A failure is NOT final: the first attempt runs while the editor is still
    /// starting (NSApp or the icon file may not be ready yet), and a permanent "failed" flag there left
    /// the Dock untouched until Tools > Refresh Editor Dock Icon was used by hand. Retry slowly instead.
    /// </summary>
    static int _failures;
    static bool GaveUp => _failures >= MaxFailures;
    /// <summary>Fresh settings searches made while nothing is installed yet (bounded, see Poll).</summary>
    static int _startupLookups;
    static bool _warnedMissingPath;
    /// <summary>The DockIconSettings asset, found once and kept (see LoadSettings).</summary>
    static DockIconSettings _settings;
    static bool _settingsStale = true;
    static double _loadedAt, _nextSafety;
    static int _settled;
    /// <summary>A default was looked for this editor session (see EnsureDefault): once is enough, across reloads.</summary>
    const string DefaultTriedKey = "EditorDockIcon.DefaultTried";

    static EditorDockIcon()
    {
        // Defer: during static construction the editor is still wiring itself up
        // and NSApp may not be ready.
        EditorApplication.delayCall += () => { EnsureDefault(); Apply(false); };
        EditorApplication.update += Poll;
        AssemblyReloadEvents.afterAssemblyReload += () => Apply(false);
        // Back to the front: whatever Unity painted meanwhile is replaced.
        EditorApplication.focusChanged += focused => { if (focused) Reassert(); };
        _loadedAt = EditorApplication.timeSinceStartup;
        _settled = 0;
        // The only moment the settings asset can appear, move or vanish.
        EditorApplication.projectChanged += () => _settingsStale = true;
    }

    [MenuItem("Tools/Refresh Editor Dock Icon")]
    static void ApplyFromMenu() => Refresh();

    /// <summary>Re-reads DockIconSettings and re-installs the Dock icon right
    /// away. Shared by the menu item above and by anything that just changed
    /// the settings asset (the Project Settings page, the Project-window
    /// "Set as Editor Dock Icon" shortcut) so there is no separate "now apply
    /// it" step after editing.</summary>
    internal static void Refresh()
    {
        _failures = 0;
        _settingsStale = true;   // look the settings asset up again, it may have just been created or moved
        _warnedMissingPath = false;
        Discard();
        Apply(true);
    }

    /// <summary>Jumps to the Project Settings page (DockIconSettingsProvider),
    /// creating the settings asset on first use.</summary>
    [MenuItem("Tools/Dock Icon Settings")]
    static void OpenSettings()
    {
        _ = LoadSettings() ?? CreateSettings();
        SettingsService.OpenProjectSettings("Project/Dock Icon");
    }

    static void Discard()
    {
        if (_icon != IntPtr.Zero) Send(_icon, Sel("release"));
        _icon = IntPtr.Zero;
        _loadedPath = null;
        _loadedStamp = default;
    }

    /// <summary>
    /// Re-install the icon if something else (Unity's compile-progress tile)
    /// has taken the Dock over - which it does while compiling or importing, so
    /// the icon goes back when that ends. Two bools and a file date per second.
    /// </summary>
    static void Poll()
    {
        if (GaveUp) return;
        if (EditorApplication.timeSinceStartup < _nextPoll) return;

        // Nothing installed yet: the settings asset may simply not exist at editor
        // start-up. Keep retrying, but slowly - each attempt does an asset search.
        if (_icon == IntPtr.Zero)
        {
            _nextPoll = EditorApplication.timeSinceStartup + RetrySeconds;
            // A search made during start-up can run before the asset database is ready and cache "no settings";
            // search again on the first retries (about a minute), then trust the cache (FindAssets is costly).
            if (_startupLookups < MaxFailures) { _startupLookups++; _settingsStale = true; }
            if (ResolveIconPath() != null) Apply(false);
            return;
        }

        _nextPoll = EditorApplication.timeSinceStartup + PollSeconds;

        try
        {
            // Picked a different texture, or rewrote the same file? Rebuild from disk.
            var current = ResolveIconPath();
            if (current != _loadedPath ||
                (current != null && File.GetLastWriteTimeUtc(current) != _loadedStamp))
            {
                Discard(); Apply(false); return;
            }

            // Unity just stopped painting its progress (a compile, an import, any Progress task): ours again.
            var busy = EditorApplication.isCompiling || EditorApplication.isUpdating || ProgressRunning();
            var done = _wasBusy && !busy;
            _wasBusy = busy;
            var now = EditorApplication.timeSinceStartup;
            // The first minute after a load, and a slow safety tick afterwards.
            var settle = _settled < SettleSeconds.Length && now - _loadedAt >= SettleSeconds[_settled];
            if (settle) _settled++;
            var safety = !busy && now >= _nextSafety;
            if (done || settle || safety) Reassert();
        }
        catch (Exception e)
        {
            Fail(e, false);
        }
    }

    /// <summary>Puts the loaded image back on the tile: one AppKit call, no file read.</summary>
    static void Reassert()
    {
        if (_icon == IntPtr.Zero || GaveUp) return;
        _nextSafety = EditorApplication.timeSinceStartup + SafetySeconds;
        try
        {
            var app = Send(GetClass("NSApplication"), Sel("sharedApplication"));
            if (app != IntPtr.Zero) Send(app, Sel("setApplicationIconImage:"), _icon);
        }
        catch (Exception e) { Fail(e, false); }
    }

    /// <summary>Any Progress item still running (Unity paints the Dock tile's progress bar for them).</summary>
    static bool ProgressRunning()
    {
        foreach (var item in Progress.EnumerateItems())
            if (item != null && item.running) return true;
        return false;
    }

    /// <summary>
    /// A project where nothing gives an icon - no settings asset (or an empty one) and no Standalone player icon -
    /// gets one without anybody choosing: the settings asset is created if needed and pointed at the best image
    /// found under Assets/ (.icns, then .ico, then the largest texture named *icon* or *logo*). Once per session,
    /// and only while nothing resolves, so a choice made by hand is never overwritten.
    /// </summary>
    static void EnsureDefault()
    {
        if (SessionState.GetBool(DefaultTriedKey, false)) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += EnsureDefault;   // the asset database is busy: after it
            return;
        }
        SessionState.SetBool(DefaultTriedKey, true);
        try
        {
            _settingsStale = true;
            if (ResolveIconPath() != null) return;
            var found = FindProjectImage();
            if (found == null) return;
            var settings = LoadSettings() ?? CreateSettings();
            if (found.EndsWith(".icns", StringComparison.OrdinalIgnoreCase) || found.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                settings.iconFilePath = found;
            else
                settings.icon = AssetDatabase.LoadAssetAtPath<Texture2D>(found);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"[EditorDockIcon] No Dock icon was set for this project: using {found} (Tools > Dock Icon Settings to change it).");
        }
        catch (Exception e) { Debug.LogWarning($"[EditorDockIcon] Could not pick a default Dock icon: {e.Message}"); }
    }

    /// <summary>The project's best icon-like image, as an Assets/ path, or null. A file walk, done once.</summary>
    static string FindProjectImage()
    {
        var root = Path.GetDirectoryName(Application.dataPath) ?? "";
        string best = null; int rank = int.MaxValue; long size = -1;
        foreach (var full in Directory.EnumerateFiles(Application.dataPath, "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(full).ToLowerInvariant();
            var name = Path.GetFileNameWithoutExtension(full).ToLowerInvariant();
            int r = ext == ".icns" ? 0 : ext == ".ico" ? 1
                  : (ext == ".png" || ext == ".jpg" || ext == ".jpeg") && (name.Contains("icon") || name.Contains("logo")) ? 2 : -1;
            if (r < 0 || r > rank) continue;
            long len = new FileInfo(full).Length;
            if (r < rank || len > size) { best = full; rank = r; size = len; }
        }
        return best == null ? null : best.Substring(root.Length + 1).Replace('\\', '/');
    }

    /// <summary>Counts a failure and backs off; warns once when giving up (or right away when asked by hand).</summary>
    static void Fail(Exception e, bool verbose)
    {
        _failures++;
        _nextPoll = EditorApplication.timeSinceStartup + RetrySeconds;
        if (verbose || _failures == MaxFailures)
            Debug.LogWarning($"[EditorDockIcon] Could not set the Dock icon: {e.Message}" +
                             (GaveUp ? " (giving up until Tools > Refresh Editor Dock Icon)" : ""));
    }

    static void Apply(bool verbose)
    {
        if (GaveUp && !verbose) return;

        var path = ResolveIconPath();
        if (path == null)
        {
            if (verbose)
                Debug.LogWarning("[EditorDockIcon] No Standalone player icon is set " +
                                 "(Project Settings > Player > Icon), so there is nothing to show.");
            return;
        }

        try
        {
            if (_icon == IntPtr.Zero)
            {
                _icon = LoadImage(path);
                _loadedPath = path;
                _loadedStamp = File.GetLastWriteTimeUtc(path);
            }
            var app = Send(GetClass("NSApplication"), Sel("sharedApplication"));
            Send(app, Sel("setApplicationIconImage:"), _icon);
            SetProcessName(PlayerSettings.productName);

            _failures = 0;
            if (verbose)
                Debug.Log($"[EditorDockIcon] Dock icon set from {path}; " +
                          $"process name set to \"{PlayerSettings.productName}\"");
        }
        catch (Exception e)
        {
            Fail(e, verbose);
        }
    }

    /// <summary>
    /// Absolute path of the image to show: the DockIconSettings override if set,
    /// otherwise the largest configured Standalone icon. Null when neither exists.
    /// </summary>
    static string ResolveIconPath()
    {
        var settings = LoadSettings();

        // A raw path first: .ico/.icns have no Unity importer, so they can never be
        // assigned to the Texture2D field, but macOS decodes them natively.
        if (settings != null && !string.IsNullOrEmpty(settings.iconFilePath))
        {
            var raw = settings.iconFilePath;
            if (!Path.IsPathRooted(raw))
                raw = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", raw);
            if (File.Exists(raw)) return raw;
            if (!_warnedMissingPath)
            {
                _warnedMissingPath = true;
                Debug.LogWarning($"[EditorDockIcon] Icon File Path not found: {settings.iconFilePath}");
            }
        }

        if (settings != null && settings.icon != null)
        {
            var overridePath = AbsolutePath(settings.icon);
            if (overridePath != null) return overridePath;
        }

        var icons = PlayerSettings.GetIcons(NamedBuildTarget.Standalone, IconKind.Any);
        if (icons == null) return null;

        Texture2D best = null;
        foreach (var icon in icons)
            if (icon != null && (best == null || icon.width > best.width))
                best = icon;
        return best == null ? null : AbsolutePath(best);
    }

    static string AbsolutePath(Texture2D texture)
    {
        var assetPath = AssetDatabase.GetAssetPath(texture);
        if (string.IsNullOrEmpty(assetPath)) return null;

        // dataPath ends in "/Assets"; asset paths start with "Assets/".
        var full = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", assetPath);
        return File.Exists(full) ? full : null;
    }

    /// <summary>
    /// The settings asset, SEARCHED FOR ONCE and then kept until the project changes. Poll resolves the icon every
    /// second, and AssetDatabase.FindAssets allocates about 9 MB of native memory per call (measured): at 1 Hz
    /// that is ~9 MB/s, which Unity only hands back on its periodic asset garbage collection - the idle editor
    /// climbed from ~7.5 to ~11 GB and fell back every 8 minutes, all night. Unity's null check also covers the
    /// asset being deleted.
    /// </summary>
    internal static DockIconSettings LoadSettings()
    {
        if (!_settingsStale && _settings != null) return _settings;
        if (!_settingsStale && _settings == null && _searchedEmpty) return null;
        var guids = AssetDatabase.FindAssets("t:DockIconSettings");
        _settings = guids.Length == 0
            ? null
            : AssetDatabase.LoadAssetAtPath<DockIconSettings>(AssetDatabase.GUIDToAssetPath(guids[0]));
        _searchedEmpty = _settings == null;
        _settingsStale = false;
        return _settings;
    }

    static bool _searchedEmpty;

    /// <summary>Creates the asset beside this script, so it lands in the editor assembly.</summary>
    internal static DockIconSettings CreateSettings()
    {
        var settings = ScriptableObject.CreateInstance<DockIconSettings>();
        var script = MonoScript.FromScriptableObject(settings);
        var dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(script));
        if (string.IsNullOrEmpty(dir)) dir = "Assets/Editor";
        if (!AssetDatabase.IsValidFolder(dir)) dir = "Assets";

        AssetDatabase.CreateAsset(settings, $"{dir}/DockIconSettings.asset");
        AssetDatabase.SaveAssets();
        _settings = settings; _settingsStale = false; _searchedEmpty = false;
        return settings;
    }

    /// <summary>
    /// Loads a retained NSImage. Deliberately never released: it stays installed
    /// on the Dock tile for the whole editor session, and re-creating it on every
    /// domain reload would leak far more than holding this one.
    /// </summary>
    static IntPtr LoadImage(string absolutePath)
    {
        var utf8 = Utf8(absolutePath);
        try
        {
            var nsPath = Send(GetClass("NSString"), Sel("stringWithUTF8String:"), utf8);
            if (nsPath == IntPtr.Zero) throw new Exception("NSString allocation failed");

            var image = Send(GetClass("NSImage"), Sel("alloc"));
            image = Send(image, Sel("initWithContentsOfFile:"), nsPath);
            if (image == IntPtr.Zero) throw new Exception($"NSImage could not read {absolutePath}");
            return image;
        }
        finally { Marshal.FreeHGlobal(utf8); }
    }

    /// <summary>
    /// Renames the running process to the product name. This reaches anything
    /// that asks NSProcessInfo for the app's name; it does NOT reach the Dock
    /// tile's tooltip, which LaunchServices reads once from Info.plist at
    /// launch and never re-reads. Only a renamed copy of Unity.app changes that.
    /// </summary>
    static void SetProcessName(string name)
    {
        var utf8 = Utf8(name);
        try
        {
            var nsName = Send(GetClass("NSString"), Sel("stringWithUTF8String:"), utf8);
            var info = Send(GetClass("NSProcessInfo"), Sel("processInfo"));
            if (nsName != IntPtr.Zero && info != IntPtr.Zero)
                Send(info, Sel("setProcessName:"), nsName);
        }
        finally { Marshal.FreeHGlobal(utf8); }
    }

    static IntPtr Utf8(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        var p = Marshal.AllocHGlobal(bytes.Length + 1);
        Marshal.Copy(bytes, 0, p, bytes.Length);
        Marshal.WriteByte(p, bytes.Length, 0);
        return p;
    }
}
#endif
