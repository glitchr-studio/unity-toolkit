// PackagePublisher.cs
//
// Publishes a package of this project, as a UPM tarball or a .unitypackage, in one of three forms. Right-click the
// package's folder in the Project window (or anything inside it) > Forge Toolkit > Publish Package:
//
//   Raw                    the package as it is, sources and .meta files, without its tests
//   Compiled               every assembly replaced by the DLL Unity compiled for it in this project (editor
//                          assemblies editor-only, runtime ones for every platform); no .cs ships
//   Compiled + Obfuscated  the same DLLs through the Obfuscator; its rename map (Mapping.txt) stays beside the
//                          output and never ships
//
// Output: Releases/<mode>/<name>-<version>.tgz (Package Manager > + > Install package from tarball), beside the
// staged folder. Tests never ship: folders named Tests and assemblies that need the test framework are left out, and
// neither do dot files. A package can leave out more in a .publishignore file at its root (Unity does not import dot
// files): one pattern per line, relative to the package, '*' within a name, a trailing '/' for a folder, '#' for a
// comment, '!' to take back what an earlier line left out; a pattern without '/' matches a name at any depth, one with
// '/' (a leading one included: "/Assets") is anchored at the package root, and one naming a folder covers all it
// holds - e.g. "Samples/*", "!Samples/Demo/", "*.psd".
//
// A package published another way (an Asset Store .unitypackage, say) says how in a "publish" section of its
// package.json (Package Manager ignores fields it does not know), or in a file given with -config holding that section
// alone. Nothing is left out that the section does not name, beyond tests and dot files. Every field is optional:
//
//   format            "tgz" (default) or "unitypackage": <guid>/pathname, asset, asset.meta entries under installRoot,
//                     and the package.json dependencies as the packagemanagermanifest entry Unity installs on import
//                     (Unity imports no folder ending in ~ from one: package.json's samples kept in Samples~ are
//                     left out of it)
//   fileName          output name without extension, "{name}" and "{version}" replaced; default "{name}-{version}"
//   installRoot       where a .unitypackage installs; default "Packages/<name>"
//   guidSeed          prefix of every GUID made here (MD5 of the seed and the DLL's file name, a generated folder's
//                     path in the package, a generated file's install path); default "<name>/"
//   runtimeDllFolder  where the runtime DLLs go, relative to the package ("Plugins"); default beside their asmdef
//   editorDllFolder   the same for editor DLLs ("Plugins/Editor")
//   exclude           more .publishignore lines
//   add               [{ "from": project-relative path, "to": package-relative path }]: files or folders (with their
//                     .meta) put in after the exclusions
//   forbid            patterns (same syntax, case ignored) nothing published may match, '!' for exceptions; compiled
//                     forms also refuse .cs, .asmdef, .asmref, .pdb and Mapping.txt
//   forbidInDlls      strings no published DLL may contain (type names of a dev-only tool)
//   assetStoreNaming  true: no file or folder name may start with '_' (the Asset Store validator's naming check)
//   versionFile, versionPattern
//                     a source file and a regex whose first group must equal package.json's version (a compiled
//                     constant forgotten at the last release)
//
// Whatever the form, layouts (.wlt) lose the author's project path (m_LastProjectPath) and every pane whose window does
// not ship (Unity would drop it on load and rearrange the dock around the hole), and no text asset may name a path of
// the machine that built it (/Users/<name>/, /private/tmp/...).
//
// The packaged code knows nothing of this tool; packaging is a studio feature, not the package's. Headless:
//   Unity -batchmode -quit -projectPath <project> -executeMethod PackagePublisher.PublishFromCommandLine
//         -package com.example.tools -mode compiled [-config <file>] [-out <folder>]   (raw | compiled | obfuscated)
// -out puts the staged folder, the output and the rename map in <folder> instead of Releases/<mode>/.
//
// Compiled forms keep working for whoever installed an earlier one: each DLL gets a GUID derived from the seed and
// its file name, the same in every release, and every asset of the package that referenced one of its scripts (a
// layout, a prefab, a ScriptableObject) is rewritten to the class inside the DLL. Publish from the oldest Unity the
// package supports, so the DLLs use no newer API.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

public static partial class PackagePublisher
{
    public enum Mode { Raw, Compiled, Obfuscated }

    /// <summary>How a package is published: the "publish" section of its package.json (see the file's header).</summary>
    [Serializable]
    public sealed class Config
    {
        public string format = "tgz";
        public string fileName = "";
        public string installRoot = "";
        public string guidSeed = "";
        public string runtimeDllFolder = "";
        public string editorDllFolder = "";
        public string[] exclude = new string[0];
        public AddedFile[] add = new AddedFile[0];
        public string[] forbid = new string[0];
        public string[] forbidInDlls = new string[0];
        public bool assetStoreNaming;
        public string versionFile = "";
        public string versionPattern = "";
    }

    [Serializable]
    sealed class PackageJson
    {
        public Config publish;
    }

    [Serializable]
    public sealed class AddedFile
    {
        public string from, to;
    }

    const string Menu = "Assets/Forge Toolkit/Publish Package/";

    [MenuItem(Menu + "Raw", false, 2000)] static void PublishRaw() => PublishSelected(Mode.Raw);
    [MenuItem(Menu + "Compiled", false, 2001)] static void PublishCompiled() => PublishSelected(Mode.Compiled);
    [MenuItem(Menu + "Compiled + Obfuscated", false, 2002)] static void PublishObfuscated() => PublishSelected(Mode.Obfuscated);

    [MenuItem(Menu + "Raw", true)]
    [MenuItem(Menu + "Compiled", true)]
    [MenuItem(Menu + "Compiled + Obfuscated", true)]
    static bool HasSelectedPackage() => SelectedPackage() != null;

    static void PublishSelected(Mode mode)
    {
        if (EditorApplication.isCompiling) { Debug.LogWarning("[Publish] Wait for the scripts to compile, then publish."); return; }
        string output = Publish(SelectedPackage(), mode);
        if (output != null) EditorUtility.RevealInFinder(output);
    }

    /// <summary>The package the Project window selection lies in (its name), or null.</summary>
    static string SelectedPackage()
    {
        string path = Selection.activeObject != null ? AssetDatabase.GetAssetPath(Selection.activeObject) : null;
        if (string.IsNullOrEmpty(path) || !path.StartsWith("Packages/")) return null;
        string[] parts = path.Split('/');
        if (parts.Length < 2) return null;
        PackageInfo info = PackageInfo.FindForAssetPath("Packages/" + parts[1]);
        // Only packages whose files are here to read: embedded or linked ones, a local folder.
        return info != null && (info.source == PackageSource.Embedded || info.source == PackageSource.Local) ? info.name : null;
    }

