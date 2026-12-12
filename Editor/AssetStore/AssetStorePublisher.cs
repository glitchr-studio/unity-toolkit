// AssetStorePublisher.cs
//
// Uploads a .unitypackage into its Asset Store draft from Unity batch mode (a CI job, after the package's tests), through
// the Asset Store Publishing Tools' own API - com.unity.asset-store-tools 12.0.x, which AssetStoreToolsInstaller adds to
// every project. That API is internal; the tools grant their internals to an assembly named "ab-builder", which this
// folder's asmdef is, so every call below is checked by the compiler. The asmdef compiles only with the tools 12.0.x
// installed: another version may have changed what is used here, and this assembly is then left out rather than broken.
//
//   Unity -batchmode -projectPath <project> -executeMethod AssetStorePublisher.UploadFromCommandLine
//         -unitypackage <file> -packageId <id> -packageVersion <version> [-mode list|upload]
//
//   list    (the default) log in, print what the server holds for the package, upload nothing
//   upload  the same, then upload - only to a package whose status is draft. A draft still named after the last
//           version (or not named) is uploaded to all the same, and the difference said: the draft is renamed on
//           publisher.unity.com after the upload. Submitting for review stays on publisher.unity.com.
//
// (-packageVersion, not -version: Unity takes -version for itself, prints its own and quits.)
//
// No -quit: the calls are awaited on the main thread (the tools build their URLs from main-thread APIs), and the editor
// exits with 0 or 1 once they are done. -packageId, -packageVersion and -mode may come from ASSET_STORE_PACKAGE_ID,
// ASSET_STORE_VERSION and ASSET_STORE_MODE instead; the account only ever from ASSET_STORE_USER and ASSET_STORE_PASSWORD
// (an account without two-step verification: the tools' login has none), never the command line. Without them, list
// skips and upload fails - unless the Asset Store Uploader window logged in on this machine and kept its session, which
// Upload() then reuses, or the editor is signed in to a Unity account (both from a script in an open editor). Every line meant for a CI log starts with "STORE|"; nothing secret is printed (no session id,
// server fields named like a secret masked, the account name masked).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AssetStoreTools;
using AssetStoreTools.Api;
using AssetStoreTools.Api.Models;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

public static class AssetStorePublisher
{
    const double TimeoutSeconds = 3600;
    static double s_Deadline;
    static int s_Exit = -1;
    static string s_User = "";

