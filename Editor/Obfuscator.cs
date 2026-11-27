// Obfuscator.cs
//
// Light IP protection for compiled assemblies with Obfuscar, with settings proven on a shipped Asset Store package: private and
// internal types, methods, properties and events are renamed; kept are the public API (Unity binds components by
// namespace + class name, other code calls it), every field name (serialized data keeps loading across releases) and
// every method Unity may call by name (On*, Awake, Start, Update...: renamed, editor windows opened blank) and the
// names of enum types (see below). Strings
// are not hidden: Obfuscar's decryptor referenced the tool's own runtime and Unity refused the DLL.
//
//   Tools > Forge Toolkit > Obfuscate Assembly...   pick a .dll; the obfuscated copy and its rename map
//                                                       (Mapping.txt: reads obfuscated stack traces, never ship it)
//                                                       go to <project>/Obfuscated/.
//   Obfuscator.Run(dlls, outDir)                        the same from a build or export script; false (and the
//                                                       reason in the Console) when it fails.
//
// Obfuscar is fetched once from nuget.org into Library/Obfuscar (version pinned and SHA-256 checked: it is run) and
// runs on the editor's own mono. References resolve against Unity's assemblies and the project's compiled ones.

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class Obfuscator
{
    const string ObfuscarVersion = "2.2.50";
    const string ObfuscarSha256 = "8790e1e36d613613311ec512129a6701c63576428692f20a95988a351fdc3187";
    static string ObfuscarExe => Path.GetFullPath("Library/Obfuscar/Obfuscar.Console.exe");

    // Methods the engine and the editor call BY NAME: renamed, they would silently stop being called. A few internal
    // helpers keeping their names is the price.
    static readonly string[] MessagePatterns = { @"^On[A-Z]\w*$", @"^(Awake|Start|Update|LateUpdate|FixedUpdate|Reset|CreateGUI|ShowButton|OnGUI)$" };

    [MenuItem("Tools/Forge Toolkit/Obfuscate Assembly...", false, 40)]
    static void ObfuscateMenu()
    {
        string dll = EditorUtility.OpenFilePanel("Obfuscate Assembly", "Library/ScriptAssemblies", "dll");
        if (string.IsNullOrEmpty(dll)) return;
        string outDir = Path.GetFullPath("Obfuscated");
        if (Run(new[] { dll }, outDir)) EditorUtility.RevealInFinder(Path.Combine(outDir, Path.GetFileName(dll)));
    }

    /// <summary>Obfuscates <paramref name="dlls"/> (left untouched) into <paramref name="outDir"/>, with Obfuscar's
    /// Mapping.txt beside them. <paramref name="searchPaths"/> adds folders where their references are found (a
    /// package's plugins, say) to Unity's assemblies and the project's compiled ones.</summary>
    public static bool Run(string[] dlls, string outDir, string[] searchPaths = null)
    {
        if (!EnsureObfuscar()) return false;
        string mono = Path.Combine(ScriptingRoot, "MonoBleedingEdge/bin/mono");
        if (!File.Exists(mono)) { Debug.LogError("[Obfuscator] Unity's mono not found at " + mono); return false; }

        string work = Path.Combine(Path.GetTempPath(), "obfuscator_" + Guid.NewGuid().ToString("N"));
        string inDir = Path.Combine(work, "in"), obfDir = Path.Combine(work, "out");
        Directory.CreateDirectory(inDir);
        try
        {
            foreach (string dll in dlls) File.Copy(dll, Path.Combine(inDir, Path.GetFileName(dll)));

            var cfg = new StringBuilder();
            cfg.AppendLine("<?xml version='1.0'?>");
            cfg.AppendLine("<Obfuscator>");
            cfg.AppendLine($"  <Var name=\"InPath\" value=\"{inDir}\" />");
            cfg.AppendLine($"  <Var name=\"OutPath\" value=\"{obfDir}\" />");
            cfg.AppendLine("  <Var name=\"KeepPublicApi\" value=\"true\" />");
            cfg.AppendLine("  <Var name=\"HidePrivateApi\" value=\"true\" />");
            cfg.AppendLine("  <Var name=\"RenameFields\" value=\"false\" />");
            cfg.AppendLine("  <Var name=\"RenameProperties\" value=\"true\" />");
            cfg.AppendLine("  <Var name=\"RenameEvents\" value=\"true\" />");
            cfg.AppendLine("  <Var name=\"ReuseNames\" value=\"true\" />");
            cfg.AppendLine("  <Var name=\"HideStrings\" value=\"false\" />");
            cfg.AppendLine("  <Var name=\"OptimizeMethods\" value=\"true\" />");
            cfg.AppendLine("  <Var name=\"SuppressIldasm\" value=\"false\" />");
            cfg.AppendLine("  <Var name=\"RegenerateDebugInfo\" value=\"false\" />");
            foreach (string dir in SearchPaths().Concat(searchPaths ?? new string[0]).Where(Directory.Exists).Distinct())
                cfg.AppendLine($"  <AssemblySearchPath path=\"{dir}\" />");
            foreach (string dll in dlls)
            {
                cfg.AppendLine($"  <Module file=\"$(InPath)/{Path.GetFileName(dll)}\">");
                foreach (string rx in MessagePatterns) cfg.AppendLine($"    <SkipMethod type=\"*\" rx=\"{rx}\" />");
                // Enum types keep their names (their values do anyway, as fields): one used as a parameter's default
                // value in another assembly of the same run (friend assemblies) is looked up by name when that
                // assembly is saved, in the copy on disk, and a renamed one stopped the run ("Failed to resolve").
                foreach (string name in EnumTypes(dll)) cfg.AppendLine($"    <SkipType name=\"{name}\" />");
                cfg.AppendLine("  </Module>");
            }
            cfg.AppendLine("</Obfuscator>");
            string cfgPath = Path.Combine(work, "obfuscar.xml");
            File.WriteAllText(cfgPath, cfg.ToString());

            var psi = new System.Diagnostics.ProcessStartInfo(mono, $"\"{ObfuscarExe}\" \"{cfgPath}\"")
                { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd(), stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0 || dlls.Any(d => !File.Exists(Path.Combine(obfDir, Path.GetFileName(d)))))
                {
                    Debug.LogError($"[Obfuscator] Obfuscar failed (exit {p.ExitCode}).\n{stdout}\n{stderr}");
                    return false;
                }
            }

            Directory.CreateDirectory(outDir);
            foreach (string dll in dlls)
                File.Copy(Path.Combine(obfDir, Path.GetFileName(dll)), Path.Combine(outDir, Path.GetFileName(dll)), true);
            string map = Path.Combine(obfDir, "Mapping.txt");
            if (File.Exists(map)) File.Copy(map, Path.Combine(outDir, "Mapping.txt"), true);
            Debug.Log($"[Obfuscator] {dlls.Length} assembly(ies) obfuscated into {outDir} (rename map: Mapping.txt, never ship it).");
            return true;
        }
        catch (Exception e) { Debug.LogError("[Obfuscator] " + e.Message); return false; }
        finally { try { Directory.Delete(work, true); } catch { } }
    }

    // The enum types of an assembly this editor has loaded (the project's compiled ones are), named as Obfuscar
    // names them ('/' before a nested type); none for a DLL from elsewhere.
    static string[] EnumTypes(string dll)
    {
        string name = Path.GetFileNameWithoutExtension(dll);
        var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == name);
        if (assembly == null) return new string[0];
        Type[] types;
        try { types = assembly.GetTypes(); }
        catch (System.Reflection.ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        return types.Where(t => t.IsEnum).Select(t => t.FullName.Replace('+', '/')).ToArray();
    }

    // Unity's managed assemblies, the project's compiled ones and mono's class libraries for this editor.
    static string[] SearchPaths()
    {
        string root = ScriptingRoot, monoLib = Path.Combine(root, "MonoBleedingEdge/lib/mono");
        return new[] { Path.Combine(root, "Managed"), Path.Combine(root, "Managed/UnityEngine"), Path.GetFullPath("Library/ScriptAssemblies") }
            .Concat(Directory.Exists(monoLib)
                ? Directory.GetDirectories(monoLib).Where(d => Path.GetFileName(d).StartsWith("unityjit"))
                    .SelectMany(d => new[] { d, Path.Combine(d, "Facades") })
                : Enumerable.Empty<string>())
            .Where(Directory.Exists).Distinct().ToArray();
    }

    // Where the editor keeps Managed/ and MonoBleedingEdge/: under Contents/Resources/Scripting from Unity 6000.5,
    // directly in Contents/ before.
    static string ScriptingRoot
    {
        get
        {
            string contents = EditorApplication.applicationContentsPath;
            foreach (string root in new[] { Path.Combine(contents, "Resources/Scripting"), contents })
                if (Directory.Exists(Path.Combine(root, "MonoBleedingEdge/bin")) && Directory.Exists(Path.Combine(root, "Managed")))
                    return root;
            return contents;
        }
    }

    static bool EnsureObfuscar()
    {
        if (File.Exists(ObfuscarExe)) return true;
        string tmp = Path.Combine(Path.GetTempPath(), "obfuscar_" + Guid.NewGuid().ToString("N") + ".nupkg");
        try
        {
            Debug.Log($"[Obfuscator] Fetching Obfuscar {ObfuscarVersion} from nuget.org (once per project, ~2 MB)...");
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            using (var wc = new System.Net.WebClient())
                wc.DownloadFile($"https://www.nuget.org/api/v2/package/Obfuscar/{ObfuscarVersion}", tmp);
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(tmp))
            {
                string hash = string.Concat(sha.ComputeHash(fs).Select(b => b.ToString("x2")));
                if (hash != ObfuscarSha256)
                {
                    Debug.LogError($"[Obfuscator] Obfuscar download hash mismatch (got {hash}): not run.");
                    return false;
                }
            }
            string dir = Path.GetDirectoryName(ObfuscarExe);
            Directory.CreateDirectory(dir);
            using (var zip = System.IO.Compression.ZipFile.OpenRead(tmp))
                foreach (var e in zip.Entries)
                    if (e.FullName.StartsWith("tools/") && e.Name.Length > 0)
                        using (var from = e.Open())
                        using (var to = File.Create(Path.Combine(dir, e.Name)))
                            from.CopyTo(to);
            return File.Exists(ObfuscarExe);
        }
        catch (Exception e)
        {
            Debug.LogError($"[Obfuscator] Could not fetch Obfuscar ({e.Message}): check the network, or extract the " +
                           "NuGet package's tools/ folder into Library/Obfuscar.");
            return false;
        }
        finally { try { File.Delete(tmp); } catch { } }
    }
}