    /// <summary>-executeMethod entry: -package &lt;name&gt; -mode raw|compiled|obfuscated [-config &lt;file&gt;] [-out &lt;folder&gt;].</summary>
    public static void PublishFromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        string Arg(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        string name = Arg("-package");
        Mode mode = (Arg("-mode") ?? "compiled").ToLowerInvariant() switch
        {
            "raw" => Mode.Raw, "obfuscated" => Mode.Obfuscated, _ => Mode.Compiled,
        };
        if (Publish(name, mode, Arg("-config"), Arg("-out")) == null) EditorApplication.Exit(1);
    }

    /// <summary>Publishes <paramref name="packageName"/> as its package.json's "publish" section (or
    /// <paramref name="configPath"/>) says, into <paramref name="outFolder"/> (default Releases/&lt;mode&gt;); returns
    /// the output's path, or null (the reason logged).</summary>
    public static string Publish(string packageName, Mode mode, string configPath = null, string outFolder = null)
    {
        PackageInfo info = string.IsNullOrEmpty(packageName) ? null : PackageInfo.FindForAssetPath("Packages/" + packageName);
        if (info == null) { Debug.LogError($"[Publish] No package '{packageName}' in this project."); return null; }

        string source = info.resolvedPath;
        string project = Directory.GetParent(Application.dataPath).FullName;
        string outDir = !string.IsNullOrEmpty(outFolder) ? Path.GetFullPath(outFolder)
            : Path.Combine(project, "Releases", mode == Mode.Obfuscated ? "obfuscated" : mode.ToString().ToLowerInvariant());
        string stage = Path.Combine(outDir, info.name);
        try
        {
            if (!EmbeddedFeaturesCurrent(info)) return null;
            Config config = LoadConfig(source, configPath, info);
            if (config == null || !Stage(info, mode, config, stage, outDir, null)) return null;

            string fileName = config.fileName.Replace("{name}", info.name).Replace("{version}", info.version);
            string output = config.format == "unitypackage"
                ? WriteUnityPackage(stage, Path.Combine(outDir, fileName + ".unitypackage"), info, config)
                : Pack(stage, outDir, info, fileName);
            if (output != null)
                Debug.Log($"[Publish] {info.name} {info.version} ({ModeName(mode)}): {output}");
            return output;
        }
        catch (Exception e)
        {
            Debug.LogError($"[Publish] {info.name} ({ModeName(mode)}) failed: {e.Message}");
            return null;
        }
    }

    /// <summary>THE TOOLKIT'S FEATURES ARE COPIED AT BUILD TIME. A package whose package.json has a "glitchr" section
    /// ({ "namespace", "embed": ["welcome", "layout", ...] }) ships its own copies of those toolkit files; before it is
    /// published they are brought up to date with this toolkit (Decouple.Embed; Tools~/embed_features.py for CI). When that changed a file the
    /// DLLs Unity compiled are older than the copies, so nothing is published: compile, then publish again. True when
    /// the package embeds nothing or its copies are current.</summary>
    static bool EmbeddedFeaturesCurrent(PackageInfo info)
    {
        if (GlitchArt.Studio.Decouple.Read(info.resolvedPath) == null) return true;
        try
        {
            var written = GlitchArt.Studio.Decouple.Embed(info.resolvedPath);
            if (written.Count == 0) { Debug.Log($"[Publish] {info.name}: its toolkit copies are this toolkit's."); return true; }
            AssetDatabase.Refresh();
            Debug.LogError($"[Publish] {info.name}: the toolkit's features were copied again ({string.Join(", ", written)}). " +
                           "Let Unity compile, then publish again.");
        }
        catch (Exception e) { Debug.LogError($"[Publish] {info.name}: decoupling failed: {e.Message}"); }
        return false;
    }

    /// <summary>
    /// Puts a package's files into <paramref name="stage"/> in a form, as <paramref name="config"/> says, checked and
    /// ready to be written out. <paramref name="keepAsSource"/>: assemblies that ship as source in a compiled form (an
    /// assembly that switches itself on with another package always does). False (the reason logged) when it cannot.
    /// </summary>
    static bool Stage(PackageInfo info, Mode mode, Config config, string stage, string outDir, ICollection<string> keepAsSource)
    {
        string source = info.resolvedPath;
        string project = Directory.GetParent(Application.dataPath).FullName;
        if (!VersionMatches(source, info, config)) return false;
        if (Directory.Exists(stage)) Directory.Delete(stage, true);
        Directory.CreateDirectory(stage);

        HashSet<string> testDirs = TestFolders(source);
        ignored = CompileRules(IgnoreLines(source).Concat(config.exclude));
        var sourceDirs = new List<string>();
        if (mode == Mode.Raw)
        {
            CopyTree(source, stage, testDirs, keepCode: true);
            AddFiles(project, stage, config);
        }
        else if (!StageCompiled(info, source, stage, testDirs, mode, outDir, project, config, keepAsSource, sourceDirs))
            return false;

        StageLayouts(stage);
        RemoveEmptyFolders(stage);
        GenerateMissingMetas(stage, config);
        return OutputIsClean(stage, mode, config, sourceDirs);
    }

    static string ModeName(Mode mode) => mode == Mode.Obfuscated ? "compiled + obfuscated" : mode.ToString().ToLowerInvariant();

    static Config LoadConfig(string source, string configPath, PackageInfo info)
    {
        string file;
        Config config;
        if (!string.IsNullOrEmpty(configPath))
        {
            file = Path.GetFullPath(configPath);
            if (!File.Exists(file)) { Debug.LogError("[Publish] No configuration at " + file); return null; }
            config = new Config();
            JsonUtility.FromJsonOverwrite(File.ReadAllText(file), config);
        }
        else
        {
            file = Path.Combine(source, "package.json");
            var manifest = new PackageJson { publish = new Config() };
            JsonUtility.FromJsonOverwrite(File.ReadAllText(file), manifest);
            config = manifest.publish ?? new Config();
        }
        if (config.format != "tgz" && config.format != "unitypackage")
        {
            Debug.LogError($"[Publish] format '{config.format}' in {file}: tgz or unitypackage.");
            return null;
        }
        if (string.IsNullOrEmpty(config.fileName)) config.fileName = "{name}-{version}";
        if (string.IsNullOrEmpty(config.installRoot)) config.installRoot = "Packages/" + info.name;
        if (string.IsNullOrEmpty(config.guidSeed)) config.guidSeed = info.name + "/";
        config.installRoot = config.installRoot.TrimEnd('/');
        return config;
    }

