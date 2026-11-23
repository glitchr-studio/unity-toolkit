#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace GlitchArt.Studio
{
    /// <summary>Tools > Forge Toolkit > Sandboxes: test one of this project's packages at one version in a fresh
    /// project of its own before installing or uploading it (see <see cref="Sandbox"/>). Tests run one at a time in a
    /// separate, windowless Unity; this editor stays free.</summary>
    public sealed class SandboxWindow : EditorWindow
    {
        [MenuItem("Tools/Forge Toolkit/Sandboxes", false, 30)]
        static void Open() => GetWindow<SandboxWindow>("Sandboxes").Show();

        List<UnityEditor.PackageManager.PackageInfo> packages;
        List<string> versions, unities;
        int pkg, ver, uni;
        string unitypackage = "";
        bool mcp;
        List<Sandbox.Info> sandboxes;
        readonly Queue<Sandbox.Info> queue = new Queue<Sandbox.Info>();
        Sandbox.Run running;
        Vector2 scroll;
        string error;

        void OnEnable()
        {
            Refresh();
            EditorApplication.update += Tick;
        }

        void OnDisable() => EditorApplication.update -= Tick;

        void Refresh()
        {
            packages = Sandbox.Packages();
            unities = Sandbox.UnityVersions();
            pkg = Mathf.Clamp(pkg, 0, Math.Max(0, packages.Count - 1));
            versions = packages.Count > 0 ? Sandbox.Versions(packages[pkg].resolvedPath) : new List<string> { "dev" };
            ver = Mathf.Clamp(ver, 0, versions.Count - 1);
            sandboxes = Sandbox.All();
        }

        void Tick()
        {
            if (running != null)
            {
                Sandbox.Step(running);
                if (running.Done) { running = null; sandboxes = Sandbox.All(); }
                Repaint();
            }
            if (running == null && queue.Count > 0)
            {
                var next = queue.Dequeue();
                try { running = Sandbox.Test(next); }
                catch (Exception e) { error = e.Message; }
                Repaint();
            }
        }

        void OnGUI()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("New sandbox", EditorStyles.boldLabel);
            if (packages.Count == 0)
            {
                EditorGUILayout.HelpBox("This project has no embedded or local package to test.", MessageType.Info);
            }
            else
            {
                int p = EditorGUILayout.Popup("Package", pkg, packages.Select(x => $"{x.displayName} ({x.name} {x.version})").ToArray());
                if (p != pkg) { pkg = p; ver = 0; versions = Sandbox.Versions(packages[pkg].resolvedPath); }
                ver = EditorGUILayout.Popup(new GUIContent("Version", "dev: the working tree as it is now; otherwise a git tag of the package's repository"),
                                            ver, versions.ToArray());
                uni = EditorGUILayout.Popup(new GUIContent("Unity", "The editors installed beside this one"), uni, unities.ToArray());
                using (new EditorGUILayout.HorizontalScope())
                {
                    unitypackage = EditorGUILayout.TextField(new GUIContent(".unitypackage", "Import a built package instead of the source: what a store customer gets"), unitypackage);
                    if (GUILayout.Button("…", EditorStyles.miniButton, GUILayout.Width(24)))
                    {
                        var f = EditorUtility.OpenFilePanel("Built package", "", "unitypackage");
                        if (!string.IsNullOrEmpty(f)) unitypackage = f;
                    }
                }
                mcp = EditorGUILayout.Toggle(new GUIContent("Link Forge MCP", "To drive the sandbox from an assistant (a demo take); not part of what is tested"), mcp);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Create", EditorStyles.miniButton, GUILayout.Width(80))) Create(test: false);
                    if (GUILayout.Button("Create and Test", EditorStyles.miniButton, GUILayout.Width(110))) Create(test: true);
                }
            }

            EditorGUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"Sandboxes ({sandboxes.Count})", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(sandboxes.Count == 0))
                    if (GUILayout.Button(new GUIContent("Test all", "One by one, in this order"), EditorStyles.miniButton, GUILayout.Width(70)))
                        foreach (var s in sandboxes) queue.Enqueue(s);
                if (GUILayout.Button("Reveal", EditorStyles.miniButton, GUILayout.Width(60)))
                {
                    System.IO.Directory.CreateDirectory(Sandbox.Root);
                    EditorUtility.RevealInFinder(Sandbox.Root);
                }
                if (GUILayout.Button("Refresh", EditorStyles.miniButton, GUILayout.Width(60))) Refresh();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                var root = EditorGUILayout.DelayedTextField(new GUIContent("Folder", "Where sandboxes are made"), Sandbox.Root);
                if (root != Sandbox.Root) { Sandbox.Root = root; Refresh(); }
            }
            if (running != null) EditorGUILayout.HelpBox($"{running.info.Name}: {running.step}…  ({queue.Count} waiting)", MessageType.None);
            if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Warning);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var s in sandboxes.ToList())
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(new GUIContent(s.Name, $"{s.package} {s.version} ({s.commit}{s.unitypackage}), Unity {s.unity}\nMCP pin: {s.mcpPin}"),
                                               new GUIContent(s.Tested ? s.last.ToString() : "not tested"));
                    bool busy = running != null && running.info.path == s.path || queue.Any(q => q.path == s.path);
                    using (new EditorGUI.DisabledScope(busy))
                    {
                        if (GUILayout.Button("Test", EditorStyles.miniButton, GUILayout.Width(44))) queue.Enqueue(s);
                        if (GUILayout.Button("Open", EditorStyles.miniButton, GUILayout.Width(44))) Try(() => Sandbox.Open(s));
                        if (GUILayout.Button("Delete", EditorStyles.miniButton, GUILayout.Width(50)) &&
                            EditorUtility.DisplayDialog("Sandboxes", $"Delete {s.Name}?\n\n{s.path}", "Delete", "Cancel"))
                        { Try(() => Sandbox.Delete(s)); sandboxes = Sandbox.All(); GUIUtility.ExitGUI(); }
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }

        void Create(bool test)
        {
            Try(() =>
            {
                var info = Sandbox.Create(packages[pkg], versions[ver], unities[uni],
                                          string.IsNullOrWhiteSpace(unitypackage) ? null : unitypackage.Trim(), mcp);
                sandboxes = Sandbox.All();
                if (test) queue.Enqueue(info);
            });
        }

        void Try(Action a)
        {
            error = null;
            try { a(); }
            catch (Exception e) { error = e.Message; }
        }
    }
}
#endif
