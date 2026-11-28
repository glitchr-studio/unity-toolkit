#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace GlitchArt.Studio
{
    /// <summary>
    /// DECOUPLE A PLUGIN FROM THE TOOLKIT. A plugin ships without the Forge Toolkit (the Asset Store installs no
    /// dependency of one asset on another), so the features every plugin shares are copied into it, under its own
    /// namespace: the toolkit's files are the master, the plugin's copies are generated from them and never edited.
    /// Where the toolkit is installed too, nothing clashes (two namespaces) and the toolkit still finds the plugin's
    /// pages, its Report a Problem window and its layout by convention.
    ///
    /// Beside its copies a decoupled plugin gets Editor/ForgeEmbedded.cs, a class of constants: the toolkit version and
    /// the features it was decoupled with, and a stamp of the master files they came from. A toolkit that finds such a
    /// class in a project (a plugin just added, say) knows the plugin is decoupled, and whether its copies are its own
    /// version's (<see cref="Installed"/>). What a package embeds is said in its package.json:
    ///   "glitchr": { "namespace": "TileWeaver.Editor", "embed": ["welcome", "support"] }
    /// Tools > Forge Toolkit > Decouple Plugins does it from the editor; Tools~/embed_features.py does the same for a
    /// build (CI) and writes the same bytes - change both together.
    /// </summary>
    public static class Decouple
    {
        public const string MasterNamespace = "GlitchArt.Studio";
        public const string ConstantsClass = "ForgeEmbedded";
        public const string ConstantsFile = "Editor/ForgeEmbedded.cs";

        /// <summary>Each feature and the toolkit files it copies (paths relative to the toolkit and to the plugin).</summary>
        public static readonly Dictionary<string, string[]> Features = new Dictionary<string, string[]>
        {
            ["welcome"] = new[] { "Editor/Welcome/WelcomeWindow.cs", "Editor/Welcome/McpLink.cs", "Editor/Welcome/WelcomeSettings.cs" },
            ["tutorial"] = new[] { "Editor/Welcome/TutorialWindow.cs" },
            ["layout"] = new[] { "Editor/Layout/PluginLayout.cs" },
            ["support"] = new[] { "Editor/Support/SupportWindow.cs" },
            ["hud"] = new[] { "Runtime/Hud/HudAttribute.cs", "Runtime/Hud/HudPanel.cs" },
            ["orbit"] = new[] { "Runtime/OrbitView.cs" },
            ["hudkit"] = new[] { "Runtime/Hud/HudBar.cs", "Runtime/Hud/HudSections.cs", "Runtime/Hud/HudParts.cs", "Runtime/Hud/HudHandle.cs", "Runtime/Hud/HudSwitches.cs", "Runtime/Hud/HudWheel.cs" },
            ["tour"] = new[] { "Runtime/Hud/HudTour.cs", "Runtime/Hud/HudTourEdits.cs", "Runtime/Hud/HudJsonTour.cs", "Runtime/Hud/HudPlayerBar.cs", "Runtime/Hud/HudBar.cs", "Runtime/Hud/HudSwitches.cs" },
            ["playerbar"] = new[] { "Runtime/Hud/HudTour.cs", "Runtime/Hud/HudTourEdits.cs", "Runtime/Hud/HudJsonTour.cs", "Runtime/Hud/HudPlayerBar.cs", "Runtime/Hud/HudBar.cs", "Runtime/Hud/HudSwitches.cs" },
        };

        /// <summary>What each feature is, for the window: its title and what it gives the plugin.</summary>
        public static readonly Dictionary<string, (string Title, string About)> Descriptions = new Dictionary<string, (string, string)>
        {
            ["welcome"] = ("Welcome", "The plugin's Welcome page: its logo and version, buttons to its windows, parts that fold, and Forge MCP's state when it is installed."),
            ["tutorial"] = ("Tutorial", "A step-by-step page beside the Welcome page, each step ticked when the user has done it."),
            ["layout"] = ("Layout", "Applies and saves the plugin's recommended editor layout (a .wlt file it ships)."),
            ["support"] = ("Support", "Report a Problem: a checklist that zips the files the plugin asks for, the versions and the Editor log, and writes the mail to support."),
            ["hud"] = ("HUD", "The [Hud] attribute and the rows it makes in a game's own panel, as the Inspector makes its own: a slider for a [Range], a tick box, a row of buttons for an enum. Runtime code: its copy is in the plugin's runtime namespace."),
            ["orbit"] = ("Orbit", "The orbit every Forge camera shares, as numbers alone (two angles and a distance round a point; what a drag and the wheel do to them; the camera's rotation, or the content's when the camera stays still). Runtime code with no dependency: its copy is in the plugin's runtime namespace."),
            ["hudkit"] = ("HUD kit", "A game HUD's bar (back, play or pause, on, the panels shown or hidden; drawn icons), panels laid out as sections that fold with a summary of what they hold, a reset button and marks on a slider (from Sim Weaver), handles dragged between blocks to resize them, rows of switches (tabs, layers shown or not), and the wheel without Play (handed to the HUD where the pointer is, not taken by the Game view for its Scale). Runtime code: its copy is in the plugin's runtime namespace."),
            ["tour"] = ("Step tour", "A scene told in steps for learners, as a video would: a panel with the step's name, its points and its code, and a timeline of every step with back, play and on; each step sets the scene up and may move it. A tour can be written as JSON alone (HudJsonTour: marks, sliders and actions found by name) and sit behind the player bar's Learn button, which comes with it. Where the panel, the timeline (and any HUD part) sit is chosen in the Inspector: a corner, the middle of an edge, or the middle (ScreenPlace). Runtime code: its copy is in the plugin's runtime namespace."),
            ["playerbar"] = ("Player bar", "The bar over a game's picture in Play: back, play or pause, on, the camera's best view, Learn (the scene's tour) and the panels shown or hidden; the panels slide in and out by their nearest edge, a Keep box on each; axes under it that show which way the camera looks (2D, 3D or 4D), clicked to look along an axis or to go iso; the camera's place written under it. The game tells it what it has through small interfaces (IHudTransport, IHudView, IHudSpace, IHudViewTurn, IHudLearn). The same files as the step tour: the bar and the tour go together (Learn). Runtime code: its copy is in the plugin's runtime namespace."),
        };

        /// <summary>The feature's contract: the toolkit classes it replaces, each by the plugin's own copy.</summary>
        public static List<string> Contract(string feature) =>
            Features.ContainsKey(feature) ? CopiedTypes(new[] { feature }).OrderBy(t => t, StringComparer.Ordinal).ToList() : new List<string>();

        public static string ToolkitRoot => PackageInfo.FindForAssembly(typeof(Decouple).Assembly)?.resolvedPath;
        public static string ToolkitVersion => PackageInfo.FindForAssembly(typeof(Decouple).Assembly)?.version ?? "0.0.0";

        // ── what a package says ─────────────────────────────────────────────────────────────────────────────────

        public sealed class Config { public string Namespace; public List<string> Embed = new List<string>(); }

        /// <summary>The package.json "glitchr" section, or null when the package has none.</summary>
        public static Config Read(string packagePath)
        {
            var json = File.ReadAllText(Path.Combine(packagePath, "package.json"));
            var m = Regex.Match(json, "\"glitchr\"\\s*:\\s*\\{([^{}]*)\\}");
            if (!m.Success) return null;
            var c = new Config();
            var ns = Regex.Match(m.Groups[1].Value, "\"namespace\"\\s*:\\s*\"([^\"]+)\"");
            if (ns.Success) c.Namespace = ns.Groups[1].Value;
            var em = Regex.Match(m.Groups[1].Value, "\"embed\"\\s*:\\s*\\[([^\\]]*)\\]");
            if (em.Success) c.Embed = Regex.Matches(em.Groups[1].Value, "\"([^\"]+)\"").Cast<Match>().Select(x => x.Groups[1].Value).ToList();
            return c;
        }

        /// <summary>Writes the "glitchr" section into the package's package.json (replacing it, or added last).</summary>
        public static void Write(string packagePath, Config c)
        {
            var path = Path.Combine(packagePath, "package.json");
            var json = File.ReadAllText(path);
            string list = string.Join(", ", c.Embed.Select(e => $"\"{e}\""));
            string section = $"\"glitchr\": {{\n    \"namespace\": \"{c.Namespace}\",\n    \"embed\": [ {list} ]\n  }}";
            var m = Regex.Match(json, "\"glitchr\"\\s*:\\s*\\{[^{}]*\\}");
            if (m.Success) json = json.Substring(0, m.Index) + section + json.Substring(m.Index + m.Length);
            else
            {
                int end = json.LastIndexOf('}');
                string head = json.Substring(0, end).TrimEnd();
                json = head + ",\n  " + section + "\n}\n";
            }
            File.WriteAllText(path, json, new UTF8Encoding(false));
        }

        /// <summary>A namespace to offer for a package that has none yet: its editor assembly's root namespace, else the
        /// first namespace of its editor code.</summary>
        public static string GuessNamespace(string packagePath)
        {
            var editor = Path.Combine(packagePath, "Editor");
            if (!Directory.Exists(editor)) return "";
            foreach (var asmdef in Directory.GetFiles(editor, "*.asmdef"))
            {
                var m = Regex.Match(File.ReadAllText(asmdef), "\"rootNamespace\"\\s*:\\s*\"([^\"]+)\"");
                if (m.Success) return m.Groups[1].Value;
            }
            foreach (var cs in Directory.GetFiles(editor, "*.cs", SearchOption.AllDirectories).Take(200))
            {
                var m = Regex.Match(File.ReadAllText(cs), @"(?m)^\s*namespace\s+([\w.]+)");
                if (m.Success && m.Groups[1].Value != MasterNamespace) return m.Groups[1].Value;
            }
            return "";
        }

        // ── the copies ──────────────────────────────────────────────────────────────────────────────────────────

        static string Normalized(string text) => text.TrimStart('﻿').Replace("\r\n", "\n");

        /// <summary>The namespaces a master file may be in: the toolkit's older files, and its newer.</summary>
        public static readonly string[] MasterNamespaces = { MasterNamespace, "Forge.Toolkit" };

        /// <summary>The namespace of a copy: the package's, without its closing ".Editor" for a file of its runtime.</summary>
        public static string NamespaceFor(string rel, string ns) =>
            rel.StartsWith("Runtime/") && ns.EndsWith(".Editor") ? ns.Substring(0, ns.Length - ".Editor".Length) : ns;

        /// <summary>The namespace a master file is in.</summary>
        public static string MasterOf(string rel)
        {
            var src = File.ReadAllText(Path.Combine(ToolkitRoot, rel));
            return MasterNamespaces.FirstOrDefault(m => src.Contains("namespace " + m)) ?? MasterNamespace;
        }

        /// <summary>The plugin's copy of a toolkit file: its namespace, under a header saying where it comes from.</summary>
        public static string Made(string rel, string ns)
        {
            var src = Normalized(File.ReadAllText(Path.Combine(ToolkitRoot, rel)));
            var masters = MasterNamespaces.Where(m => src.Contains("namespace " + m)).ToList();
            if (masters.Count != 1 || Regex.Matches(src, Regex.Escape("namespace " + masters[0])).Count != 1)
                throw new Exception($"{rel}: exactly one 'namespace {string.Join(" or ", MasterNamespaces)}' expected");
            var body = src.Replace("namespace " + masters[0], "namespace " + NamespaceFor(rel, ns));
            foreach (var m in MasterNamespaces)
                if (body.Contains(m)) throw new Exception($"{rel}: it still names {m}: the copy would need the toolkit");
            return $"// Generated from Forge Toolkit {ToolkitVersion} ({rel}): do not edit.\n" +
                   "// This plugin's own copy, so it needs no toolkit. Change the toolkit's file, then decouple again.\n" + body;
        }

        /// <summary>A stamp of the master files of <paramref name="features"/>: two copies with the same stamp come
        /// from the same toolkit files.</summary>
        public static string Stamp(IEnumerable<string> features)
        {
            var rels = features.Where(Features.ContainsKey).SelectMany(f => Features[f]).Distinct().OrderBy(r => r, StringComparer.Ordinal);
            var sb = new StringBuilder();
            foreach (var rel in rels) sb.Append(rel).Append('\n').Append(Normalized(File.ReadAllText(Path.Combine(ToolkitRoot, rel))));
            using var md5 = MD5.Create();
            return string.Concat(md5.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString())).Select(b => b.ToString("x2")));
        }

        public static string Constants(string package, string ns, IList<string> features) =>
            "// Generated by the Forge Toolkit when this plugin was decoupled: do not edit.\n" +
            "// The toolkit reads these constants to know that the plugin carries its own copies, and of what.\n" +
            "#if UNITY_EDITOR\n" +
            $"namespace {ns}\n{{\n" +
            $"    public static class {ConstantsClass}\n    {{\n" +
            $"        public const string Package = \"{package}\";\n" +
            $"        public const string ToolkitVersion = \"{ToolkitVersion}\";\n" +
            $"        public const string Features = \"{string.Join(",", features)}\";\n" +
            $"        public const string Stamp = \"{Stamp(features)}\";\n" +
            "    }\n}\n#endif\n";

        /// <summary>Writes (or, with <paramref name="check"/>, only compares) the package's copies and its constants.
        /// Returns the files that were, or would be, written.</summary>
        public static List<string> Embed(string packagePath, bool check = false)
        {
            var c = Read(packagePath) ?? throw new Exception("No \"glitchr\" section in package.json.");
            if (string.IsNullOrEmpty(c.Namespace) || !Regex.IsMatch(c.Namespace, @"^[A-Za-z_][\w.]*$"))
                throw new Exception("No valid namespace in the \"glitchr\" section.");
            var unknown = c.Embed.Where(f => !Features.ContainsKey(f)).ToList();
            if (unknown.Count > 0) throw new Exception("Unknown feature(s): " + string.Join(", ", unknown));
            string name = Regex.Match(File.ReadAllText(Path.Combine(packagePath, "package.json")), "\"name\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
            var files = c.Embed.SelectMany(f => Features[f]).Distinct().Select(rel => (rel, text: Made(rel, c.Namespace))).ToList();
            if (c.Embed.Count > 0) files.Add((ConstantsFile, Constants(name, c.Namespace, c.Embed)));
            var written = new List<string>();
            foreach (var (rel, text) in files)
            {
                var path = Path.Combine(packagePath, rel);
                if (File.Exists(path) && File.ReadAllText(path) == text) continue;
                written.Add(rel);
                if (check) continue;
                var folder = Path.GetDirectoryName(path);
                if (!Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                    WriteMeta(folder + ".meta", name, Path.GetDirectoryName(rel).Replace('\\', '/'), folder: true);
                }
                File.WriteAllText(path, text, new UTF8Encoding(false));
                WriteMeta(path + ".meta", name, rel, folder: false);   // an existing .meta (the script's id) is kept
            }
            return written;
        }

        static void WriteMeta(string meta, string package, string rel, bool folder)
        {
            if (File.Exists(meta)) return;
            string guid;
            using (var md5 = MD5.Create())
                guid = string.Concat(md5.ComputeHash(Encoding.UTF8.GetBytes($"{package}/{rel}")).Select(b => b.ToString("x2")));
            File.WriteAllText(meta, folder
                ? $"fileFormatVersion: 2\nguid: {guid}\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
                : $"fileFormatVersion: 2\nguid: {guid}\nMonoImporter:\n  externalObjects: {{}}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {{instanceID: 0}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n",
                new UTF8Encoding(false));
        }

        // ── the plugin's own code, rewired to its copies ─────────────────────────────────────────────────────────

        /// <summary>The top-level types the given features copy (welcome: WelcomeWindow, WelcomeButton, ...).</summary>
        static HashSet<string> CopiedTypes(IEnumerable<string> features) => new HashSet<string>(features.Where(Features.ContainsKey)
            .SelectMany(f => Features[f]).Distinct()
            .SelectMany(rel => TopLevelTypes(File.ReadAllText(System.IO.Path.Combine(ToolkitRoot, rel)))));

        /// <summary>The features the plugin's own code takes from the toolkit: those whose classes it names (with
        /// "GlitchArt.Studio." or under a "using GlitchArt.Studio;"). Decoupling adds them, whatever was ticked: a plugin
        /// whose code uses PluginLayout needs the layout feature to stand without the toolkit.</summary>
        public static List<string> NeededFeatures(string packagePath)
        {
            var generated = new HashSet<string>(Features.Values.SelectMany(x => x).Append(ConstantsFile)
                .Select(r => System.IO.Path.GetFullPath(System.IO.Path.Combine(packagePath, r))));
            var needed = new List<string>();
            var code = Directory.GetFiles(packagePath, "*.cs", SearchOption.AllDirectories)
                .Where(f => !generated.Contains(System.IO.Path.GetFullPath(f)) && !IsToolkitBridge(OwningAsmdef(packagePath, f)))
                .Select(File.ReadAllText).Where(t => t.Contains(MasterNamespace)).ToList();
            foreach (var feature in Features.Keys)
            {
                var types = CopiedTypes(new[] { feature });
                if (code.Any(t => types.Any(ty => Regex.IsMatch(t, $@"\b{ty}\b")))) needed.Add(feature);
            }
            return needed;
        }

        /// <summary>Every top-level type the toolkit declares (namespace GlitchArt.Studio), copied ones included.</summary>
        static HashSet<string> ToolkitTypes() => new HashSet<string>(
            Directory.GetFiles(ToolkitRoot, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Replace('\\', '/').Contains("/Tests/"))
                .SelectMany(f => { try { return TopLevelTypes(File.ReadAllText(f)); } catch (Exception) { return Enumerable.Empty<string>(); } }));

        static IEnumerable<string> TopLevelTypes(string source) =>
            Regex.Matches(source, @"(?m)^    (?:\[[^\]]*\]\s*)?(?:public |internal )?(?:sealed |abstract |static |readonly |partial )*(?:class|struct|enum|interface) (\w+)")
                .Cast<Match>().Select(m => m.Groups[1].Value);

        /// <summary>The asmdef that compiles <paramref name="file"/>: the nearest one above it inside the package.</summary>
        static string OwningAsmdef(string packagePath, string file)
        {
            for (var d = System.IO.Path.GetDirectoryName(file); d != null && d.Length >= packagePath.Length; d = System.IO.Path.GetDirectoryName(d))
            {
                var a = Directory.GetFiles(d, "*.asmdef");
                if (a.Length > 0) return a[0];
            }
            return null;
        }

        /// <summary>An assembly that switches itself on only where the toolkit is installed (a version define on
        /// io.glitchr.toolkit): a bridge to the toolkit's own tools, never rewired.</summary>
        static bool IsToolkitBridge(string asmdef) =>
            asmdef != null && Regex.IsMatch(File.ReadAllText(asmdef), "\"versionDefines\"[^\\]]*\"io\\.glitchr\\.toolkit\"");

        public sealed class RewireReport { public List<string> Changed = new List<string>(); public List<string> StillToolkit = new List<string>(); }

        /// <summary>
        /// DECOUPLING REWIRES, IT NEVER REMOVES. The plugin's own code that took a copied class from the toolkit takes
        /// its own copy instead: "GlitchArt.Studio.WelcomeWindow" becomes the local WelcomeWindow, a "using
        /// GlitchArt.Studio;" that served only copied classes becomes the plugin's namespace, and an assembly that then
        /// names the toolkit nowhere loses its reference to it. No file, class or line of the plugin is deleted;
        /// bridges to the toolkit's own tools (assemblies on only where the toolkit is installed) are left alone, and
        /// a file that still needs the toolkit for something not copied is reported, not changed.
        /// </summary>
        public static RewireReport Rewire(string packagePath, string ns, bool check = false)
        {
            var report = new RewireReport();
            var generated = new HashSet<string>(Features.Values.SelectMany(x => x).Append(ConstantsFile)
                .Select(r => System.IO.Path.GetFullPath(System.IO.Path.Combine(packagePath, r))));
            // Only the classes this plugin has copies of: any other stays the toolkit's, and is reported.
            var copied = CopiedTypes(Read(packagePath)?.Embed ?? new List<string>());
            var notCopied = new HashSet<string>(ToolkitTypes().Where(t => !copied.Contains(t)));
            foreach (var file in Directory.GetFiles(packagePath, "*.cs", SearchOption.AllDirectories))
            {
                if (generated.Contains(System.IO.Path.GetFullPath(file))) continue;
                var text = File.ReadAllText(file);
                if (!text.Contains(MasterNamespace)) continue;
                var asmdef = OwningAsmdef(packagePath, file);
                if (IsToolkitBridge(asmdef)) continue;
                var rel = file.Substring(packagePath.Length).TrimStart('/', '\\').Replace('\\', '/');
                var after = text;
                foreach (var t in copied)   // fully named copied classes: the local copy
                    after = Regex.Replace(after, $@"\b(?:global::)?{Regex.Escape(MasterNamespace)}\.{t}\b", t);
                bool needsToolkit = Regex.IsMatch(after, $@"\b{Regex.Escape(MasterNamespace)}\.\w") ||
                                    notCopied.Any(t => Regex.IsMatch(after, $@"\b{t}\b"));
                var usingLine = new Regex($@"(?m)^[ \t]*using[ \t]+{Regex.Escape(MasterNamespace)}[ \t]*;[ \t]*\r?\n");
                if (!needsToolkit && usingLine.IsMatch(after))
                {
                    var fileNs = Regex.Match(after, @"(?m)^\s*namespace\s+([\w.]+)").Groups[1].Value;
                    bool inside = fileNs == ns || fileNs.StartsWith(ns + ".");
                    after = usingLine.Replace(after, inside ? "" : $"using {ns};\n", 1);
                }
                if (needsToolkit) report.StillToolkit.Add(rel);
                if (after == text) continue;
                report.Changed.Add(rel);
                if (!check) File.WriteAllText(file, after, new UTF8Encoding(false));
            }
            // An assembly whose code names the toolkit nowhere any more does not reference it either.
            foreach (var asmdef in Directory.GetFiles(packagePath, "*.asmdef", SearchOption.AllDirectories))
            {
                if (IsToolkitBridge(asmdef)) continue;
                var json = File.ReadAllText(asmdef);
                var refs = new Regex("\\s*\"(GlitchArt\\.Studio(?:\\.Editor)?)\"\\s*,?");
                if (!refs.IsMatch(json)) continue;
                var dir = System.IO.Path.GetDirectoryName(asmdef);
                bool used = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories)
                    .Where(f => OwningAsmdef(packagePath, f) == asmdef && !generated.Contains(System.IO.Path.GetFullPath(f)))
                    .Any(f => File.ReadAllText(f).Contains(MasterNamespace) && !report.Changed.Contains(f.Substring(packagePath.Length).TrimStart('/', '\\').Replace('\\', '/')))
                    || report.StillToolkit.Any(r => OwningAsmdef(packagePath, System.IO.Path.Combine(packagePath, r)) == asmdef);
                if (used) continue;
                var cleaned = refs.Replace(json, "");
                cleaned = Regex.Replace(cleaned, ",(\\s*)\\]", "$1]");   // no comma left before a closing bracket
                report.Changed.Add(asmdef.Substring(packagePath.Length).TrimStart('/', '\\').Replace('\\', '/'));
                if (!check) File.WriteAllText(asmdef, cleaned, new UTF8Encoding(false));
            }
            return report;
        }

        // ── the decoupled plugins of this project ───────────────────────────────────────────────────────────────

        /// <summary>A plugin as the toolkit sees it: one of the project's packages, or a package folder added by hand.</summary>
        public sealed class Plugin
        {
            public string Name, DisplayName, Version, Path;
            public bool Writable;              // its copies can be (re)written: an embedded, local or added package
            public bool Added;                 // a folder added by hand in the window, not a package of the project
            public string Namespace, ToolkitVersion, Stamp, Features = "";
            public bool Decoupled => !string.IsNullOrEmpty(Stamp);
            /// <summary>Its copies come from this toolkit's files (same stamp for the same features).</summary>
            public bool Current;
        }

        const string AddedKey = "ForgeToolkit.Decouple.Added";

        /// <summary>Package folders added by hand (this user, this machine): plugins decoupled without installing them.</summary>
        public static List<string> AddedFolders
        {
            get => EditorPrefs.GetString(AddedKey, "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            set => EditorPrefs.SetString(AddedKey, string.Join("\n", value.Distinct()));
        }

        /// <summary>Adds a package folder (one holding a package.json) to the window's list. False when it is not one.</summary>
        public static bool Add(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !File.Exists(System.IO.Path.Combine(folder, "package.json"))) return false;
            var list = AddedFolders;
            list.Add(System.IO.Path.GetFullPath(folder));
            AddedFolders = list;
            return true;
        }

        public static void Remove(string folder) => AddedFolders = AddedFolders.Where(f => f != folder).ToList();

        static readonly HashSet<string> NotPlugins = new HashSet<string> { "io.glitchr.mcp", "com.coplaydev.unity-mcp" };

        static string JsonString(string json, string key)
        {
            var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        /// <summary>The ForgeEmbedded constants written in a package folder (read from the file: right after a decouple,
        /// before Unity compiles it).</summary>
        static void ReadConstantsFile(Plugin p)
        {
            var f = System.IO.Path.Combine(p.Path, ConstantsFile);
            if (!File.Exists(f)) return;
            var text = File.ReadAllText(f);
            string Const(string n) { var m = Regex.Match(text, n + "\\s*=\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value : ""; }
            p.ToolkitVersion = Const("ToolkitVersion"); p.Stamp = Const("Stamp"); p.Features = Const("Features");
            var ns = Regex.Match(text, @"(?m)^namespace\s+([\w.]+)");
            if (ns.Success) p.Namespace = ns.Groups[1].Value;
        }

        /// <summary>The project's packages but the toolkit (a read-only one shown only when it is decoupled: its compiled
        /// ForgeEmbedded class says so) and the folders added by hand.</summary>
        public static List<Plugin> Installed()
        {
            var compiled = new Dictionary<string, Type>();
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); } catch (Exception) { continue; }
                foreach (var t in types)
                    if (t.Name == ConstantsClass && t.IsAbstract && t.IsSealed)
                    {
                        var name = (string)t.GetField("Package")?.GetRawConstantValue();
                        if (!string.IsNullOrEmpty(name)) compiled[name] = t;
                    }
            }
            var self = PackageInfo.FindForAssembly(typeof(Decouple).Assembly)?.name;
            var list = new List<Plugin>();
            foreach (var info in PackageInfo.GetAllRegisteredPackages())
            {
                // Not Unity's packages; tooling (Forge MCP) only once it embeds features itself (a "glitchr" section, or
                // compiled ForgeEmbedded constants): until then it uses none and decoupling it means nothing.
                if (info.name == self || info.name.StartsWith("com.unity.")) continue;
                if (NotPlugins.Contains(info.name) && !compiled.ContainsKey(info.name) &&
                    !(File.Exists(System.IO.Path.Combine(info.resolvedPath, "package.json")) && Read(info.resolvedPath) != null)) continue;
                var p = new Plugin
                {
                    Name = info.name, DisplayName = info.displayName, Version = info.version, Path = info.resolvedPath,
                    Writable = info.source == UnityEditor.PackageManager.PackageSource.Embedded ||
                               info.source == UnityEditor.PackageManager.PackageSource.Local,
                };
                if (p.Writable) ReadConstantsFile(p);
                else if (compiled.TryGetValue(info.name, out var t))
                {
                    string Const(string n) => (string)t.GetField(n)?.GetRawConstantValue() ?? "";
                    p.Namespace = t.Namespace; p.ToolkitVersion = Const("ToolkitVersion"); p.Stamp = Const("Stamp"); p.Features = Const("Features");
                }
                if (p.Writable || p.Decoupled) list.Add(p);
            }
            foreach (var folder in AddedFolders)
            {
                if (list.Any(p => string.Equals(System.IO.Path.GetFullPath(p.Path), folder, StringComparison.OrdinalIgnoreCase))) continue;
                var pj = System.IO.Path.Combine(folder, "package.json");
                if (!File.Exists(pj)) continue;
                var json = File.ReadAllText(pj);
                var p = new Plugin { Name = JsonString(json, "name"), DisplayName = JsonString(json, "displayName"), Version = JsonString(json, "version"),
                                     Path = folder, Writable = true, Added = true };
                if (string.IsNullOrEmpty(p.DisplayName)) p.DisplayName = p.Name;
                ReadConstantsFile(p);
                list.Add(p);
            }
            foreach (var p in list)
            {
                if (string.IsNullOrEmpty(p.Namespace) && p.Writable && Read(p.Path) is Config c) p.Namespace = c.Namespace;
                if (p.Decoupled)
                    try { p.Current = p.Stamp == Stamp(p.Features.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); } catch (Exception) { }
            }
            return list.OrderBy(p => p.Added).ThenBy(p => p.DisplayName).ToList();
        }

        // A plugin added to the project, or a toolkit updated under it: said once per session in the Console, the
        // window does the rest.
        [InitializeOnLoadMethod]
        static void SayStale()
        {
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess()) return;
            if (SessionState.GetBool("ForgeToolkit.DecoupleChecked", false)) return;
            SessionState.SetBool("ForgeToolkit.DecoupleChecked", true);
            EditorApplication.delayCall += () =>
            {
                try
                {
                    var stale = Installed().Where(p => p.Decoupled && !p.Current && p.Writable).ToList();
                    if (stale.Count > 0)
                        Debug.Log($"[Forge Toolkit] {string.Join(", ", stale.Select(p => p.DisplayName))}: decoupled from another toolkit " +
                                  "version than this one. Tools > Forge Toolkit > Decouple Plugins brings their copies up to date.");
                }
                catch (Exception) { }
            };
        }
    }
}
#endif