    // A version constant compiled into the package (what an installed copy reports) left behind package.json.
    static bool VersionMatches(string source, PackageInfo info, Config config)
    {
        if (string.IsNullOrEmpty(config.versionFile)) return true;
        string file = Path.Combine(source, config.versionFile);
        Match m = File.Exists(file) ? Regex.Match(File.ReadAllText(file), config.versionPattern) : Match.Empty;
        if (m.Success && m.Groups[1].Value == info.version) return true;
        Debug.LogError($"[Publish] package.json says {info.version} but {config.versionFile} says " +
                       (m.Success ? m.Groups[1].Value : "nothing matching " + config.versionPattern) + ": bump it first.");
        return false;
    }

    // ---- compiled forms ------------------------------------------------------------------------------------------

    class Assembly
    {
        public string Name, Dir, Dll;
        public bool EditorOnly;
        public string Guid;
    }

    static bool StageCompiled(PackageInfo info, string source, string stage, HashSet<string> testDirs, Mode mode, string outDir,
                              string project, Config config, ICollection<string> keepAsSource = null, List<string> sourceDirs = null)
    {
        var asSource = new List<(string dir, AsmdefJson def, string file)>();
        // After a failed compile Library/ScriptAssemblies still holds the last good DLLs, older than the sources. Unity
        // says so itself; file dates cannot: a compile whose output is unchanged leaves the DLL's date as it was, older
        // than scripts just checked out.
        if (EditorUtility.scriptCompilationFailed)
        {
            Debug.LogError("[Publish] The scripts do not compile: fix the errors in the Console, then publish.");
            return false;
        }
        string compiled = Path.Combine(project, "Library/ScriptAssemblies");
        var assemblies = new List<Assembly>();
        foreach (string asmdef in Directory.GetFiles(source, "*.asmdef", SearchOption.AllDirectories))
        {
            if (InAny(asmdef, testDirs) || Ignored(source, asmdef)) continue;
            var def = JsonUtility.FromJson<AsmdefJson>(File.ReadAllText(asmdef));
            // An assembly that switches itself on when another package is there ships as source, with its switch: a DLL
            // of it would load without that package and fail in the customer's project. So does one the release names.
            if (IsOptional(def) || (keepAsSource != null && keepAsSource.Contains(def.name)))
            {
                asSource.Add((Path.GetDirectoryName(asmdef), def, asmdef));
                Debug.Log($"[Publish] {def.name} ships as source" + (IsOptional(def) ? $" (it switches itself on with {string.Join(", ", def.versionDefines.Select(v => v.name))})" : ""));
                continue;
            }
            string dll = Path.Combine(compiled, def.name + ".dll");
            if (!File.Exists(dll))
            {
                // An assembly whose define constraints this project does not meet was never compiled here.
                if (def.defineConstraints != null && def.defineConstraints.Length > 0)
                {
                    Debug.LogWarning($"[Publish] {def.name} is not compiled in this project (constraints: " +
                                     $"{string.Join(", ", def.defineConstraints)}): left out of the package.");
                    continue;
                }
                Debug.LogError($"[Publish] {def.name}.dll is missing from Library/ScriptAssemblies: let Unity compile first.");
                return false;
            }
            string dir = Path.GetDirectoryName(asmdef);
            assemblies.Add(new Assembly
            {
                Name = def.name, Dir = dir, Dll = dll,
                EditorOnly = def.includePlatforms != null && def.includePlatforms.Length == 1 && def.includePlatforms[0] == "Editor",
                Guid = StableGuid(config.guidSeed + def.name + ".dll"),
            });
        }
        if (assemblies.Count == 0) { Debug.LogError($"[Publish] {info.name} has no assembly to compile."); return false; }

        // Everything but the code, with its .meta (GUIDs kept), then each DLL where its asmdef was or in its folder.
        CopyTree(source, stage, testDirs, keepCode: false);
        AddFiles(project, stage, config);
        var staged = new List<string>();
        foreach (Assembly a in assemblies)
        {
            string folder = a.EditorOnly ? config.editorDllFolder : config.runtimeDllFolder;
            string dst = Path.Combine(stage, string.IsNullOrEmpty(folder) ? Rel(source, a.Dir) : folder, a.Name + ".dll");
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(a.Dll, dst, true);
            File.WriteAllText(dst + ".meta", PluginMeta(a.Guid, a.EditorOnly));
            staged.Add(dst);
        }
        RewriteScriptReferences(stage, assemblies);
        StagedAssemblies.AddRange(assemblies);
        StageSourceAssemblies(source, stage, asSource, assemblies, sourceDirs);

        if (mode == Mode.Obfuscated)
        {
            string work = Path.Combine(Path.GetTempPath(), "publish_obf_" + Guid.NewGuid().ToString("N"));
            try
            {
                if (!Obfuscator.Run(staged.ToArray(), work, PluginFolders(source))) return false;
                foreach (string dll in staged) File.Copy(Path.Combine(work, Path.GetFileName(dll)), dll, true);
                string map = Path.Combine(work, "Mapping.txt");
                if (File.Exists(map)) File.Copy(map, Path.Combine(outDir, $"{info.name}-{info.version}-Mapping.txt"), true);
            }
            finally { try { Directory.Delete(work, true); } catch { } }
        }
        return true;
    }

    [Serializable]
    class AsmdefJson
    {
        public string name;
        public string[] includePlatforms;
        public string[] defineConstraints;
        public string[] references;
        public VersionDefineJson[] versionDefines;
    }

    [Serializable]
    class VersionDefineJson
    {
        public string name, expression, define;
    }

    /// <summary>An assembly that switches itself on with another package: each of its define constraints is set by one of
    /// its own version defines (SIMWEAVER_TOOLKIT when io.glitchr.toolkit is there).</summary>
    static bool IsOptional(AsmdefJson def) =>
        def.defineConstraints != null && def.defineConstraints.Length > 0 && def.versionDefines != null &&
        def.defineConstraints.All(c => def.versionDefines.Any(v => v.define == c.TrimStart('!')));

    // Source assemblies of a compiled form: their code and .meta files back in the stage, and their asmdef pointed at the
    // DLLs of the assemblies they referenced (PointAtDlls: a DLL is not named among an asmdef's references; the other
    // references, the toolkit's say, stay as they were).
    static void StageSourceAssemblies(string source, string stage, List<(string dir, AsmdefJson def, string file)> asSource,
                                      List<Assembly> compiled, List<string> sourceDirs)
    {
        string[] code = { ".cs", ".asmdef", ".asmref" };
        foreach (var (dir, def, file) in asSource)
        {
            sourceDirs?.Add(Rel(source, dir));
            foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
            {
                string bare = f.EndsWith(".meta") ? f.Substring(0, f.Length - 5) : f;
                if (!code.Contains(Path.GetExtension(bare)) || Hidden(Rel(source, f)) || Ignored(source, f)) continue;
                string dst = Path.Combine(stage, Rel(source, f));
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(f, dst, true);
            }
            var toDlls = (def.references ?? new string[0]).Where(r => compiled.Any(a => a.Name == r)).ToList();
            if (toDlls.Count == 0) continue;
            string staged = Path.Combine(stage, Rel(source, file));
            File.WriteAllText(staged, PointAtDlls(File.ReadAllText(staged), toDlls));
            Debug.Log($"[Publish] {def.name}: references {string.Join(", ", toDlls)} as their DLLs");
        }
    }

