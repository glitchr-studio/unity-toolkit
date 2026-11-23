#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace GlitchArt.Studio
{
    /// <summary>
    /// TEST A PACKAGE ALONE, AT ONE VERSION, BEFORE IT IS INSTALLED OR UPLOADED. A sandbox is a fresh Unity project of
    /// its own (under <see cref="Root"/>) holding a COPY of one package at one version - a git tag or commit of its
    /// repository, its working tree ("dev"), or a built .unitypackage - with only Unity's modules and the test framework
    /// beside it: what a customer starts from. It is never a link to the source, so nothing done in it changes the code
    /// it tests. Test compiles it headless and runs the package's EditMode tests in a separate Unity; Open opens it.
    ///
    /// Window: Tools > Forge Toolkit > Sandboxes. Command line (CI, or one by one from a script):
    ///   Unity -batchmode -quit -projectPath &lt;any project&gt; -executeMethod GlitchArt.Studio.Sandbox.RunFromCommandLine
    ///         -sandbox io.glitchr.tileweaver@v0.4.3 [-sandbox ...] [-sandboxUnity 6000.3.28f1] [-sandboxPackageFile x.unitypackage]
    /// Exit code 0 when every sandbox passed.
    /// </summary>
    public static class Sandbox
    {
        public const string RootPref = "GlitchArt.Sandbox.Root";
        const string MetaFile = "sandbox.json";

        /// <summary>Where sandboxes are made: a preference, by default a "Sandboxes" folder beside this project.</summary>
        public static string Root
        {
            get => EditorPrefs.GetString(RootPref, Path.Combine(Path.GetDirectoryName(ProjectPath), "Sandboxes"));
            set => EditorPrefs.SetString(RootPref, value);
        }

        static string ProjectPath => Path.GetDirectoryName(Application.dataPath);

        // ── what can be tested ──────────────────────────────────────────────────────────────────────────────────

        /// <summary>This project's packages that have a source here: embedded or local ones (a link counts).</summary>
        public static List<PackageInfo> Packages() =>
            PackageInfo.GetAllRegisteredPackages()
                .Where(p => p.source == UnityEditor.PackageManager.PackageSource.Embedded ||
                            p.source == UnityEditor.PackageManager.PackageSource.Local)
                .OrderBy(p => p.name).ToList();

        /// <summary>"dev" (the working tree) then the git tags of the package's repository, newest first.</summary>
        public static List<string> Versions(string packagePath)
        {
            var list = new List<string> { "dev" };
            var repo = RepoOf(packagePath);
            if (repo == null) return list;
            var (ok, output) = Git(repo, "tag --sort=-creatordate");
            if (ok) list.AddRange(output.Split('\n').Select(t => t.Trim()).Where(t => t.Length > 0));
            return list;
        }

        /// <summary>The Unity editors installed beside this one (a Hub's Editor folder), this one first.</summary>
        public static List<string> UnityVersions()
        {
            var list = new List<string> { Application.unityVersion };
            try
            {
                var hub = EditorFolder(Application.unityVersion);
                if (hub != null)
                    list.AddRange(Directory.GetDirectories(Path.GetDirectoryName(hub)).Select(Path.GetFileName)
                        .Where(v => v != Application.unityVersion && File.Exists(UnityExecutable(v))).OrderByDescending(v => v));
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>The executable of Unity <paramref name="version"/>, beside this editor; null when not installed.</summary>
        public static string UnityExecutable(string version)
        {
            if (version == Application.unityVersion)
                return Application.platform == RuntimePlatform.OSXEditor
                    ? Path.Combine(EditorApplication.applicationPath, "Contents", "MacOS", "Unity")
                    : EditorApplication.applicationPath;
            var here = EditorFolder(Application.unityVersion);
            if (here == null) return null;
            var other = Path.Combine(Path.GetDirectoryName(here), version);
            var exe = Application.platform == RuntimePlatform.OSXEditor ? Path.Combine(other, "Unity.app", "Contents", "MacOS", "Unity")
                    : Application.platform == RuntimePlatform.WindowsEditor ? Path.Combine(other, "Editor", "Unity.exe")
                    : Path.Combine(other, "Editor", "Unity");
            return File.Exists(exe) ? exe : null;
        }

        /// <summary>This editor's version folder (…/Hub/Editor/&lt;version&gt;), when it sits in one.</summary>
        static string EditorFolder(string version)
        {
            var p = EditorApplication.applicationPath.Replace('\\', '/');
            int i = p.IndexOf("/" + version + "/", StringComparison.Ordinal);
            return i < 0 ? null : p.Substring(0, i + version.Length + 1);
        }

        // ── a sandbox ───────────────────────────────────────────────────────────────────────────────────────────

        [Serializable] public sealed class Info
        {
            public string package, version, unity, commit, unitypackage, created, mcpPin;
            public bool mcp;
            public Result last;
            [NonSerialized] public string path;
            public string Name => Path.GetFileName(path);
            public bool Tested => last != null && !last.Never;
        }

        [Serializable] public sealed class Result
        {
            public string when, crash;
            public int compileErrors, total, passed, failed, skipped;
            public bool tested, ok;
            /// <summary>Never run: JsonUtility stores an absent result as an empty one, not as null.</summary>
            public bool Never => string.IsNullOrEmpty(when);
            public override string ToString() =>
                compileErrors > 0 ? $"FAIL: {compileErrors} compile error(s)"
                : !string.IsNullOrEmpty(crash) ? $"FAIL: Unity crashed ({crash})"
                : !tested ? (ok ? "PASS: compiles (no tests)" : "FAIL: no test results")
                : $"{(ok ? "PASS" : "FAIL")}: {passed}/{total} passed, {failed} failed, {skipped} skipped";
        }

        public static List<Info> All()
        {
            var list = new List<Info>();
            if (!Directory.Exists(Root)) return list;
            foreach (var d in Directory.GetDirectories(Root).OrderBy(d => d))
            {
                var i = Load(d);
                if (i != null) list.Add(i);
            }
            return list;
        }

        public static Info Load(string path)
        {
            var f = Path.Combine(path, MetaFile);
            if (!File.Exists(f)) return null;
            try { var i = JsonUtility.FromJson<Info>(File.ReadAllText(f)); i.path = path; return i; }
            catch (Exception) { return null; }
        }

        static void Store(Info i) => File.WriteAllText(Path.Combine(i.path, MetaFile), JsonUtility.ToJson(i, true));

        /// <summary>Makes a sandbox for <paramref name="package"/> (a package of this project) at <paramref name="version"/>
        /// with Unity <paramref name="unity"/>; with <paramref name="unitypackageFile"/> that file is imported instead of
        /// the source. <paramref name="mcp"/> links Forge MCP in, when this project has it (to drive the sandbox,
        /// not to test it). Returns the existing sandbox when there is one.</summary>
        public static Info Create(PackageInfo package, string version, string unity, string unitypackageFile = null, bool mcp = false)
        {
            if (UnityExecutable(unity) == null) throw new Exception($"Unity {unity} is not installed beside this editor.");
            string label = !string.IsNullOrEmpty(unitypackageFile)
                ? "store-" + Regex.Replace(Path.GetFileNameWithoutExtension(unitypackageFile), "[^A-Za-z0-9.]+", "")
                : Regex.Replace(version, "[^A-Za-z0-9._-]+", "-");
            string shortName = package.name.Substring(package.name.LastIndexOf('.') + 1);
            string path = Path.Combine(Root, $"{shortName}-{label}-{unity}");
            var existing = Load(path);
            if (existing != null) return existing;
            if (Directory.Exists(path)) throw new Exception("A folder that is not a sandbox is in the way: " + path);

            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Root)));
            if (drive.AvailableFreeSpace < 10L * 1024 * 1024 * 1024)
                throw new Exception($"Only {drive.AvailableFreeSpace / 1e9:0} GB free: a sandbox needs room for its Library (10 GB at least).");

            Directory.CreateDirectory(Path.Combine(path, "Assets"));
            Directory.CreateDirectory(Path.Combine(path, "ProjectSettings"));
            Directory.CreateDirectory(Path.Combine(path, "Packages"));
            File.WriteAllText(Path.Combine(path, "ProjectSettings", "ProjectVersion.txt"), $"m_EditorVersion: {unity}\n");
            var info = new Info { package = package.name, version = version, unity = unity, path = path,
                                  created = DateTime.Now.ToString("s"), mcp = mcp };
            info.mcpPin = Path.GetFileName(path) + "@" + Sha1Hex(Path.Combine(path, "Assets").Replace('\\', '/')).Substring(0, 16);
            try
            {
                bool source = string.IsNullOrEmpty(unitypackageFile);
                if (source) info.commit = CopyPackage(package.resolvedPath, version, Path.Combine(path, "Packages", package.name));
                else info.unitypackage = Path.GetFullPath(unitypackageFile);
                if (mcp)
                {
                    var m = PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p => p.name == "io.glitchr.mcp" || p.name == "com.coplaydev.unity-mcp");
                    if (m != null) Link(m.resolvedPath, Path.Combine(path, "Packages", m.name));
                    else info.mcp = false;
                }
                File.WriteAllText(Path.Combine(path, "Packages", "manifest.json"), Manifest(source ? package.name : null));
                Store(info);
                return info;
            }
            catch
            {
                Delete(info);
                throw;
            }
        }

        /// <summary>Unity's modules, uGUI and the test framework as this project lists them; the package tested (a
        /// source copy) is "testable" so its tests run.</summary>
        static string Manifest(string testable)
        {
            var text = File.ReadAllText(Path.Combine(ProjectPath, "Packages", "manifest.json"));
            var deps = Regex.Matches(text, "\"((?:com\\.unity\\.modules\\.[\\w.]+)|com\\.unity\\.test-framework|com\\.unity\\.ugui)\"\\s*:\\s*\"([^\"]+)\"")
                .Cast<Match>().Select(m => $"    \"{m.Groups[1].Value}\": \"{m.Groups[2].Value}\"").Distinct().ToList();
            if (!deps.Any(d => d.Contains("com.unity.test-framework"))) deps.Add("    \"com.unity.test-framework\": \"1.6.0\"");
            var sb = new StringBuilder("{\n  \"dependencies\": {\n").Append(string.Join(",\n", deps)).Append("\n  }");
            if (testable != null) sb.Append($",\n  \"testables\": [ \"{testable}\" ]");
            return sb.Append("\n}\n").ToString();
        }

        /// <summary>A copy (never a link) of the package at <paramref name="source"/> as it is at <paramref name="version"/>.
        /// Returns the commit it came from ("+dirty" for a working tree with changes).</summary>
        static string CopyPackage(string source, string version, string dest)
        {
            var repo = RepoOf(source);
            if (version == "dev")
            {
                CopyTree(source, dest);
                if (repo == null) return "";
                var head = Git(repo, "rev-parse --short HEAD").output.Trim();
                var dirty = Git(repo, $"status --porcelain -- \"{source}\"").output.Trim().Length > 0;
                return head + (dirty ? "+dirty" : "");
            }
            if (repo == null) throw new Exception("Not in a git repository, so only 'dev' can be tested: " + source);
            var (ok, commit) = Git(repo, $"rev-parse --short \"{version}^{{commit}}\"");
            if (!ok) throw new Exception($"No version '{version}' in {repo}.");
            string rel = Path.GetRelativePath(repo, source).Replace('\\', '/');
            if (rel == ".") rel = "";
            string zip = Path.Combine(Path.GetTempPath(), "glitchr-sandbox-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                var (archived, err) = Git(repo, $"archive --format=zip -o \"{zip}\" \"{version}\"" + (rel.Length > 0 ? $" -- \"{rel}\"" : ""));
                if (!archived) throw new Exception("git archive failed: " + err);
                using var z = ZipFile.OpenRead(zip);
                string prefix = rel.Length > 0 ? rel + "/" : "";
                foreach (var e in z.Entries)
                {
                    if (!e.FullName.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    var r = e.FullName.Substring(prefix.Length);
                    if (r.Length == 0 || r.Contains("..")) continue;
                    var to = Path.Combine(dest, r);
                    if (r.EndsWith("/")) { Directory.CreateDirectory(to); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    e.ExtractToFile(to, true);
                }
            }
            finally { try { File.Delete(zip); } catch (Exception) { } }
            if (!File.Exists(Path.Combine(dest, "package.json"))) throw new Exception($"No package.json at '{rel}' in {version}.");
            return commit.Trim();
        }

        static void CopyTree(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from))
                if (!Path.GetFileName(f).StartsWith(".")) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(from))
                if (!Path.GetFileName(d).StartsWith(".")) CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
        }

        // ── test, open, delete ──────────────────────────────────────────────────────────────────────────────────

        /// <summary>A test in a separate Unity: compile, then the EditMode tests. Poll <see cref="Done"/>.</summary>
        public sealed class Run
        {
            public Info info;
            public string step = "starting";
            public bool Done;
            public Result result;
            internal Process proc;
            internal int phase;
            internal string xml, clog, tlog;
        }

        public static bool IsOpen(Info i)
        {
            try
            {
                var lockFile = Path.Combine(i.path, "Temp", "UnityLockfile");
                if (!File.Exists(lockFile)) return false;
                using (new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false;
            }
            catch (IOException) { return true; }
            catch (Exception) { return false; }
        }

        public static Run Test(Info info)
        {
            if (IsOpen(info)) throw new Exception(info.Name + " is open in Unity: close it first (a headless Unity cannot open it too).");
            var logs = Path.Combine(info.path, "Logs");
            Directory.CreateDirectory(logs);
            var run = new Run { info = info, xml = Path.Combine(info.path, "TestResults-EditMode.xml"),
                                clog = Path.Combine(logs, "compile.log"), tlog = Path.Combine(logs, "tests.log") };
            if (File.Exists(run.xml)) File.Delete(run.xml);
            string args = $"-batchmode -nographics -quit -projectPath \"{info.path}\" -logFile \"{run.clog}\"";
            if (!string.IsNullOrEmpty(info.unitypackage) && !info.Tested) args += $" -importPackage \"{info.unitypackage}\"";
            run.step = "compiling";
            run.proc = Start(info.unity, args);
            return run;
        }

        /// <summary>Advances <paramref name="run"/>; call from an update loop until it is done.</summary>
        public static void Step(Run run)
        {
            if (run.Done || run.proc == null || !run.proc.HasExited) return;
            if (run.phase == 0)
            {
                var text = File.Exists(run.clog) ? File.ReadAllText(run.clog) : "";
                var errors = Regex.Matches(text, @"^.*error CS\d{4}.*$", RegexOptions.Multiline).Cast<Match>().Select(m => m.Value.Trim()).Distinct().ToList();
                run.result = new Result { when = DateTime.Now.ToString("s"), compileErrors = errors.Count };
                if (errors.Count > 0) { Debug.LogWarning($"[Sandbox] {run.info.Name}: compile errors\n" + string.Join("\n", errors.Take(30))); Finish(run); return; }
                if (string.IsNullOrEmpty(run.info.commit) && !string.IsNullOrEmpty(run.info.unitypackage)) { run.result.ok = true; Finish(run); return; }
                run.phase = 1;
                run.step = "running tests";
                // With graphics (still no window): a test that renders (a camera shot) crashes Unity under -nographics.
                run.proc = Start(run.info.unity, $"-batchmode -projectPath \"{run.info.path}\" -runTests -testPlatform EditMode " +
                                                 $"-testResults \"{run.xml}\" -logFile \"{run.tlog}\"");
                return;
            }
            var r = run.result;
            if (File.Exists(run.xml))
            {
                var root = XDocument.Load(run.xml).Root;
                int Attr(string n) => int.TryParse((string)root?.Attribute(n), out var v) ? v : 0;
                r.tested = true;
                r.total = Attr("total"); r.passed = Attr("passed"); r.failed = Attr("failed"); r.skipped = Attr("skipped");
                r.ok = r.failed == 0 && r.total > 0;
                foreach (var c in root.Descendants("test-case").Where(c => (string)c.Attribute("result") == "Failed").Take(20))
                    Debug.LogWarning($"[Sandbox] {run.info.Name}: FAILED {(string)c.Attribute("fullname")}\n{c.Element("failure")?.Element("message")?.Value}");
            }
            else
            {
                var log = File.Exists(run.tlog) ? File.ReadAllText(run.tlog) : "";
                if (log.Contains("Crash!!!") || log.Contains("Obtained") && log.Contains("stack frames"))
                {
                    var where = Regex.Match(log, @"in\s+([\w.]+Tests?[\w.]*)[/:<]");
                    r.crash = where.Success ? where.Groups[1].Value : "see Logs/tests.log";
                }
            }
            Finish(run);
        }

        static void Finish(Run run)
        {
            run.info.last = run.result;
            Store(run.info);
            run.Done = true;
            run.step = run.result.ToString();
            Debug.Log($"[Sandbox] {run.info.Name}: {run.result}");
        }

        public static void Open(Info info) => Start(info.unity, $"-projectPath \"{info.path}\"", hidden: false);

        /// <summary>Deletes a sandbox (only a folder under <see cref="Root"/> holding sandbox.json); a link inside (Glitch
        /// Art MCP) is removed, never what it points to.</summary>
        public static void Delete(Info info)
        {
            var full = Path.GetFullPath(info.path);
            if (!full.StartsWith(Path.GetFullPath(Root) + Path.DirectorySeparatorChar)) return;
            if (IsOpen(info)) throw new Exception(info.Name + " is open in Unity.");
            DeleteNoLinks(full);
        }

        static void DeleteNoLinks(string dir)
        {
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) { UnlinkDirectory(dir); return; }
            foreach (var d in Directory.GetDirectories(dir))
                if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) UnlinkDirectory(d); else DeleteNoLinks(d);
            foreach (var f in Directory.GetFiles(dir)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
            Directory.Delete(dir, false);
        }

        // Unity's Mono removes a link to a folder with File.Delete on macOS without entering it; on Windows a folder
        // link or junction goes with a non-recursive Directory.Delete.
        static void UnlinkDirectory(string link)
        {
            if (Application.platform == RuntimePlatform.WindowsEditor) Directory.Delete(link, false);
            else File.Delete(link);
        }

        static void Link(string target, string link)
        {
            if (Application.platform == RuntimePlatform.WindowsEditor)
                Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })?.WaitForExit();
            else
                Process.Start(new ProcessStartInfo("/bin/ln", $"-s \"{target}\" \"{link}\"") { UseShellExecute = false })?.WaitForExit();
        }

        // ── helpers ─────────────────────────────────────────────────────────────────────────────────────────────

        static Process Start(string unity, string args, bool hidden = true)
        {
            var exe = UnityExecutable(unity) ?? throw new Exception($"Unity {unity} is not installed beside this editor.");
            return Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = hidden });
        }

        static string RepoOf(string path)
        {
            for (var d = new DirectoryInfo(Path.GetFullPath(path)); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, ".git")) || File.Exists(Path.Combine(d.FullName, ".git"))) return d.FullName;
            return null;
        }

        static (bool ok, string output) Git(string repo, string args)
        {
            try
            {
                var p = Process.Start(new ProcessStartInfo("git", $"-C \"{repo}\" {args}")
                    { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true });
                string o = p.StandardOutput.ReadToEnd(), e = p.StandardError.ReadToEnd();
                p.WaitForExit();
                return (p.ExitCode == 0, p.ExitCode == 0 ? o : e);
            }
            catch (Exception ex) { return (false, "git: " + ex.Message); }
        }

        static string Sha1Hex(string s)
        {
            using var sha = SHA1.Create();
            return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(s)).Select(b => b.ToString("x2")));
        }

        // ── command line ────────────────────────────────────────────────────────────────────────────────────────

        /// <summary>-executeMethod entry: one sandbox per -sandbox name[@version], made if needed and tested one by one.</summary>
        public static void RunFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
            var specs = args.Select((a, i) => (a, i)).Where(t => t.a == "-sandbox" && t.i + 1 < args.Length).Select(t => args[t.i + 1]).ToList();
            string unity = Arg("-sandboxUnity") ?? Application.unityVersion, file = Arg("-sandboxPackageFile");
            if (Arg("-sandboxRoot") is string root) Root = root;
            bool all = true;
            foreach (var spec in specs)
            {
                var name = spec.Split('@')[0];
                var version = spec.Contains("@") ? spec.Substring(spec.IndexOf('@') + 1) : "dev";
                var pkg = Packages().FirstOrDefault(p => p.name == name || p.name.EndsWith("." + name));
                if (pkg == null) { Debug.LogError($"[Sandbox] no package '{name}' in this project"); all = false; continue; }
                try
                {
                    var info = Create(pkg, version, unity, file);
                    var run = Test(info);
                    while (!run.Done) { System.Threading.Thread.Sleep(500); Step(run); }
                    all &= run.result.ok;
                }
                catch (Exception e) { Debug.LogError($"[Sandbox] {spec}: {e.Message}"); all = false; }
            }
            EditorApplication.Exit(all ? 0 : 1);
        }
    }
}
#endif
