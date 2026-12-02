// PackagePublisher.Release.cs
//
// A release: one or more packages of this project shipped together, each in its own form, as one .unitypackage (or a
// tarball each), said in a release profile - a <product>.release.json file kept in the product's own repository:
//
//   {
//     "name": "Sim Weaver",                       the product
//     "fileName": "{name}-{version}",             output name ({name}, {version}); default this
//     "version": "",                              default: the first package's
//     "format": "unitypackage",                   or "tgz": one tarball a package
//     "packages": [
//       { "name": "io.glitchr.simweaver", "mode": "obfuscated",      raw | compiled | obfuscated
//         "exclude": ["Samples/Heavy/"],                             more .publishignore lines for this package
//         "keepAsSource": [] }                                       assemblies shipped as source in a compiled form
//     ],
//     "assets": ["Assets/Scenes"],                project folders shipped as they are beside the packages (demos the
//                                                 customer may import or leave out), with their .meta files; unitypackage only
//     "assetsNeed": ["com.unity.ugui@2.0.0"],     packages those folders use (name@version, Unity's or public), added to
//                                                 the manifest Unity merges on import
//     "installFrom": ["io.glitchr.store@https://github.com/glitchr-forge/unity-store.git#v1.9.1"],
//                                                 packages the customer's manifest gets from a public Git address on
//                                                 import (name@url), in place of the version a package.json asks for:
//                                                 Unity resolves package.json dependencies from registries only
//     "exclude": ["*.psd", "Docs~/"],             .publishignore lines for every package and every assets folder
//     "forbid": [], "forbidInDlls": [],           as a package's "publish" section
//     "assetStoreNaming": true,
//     "publicPackages": ["io.glitchr.toolkit"],   packages a customer can get (free); a dependency on any other package
//                                                 that is not in the release and not Unity's (com.unity.*) stops it
//     "toolkit": "optional",                      the Forge Toolkit, when a package uses it:
//                                                   optional  nothing more: what uses it switches itself on when the
//                                                             customer has it (and ships as source for that)
//                                                   bundled   the toolkit goes in the release too, raw
//                                                   required  the toolkit is added to the customer's manifest on import,
//                                                             from toolkitUrl
//     "toolkitUrl": "https://github.com/glitchr-studio/unity-toolkit.git",
//     "assetStoreId": 0                           the Asset Store package, for AssetStorePublisher (not used here)
//   }
//
// Each package keeps its own "publish" section (install root, GUID seed, DLL folders, its own exclusions...); the
// profile adds to it. Output: Releases/<name>/ (the staged packages, the file, each obfuscated package's Mapping.txt).
//
//   Select the .release.json in the Project window > Assets > Forge Toolkit > Build Release
//   Unity -batchmode -quit -projectPath <project> -executeMethod PackagePublisher.BuildReleaseFromCommandLine
//         -release <file> [-out <folder>]

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

public static partial class PackagePublisher
{
    public const string ToolkitPackage = "io.glitchr.toolkit";

    [Serializable]
    public sealed class Release
    {
        public string name = "";
        public string fileName = "{name}-{version}";
        public string version = "";
        public string format = "unitypackage";
        public ReleasePackage[] packages = new ReleasePackage[0];
        public string[] assets = new string[0];
        public string[] assetsNeed = new string[0];
        public string[] installFrom = new string[0];
        public string[] exclude = new string[0];
        public string[] forbid = new string[0];
        public string[] forbidInDlls = new string[0];
        public bool assetStoreNaming = true;
        public string[] publicPackages = { ToolkitPackage };
        public string toolkit = "optional";
        public string toolkitUrl = "https://github.com/glitchr-studio/unity-toolkit.git";
        public long assetStoreId;
    }

    [Serializable]
    public sealed class ReleasePackage
    {
        public string name = "";
        public string mode = "compiled";
        public string[] exclude = new string[0];
        public string[] keepAsSource = new string[0];
    }

    const string ReleaseMenu = "Assets/Forge Toolkit/Build Release";