    /// <summary>An asmdef's text with these references (assemblies that now ship as DLLs) taken out of its
    /// "references" list; the same name elsewhere (a root namespace) stays. The DLLs are auto-referenced
    /// (<see cref="PluginMeta"/>), so an asmdef that does not override its references reaches them as it is, along
    /// with every other auto-referenced DLL its source compiled against (Newtonsoft.Json.dll of
    /// com.unity.nuget.newtonsoft-json, say): overriding its references there would drop those, and the customer's
    /// project would stop compiling. One that already overrides them gets the DLLs added to its own precompiled
    /// references.</summary>
    public static string PointAtDlls(string asmdef, IList<string> names)
    {
        string text = Regex.Replace(asmdef, "(\"references\"\\s*:\\s*\\[)([^\\]]*)(\\])", m =>
        {
            var kept = Regex.Matches(m.Groups[2].Value, "\"([^\"]*)\"").Cast<Match>().Select(x => x.Groups[1].Value)
                .Where(r => !names.Contains(r)).Select(r => "\n        \"" + r + "\"");
            string list = string.Join(",", kept);
            return m.Groups[1].Value + (list.Length > 0 ? list + "\n    " : "") + m.Groups[3].Value;
        });
        if (!Regex.IsMatch(text, "\"overrideReferences\"\\s*:\\s*true")) return text;
        string dlls = string.Join(", ", names.Select(r => "\"" + r + ".dll\""));
        if (Regex.IsMatch(text, "\"precompiledReferences\"\\s*:"))
            text = Regex.Replace(text, "\"precompiledReferences\"\\s*:\\s*\\[([^\\]]*)\\]", m =>
                "\"precompiledReferences\": [" + (m.Groups[1].Value.Trim().Length > 0 ? m.Groups[1].Value.Trim() + ", " : "") + dlls + "]");
        else
            text = Regex.Replace(text, "\\s*\\}\\s*$", ",\n    \"precompiledReferences\": [" + dlls + "]\n}\n");
        return text;
    }

    // The assemblies compiled by the last packages staged: a release's assets folders point at their classes too.
    static readonly List<Assembly> StagedAssemblies = new();

    const string ScriptRef = @"\{fileID: 11500000, guid: ([0-9a-f]{32}), type: 3\}";

    /// <summary>
    /// Assets of the package that referenced one of its scripts point at the class inside the DLL instead. Unity names a
    /// class in a DLL by the DLL's GUID and a fileID derived from the class: the first four bytes of
    /// MD4("s\0\0\0" + namespace + class), little-endian, the two names joined with no dot (layouts
    /// rewritten this way resolve their windows in installed DLL builds).
    /// </summary>
    static void RewriteScriptReferences(string stage, List<Assembly> assemblies)
    {
        var map = new Dictionary<string, string>();   // script GUID -> "{fileID: n, guid: g, type: 3}"
        foreach (Assembly a in assemblies)
            foreach (string cs in Directory.GetFiles(a.Dir, "*.cs", SearchOption.AllDirectories))
            {
                if (!File.Exists(cs + ".meta") || Owner(cs, assemblies) != a) continue;
                string guid = GuidIn(File.ReadAllText(cs + ".meta"));
                if (guid == null) continue;
                string cls = Path.GetFileNameWithoutExtension(cs);
                string text = File.ReadAllText(cs);
                Match ns = Regex.Match(text, @"(?m)^\s*namespace\s+([\w.]+)");
                if (!Regex.IsMatch(text, @"\b(class|struct)\s+" + Regex.Escape(cls) + @"\b")) continue;
                map[guid] = $"{{fileID: {ClassFileId(ns.Success ? ns.Groups[1].Value : "", cls)}, guid: {a.Guid}, type: 3}}";
            }

        string[] kinds = { ".asset", ".prefab", ".unity", ".mat", ".controller", ".overrideController", ".anim", ".wlt", ".playable", ".signal", ".preset" };
        foreach (string file in Directory.GetFiles(stage, "*", SearchOption.AllDirectories))
        {
            if (!kinds.Contains(Path.GetExtension(file))) continue;
            string text = File.ReadAllText(file);
            string rewritten = Regex.Replace(text, ScriptRef, m => map.TryGetValue(m.Groups[1].Value, out string to) ? to : m.Value);
            if (rewritten != text) File.WriteAllText(file, rewritten);
        }
    }

    static Assembly Owner(string cs, List<Assembly> assemblies) =>
        assemblies.Where(a => cs.StartsWith(a.Dir + Path.DirectorySeparatorChar)).OrderByDescending(a => a.Dir.Length).FirstOrDefault();

    /// <summary>The fileID Unity gives class <paramref name="className"/> of <paramref name="ns"/> inside a DLL.</summary>
    public static int ClassFileId(string ns, string className) =>
        BitConverter.ToInt32(Md4(Encoding.UTF8.GetBytes("s\0\0\0" + ns + className)), 0);