    public static void UploadFromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        string Arg(string key, string env)
        {
            int i = Array.IndexOf(args, key);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : Env(env);
        }
        string file = Arg("-unitypackage", null), id = Arg("-packageId", "ASSET_STORE_PACKAGE_ID");
        string version = Arg("-packageVersion", "ASSET_STORE_VERSION"), mode = Arg("-mode", "ASSET_STORE_MODE");
        s_Deadline = EditorApplication.timeSinceStartup + TimeoutSeconds;
        EditorApplication.update += Watch;
        Go(file, id, version, mode == "" ? "list" : mode);
    }

    static async void Go(string file, string id, string version, string mode)
    {
        try { s_Exit = await Upload(file, id, version, mode, Env("ASSET_STORE_USER"), Env("ASSET_STORE_PASSWORD")); }
        catch (Exception e) { Say("FAIL " + Clean(e.GetBaseException().Message)); s_Exit = 1; }
    }

    static void Watch()
    {
        if (s_Exit < 0 && EditorApplication.timeSinceStartup < s_Deadline) return;
        if (s_Exit < 0) { Say($"FAIL no answer after {TimeoutSeconds:0} s"); s_Exit = 1; }
        EditorApplication.update -= Watch;
        EditorApplication.Exit(s_Exit);
    }

    /// <summary>Shows what the Asset Store holds for package <paramref name="packageId"/> and, when
    /// <paramref name="upload"/> is set, uploads <paramref name="file"/> into its draft (refused unless the draft is
    /// version <paramref name="version"/>). Returns 0 or 1, the reason in "STORE|" lines of the log.</summary>
    public static Task<int> Upload(string file, string packageId, string version, bool upload, string user, string password) =>
        Upload(file, packageId ?? "", version ?? "", upload ? "upload" : "list", user, password);

    static async Task<int> Upload(string file, string id, string version, string mode, string user, string pass)
    {
        s_User = user ?? "";
        if (mode != "list" && mode != "upload") return Fail($"the mode is '{mode}': list or upload");
        bool upload = mode == "upload";
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) return Fail($"no .unitypackage at '{file}' (-unitypackage)");
        Say($"{mode}: {Path.GetFileName(file)}, package {(id == "" ? "?" : id)}, version {(version == "" ? "?" : version)}");
        // Without an account, the session the Asset Store Uploader window keeps after its login (in an open editor).
        // Or, failing that, the Unity account the editor is signed in to (the Uploader's "Log in with Unity").
        bool noAccount = s_User == "" || string.IsNullOrEmpty(pass);
        string session = noAccount ? EditorPrefs.GetString(Constants.Cache.SessionTokenKey, "") : "";
        string cloud = noAccount && session == "" && !Application.isBatchMode && CloudProjectSettings.userName != "anonymous"
            ? CloudProjectSettings.accessToken ?? "" : "";
        if (noAccount && session == "" && cloud == "")
        {
            if (!upload) { Say("SKIP no ASSET_STORE_USER / ASSET_STORE_PASSWORD and no Uploader session: nothing asked of the Asset Store"); return 0; }
            return Fail("upload asked, but ASSET_STORE_USER / ASSET_STORE_PASSWORD are not set and the Uploader has no session");
        }
        if (string.IsNullOrEmpty(id)) return Fail("no package id (-packageId or ASSET_STORE_PACKAGE_ID: the package's id on publisher.unity.com)");
        if (string.IsNullOrEmpty(version)) return Fail("no version to check the draft against (-packageVersion or ASSET_STORE_VERSION)");

        var client = new AssetStoreClient();
        var api = new AssetStoreApi(client);
        var auth = await api.Authenticate(session != "" ? new SessionAuthentication(session)
                                        : cloud != "" ? new CloudTokenAuthentication(cloud)
                                        : (IAuthenticationType)new CredentialsAuthentication(s_User, pass));
        if (!auth.Success) return Fail("login refused: " + Clean(auth.Exception?.Message));
        Say("logged in" + (auth.User.IsPublisher ? ", a publisher account" : ""));
        if (!auth.User.IsPublisher) return Fail("the account is not a publisher account");

        try
        {
            var packages = await api.GetPackages();
            if (!packages.Success) return Fail("package list: " + Clean(packages.Exception?.Message));
            var p = packages.Packages.FirstOrDefault(x => x.PackageId == id);
            if (p == null)
                return Fail($"no package {id} among the account's {packages.Packages.Count}: " +
                            string.Join(", ", packages.Packages.Select(x => $"{x.PackageId} '{x.Name}' ({x.Status})")));
            Say($"package {p.PackageId} '{p.Name}': status {p.Status}, version id {p.VersionId}, category {p.Category}, " +
                $"root path '{p.RootPath}', modified {p.Modified}, size {p.Size}");

            // The tools' Package model has no version name: read it from the raw entries, and show both, masked.
            var metadata = Find(await Raw(client, Constants.Api.GetPackagesUrl), id);
            var management = Find(await Raw(client, Constants.Api.GetPackagesAdditionalDataUrl), id);
            Say("metadata entry: " + Redact(metadata));
            Say("management entry: " + Redact(management));
            var (draftVersion, from) = VersionName(management, p.VersionId, metadata);
            Say(draftVersion == null ? "draft version name: not found in either entry"
                                     : $"draft version name: '{draftVersion}' (from {from})");

            var uploaded = await api.GetPackageUploadedVersions(p);
            if (uploaded.Success)
                Say("Unity versions already uploaded to it: " + (uploaded.UnityVersions.Count == 0 ? "none" : string.Join(", ", uploaded.UnityVersions)));

            var problems = new List<string>();
            if (!string.Equals(p.Status, "draft", StringComparison.OrdinalIgnoreCase))
                problems.Add($"its status is '{p.Status}', not draft (create the new version's draft on publisher.unity.com)");
            if (draftVersion == null) Say("NOTE the server's data carries no version name");
            // A draft named after the last version is uploaded to all the same: the publisher renames it once the
            // package is there (Marco, 2026-11-18). The difference is said, not refused.
            else if (draftVersion != version) Say($"NOTE the draft is named '{draftVersion}', the package is '{version}': rename the draft after the upload");

            if (!upload)
            {
                Say(problems.Count == 0 ? $"MATCH: an upload would go to this draft ({version})" : "WOULD NOT UPLOAD: " + string.Join("; ", problems));
                return 0;
            }
            if (problems.Count > 0) return Fail("no upload: " + string.Join("; ", problems));

            // Exactly what the tools' "Pre-exported .unitypackage" workflow sends (UnityPackageWorkflow): no root guid or
            // path, the file's path as project path.
            var uploader = new UnityPackageUploader(new UnityPackageUploadSettings
            {
                VersionId = p.VersionId, UnityPackagePath = file, RootGuid = string.Empty, RootPath = string.Empty, ProjectPath = file,
            });
            Say($"uploading {Path.GetFileName(file)} ({new FileInfo(file).Length / 1024} KB) to version id {p.VersionId}, as a pre-exported .unitypackage");
            int step = -1;
            var progress = new Progress<float>(f => { int s = (int)(f / 25); if (s > step) { step = s; Say($"  {Math.Min(100, s * 25)}%"); } });
            var result = await api.UploadPackage(uploader, progress);
            if (!result.Success) return Fail("upload: " + Clean(result.Exception?.Message));
            Say("UPLOADED: " + result.Status + (result.Status == UploadStatus.ResponseTimeout
                ? " - every byte was sent but the server did not answer within 10 s; check the draft on publisher.unity.com" : ""));
            Say("Submit for review stays on publisher.unity.com");
            return 0;
        }
        finally { api.Deauthenticate(); }
    }

    static async Task<JToken> Raw(AssetStoreClient client, string url)
    {
        var response = await client.Get(ApiUtility.CreateUri(url, true));
        response.EnsureSuccessStatusCode();
        return JToken.Parse(await response.Content.ReadAsStringAsync());
    }

    // The package's entry: keyed by its id (metadata) or an object whose id / package_id is it (management).
    static JToken Find(JToken node, string id)
    {
        if (node is JObject o)
        {
            if (o.TryGetValue(id, out var keyed) && keyed is JObject) return keyed;
            foreach (var k in new[] { "id", "package_id" })
                if (o.TryGetValue(k, out var v) && v.Type != JTokenType.Object && v.ToString() == id && (o.ContainsKey("versions") || o.ContainsKey("name"))) return o;
            foreach (var prop in o.Properties()) { var hit = Find(prop.Value, id); if (hit != null) return hit; }
        }
        else if (node is JArray a)
            foreach (var item in a) { var hit = Find(item, id); if (hit != null) return hit; }
        return null;
    }

    // The draft's version name: the management entry's version with the draft's id first, then the metadata entry.
    static (string, string) VersionName(JToken management, string versionId, JToken metadata)
    {
        var version = (management?["versions"] as JArray)?.FirstOrDefault(v => v["id"]?.ToString() == versionId);
        foreach (var (node, where) in new[] { (version, "management versions[id " + versionId + "]"), (metadata, "metadata") })
        {
            if (!(node is JObject o)) continue;
            foreach (var key in new[] { "version_name", "versionName", "version" })
                if (o[key]?.Type == JTokenType.String) return (o[key].ToString(), where + "." + key);
            if (node == version && o["name"]?.Type == JTokenType.String && Regex.IsMatch(o["name"].ToString(), @"^\d+\.\d+"))
                return (o["name"].ToString(), where + ".name");
        }
        return (null, null);
    }

    static readonly Regex Secretish = new Regex("session|token|hash|pass|secret|mail|key|auth", RegexOptions.IgnoreCase);

    static string Redact(JToken node) => node == null ? "(none)" : Clean(Masked(node).ToString(Newtonsoft.Json.Formatting.None));

    // A field named like a secret is hidden whole, object or not; long strings are cut.
    static JToken Masked(JToken node)
    {
        switch (node)
        {
            case JObject o:
                return new JObject(o.Properties().Select(p => new JProperty(p.Name, Secretish.IsMatch(p.Name) ? "[hidden]" : Masked(p.Value))));
            case JArray a:
                return new JArray(a.Select(Masked));
            default:
                return node.Type == JTokenType.String && node.ToString().Length > 160 ? node.ToString().Substring(0, 160) + "…" : node.DeepClone();
        }
    }

    // Anything token-like (24+ id characters) and the account name go out masked.
    static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "(no detail)";
        if (s_User != "") s = s.Replace(s_User, "[user]");
        return Regex.Replace(s, @"[A-Za-z0-9_\-]{24,}", "[hidden]");
    }

    static int Fail(string why) { Say("FAIL " + why); return 1; }
    static void Say(string s) => Debug.Log("STORE| " + s);
    static string Env(string name) => name != null && Environment.GetEnvironmentVariable(name) is string v ? v : "";
}
