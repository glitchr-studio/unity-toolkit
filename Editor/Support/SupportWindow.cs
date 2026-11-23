#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace GlitchArt.Studio
{
    /// <summary>
    /// Report a problem with a Forge plugin, as a checklist: the files that show the problem, asked for one by
    /// one as the plugin says it needs them, or attached without asking when the plugin knows them (its SupportFiles,
    /// read by name); what was expected and what happened; and what is attached every time, the versions and the end
    /// of the Editor log. One zip on the desktop and a mail to support@glitchr.io already written, the report in it,
    /// the zip to drag in (a mail link carries no attachment). Mastered in the toolkit and copied into each plugin
    /// under its namespace, so a plugin has its Support button without the toolkit; a Welcome page finds the window by
    /// convention (a window named SupportWindow with a public static Open(string package), its own namespace's
    /// first). It has no menu of its own (a copy a plugin would add the same menu twice): the toolkit's is in its
    /// Welcome page's file. Nothing here knows a plugin's file formats: what a report needs is each plugin's to say.
    /// </summary>
    public sealed class SupportWindow : EditorWindow
    {
        /// <summary>Where every report goes: the support address, never a person's.</summary>
        public const string SupportEmail = "support@glitchr.io";
        const long MaxLogBytes = 512 * 1024;
        // Mail servers refuse more: 25 MB advertised is the encoded size, a third larger than the file.
        const long MailLimitBytes = 18L * 1024 * 1024;

        [Serializable] sealed class Asked { public string label, extensions, why, path = ""; public bool needed; }

        [SerializeField] string package;
        [SerializeField] string askedFor;              // the package the asked files were read for
        [SerializeField] List<Asked> asked = new();
        [SerializeField] List<string> more = new();
        [SerializeField] string expected = "", actual = "";
        [SerializeField] bool mayShare;
        Vector2 scroll;
        [NonSerialized] GUIStyle area, note;

        /// <summary>Opens the window for a plugin (its package's name); null: the first Forge plugin installed.</summary>
        public static void Open(string packageName)
        {
            var w = GetWindow<SupportWindow>(true, "Report a Problem", true);
            w.minSize = new Vector2(480f, 560f);
            if (!string.IsNullOrEmpty(packageName)) w.package = packageName;
            w.ShowUtility();
        }

        static List<PackageInfo> Plugins() => PackageInfo.GetAllRegisteredPackages()
            .Where(p => p.name.StartsWith("io.glitchr.")).OrderBy(p => p.displayName).ToList();

        static string Mb(long bytes) => (bytes / (1024f * 1024f)).ToString("0.0");
        static string Name(PackageInfo p) => string.IsNullOrEmpty(p.displayName) ? p.name : p.displayName;
        // A file's size, or a folder's with all in it (a plugin's source can be a folder): 0 when it is not there.
        static long Size(string path)
        {
            if (string.IsNullOrEmpty(path)) return 0;
            if (File.Exists(path)) return new FileInfo(path).Length;
            try { return Directory.Exists(path) ? Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0; }
            catch (Exception) { return 0; }
        }
        static bool There(string path) => !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path));

        /// <summary>
        /// The files the plugin says a report needs: the SupportFiles of a window of its own that tells its PackageId
        /// (its Welcome page, or any other), each "Label|extensions|why|path": * after the label = needed, and the path,
        /// optional, is the file itself when the plugin knows it, attached without asking. What the files are is the
        /// plugin's business: nothing here knows a format. A scene without one.
        /// </summary>
        static List<Asked> AskedBy(string packageName)
        {
            string[] lines = null;
            foreach (var t in TypeCache.GetTypesDerivedFrom<EditorWindow>())
            {
                if (t.IsAbstract || t.IsGenericType) continue;
                var id = t.GetProperty("PackageId", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                var files = t.GetProperty("SupportFiles", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (id == null || files == null || id.PropertyType != typeof(string) || files.PropertyType != typeof(string[])) continue;
                var page = CreateInstance(t);
                try { if (id.GetValue(page) as string == packageName) lines = files.GetValue(page) as string[]; }
                catch (Exception) { }
                finally { DestroyImmediate(page); }
                if (lines != null) break;
            }
            lines ??= new[] { "Scene*|unity|The scene where it happens: the problem can then be seen on our side." };
            var list = new List<Asked>();
            foreach (var line in lines)
            {
                var parts = (line ?? "").Split('|');
                if (parts.Length == 0 || string.IsNullOrWhiteSpace(parts[0])) continue;
                bool needed = parts[0].TrimEnd().EndsWith("*");
                // A fourth part is the file itself, when the plugin knows it (what it is working on): attached without asking.
                string known = parts.Length > 3 ? parts[3].Trim() : "";
                list.Add(new Asked { label = parts[0].TrimEnd().TrimEnd('*').Trim(), needed = needed, extensions = parts.Length > 1 ? parts[1].Replace(" ", "") : "", why = parts.Length > 2 ? parts[2].Trim() : "", path = There(known) ? known : "" });
            }
            return list;
        }

        void Styles()
        {
            if (area != null) return;
            area = new GUIStyle(EditorStyles.textArea) { wordWrap = true };
            note = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };
        }

        void OnGUI()
        {
            Styles();
            var plugins = Plugins();
            if (plugins.Count == 0) { GUILayout.Label("No Forge plugin is installed in this project.", note); return; }
            int index = Mathf.Max(0, plugins.FindIndex(p => p.name == package));
            var plugin = plugins[index];
            package = plugin.name;
            if (askedFor != package) { asked = AskedBy(package); askedFor = package; }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            GUILayout.Space(6f);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Plugin", EditorStyles.boldLabel, GUILayout.Width(110f));
                int now = EditorGUILayout.Popup(index, plugins.Select(p => $"{Name(p)} {p.version}").ToArray());
                if (now != index) package = plugins[now].name;
            }

            // ---- 1: the files ---------------------------------------------------------------------------------------
            GUILayout.Space(8f);
            GUILayout.Label("1 · The files that show the problem", EditorStyles.boldLabel);
            foreach (var a in asked)
            {
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent(a.label, a.why), GUILayout.Width(110f));
                    a.path = EditorGUILayout.TextField(a.path);
                    if (GUILayout.Button("Browse", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        var p = EditorUtility.OpenFilePanel(a.label, "Assets", a.extensions.Contains(",") ? "" : a.extensions);
                        if (!string.IsNullOrEmpty(p)) a.path = p;
                        GUI.FocusControl(null);
                    }
                    // The scene open now is the one most often meant.
                    if (a.extensions == "unity" && string.IsNullOrEmpty(a.path) && GUILayout.Button(new GUIContent("Open scene", "The scene open now (save it first: the file on disk is what is sent)"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                    {
                        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                        if (!string.IsNullOrEmpty(scene.path)) a.path = Path.GetFullPath(scene.path);
                    }
                }
                bool given = !string.IsNullOrEmpty(a.path);
                if (given && !There(a.path)) GUILayout.Label("    This file is not there.", note);
                else if (!given && a.needed) GUILayout.Label($"    Please add it. {a.why}", note);
                else if (!given && !string.IsNullOrEmpty(a.why)) GUILayout.Label($"    {a.why}", note);
            }
            for (int i = 0; i < more.Count; i++)
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Label("Also", GUILayout.Width(110f));
                    GUILayout.Label(new GUIContent(Path.GetFileName(more[i]), more[i]));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(File.Exists(more[i]) ? $"{Mb(Size(more[i]))} MB" : "missing", EditorStyles.miniLabel);
                    if (GUILayout.Button("Remove", EditorStyles.miniButton, GUILayout.ExpandWidth(false))) { more.RemoveAt(i); i--; }
                }
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Add another file", EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                {
                    var p = EditorUtility.OpenFilePanel("Another file that shows the problem", "Assets", "");
                    if (!string.IsNullOrEmpty(p) && !more.Contains(p)) more.Add(p);
                }
            }

            // ---- 2: the words ---------------------------------------------------------------------------------------
            GUILayout.Space(8f);
            GUILayout.Label("2 · What you expected, and what happened", EditorStyles.boldLabel);
            GUILayout.Label("Expected", EditorStyles.miniLabel);
            expected = EditorGUILayout.TextArea(expected, area, GUILayout.MinHeight(48f));
            GUILayout.Label("What happened (the steps that lead to it)", EditorStyles.miniLabel);
            actual = EditorGUILayout.TextArea(actual, area, GUILayout.MinHeight(72f));

            // ---- 3: what goes with it -------------------------------------------------------------------------------
            GUILayout.Space(8f);
            GUILayout.Label("3 · Attached automatically", EditorStyles.boldLabel);
            GUILayout.Label($"    The versions: {Name(plugin)} {plugin.version}, Unity {Application.unityVersion}, the system, the render pipeline, the Forge packages installed.", note);
            string log = EditorLogPath();
            GUILayout.Label(log != null && File.Exists(log)
                ? "    The end of Unity's Editor log (its last 512 KB): the errors round the problem. It names this project's folders and files."
                : "    The Editor log was not found: it will be missing from the report.", note);

            GUILayout.Space(8f);
            long size = asked.Sum(a => Size(a.path)) + more.Sum(Size);
            GUILayout.Label(size > MailLimitBytes
                ? $"Attachments: {Mb(size)} MB, more than most mail servers take (about {Mb(MailLimitBytes)} MB). The zip is still built: send a download link to it."
                : $"Attachments: {Mb(size)} MB, fits in an email.", note);
            mayShare = EditorGUILayout.ToggleLeft("I may share these files and this log with Forge support", mayShare);
            EditorGUILayout.EndScrollView();

            var missing = asked.Where(a => a.needed && Size(a.path) == 0).Select(a => a.label).ToList();
            string hold = string.IsNullOrWhiteSpace(actual) ? "Say what happened." : !mayShare ? "Tick the box above." : null;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(hold ?? (missing.Count > 0 ? $"Without: {string.Join(", ", missing)}. To {SupportEmail}" : $"To {SupportEmail}"), EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(hold != null))
                    if (GUILayout.Button(new GUIContent("Build the report", "A zip on the desktop and a mail already written: drag the zip into it."), GUILayout.ExpandWidth(false)))
                        if (missing.Count == 0 || EditorUtility.DisplayDialog("Report a Problem", $"The report goes without: {string.Join(", ", missing)}.\n\nWithout it the problem can often not be seen on our side, and the answer is a question.", "Build it anyway", "Add it first"))
                            Build(plugin);
                GUILayout.Space(6f);
            }
            GUILayout.Space(6f);
        }

        IEnumerable<(string label, string path)> Attached()
        {
            foreach (var a in asked) if (Size(a.path) > 0) yield return (a.label, a.path);
            foreach (var m in more) if (Size(m) > 0) yield return ("Also", m);
        }

        string Report(PackageInfo plugin)
        {
            var sb = new StringBuilder()
                .AppendLine($"{Name(plugin)} problem report")
                .AppendLine($"Date:      {DateTime.Now:yyyy-MM-dd HH:mm}")
                .AppendLine($"Plugin:    {plugin.name} {plugin.version} ({plugin.source})")
                .AppendLine($"Unity:     {Application.unityVersion}")
                .AppendLine($"System:    {SystemInfo.operatingSystem}")
                .AppendLine($"Pipeline:  {(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.GetType().Name : "Built-in")}, {QualitySettings.activeColorSpace}")
                .AppendLine($"Target:    {EditorUserBuildSettings.activeBuildTarget}")
                .AppendLine()
                .AppendLine("Forge packages");
            foreach (var p in Plugins()) sb.AppendLine($"  {p.name} {p.version} ({p.source})");
            sb.AppendLine().AppendLine("Files");
            foreach (var a in asked)
                sb.AppendLine($"  {a.label}: " + (Size(a.path) > 0 ? $"{Path.GetFileName(a.path)} ({Mb(Size(a.path))} MB)" : a.needed ? "(NOT PROVIDED)" : "(none)"));
            foreach (var m in more) if (Size(m) > 0) sb.AppendLine($"  Also: {Path.GetFileName(m)} ({Mb(Size(m))} MB)");
            sb.AppendLine($"  Editor log end: {(EditorLogPath() is string l && File.Exists(l) ? "attached" : "not found")}")
              .AppendLine($"  May be shared with Forge support: {(mayShare ? "yes" : "no")}")
              .AppendLine().AppendLine("Expected").AppendLine(expected)
              .AppendLine().AppendLine("What happened").AppendLine(actual);
            return sb.ToString();
        }

        void Build(PackageInfo plugin)
        {
            try
            {
                string slug = new string(Name(plugin).Where(char.IsLetterOrDigit).ToArray());
                string zipPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{slug}-Report-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
                string report = Report(plugin);
                using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
                {
                    using (var s = new StreamWriter(zip.CreateEntry("report.txt").Open())) s.Write(report);
                    var names = new HashSet<string>();
                    foreach (var (_, f) in Attached())
                    {
                        string name = Path.GetFileName(f);
                        for (int n = 2; !names.Add(name); n++) name = $"{Path.GetFileNameWithoutExtension(f)} ({n}){Path.GetExtension(f)}";
                        if (Directory.Exists(f))
                        {
                            // A folder goes in whole, under its own name.
                            string root = Path.GetFullPath(f).TrimEnd(Path.DirectorySeparatorChar);
                            foreach (var inner in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                                zip.CreateEntryFromFile(inner, name + "/" + inner.Substring(root.Length + 1).Replace('\\', '/'));
                            continue;
                        }
                        zip.CreateEntryFromFile(f, name);
                        // An asset's .meta goes with it: its import settings are often the problem.
                        if (File.Exists(f + ".meta")) zip.CreateEntryFromFile(f + ".meta", name + ".meta");
                    }
                    string log = EditorLogPath();
                    if (log != null && File.Exists(log))
                    {
                        using var src = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        if (src.Length > MaxLogBytes) src.Seek(-MaxLogBytes, SeekOrigin.End);
                        using var dst = zip.CreateEntry("Editor-log-end.txt").Open();
                        src.CopyTo(dst);
                    }
                }
                long size = new FileInfo(zipPath).Length;
                EditorUtility.RevealInFinder(zipPath);
                // The mail reads on its own (the report in it, cut to what a mail link carries): a zip forgotten is then
                // not an empty mail.
                const int inline = 1500;
                string text = report.Length > inline ? report.Substring(0, inline) + "\n... (the whole report is report.txt in the zip)" : report;
                string body = "Hello,\n\n" + text + $"\n\nATTACH: {Path.GetFileName(zipPath)}, on the desktop (its folder is open): drag it into this mail.\n"
                              + (size > MailLimitBytes ? $"It is {Mb(size)} MB, more than most mail servers take: send a download link instead.\n" : $"({Mb(size)} MB: within what mail takes.)\n");
                Application.OpenURL($"mailto:{SupportEmail}?subject={Uri.EscapeDataString($"{Name(plugin)} {plugin.version}: problem report")}&body={Uri.EscapeDataString(body)}");
                Debug.Log($"{Name(plugin)}: report built, {zipPath} ({Mb(size)} MB). Attach it to the mail that opened.");
                Close();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Report a Problem", $"The report could not be built:\n{e.Message}", "OK");
            }
        }

        static string EditorLogPath()
        {
            try
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
                if (Application.platform == RuntimePlatform.OSXEditor) return Path.Combine(home, "Library/Logs/Unity/Editor.log");
                if (Application.platform == RuntimePlatform.WindowsEditor)
                    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unity", "Editor", "Editor.log");
                return Path.Combine(home, ".config/unity3d/Editor.log");
            }
            catch (Exception) { return null; }
        }
    }
}
#endif