    // MD4 (RFC 1320): .NET has none, and Unity's DLL script identifiers need it.
    static byte[] Md4(byte[] message)
    {
        uint F(uint x, uint y, uint z) => (x & y) | (~x & z);
        uint G(uint x, uint y, uint z) => (x & y) | (x & z) | (y & z);
        uint H(uint x, uint y, uint z) => x ^ y ^ z;
        uint Rol(uint v, int s) => (v << s) | (v >> (32 - s));

        int padded = ((message.Length + 8) / 64 + 1) * 64;
        byte[] m = new byte[padded];
        Array.Copy(message, m, message.Length);
        m[message.Length] = 0x80;
        BitConverter.GetBytes((ulong)message.Length * 8).CopyTo(m, padded - 8);

        uint a0 = 0x67452301, b0 = 0xefcdab89, c0 = 0x98badcfe, d0 = 0x10325476;
        var x = new uint[16];
        for (int off = 0; off < padded; off += 64)
        {
            for (int i = 0; i < 16; i++) x[i] = BitConverter.ToUInt32(m, off + i * 4);
            uint a = a0, b = b0, c = c0, d = d0;
            int[] s1 = { 3, 7, 11, 19 };
            for (int i = 0; i < 16; i++)
            {
                uint t = Rol(a + F(b, c, d) + x[i], s1[i % 4]);
                a = d; d = c; c = b; b = t;
            }
            int[] s2 = { 3, 5, 9, 13 };
            for (int i = 0; i < 16; i++)
            {
                int k = (i % 4) * 4 + i / 4;
                uint t = Rol(a + G(b, c, d) + x[k] + 0x5a827999, s2[i % 4]);
                a = d; d = c; c = b; b = t;
            }
            int[] s3 = { 3, 9, 11, 15 };
            int[] order = { 0, 8, 4, 12, 2, 10, 6, 14, 1, 9, 5, 13, 3, 11, 7, 15 };
            for (int i = 0; i < 16; i++)
            {
                uint t = Rol(a + H(b, c, d) + x[order[i]] + 0x6ed9eba1, s3[i % 4]);
                a = d; d = c; c = b; b = t;
            }
            a0 += a; b0 += b; c0 += c; d0 += d;
        }
        var digest = new byte[16];
        BitConverter.GetBytes(a0).CopyTo(digest, 0);
        BitConverter.GetBytes(b0).CopyTo(digest, 4);
        BitConverter.GetBytes(c0).CopyTo(digest, 8);
        BitConverter.GetBytes(d0).CopyTo(digest, 12);
        return digest;
    }

    // Folders holding DLLs the package's assemblies may reference: its own plugins and every package's.
    static string[] PluginFolders(string source)
    {
        string cache = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Library/PackageCache");
        return new[] { source, cache }.Where(Directory.Exists)
            .SelectMany(root => Directory.GetFiles(root, "*.dll", SearchOption.AllDirectories))
            .Select(Path.GetDirectoryName).Distinct().ToArray();
    }

    // ---- files -------------------------------------------------------------------------------------------------

    /// <summary>Folders of tests: named Tests, or holding an assembly that needs the test framework.</summary>
    static HashSet<string> TestFolders(string source)
    {
        var dirs = new HashSet<string>(Directory.GetDirectories(source, "Tests", SearchOption.AllDirectories));
        foreach (string asmdef in Directory.GetFiles(source, "*.asmdef", SearchOption.AllDirectories))
        {
            var def = JsonUtility.FromJson<AsmdefJson>(File.ReadAllText(asmdef));
            bool test = (def.defineConstraints ?? new string[0]).Contains("UNITY_INCLUDE_TESTS")
                     || (def.references ?? new string[0]).Any(r => r == "UnityEngine.TestRunner" || r == "UnityEditor.TestRunner");
            if (test) dirs.Add(Path.GetDirectoryName(asmdef));
        }
        return dirs;
    }

    static bool InAny(string path, HashSet<string> dirs) =>
        dirs.Any(d => path == d || path == d + ".meta" || path.StartsWith(d + Path.DirectorySeparatorChar));

    sealed class Rule
    {
        public Regex Pattern;
        public bool Negated;
    }

    static Rule[] ignored = new Rule[0];

    static IEnumerable<string> IgnoreLines(string source)
    {
        string file = Path.Combine(source, ".publishignore");
        return File.Exists(file) ? File.ReadAllLines(file) : new string[0];
    }

    /// <summary>Whether <paramref name="relativePath"/> (inside the package, '/' separated) is left out by these
    /// .publishignore lines.</summary>
    public static bool IsIgnored(string relativePath, IEnumerable<string> lines) => Matches(CompileRules(lines), relativePath);