    [MenuItem(ReleaseMenu, false, 2010)]
    static void BuildSelectedRelease()
    {
        if (EditorApplication.isCompiling) { Debug.LogWarning("[Release] Wait for the scripts to compile, then build."); return; }
        string output = BuildRelease(AssetDatabase.GetAssetPath(Selection.activeObject));
        if (output != null) EditorUtility.RevealInFinder(output);
    }

    [MenuItem(ReleaseMenu, true)]
    static bool IsReleaseSelected() => Selection.activeObject != null && AssetDatabase.GetAssetPath(Selection.activeObject).EndsWith(".release.json");

    /// <summary>-executeMethod entry: -release &lt;file&gt; [-out &lt;folder&gt;].</summary>
    public static void BuildReleaseFromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        string Arg(string key) { int i = Array.IndexOf(args, key); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        if (BuildRelease(Arg("-release"), Arg("-out")) == null) EditorApplication.Exit(1);
    }

    public static Release LoadRelease(string file)
    {
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) { Debug.LogError("[Release] No release profile at " + file); return null; }
        var release = new Release();
        JsonUtility.FromJsonOverwrite(File.ReadAllText(file), release);
        if (string.IsNullOrEmpty(release.name)) release.name = Path.GetFileName(file).Replace(".release.json", "");
        return release;
    }

    static Mode ParseMode(string mode) => (mode ?? "").ToLowerInvariant() switch
    {
        "raw" => Mode.Raw, "obfuscated" => Mode.Obfuscated, _ => Mode.Compiled,
    };

    /// <summary>Builds a release profile; returns the output's path (the .unitypackage, or the folder of tarballs), or null (the reasons logged).</summary>
    public static string BuildRelease(string profile, string outFolder = null)
    {
        Release release = LoadRelease(profile);
        if (release == null) return null;
        if (release.format != "unitypackage" && release.format != "tgz") { Debug.LogError($"[Release] format '{release.format}': unitypackage or tgz."); return null; }
        if (EditorUtility.scriptCompilationFailed) { Debug.LogError("[Release] The scripts do not compile: fix the errors in the Console first."); return null; }

        // The packages, the toolkit too when it is bundled.
        var entries = release.packages.Where(p => !string.IsNullOrEmpty(p.name)).ToList();
        if (release.toolkit == "bundled" && entries.All(p => p.name != ToolkitPackage))
            entries.Add(new ReleasePackage { name = ToolkitPackage, mode = "raw" });
        if (entries.Count == 0) { Debug.LogError("[Release] The profile names no package."); return null; }
        var infos = new List<PackageInfo>();
        foreach (var e in entries)
        {
            var info = PackageInfo.FindForAssetPath("Packages/" + e.name);
            if (info == null) { Debug.LogError($"[Release] No package '{e.name}' in this project."); return null; }
            infos.Add(info);
        }

        // What the customer's project must get, and whether it can.
        var problems = new List<string>();
        var dependencies = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var shipped = new HashSet<string>(entries.Select(e => e.name));
        foreach (var info in infos)
            foreach (var d in info.dependencies ?? new UnityEditor.PackageManager.DependencyInfo[0])
            {
                if (shipped.Contains(d.name)) continue;
                bool unitys = d.name.StartsWith("com.unity.");
                bool isPublic = release.publicPackages.Contains(d.name);
                if (!unitys && !isPublic) { problems.Add($"{info.name} needs {d.name}, which is neither in the release, nor Unity's, nor public"); continue; }
                if (d.name == ToolkitPackage && release.toolkit == "optional")
                {
                    problems.Add($"{info.name} needs the toolkit in its package.json: with \"toolkit\": \"optional\" it must not (use \"required\" or \"bundled\")");
                    continue;
                }
                if (unitys && (!dependencies.TryGetValue(d.name, out string had) || Newer(d.version, had))) dependencies[d.name] = d.version;
                else if (!unitys) dependencies[d.name] = d.name == ToolkitPackage ? release.toolkitUrl : d.version;
            }
        if (release.toolkit == "required" && !shipped.Contains(ToolkitPackage)) dependencies[ToolkitPackage] = release.toolkitUrl;
        // What the shipped folders use beside the packages.
        foreach (string need in release.assetsNeed ?? new string[0])
        {
            int at = (need ?? "").LastIndexOf('@');
            if (at <= 0 || at == need.Length - 1) { problems.Add($"assetsNeed \"{need}\": write name@version"); continue; }
            string name = need.Substring(0, at), v = need.Substring(at + 1);
            if (!name.StartsWith("com.unity.") && !release.publicPackages.Contains(name)) { problems.Add($"assetsNeed {name}: neither Unity's nor public"); continue; }
            if (!dependencies.TryGetValue(name, out string had) || Newer(v, had)) dependencies[name] = v;
        }
        // Packages the customer gets from a Git address, whatever version a package.json names.
        foreach (string from in release.installFrom ?? new string[0])
        {
            int at = (from ?? "").IndexOf('@');
            if (at <= 0 || at == from.Length - 1) { problems.Add($"installFrom \"{from}\": write name@url"); continue; }
            dependencies[from.Substring(0, at)] = from.Substring(at + 1);
        }
        // A package installed from a Git address must be readable by anyone: a private repository fails every customer's import.
        foreach (var d in dependencies)
            if (d.Value.Contains("://") || d.Value.StartsWith("git@"))
            {
                string why = AnonymousGitProblem(d.Value);
                if (why != null) problems.Add($"{d.Key} would install from {d.Value}, which a customer cannot read: {why}");
            }
        if (problems.Count > 0) { Debug.LogError($"[Release] {release.name} not built, {problems.Count} problem(s):\n  " + string.Join("\n  ", problems)); return null; }

        string version = !string.IsNullOrEmpty(release.version) ? release.version : infos[0].version;
        string project = Directory.GetParent(Application.dataPath).FullName;
        string outDir = !string.IsNullOrEmpty(outFolder) ? Path.GetFullPath(outFolder) : Path.Combine(project, "Releases", release.name);
        Directory.CreateDirectory(outDir);

        StagedAssemblies.Clear();
        // Each package staged in its own form, its own "publish" section with the profile's rules added.
        var parts = new List<(string stage, string root)>();
        var configs = new List<Config>();
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i]; var info = infos[i];
            Config config = LoadConfig(info.resolvedPath, null, info);
            if (config == null) return null;
            config.exclude = config.exclude.Concat(release.exclude).Concat(e.exclude ?? new string[0]).ToArray();
            config.forbid = config.forbid.Concat(release.forbid).ToArray();
            config.forbidInDlls = config.forbidInDlls.Concat(release.forbidInDlls).ToArray();
            config.assetStoreNaming |= release.assetStoreNaming;
            Mode mode = ParseMode(e.mode);
            string stage = Path.Combine(outDir, "staged", info.name);
            if (!Stage(info, mode, config, stage, outDir, e.keepAsSource)) { Debug.LogError($"[Release] {release.name} not built: {info.name} could not be staged (above)."); return null; }
            Debug.Log($"[Release] {info.name} {info.version} staged {ModeName(mode)}");
            parts.Add((stage, config.installRoot));
            configs.Add(config);
        }

        // The project's folders that go along as they are (demo scenes and their files), staged under Assets/.
        if (release.assets.Length > 0)
        {
            if (release.format != "unitypackage") { Debug.LogError($"[Release] {release.name} not built: \"assets\" go only into a unitypackage."); return null; }
            string assetsStage = Path.Combine(outDir, "staged", "Assets");
            if (Directory.Exists(assetsStage)) Directory.Delete(assetsStage, true);
            var skip = CompileRules(release.exclude, ignoreCase: true);
            var forbidden = CompileRules(release.forbid, ignoreCase: true);
            var assetProblems = new List<string>();
            int copied = 0;
            foreach (string folder in release.assets)
            {
                string rel = (folder ?? "").Replace('\\', '/').TrimEnd('/');
                if (!rel.StartsWith("Assets/") || !AssetDatabase.IsValidFolder(rel)) { assetProblems.Add($"\"{folder}\" is not a folder under Assets/"); continue; }
                string source = Path.Combine(project, rel), inStage = rel.Substring("Assets/".Length);
                if (!File.Exists(source + ".meta")) { assetProblems.Add($"{rel}: no .meta"); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(assetsStage, inStage)));
                File.Copy(source + ".meta", Path.Combine(assetsStage, inStage + ".meta"));
                foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                {
                    string within = inStage + "/" + Rel(source, file);
                    if (Hidden(within) || Matches(skip, within)) continue;
                    if (Matches(forbidden, within)) { assetProblems.Add("forbidden: " + rel + "/" + Rel(source, file)); continue; }
                    string to = Path.Combine(assetsStage, within);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.Copy(file, to);
                    if (!file.EndsWith(".meta")) copied++;
                }
                // (A folder left empty by the exclusions would still carry its .meta: harmless, Unity makes it again.)
                foreach (string dir in Directory.GetDirectories(Path.Combine(assetsStage, inStage), "*", SearchOption.AllDirectories))
                    if (!File.Exists(dir + ".meta")) assetProblems.Add($"{rel}/{Rel(Path.Combine(assetsStage, inStage), dir)}: no .meta");
            }
            if (assetProblems.Count > 0) { Debug.LogError($"[Release] {release.name} not built, {assetProblems.Count} problem(s) in its assets:\n  " + string.Join("\n  ", assetProblems.Take(40))); return null; }
            // Their scenes and prefabs point at the packages' scripts by the scripts' GUIDs: at the classes in the DLLs now.
            RewriteScriptReferences(assetsStage, StagedAssemblies);
            parts.Add((assetsStage, "Assets"));
            Debug.Log($"[Release] {copied} files of {string.Join(", ", release.assets)} staged as they are");
        }

        string fileName = release.fileName.Replace("{name}", release.name).Replace("{version}", version);
        string output;
        if (release.format == "unitypackage")
        {
            var manifest = "{\n  \"dependencies\": {\n" + string.Join(",\n", dependencies.Select(d => $"    \"{d.Key}\": \"{d.Value}\"")) + "\n  }\n}";
            output = WriteUnityPackage(parts, Path.Combine(outDir, fileName + ".unitypackage"), manifest);
        }
        else
        {
            output = outDir;
            for (int i = 0; i < parts.Count && output != null; i++)
                if (Pack(parts[i].stage, outDir, infos[i], configs[i].fileName.Replace("{name}", infos[i].name).Replace("{version}", infos[i].version)) == null) output = null;
        }
        if (output != null)
            Debug.Log($"[Release] {release.name} {version}: {output}\n  {string.Join("\n  ", entries.Select(e => $"{e.name} ({ModeName(ParseMode(e.mode))})"))}" +
                      (dependencies.Count > 0 ? $"\n  installs: {string.Join(", ", dependencies.Keys)}" : ""));
        return output;
    }

    /// <summary>Why a Git address cannot be read without an account (null: it can), asked of git itself with no login allowed.</summary>
    public static string AnonymousGitProblem(string url)
    {
        string bare = url.Split('#')[0], tag = url.Contains("#") ? url.Substring(url.IndexOf('#') + 1) : null;
        if (bare.StartsWith("git@")) return "an SSH address needs the customer's own key; use https://";
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("/usr/bin/git", $"ls-remote \"{bare}\"" + (tag != null ? $" \"{tag}\"" : ""))
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            psi.EnvironmentVariables["GIT_ASKPASS"] = "/usr/bin/true";
            psi.EnvironmentVariables["GCM_INTERACTIVE"] = "never";
            using var git = System.Diagnostics.Process.Start(psi);
            string output = git.StandardOutput.ReadToEnd(), error = git.StandardError.ReadToEnd();
            if (!git.WaitForExit(30000)) { try { git.Kill(); } catch (Exception) { } return "git did not answer in 30 s"; }
            if (git.ExitCode != 0) return "private or missing (" + error.Trim().Split('\n').Last() + ")";
            if (tag != null && output.Trim().Length == 0) return $"no '{tag}' there";
            return null;
        }
        catch (Exception e) { return "git could not be run: " + e.Message; }
    }

    // Whether version a is later than b (numbers compared part by part; a suffix after '-' ignored).
    static bool Newer(string a, string b)
    {
        int[] Parts(string v) => (v ?? "").Split('-')[0].Split('.').Select(x => int.TryParse(x, out int n) ? n : 0).ToArray();
        int[] x = Parts(a), y = Parts(b);
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
            if (p != q) return p > q;
        }
        return false;
    }
}
