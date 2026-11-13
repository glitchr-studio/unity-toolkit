#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace GlitchArt.Studio
{
    /// <summary>A button of a Welcome page's "Open a window" grid: a name, a line under it, what it does.</summary>
    public readonly struct WelcomeButton
    {
        public readonly string Title, About;
        public readonly Action Action;
        public WelcomeButton(string title, string about, Action action) { Title = title; About = about; Action = action; }
        /// <summary>A button that runs a menu item.</summary>
        public WelcomeButton(string title, string about, string menuPath) : this(title, about, () => EditorApplication.ExecuteMenuItem(menuPath)) { }
    }

    /// <summary>
    /// A folding part of a Welcome page: a bar with its name and, on the right, what it holds (read at a glance when
    /// folded), and what is drawn under it when open.
    /// </summary>
    public sealed class WelcomeSection
    {
        public readonly string Title;
        public readonly Func<string> Summary;
        public readonly Action Draw;
        public readonly bool OpenByDefault;
        public WelcomeSection(string title, Func<string> summary, Action draw, bool openByDefault = true)
        {
            Title = title; Summary = summary; Draw = draw; OpenByDefault = openByDefault;
        }
    }

    /// <summary>
    /// The contract of a Glitch Art plugin's Welcome page, so that every plugin's looks and behaves the same: the logo
    /// in a card with a line about the plugin and its version, a grid of buttons ("Open a window"), then parts that
    /// fold, and whether the page shows when the editor starts. A plugin derives one class and gives only what is its
    /// own: its package's name (the version, the links and where it is installed from are read from the package), its
    /// logo, its buttons and its parts.
    /// <code>
    /// public sealed class MyWelcome : WelcomeWindow
    /// {
    ///     protected override string PackageName => "io.glitchr.myplugin";
    ///     protected override string LogoPath => "Packages/io.glitchr.myplugin/Editor/Images/MyPluginLogo.png";
    ///     protected override IEnumerable&lt;WelcomeButton&gt; Buttons => new[] { new WelcomeButton("Import", "Drop your files", MyImport.Open) };
    ///     protected override IEnumerable&lt;WelcomeSection&gt; Sections => new[] { BuildSection(), MySection(), LinksSection() };
    ///     [MenuItem("Tools/My Plugin/Welcome")] static void Open() => Open&lt;MyWelcome&gt;();
    ///     [InitializeOnLoadMethod] static void AtStartup() => ShowAtStartup&lt;MyWelcome&gt;("io.glitchr.myplugin");
    /// }
    /// </code>
    /// The logo: a picture about 970 points wide on a transparent background, the mark over the name; a file of the
    /// same name ending in "-White" beside it is used on the dark skin.
    /// </summary>
    public abstract class WelcomeWindow : EditorWindow
    {
        // ---- What a plugin gives ------------------------------------------------------------------------------------

        /// <summary>The plugin's package (io.glitchr.…): its version, links and source are read from it.</summary>
        protected abstract string PackageName { get; }
        /// <summary>The tab's title; the package's display name unless given.</summary>
        protected virtual string ProductName => Package != null && !string.IsNullOrEmpty(Package.displayName) ? Package.displayName : PackageName;
        /// <summary>The logo's asset path (see the class summary), or null for the name in letters.</summary>
        protected virtual string LogoPath => null;
        /// <summary>A line or two about the plugin, under the logo.</summary>
        protected virtual string About => null;
        /// <summary>The "Open a window" grid's buttons, two a row.</summary>
        protected virtual IEnumerable<WelcomeButton> Buttons => Enumerable.Empty<WelcomeButton>();
        /// <summary>The page's folding parts, in order. <see cref="BuildSection"/>, <see cref="PackagesSection"/> and
        /// <see cref="LinksSection"/> are ready made.</summary>
        protected virtual IEnumerable<WelcomeSection> Sections => new[] { BuildSection(), LinksSection() };
        /// <summary>The widest the logo is drawn, in points.</summary>
        protected virtual float LogoWidth => 300f;

        // ---- Opening ------------------------------------------------------------------------------------------------

        /// <summary>Opens a plugin's Welcome page.</summary>
        public static T Open<T>() where T : WelcomeWindow
        {
            var window = GetWindow<T>();
            window.minSize = new Vector2(300f, 380f);
            window.Show();
            return window;
        }

        /// <summary>
        /// To call from a plugin's [InitializeOnLoadMethod]: opens its page the first time the plugin runs in a
        /// project, and afterwards at each start of the editor only if the page's tick asks for it. Never at a mere
        /// script reload, in batch mode, or in an import worker.
        /// </summary>
        public static void ShowAtStartup<T>(string packageName) where T : WelcomeWindow
        {
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.delayCall += () =>
            {
                string prefix = Prefix(packageName);
                if (SessionState.GetBool(prefix + "Session", false)) return;
                SessionState.SetBool(prefix + "Session", true);
                bool first = EditorUserSettings.GetConfigValue(prefix + "Seen") != "1";
                if (!first && !EditorPrefs.GetBool(prefix + "AtStartup", false)) return;
                EditorUserSettings.SetConfigValue(prefix + "Seen", "1");
                Open<T>();
            };
        }

        static string Prefix(string packageName) => "GlitchArt.Welcome." + packageName + ".";

        // ---- The package --------------------------------------------------------------------------------------------

        PackageInfo package;
        bool packageSought;

        /// <summary>The plugin's package, as the Package Manager knows it (null when it is not installed as one).</summary>
        protected PackageInfo Package
        {
            get
            {
                if (packageSought) return package;
                packageSought = true;
                package = PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p => p.name == PackageName);
                return package;
            }
        }

        /// <summary>The plugin's version, as its package says.</summary>
        protected virtual string Version => Package != null ? Package.version : "unknown";

        /// <summary>Where a package comes from, in a word or two: "source" for a folder, a Git commit, a registry.</summary>
        public static string Source(PackageInfo p)
        {
            if (p == null) return "unknown";
            if (p.git != null && !string.IsNullOrEmpty(p.git.hash)) return "Git " + p.git.hash.Substring(0, Mathf.Min(8, p.git.hash.Length));
            return p.source switch
            {
                UnityEditor.PackageManager.PackageSource.Embedded => "source",
                UnityEditor.PackageManager.PackageSource.Local => "source",
                UnityEditor.PackageManager.PackageSource.LocalTarball => "tarball",
                UnityEditor.PackageManager.PackageSource.Registry => "registry",
                UnityEditor.PackageManager.PackageSource.BuiltIn => "built in",
                _ => p.source.ToString(),
            };
        }

        // ---- Ready-made parts ---------------------------------------------------------------------------------------

        /// <summary>Which build this is: the plugin's version and source, Unity, the build target, the render pipeline, the project.</summary>
        protected WelcomeSection BuildSection() => new("Build", () => $"{Version} · Unity {Application.unityVersion}", () =>
        {
            Row(ProductName, $"{Version} ({Source(Package)})");
            Row("Unity", Application.unityVersion);
            Row("Build target", EditorUserBuildSettings.activeBuildTarget.ToString());
            Row("Render pipeline", GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.GetType().Name.Replace("Asset", "") : "Built-in");
            Row("Project", $"{Application.productName} ({PlayerSettings.companyName})");
        });

        /// <summary>The Glitch Art packages installed in this project, with their versions.</summary>
        protected WelcomeSection PackagesSection()
        {
            var family = PackageInfo.GetAllRegisteredPackages().Where(p => p.name.StartsWith("io.glitchr.")).OrderBy(p => p.displayName).ToArray();
            return new WelcomeSection("Glitch Art packages", () => $"{family.Length} installed", () =>
            {
                foreach (var p in family)
                    using (new GUILayout.HorizontalScope())
                    {
                        GUILayout.Space(Indent);
                        GUILayout.Label(new GUIContent(string.IsNullOrEmpty(p.displayName) ? p.name : p.displayName, p.name), GUILayout.MinWidth(120f));
                        GUILayout.FlexibleSpace();
                        GUILayout.Label($"{p.version} · {Source(p)}", EditorStyles.miniLabel);
                        GUILayout.Space(6f);
                    }
            }, false);
        }

        /// <summary>The package's links: documentation, changelog, licence, the author's site.</summary>
        protected WelcomeSection LinksSection() => new("Links", () => "", () =>
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(Indent);
                Link("Documentation", Package?.documentationUrl);
                Link("Changelog", Package?.changelogUrl);
                Link("Licence", Package?.licensesUrl);
                Link(Package?.author?.url?.Replace("https://", "") ?? "Website", Package?.author?.url);
                GUILayout.FlexibleSpace();
            }
        }, false);

        // ---- Pieces a part is drawn with ----------------------------------------------------------------------------

        /// <summary>A part's left margin, in points.</summary>
        protected const float Indent = 14f;

        /// <summary>A name and its value on a line (the value can be selected and copied).</summary>
        protected static void Row(string label, string value)
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(Indent);
                GUILayout.Label(label, GUILayout.Width(120f));
                EditorGUILayout.SelectableLabel(value, GUILayout.Height(EditorGUIUtility.singleLineHeight));
            }
        }

        /// <summary>A wrapped line of text (rich text: b, i).</summary>
        protected void Note(string text)
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(Indent);
                GUILayout.Label(text, wrapped);
                GUILayout.Space(6f);
            }
        }

        /// <summary>A name in bold with a wrapped line under it: a feature and what it does.</summary>
        protected void Item(string name, string about)
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(Indent);
                using (new GUILayout.VerticalScope())
                {
                    GUILayout.Label(name, bold);
                    GUILayout.Label(about, wrapped);
                }
                GUILayout.Space(6f);
            }
            GUILayout.Space(3f);
        }

        /// <summary>A small button that opens a page; greyed without one.</summary>
        protected static void Link(string label, string url)
        {
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(url)))
                if (GUILayout.Button(label, EditorStyles.miniButton, GUILayout.ExpandWidth(false))) Application.OpenURL(url);
        }

        // ---- The page -----------------------------------------------------------------------------------------------

        Vector2 scroll;
        Texture2D logo;
        bool logoSought, logoForPro;
        float logoAspect = 1f;
        GUIStyle wrapped, bold, centred, pill, sectionTitle, summaryStyle, buttonTitle, buttonAbout, bigName;
        WelcomeSection[] sections;
        WelcomeButton[] buttons;

        protected virtual void OnEnable()
        {
            packageSought = false; logoSought = false; sections = null; buttons = null;
            titleContent = new GUIContent(ProductName);
        }

        Texture2D Logo()
        {
            bool pro = EditorGUIUtility.isProSkin;
            if (logoSought && logoForPro == pro) return logo;
            logoSought = true; logoForPro = pro;
            logo = null;
            string path = LogoPath;
            if (string.IsNullOrEmpty(path)) return null;
            if (pro)
            {
                int dot = path.LastIndexOf('.');
                if (dot > 0) logo = AssetDatabase.LoadAssetAtPath<Texture2D>(path.Substring(0, dot) + "-White" + path.Substring(dot));
            }
            if (logo == null) logo = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            // The picture's own shape, not the imported texture's: an import left at Unity's defaults rounds each
            // side to a power of two (554 x 731 became 512 x 512), and the logo was drawn square.
            logoAspect = logo != null ? (float)logo.height / logo.width : 1f;
            if (logo != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(logo)) is TextureImporter importer)
            {
                importer.GetSourceTextureWidthAndHeight(out int sw, out int sh);
                if (sw > 0 && sh > 0) logoAspect = (float)sh / sw;
            }
            return logo;
        }

        void Styles()
        {
            if (wrapped != null) return;
            wrapped = new GUIStyle(EditorStyles.label) { wordWrap = true, richText = true };
            bold = new GUIStyle(EditorStyles.boldLabel) { wordWrap = true };
            centred = new GUIStyle(EditorStyles.label) { wordWrap = true, alignment = TextAnchor.UpperCenter, fontSize = 13 };
            pill = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 11 };
            sectionTitle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft };
            summaryStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            buttonTitle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.LowerCenter, fontSize = 13, clipping = TextClipping.Clip };
            buttonAbout = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter, fontSize = 11, clipping = TextClipping.Clip };
            bigName = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 24 };
        }

        void OnGUI()
        {
            Styles();
            sections ??= Sections.Where(s => s != null).ToArray();
            buttons ??= Buttons.ToArray();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            Header();
            ButtonGrid();
            foreach (var s in sections)
                if (Bar(s)) { s.Draw?.Invoke(); GUILayout.Space(4f); }
            GUILayout.Space(8f);
            string key = Prefix(PackageName) + "AtStartup";
            bool atStart = EditorPrefs.GetBool(key, false);
            bool now = EditorGUILayout.ToggleLeft("Show this page when the editor starts", atStart);
            if (now != atStart) EditorPrefs.SetBool(key, now);
            GUILayout.Space(6f);
            EditorGUILayout.EndScrollView();
        }

        // The card: the logo (never wider than the window lets it be), the line about the plugin, the version.
        void Header()
        {
            using (new GUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Space(10f);
                var picture = Logo();
                float room = Mathf.Max(60f, EditorGUIUtility.currentViewWidth - 44f);
                if (picture != null)
                {
                    float w = Mathf.Min(LogoWidth, room), h = w * logoAspect;
                    var rect = GUILayoutUtility.GetRect(w, h, GUILayout.ExpandWidth(true));
                    GUI.DrawTexture(new Rect(rect.x + (rect.width - w) * 0.5f, rect.y, w, h), picture, ScaleMode.StretchToFill, true);
                }
                else GUILayout.Label(ProductName, bigName, GUILayout.Height(40f));
                if (!string.IsNullOrEmpty(About))
                {
                    GUILayout.Space(8f);
                    GUILayout.Label(About, centred);
                }
                GUILayout.Space(8f);
                // The version, in a pill: which build this is, at a glance.
                var text = new GUIContent($"Version {Version} · {Source(Package)}");
                float pw = Mathf.Min(room, pill.CalcSize(text).x + 28f);
                var line = GUILayoutUtility.GetRect(pw, 22f, GUILayout.ExpandWidth(true));
                var box = new Rect(line.x + (line.width - pw) * 0.5f, line.y, pw, 22f);
                if (Event.current.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(box, EditorGUIUtility.isProSkin ? new Color(0.36f, 0.5f, 0.38f, 0.75f) : new Color(0.55f, 0.75f, 0.58f, 0.75f));
                }
                GUI.Label(box, text, pill);
                GUILayout.Space(10f);
            }
        }

        // The buttons, two a row; one a row when the window is too narrow for two.
        void ButtonGrid()
        {
            if (buttons.Length == 0) return;
            using (new GUILayout.VerticalScope(EditorStyles.helpBox))
            {
                GUILayout.Label("Open a window", EditorStyles.boldLabel);
                int perRow = EditorGUIUtility.currentViewWidth >= 400f ? 2 : 1;
                for (int i = 0; i < buttons.Length; i += perRow)
                {
                    // A row takes the card's whole width, shared between its buttons.
                    var row = GUILayoutUtility.GetRect(0f, 44f, GUILayout.ExpandWidth(true));
                    float w = (row.width - (perRow - 1) * 4f) / perRow;
                    for (int j = i; j < Mathf.Min(i + perRow, buttons.Length); j++)
                    {
                        var b = buttons[j];
                        var rect = new Rect(row.x + (j - i) * (w + 4f), row.y, w, 42f);
                        if (GUI.Button(rect, GUIContent.none)) b.Action?.Invoke();
                        GUI.Label(new Rect(rect.x + 4f, rect.y + 1f, rect.width - 8f, 22f), b.Title, buttonTitle);
                        GUI.Label(new Rect(rect.x + 4f, rect.y + 23f, rect.width - 8f, 16f), b.About, buttonAbout);
                    }
                }
                GUILayout.Space(2f);
            }
        }

        // A bar the width of the window: an arrow, the part's name, and on the right what it holds. A click anywhere
        // on it folds or unfolds; the state is kept.
        bool Bar(WelcomeSection s)
        {
            string key = Prefix(PackageName) + "Open." + s.Title;
            bool open = EditorPrefs.GetBool(key, s.OpenByDefault);
            GUILayout.Space(2f);
            var bar = GUILayoutUtility.GetRect(0f, 24f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.07f) : new Color(0f, 0f, 0f, 0.08f));
                EditorStyles.foldout.Draw(new Rect(bar.x + 6f, bar.y + 4f, 14f, 16f), false, false, open, false);
            }
            GUI.Label(new Rect(bar.x + 22f, bar.y, bar.width * 0.6f, bar.height), s.Title, sectionTitle);
            string summary = null;
            try { summary = s.Summary?.Invoke(); } catch (Exception) { /* a summary that fails says nothing */ }
            if (!string.IsNullOrEmpty(summary)) GUI.Label(new Rect(bar.x + bar.width * 0.4f, bar.y, bar.width * 0.6f - 8f, bar.height), summary, summaryStyle);
            if (GUI.Button(bar, GUIContent.none, GUIStyle.none))
            {
                open = !open;
                EditorPrefs.SetBool(key, open);
            }
            if (open) GUILayout.Space(4f);
            return open;
        }
    }
}
#endif