    static Rule[] CompileRules(IEnumerable<string> lines, bool ignoreCase = false)
    {
        return lines.Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).Select(l =>
        {
            bool negated = l.StartsWith("!");
            string body = (negated ? l.Substring(1) : l).TrimEnd('/');
            // A pattern without '/' matches a name at any depth; one with '/' (a leading one included) is anchored at
            // the package root.
            string head = body.Contains("/") ? "^" : "(^|/)";
            string glob = Regex.Escape(body.TrimStart('/')).Replace(@"\*", "[^/]*");
            return new Rule
            {
                Pattern = new Regex(head + glob + "$", ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None),
                Negated = negated,
            };
        }).ToArray();
    }

    // The last rule matching the path or a folder above it decides (a .meta goes with what it describes).
    static bool Matches(Rule[] rules, string rel)
    {
        string bare = rel.EndsWith(".meta") ? rel.Substring(0, rel.Length - 5) : rel;
        var candidates = new List<string>();
        for (int i = bare.IndexOf('/'); i >= 0; i = bare.IndexOf('/', i + 1)) candidates.Add(bare.Substring(0, i));
        candidates.Add(bare);
        bool hit = false;
        foreach (Rule r in rules)
            if (candidates.Any(c => r.Pattern.IsMatch(c))) hit = !r.Negated;
        return hit;
    }

    static bool Ignored(string source, string path) => Matches(ignored, Rel(source, path));

    // Dot files and folders never import into Unity and carry no .meta (.publishignore, .gitignore...).
    static bool Hidden(string rel) => rel.Split('/').Any(part => part.StartsWith("."));

    static void CopyTree(string source, string stage, HashSet<string> testDirs, bool keepCode)
    {
        string[] code = { ".cs", ".asmdef", ".asmref" };
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string rel = Rel(source, file);
            if (Hidden(rel) || InAny(file, testDirs) || Ignored(source, file)) continue;
            string bare = file.EndsWith(".meta") ? file.Substring(0, file.Length - 5) : file;
            if (!keepCode && code.Contains(Path.GetExtension(bare))) continue;
            string dst = Path.Combine(stage, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(file, dst, true);
        }
    }

    static void AddFiles(string project, string stage, Config config)
    {
        foreach (AddedFile add in config.add)
        {
            string from = Path.Combine(project, add.from), to = Path.Combine(stage, add.to);
            if (File.Exists(from))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to, true);
            }
            else if (Directory.Exists(from))
            {
                foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                {
                    if (Hidden(Rel(from, file))) continue;
                    string dst = Path.Combine(to, Rel(from, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(file, dst, true);
                }
            }
            else throw new FileNotFoundException("nothing to add at " + from);
        }
    }

    // Layouts: Unity writes the author's project path into them, and a pane whose window script does not ship is
    // dropped on load with the dock tree rearranged around the hole. The path is cleared (the customer's editor writes
    // its own) and such panes come out, from the documents and from their dock's m_Panes.
    static void StageLayouts(string stage)
    {
        var shipped = new HashSet<string>(Directory.GetFiles(stage, "*.cs.meta", SearchOption.AllDirectories)
            .Select(m => GuidIn(File.ReadAllText(m))).Where(g => g != null));
        foreach (string wlt in Directory.GetFiles(stage, "*.wlt", SearchOption.AllDirectories))
        {
            string s = File.ReadAllText(wlt);
            var foreign = new HashSet<string>(Regex.Matches(s, ScriptRef).Cast<Match>()
                .Select(m => m.Groups[1].Value).Where(g => !shipped.Contains(g)));
            if (foreign.Count > 0)
            {
                string[] docs = Regex.Split(s, @"(?m)^(--- !u!\d+ &\d+\n)");
                var kept = new StringBuilder(docs[0]);
                var dropped = new List<string>();
                for (int i = 1; i + 1 < docs.Length; i += 2)
                {
                    Match g = Regex.Match(docs[i + 1], ScriptRef);
                    if (g.Success && foreign.Contains(g.Groups[1].Value))
                    {
                        dropped.Add(Regex.Match(docs[i], @"&(\d+)").Groups[1].Value);
                        Match title = Regex.Match(docs[i + 1], @"m_Text: (.*)");
                        Debug.Log($"[Publish] {Path.GetFileName(wlt)}: dropped '{(title.Success ? title.Groups[1].Value.Trim() : "?")}', " +
                                  "a window this package does not ship.");
                        continue;
                    }
                    kept.Append(docs[i]).Append(docs[i + 1]);
                }
                s = kept.ToString();
                foreach (string id in dropped) s = Regex.Replace(s, $@"(?m)^  - \{{fileID: {id}\}}\n", "");
                s = Regex.Replace(s, @"(m_Panes:\n(?:  - \{fileID: \d+\}\n)*)  m_Selected: (\d+)", m =>
                {
                    int panes = Regex.Matches(m.Groups[1].Value, @"- \{fileID: \d+\}").Count;
                    return m.Groups[1].Value + "  m_Selected: " + Math.Min(int.Parse(m.Groups[2].Value), Math.Max(0, panes - 1));
                });
            }
            s = Regex.Replace(s, @"(?m)^(\s*m_LastProjectPath:)[^\n]*$", "$1 ");
            File.WriteAllText(wlt, s);
        }
    }

    // A folder left with nothing but .meta files (its code went into a DLL elsewhere) goes, with its own .meta, and so
    // does a .meta whose folder was never staged (it held only code): Unity complains of a .meta without its asset.
    static void RemoveEmptyFolders(string root)
    {
        foreach (string dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
        {
            if (Directory.EnumerateFileSystemEntries(dir).Any(e => !e.EndsWith(".meta") || Directory.Exists(e.Substring(0, e.Length - 5)))) continue;
            Directory.Delete(dir, true);
            if (File.Exists(dir + ".meta")) File.Delete(dir + ".meta");
        }
        foreach (string meta in Directory.GetFiles(root, "*.meta", SearchOption.AllDirectories))
        {
            string asset = meta.Substring(0, meta.Length - 5);
            if (!File.Exists(asset) && !Directory.Exists(asset)) File.Delete(meta);
        }
    }

    // Unity logs an error per entry without a .meta in an immutable (installed) package. A generated folder's GUID
    // comes from its path in the package, a generated file's from its install path.
    static void GenerateMissingMetas(string root, Config config)
    {
        const string Importer = ":\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n";
        foreach (string dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories))
            if (!File.Exists(dir + ".meta") && !Hidden(Rel(root, dir)))
                File.WriteAllText(dir + ".meta", $"fileFormatVersion: 2\nguid: {StableGuid(config.guidSeed + Rel(root, dir))}\nfolderAsset: yes\nDefaultImporter" + Importer);
        foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
        {
            if (file.EndsWith(".meta") || File.Exists(file + ".meta") || Hidden(Rel(root, file))) continue;
            string ext = Path.GetExtension(file).ToLowerInvariant();
            string importer = ext == ".json" || ext == ".md" || ext == ".txt" ? "TextScriptImporter" : "DefaultImporter";
            string guid = StableGuid(config.guidSeed + config.installRoot + "/" + Rel(root, file));
            File.WriteAllText(file + ".meta", $"fileFormatVersion: 2\nguid: {guid}\n{importer}" + Importer);
        }
    }

    // ---- what may not ship -------------------------------------------------------------------------------------

    static readonly string[] CompiledForbid = { "*.cs", "*.asmdef", "*.asmref", "*.pdb", "*Mapping.txt" };

    // Text assets that may hold a path of the machine that built them (a source path in a prefab, a layout's project).
    static readonly string[] TextKinds = { ".prefab", ".unity", ".asset", ".mat", ".anim", ".controller", ".meta", ".wlt", ".xml",
                                           ".json", ".txt", ".md", ".xfl", ".svg", ".uss", ".uxml", ".shader" };
    static readonly Regex LocalPath = new Regex(@"(/Users/[^/\s""'<>]+/|/private/(?:tmp|var)/|/home/[^/\s""'<>]+/|[A-Za-z]:\\\\Users\\\\)");

    static bool OutputIsClean(string stage, Mode mode, Config config, List<string> sourceDirs = null)
    {
        var problems = new List<string>();
        // (A compiled form forbids code, but for the assemblies that ship as source.)
        var allowed = (sourceDirs ?? new List<string>()).Select(d => "!/" + d + "/");
        Rule[] forbid = CompileRules((mode == Mode.Raw ? new string[0] : CompiledForbid).Concat(allowed).Concat(config.forbid), ignoreCase: true);
        foreach (string path in Directory.GetFileSystemEntries(stage, "*", SearchOption.AllDirectories))
        {
            string rel = Rel(stage, path);
            if (Hidden(rel)) continue;
            if (!rel.EndsWith(".meta"))
            {
                if (Matches(forbid, rel)) problems.Add("forbidden: " + rel);
                if (config.assetStoreNaming && Path.GetFileName(path).StartsWith("_")) problems.Add("name starts with '_' (Asset Store naming): " + rel);
            }
            if (File.Exists(path) && TextKinds.Contains(Path.GetExtension(path).ToLowerInvariant()))
            {
                Match local = LocalPath.Match(File.ReadAllText(path));
                if (local.Success) problems.Add($"path of this machine in {rel}: {local.Value}");
            }
            if (path.EndsWith(".dll") && config.forbidInDlls.Length > 0)
            {
                byte[] dll = File.ReadAllBytes(path);
                foreach (string s in config.forbidInDlls)
                    if (IndexOf(dll, Encoding.UTF8.GetBytes(s)) >= 0) problems.Add($"'{s}' compiled into {rel}");
            }
        }
        if (problems.Count == 0) return true;
        Debug.LogError($"[Publish] Not published, {problems.Count} problem(s):\n  " + string.Join("\n  ", problems.Take(60)));
        return false;
    }

    static int IndexOf(byte[] data, byte[] what)
    {
        for (int i = 0; i + what.Length <= data.Length; i++)
        {
            int k = 0;
            while (k < what.Length && data[i + k] == what[k]) k++;
            if (k == what.Length) return i;
        }
        return -1;
    }

    static string Rel(string root, string path) => path.Substring(root.Length).TrimStart('/', '\\').Replace('\\', '/');

    static string GuidIn(string meta)
    {
        Match g = Regex.Match(meta, @"(?m)^guid: ([0-9a-f]{32})");
        return g.Success ? g.Groups[1].Value : null;
    }

    // The same name gives the same GUID in every release, so installs of an earlier one keep their references.
    static string StableGuid(string key)
    {
        using var md5 = MD5.Create();
        return string.Concat(md5.ComputeHash(Encoding.UTF8.GetBytes(key)).Select(b => b.ToString("x2")));
    }

    // As Unity writes a plugin's importer (trailing spaces included). References are not validated on load: a DLL
    // whose optional dependency is missing still loads.
    static string PluginMeta(string guid, bool editorOnly) =>
        "fileFormatVersion: 2\n" +
        $"guid: {guid}\n" +
        "PluginImporter:\n" +
        "  externalObjects: {}\n" +
        "  serializedVersion: 2\n" +
        "  iconMap: {}\n" +
        "  executionOrder: {}\n" +
        "  defineConstraints: []\n" +
        "  isPreloaded: 0\n" +
        "  isOverridable: 0\n" +
        "  isExplicitlyReferenced: 0\n" +
        "  validateReferences: 0\n" +
        "  platformData:\n" +
        "  - first:\n" +
        "      Any: \n" +
        "    second:\n" +
        $"      enabled: {(editorOnly ? 0 : 1)}\n" +
        "      settings: {}\n" +
        "  - first:\n" +
        "      Editor: Editor\n" +
        "    second:\n" +
        $"      enabled: {(editorOnly ? 1 : 0)}\n" +
        "      settings:\n" +
        "        DefaultValueInitialized: true\n" +
        "  userData: \n" +
        "  assetBundleName: \n" +
        "  assetBundleVariant: \n";

    // ---- tarball -----------------------------------------------------------------------------------------------

    // Unity's own packer first (an npm tarball, everything under package/); tar if it does not finish.
    static string Pack(string stage, string outDir, PackageInfo info, string fileName)
    {
        string tgz = Path.Combine(outDir, fileName + ".tgz");
        try
        {
#if UNITY_6000_3_OR_NEWER   // the two-argument form is obsolete from 6000.3; the third (owner organisation) stays empty
            var request = Client.Pack(stage, outDir, null);
#else
            var request = Client.Pack(stage, outDir);
#endif
            DateTime start = DateTime.UtcNow;
            while (!request.IsCompleted && (DateTime.UtcNow - start).TotalSeconds < 90) System.Threading.Thread.Sleep(100);
            if (request.IsCompleted && request.Status == StatusCode.Success)
            {
                string packed = request.Result.tarballPath;
                if (Path.GetFullPath(packed) == Path.GetFullPath(tgz)) return tgz;
                if (File.Exists(tgz)) File.Delete(tgz);
                File.Move(packed, tgz);
                return tgz;
            }
            Debug.LogWarning($"[Publish] Client.Pack did not succeed ({request.Status}): packing with tar.");
        }
        catch (Exception e) { Debug.LogWarning("[Publish] Client.Pack failed (" + e.Message + "): packing with tar."); }

        var psi = new System.Diagnostics.ProcessStartInfo("/usr/bin/tar",
            $"-czf \"{tgz}\" -C \"{Path.GetDirectoryName(stage)}\" -s \"|^{info.name}|package|\" \"{info.name}\"")
            { UseShellExecute = false, RedirectStandardError = true };
        psi.EnvironmentVariables["COPYFILE_DISABLE"] = "1";   // no macOS ._* entries
        using var process = System.Diagnostics.Process.Start(psi);
        process.WaitForExit();
        if (process.ExitCode != 0) { Debug.LogError("[Publish] tar failed: " + process.StandardError.ReadToEnd()); return null; }
        return tgz;
    }

    // ---- .unitypackage -----------------------------------------------------------------------------------------

    // A gzipped tar of <guid>/pathname (the install path, no newline, as Unity's exporter writes it), <guid>/asset and
    // <guid>/asset.meta per file. Folders are entries too, without an asset: without them an install in an immutable
    // root drops their contents. The install root itself has none (its GUID is the project's own). The package.json
    // dependencies go in packagemanagermanifest/asset, which Unity merges into the project's manifest on import.
    static string WriteUnityPackage(string stage, string file, PackageInfo info, Config config) =>
        WriteUnityPackage(new List<(string, string)> { (stage, config.installRoot) }, file, ManifestJson(info));

    /// <summary>One .unitypackage of several staged packages, each installing under its own root, and the dependencies
    /// Unity merges into the project's manifest on import.</summary>
    static string WriteUnityPackage(List<(string stage, string root)> parts, string file, string manifest)
    {
        // Unity never imports a folder ending in ~ from a .unitypackage, Samples~ included: samples a package.json
        // keeps there are not offered, or the Package Manager would show them with nothing behind.
        foreach (var part in parts)
        {
            string packageJson = Path.Combine(part.stage, "package.json");
            if (!File.Exists(packageJson)) continue;
            var dropped = new List<string>();
            string kept = WithoutHiddenSamples(File.ReadAllText(packageJson), dropped);
            if (dropped.Count == 0) continue;
            File.WriteAllText(packageJson, kept);
            Debug.Log($"[Publish] {Path.GetFileName(part.stage)}: sample(s) {string.Join(", ", dropped)} left out of package.json " +
                      "(a .unitypackage cannot carry a folder ending in ~)");
        }
        var problems = new List<string>();
        var paths = new Dictionary<string, string>();   // GUID -> install path
        long mtime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using (var fs = File.Create(file))
        using (var gz = new GZipStream(fs, System.IO.Compression.CompressionLevel.Optimal))
        {
            TarEntry(gz, "packagemanagermanifest/asset", Encoding.UTF8.GetBytes(manifest), mtime);
            string stage = null, root = null;

            void Entry(string path, bool folder)
            {
                string pathname = root + "/" + Rel(stage, path);
                if (pathname.Split('/').Any(p => p != p.Trim())) problems.Add($"{pathname}: a name with leading or trailing space");
                if (!File.Exists(path + ".meta")) { problems.Add($"{pathname}: no .meta"); return; }
                byte[] meta = File.ReadAllBytes(path + ".meta");
                string guid = GuidIn(Encoding.UTF8.GetString(meta));
                if (guid == null) { problems.Add($"{pathname}: a .meta without a GUID"); return; }
                if (paths.TryGetValue(guid, out string other)) { problems.Add($"{pathname}: GUID {guid} also {other}"); return; }
                paths[guid] = pathname;
                TarEntry(gz, guid + "/pathname", Encoding.UTF8.GetBytes(pathname), mtime);
                if (!folder) TarEntry(gz, guid + "/asset", File.ReadAllBytes(path), mtime);
                TarEntry(gz, guid + "/asset.meta", meta, mtime);
            }

            void Walk(string dir)
            {
                foreach (string sub in Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.Ordinal))
                {
                    // (Unity never imports a folder ending in ~ from a .unitypackage: its .meta alone would land, and warn.)
                    if (Hidden(Rel(stage, sub)) || sub.EndsWith("~")) continue;
                    Entry(sub, folder: true);
                    Walk(sub);
                }
                foreach (string f in Directory.GetFiles(dir).OrderBy(f => f, StringComparer.Ordinal))
                    if (!f.EndsWith(".meta") && !Hidden(Rel(stage, f))) Entry(f, folder: false);
            }

            foreach (var part in parts) { stage = part.stage; root = part.root; Walk(stage); }
            gz.Write(new byte[1024], 0, 1024);   // the tar's end: two empty blocks
        }
        if (problems.Count == 0) return file;
        File.Delete(file);
        Debug.LogError($"[Publish] {Path.GetFileName(file)} not written, {problems.Count} problem(s):\n  " + string.Join("\n  ", problems.Take(40)));
        return null;
    }

    /// <summary>A package.json's text without the samples whose path lies in a folder ending in ~ (their names added
    /// to <paramref name="dropped"/>), the "samples" member gone when none is left; the rest of the text as it was.
    /// </summary>
    public static string WithoutHiddenSamples(string json, ICollection<string> dropped)
    {
        // The top-level "samples" array: strings skipped, depth counted.
        int depth = 0, key = -1, open = -1;
        for (int i = 0; i < json.Length && open < 0; i++)
        {
            char c = json[i];
            if (c == '"')
            {
                int end = StringEnd(json, i);
                if (depth == 1 && string.CompareOrdinal(json, i, "\"samples\"", 0, 9) == 0 && end == i + 8)
                {
                    int colon = SkipSpace(json, end + 1);
                    int bracket = colon < json.Length && json[colon] == ':' ? SkipSpace(json, colon + 1) : -1;
                    if (bracket >= 0 && bracket < json.Length && json[bracket] == '[') { key = i; open = bracket; }
                }
                i = end;
            }
            else if (c == '{' || c == '[') depth++;
            else if (c == '}' || c == ']') depth--;
        }
        if (open < 0) return json;

        // Its objects, each kept unless its path has a folder ending in ~.
        var kept = new List<string>();
        int close = -1, itemDepth = 0, start = -1;
        for (int i = open + 1; i < json.Length && close < 0; i++)
        {
            char c = json[i];
            if (c == '"') { i = StringEnd(json, i); continue; }
            if (c == '{' || c == '[') { if (itemDepth++ == 0) start = i; }
            else if (c == '}' || c == ']')
            {
                if (itemDepth == 0) { close = i; break; }
                if (--itemDepth == 0)
                {
                    string item = json.Substring(start, i - start + 1);
                    Match path = Regex.Match(item, "\"path\"\\s*:\\s*\"([^\"]*)\"");
                    bool hidden = path.Success && path.Groups[1].Value.Replace('\\', '/').Split('/').Any(p => p.EndsWith("~"));
                    if (!hidden) { kept.Add(item); continue; }
                    Match name = Regex.Match(item, "\"displayName\"\\s*:\\s*\"([^\"]*)\"");
                    dropped.Add(name.Success ? name.Groups[1].Value : path.Groups[1].Value);
                }
            }
        }
        if (close < 0 || dropped.Count == 0) return json;
        if (kept.Count > 0)
            return json.Substring(0, open) + "[\n    " + string.Join(",\n    ", kept) + "\n  ]" + json.Substring(close + 1);
        // None left: the member goes, with the comma before it (or after it, when it comes first).
        int from = key, to = close + 1;
        int before = key - 1;
        while (before >= 0 && char.IsWhiteSpace(json[before])) before--;
        if (before >= 0 && json[before] == ',') from = before;
        else
        {
            int after = SkipSpace(json, to);
            if (after < json.Length && json[after] == ',') to = after + 1;
        }
        return json.Substring(0, from) + json.Substring(to);
    }

    // The index of the quote closing the JSON string that opens at <paramref name="at"/>.
    static int StringEnd(string json, int at)
    {
        for (int i = at + 1; i < json.Length; i++)
        {
            if (json[i] == '\\') { i++; continue; }
            if (json[i] == '"') return i;
        }
        return json.Length - 1;
    }

    static int SkipSpace(string json, int at)
    {
        while (at < json.Length && char.IsWhiteSpace(json[at])) at++;
        return at;
    }

    static string ManifestJson(PackageInfo info)
    {
        var deps = (info.dependencies ?? new DependencyInfo[0]).Select(d => $"    \"{d.name}\": \"{d.version}\"");
        return "{\n  \"dependencies\": {\n" + string.Join(",\n", deps) + "\n  }\n}";
    }

    // One ustar entry: a 512-byte header (octal fields, checksum over the header with its own field as spaces), the
    // data, zeros to the next block. Names here are <guid>/<leaf>, well under the format's 100 bytes.
    static void TarEntry(Stream s, string name, byte[] data, long mtime)
    {
        var h = new byte[512];
        void Put(int offset, string value) => Encoding.ASCII.GetBytes(value).CopyTo(h, offset);
        Put(0, name);
        Put(100, "0000644\0");
        Put(108, "0000000\0");
        Put(116, "0000000\0");
        Put(124, Convert.ToString(data.LongLength, 8).PadLeft(11, '0') + "\0");
        Put(136, Convert.ToString(mtime, 8).PadLeft(11, '0') + "\0");
        Put(148, "        ");
        h[156] = (byte)'0';
        Put(257, "ustar\0");
        Put(263, "00");
        Put(148, Convert.ToString(h.Sum(b => (int)b), 8).PadLeft(6, '0') + "\0 ");
        s.Write(h, 0, h.Length);
        s.Write(data, 0, data.Length);
        int pad = (512 - data.Length % 512) % 512;
        if (pad > 0) s.Write(new byte[pad], 0, pad);
    }
}
