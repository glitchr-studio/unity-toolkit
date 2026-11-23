#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace GlitchArt.Studio
{
    /// <summary>
    /// Tools > Forge Toolkit > Decouple Plugins, as Flash Weaver's Flash Library: a table of the plugins (the project's
    /// packages, and any folder added with "+"), one row each - its version, its state, its features, its namespace -
    /// rows ticked as in Finder (a click ticks that row alone, Shift + click a range, Cmd + click one more or one less),
    /// and the action bar under the table acting on the ticked rows. Under it the row clicked last: its namespace and
    /// each feature with what it gives and its contract (the toolkit classes it replaces by the plugin's own copies).
    /// Columns go, least useful first, when the window is narrow. See <see cref="Decouple"/>.
    /// </summary>
    public sealed class DecoupleWindow : EditorWindow
    {
        [MenuItem("Tools/Forge Toolkit/Decouple Plugins", false, 31)]
        public static void Open()
        {
            var w = GetWindow<DecoupleWindow>("Decouple Plugins");
            w.minSize = new Vector2(260, 200);
            w.Show();
        }

        const float RowH = 22f;

        List<Decouple.Plugin> plugins = new List<Decouple.Plugin>();
        readonly HashSet<string> ticked = new HashSet<string>();      // rows the action bar acts on (by path)
        string active, anchor;                                         // the row clicked last; the start of a Shift range
        readonly Dictionary<string, string> namespaces = new Dictionary<string, string>();
        readonly Dictionary<string, HashSet<string>> chosen = new Dictionary<string, HashSet<string>>();
        readonly Dictionary<string, List<string>> contracts = new Dictionary<string, List<string>>();
        Vector2 tableScroll, detailScroll;
        string message;
        MessageType messageType;
        // (Not kept through a reload of the scripts: Unity gives back empty styles in their place, not null, and
        // they are then never made again: the text loses its size, weight and wrapping.)
        [System.NonSerialized] GUIStyle cell, bold, head, small, contractStyle, contractHead, contractCell;

        void OnEnable() => Refresh();
        void OnFocus() => Refresh();

        void Refresh()
        {
            contracts.Clear();
            try { foreach (var f in Decouple.Features.Keys) contracts[f] = Decouple.Contract(f); } catch (Exception) { }
            try { plugins = Decouple.Installed(); }
            catch (Exception e) { plugins = new List<Decouple.Plugin>(); Say(e.Message, MessageType.Warning); }
            ticked.RemoveWhere(k => plugins.All(p => p.Path != k));
            if (active != null && plugins.All(p => p.Path != active)) active = null;
            Repaint();
        }

        void Say(string text, MessageType type) { message = text; messageType = type; }

        void Styles()
        {
            if (cell != null) return;
            cell = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft };
            bold = new GUIStyle(cell) { fontStyle = FontStyle.Bold };
            head = new GUIStyle(EditorStyles.miniBoldLabel) { clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft };
            small = new GUIStyle(EditorStyles.miniButton) { fixedHeight = 18 };
            contractHead = new GUIStyle(EditorStyles.miniBoldLabel) { clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft };
            contractCell = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft,
                normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.6f, 0.75f, 0.9f) : new Color(0.15f, 0.3f, 0.55f) } };
            contractStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel)
                { normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.6f, 0.75f, 0.9f) : new Color(0.15f, 0.3f, 0.55f) } };
        }

        Decouple.Plugin Find(string path) => plugins.FirstOrDefault(p => p.Path == path);
        static string StateOf(Decouple.Plugin p) => !p.Decoupled ? "not decoupled" : p.Current ? "up to date" : $"from toolkit {p.ToolkitVersion}";
        static Color? StateColor(Decouple.Plugin p) => !p.Decoupled ? (Color?)null : p.Current ? new Color(0.45f, 0.75f, 0.45f) : new Color(0.95f, 0.65f, 0.25f);

        void OnGUI()
        {
            Styles();
            // Top line: what there is, "+" to add a plugin's folder, refresh.
            using (new EditorGUILayout.HorizontalScope())
            {
                int todo = plugins.Count(p => p.Writable && (!p.Decoupled || !p.Current));
                GUILayout.Label(plugins.Count == 0 ? "No plugin" : $"{plugins.Count} plugin(s), {todo} to do", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("+", "Add a package: any plugin's folder (it holds package.json), decoupled without installing it here"), small, GUILayout.Width(24)))
                    AddPackage();
                if (GUILayout.Button(new GUIContent("↻", "Refresh"), small, GUILayout.Width(24))) Refresh();
            }

            Table();
            ActionBar();
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, messageType);
            Detail();
        }

        // ── the table ──────────────────────────────────────────────────────────────────────────────────────────

        void Table()
        {
            float width = position.width - 12f;
            // Columns, least useful dropped first when the window is narrow: namespace, features, version.
            bool showNs = width > 600, showFeatures = width > 440, showVersion = width > 300;
            const float check = 22f, versionW = 52f, stateW = 110f;
            float featuresW = showFeatures ? 200f : 0f, nsW = showNs ? 130f : 0f;
            float nameW = width - check - (showVersion ? versionW : 0) - stateW - featuresW - nsW;

            // The header, its checkbox ticking or unticking every row.
            var h = GUILayoutUtility.GetRect(0, 20, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(h, EditorGUIUtility.isProSkin ? new Color(0f, 0f, 0f, 0.25f) : new Color(0f, 0f, 0f, 0.1f));
            bool all = plugins.Count > 0 && plugins.All(p => ticked.Contains(p.Path));
            bool nowAll = GUI.Toggle(new Rect(h.x + 6, h.y + 3, 14, 14), all, GUIContent.none);
            if (nowAll != all) { ticked.Clear(); if (nowAll) foreach (var p in plugins) ticked.Add(p.Path); }
            float x = h.x + check;
            GUI.Label(new Rect(x, h.y, nameW, h.height), "Plugin", head); x += nameW;
            if (showVersion) { GUI.Label(new Rect(x, h.y, versionW, h.height), "Version", head); x += versionW; }
            GUI.Label(new Rect(x, h.y, stateW, h.height), "State", head); x += stateW;
            if (showFeatures) { GUI.Label(new Rect(x, h.y, featuresW, h.height), "Features", head); x += featuresW; }
            if (showNs) GUI.Label(new Rect(x, h.y, nsW, h.height), "Namespace", head);

            float tableH = Mathf.Clamp(plugins.Count * RowH + 2, RowH * 2, position.height * 0.45f);
            tableScroll = EditorGUILayout.BeginScrollView(tableScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUI.skin.scrollView, GUILayout.Height(tableH));
            if (plugins.Count == 0)
                EditorGUILayout.LabelField("No plugin here yet: + adds a plugin's folder.", EditorStyles.wordWrappedMiniLabel);
            var keys = plugins.Select(p => p.Path).ToList();
            for (int i = 0; i < plugins.Count; i++)
            {
                var p = plugins[i];
                var r = GUILayoutUtility.GetRect(0, RowH, GUILayout.ExpandWidth(true));
                bool isTicked = ticked.Contains(p.Path);
                if (Event.current.type == EventType.Repaint)
                {
                    if (p.Path == active) EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(0.17f, 0.36f, 0.53f, 0.6f) : new Color(0.24f, 0.49f, 0.9f, 0.3f));
                    else if (i % 2 == 1) EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.03f) : new Color(0f, 0f, 0f, 0.04f));
                }
                bool nowTicked = GUI.Toggle(new Rect(r.x + 6, r.y + 4, 14, 14), isTicked, GUIContent.none);
                if (nowTicked != isTicked) { if (nowTicked) { ticked.Add(p.Path); anchor = p.Path; } else ticked.Remove(p.Path); }

                x = r.x + check;
                GUI.Label(new Rect(x, r.y, nameW - 4, r.height), new GUIContent(p.DisplayName, p.Added ? p.Path : p.Name), bold); x += nameW;
                if (showVersion) { GUI.Label(new Rect(x, r.y, versionW - 4, r.height), p.Version, cell); x += versionW; }
                var c = cell.normal.textColor;
                if (StateColor(p) is Color sc) cell.normal.textColor = sc;
                GUI.Label(new Rect(x, r.y, stateW - 4, r.height), new GUIContent(StateOf(p) + (p.Writable ? "" : ", read-only")), cell);
                cell.normal.textColor = c;
                x += stateW;
                if (showFeatures)
                {
                    string feats = string.Join(", ", (p.Features ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(f => Decouple.Descriptions.TryGetValue(f, out var d) ? d.Title : f));
                    GUI.Label(new Rect(x, r.y, featuresW - 4, r.height), new GUIContent(feats.Length > 0 ? feats : "-", feats), cell);
                    x += featuresW;
                }
                if (showNs) GUI.Label(new Rect(x, r.y, nsW - 4, r.height), new GUIContent(string.IsNullOrEmpty(p.Namespace) ? "-" : p.Namespace, p.Namespace), cell);

                // As in Finder: a click ticks that row alone and shows it below, Shift + click ticks a range, Cmd + click
                // ticks or unticks one more.
                var e = Event.current;
                if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition) && e.mousePosition.x > r.x + check)
                {
                    if (e.command || e.control) { if (!ticked.Remove(p.Path)) ticked.Add(p.Path); anchor = p.Path; }
                    else if (e.shift && anchor != null && keys.Contains(anchor))
                    {
                        int a = keys.IndexOf(anchor);
                        for (int k = Mathf.Min(a, i); k <= Mathf.Max(a, i); k++) ticked.Add(keys[k]);
                    }
                    else { ticked.Clear(); ticked.Add(p.Path); anchor = p.Path; }
                    active = p.Path;
                    e.Use();
                    Repaint();
                }
            }
            EditorGUILayout.EndScrollView();
        }

        // ── the action bar: what is done to the ticked rows ─────────────────────────────────────────────────────

        void ActionBar()
        {
            var sel = plugins.Where(p => ticked.Contains(p.Path)).ToList();
            var writable = sel.Where(p => p.Writable).ToList();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label(sel.Count == 0 ? "Tick rows to act on them" : $"{sel.Count} ticked", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(writable.Count == 0))
                {
                    string verb = writable.Count > 0 && writable.All(p => p.Decoupled) ? "Update" : "Decouple";
                    if (GUILayout.Button(new GUIContent(verb, "Copy the features into each ticked plugin and rewire its code to them; nothing of the plugin is removed"), EditorStyles.toolbarButton))
                        Apply(writable);
                    if (GUILayout.Button(new GUIContent("Check", "Say which copies differ from this toolkit, writing nothing"), EditorStyles.toolbarButton))
                        Check(writable);
                }
                var added = sel.Where(p => p.Added).ToList();
                if (added.Count > 0 && GUILayout.Button(new GUIContent("Remove", "Take the ticked added folders off the list (nothing in them is deleted)"), EditorStyles.toolbarButton))
                {
                    foreach (var p in added) { Decouple.Remove(p.Path); ticked.Remove(p.Path); }
                    Refresh();
                    GUIUtility.ExitGUI();
                }
            }
        }

        // ── the row clicked last: namespace, features and their contracts ───────────────────────────────────────

        void Detail()
        {
            var p = active != null ? Find(active) : null;
            if (p == null)
            {
                EditorGUILayout.LabelField("Click a row to see its features and what each replaces. A decoupled plugin carries its own " +
                                           "copies of the toolkit's features, so it ships without the toolkit; where the toolkit is " +
                                           "installed too, it still finds them.", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUI.skin.scrollView);
            EditorGUILayout.LabelField(new GUIContent($"{p.DisplayName}  {p.Version}", p.Name), EditorStyles.boldLabel);
            if (p.Added) EditorGUILayout.LabelField(p.Path, EditorStyles.wordWrappedMiniLabel);
            if (!p.Writable)
            {
                EditorGUILayout.LabelField($"Installed read-only, {StateOf(p)}: its copies are its publisher's.", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.EndScrollView();
                return;
            }
            string key = p.Path;
            if (!namespaces.ContainsKey(key)) namespaces[key] = !string.IsNullOrEmpty(p.Namespace) ? p.Namespace : Decouple.GuessNamespace(p.Path);
            if (!chosen.ContainsKey(key))
                chosen[key] = new HashSet<string>(!string.IsNullOrEmpty(p.Features) ? p.Features.Split(',') : new[] { "welcome", "tutorial", "support" });
            float lw = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Min(80f, position.width * 0.3f);
            namespaces[key] = EditorGUILayout.TextField(new GUIContent("Namespace", "The plugin's editor namespace: its copies are put in it"), namespaces[key]);
            EditorGUIUtility.labelWidth = lw;
            DrawFeatures(chosen[key], namespaces[key]);
            EditorGUILayout.EndScrollView();
        }

        // Each feature: a checkbox with its title, what it gives the plugin, and its contract - the toolkit classes it
        // replaces, each by the plugin's own copy. Unticking one never deletes its copies: they stay and are only no
        // longer kept up to date.
        void DrawFeatures(HashSet<string> set, string ns)
        {
            EditorGUILayout.LabelField(new GUIContent("Features", "What is copied into the plugin. Unticked: its copies are kept, no longer updated."), EditorStyles.boldLabel);
            foreach (var f in Decouple.Features.Keys)
            {
                var (title, about) = Decouple.Descriptions.TryGetValue(f, out var d) ? d : (char.ToUpper(f[0]) + f.Substring(1), "");
                bool on = set.Contains(f);
                bool now = EditorGUILayout.ToggleLeft(new GUIContent(title, about), on, EditorStyles.boldLabel);
                if (now != on) { if (now) set.Add(f); else set.Remove(f); }
                using (new EditorGUI.IndentLevelScope())
                {
                    if (!string.IsNullOrEmpty(about)) EditorGUILayout.LabelField(about, EditorStyles.wordWrappedMiniLabel);
                    if (!contracts.TryGetValue(f, out var classes)) continue;
                    string local = string.IsNullOrWhiteSpace(ns) ? "the plugin's namespace" : ns.Trim();
                    string first = Decouple.Features[f][0], master = Decouple.MasterNamespace;
                    try { master = Decouple.MasterOf(first); } catch (Exception) { }
                    ContractTable(classes, string.IsNullOrWhiteSpace(ns) ? local : Decouple.NamespaceFor(first, local), master);
                }
                GUILayout.Space(4);
            }
        }

        // The contract as a table: each toolkit class on the left, the plugin's own copy that replaces it on the right.
        // Half the width each; a name too long for its cell is cut and shown whole under the pointer.
        void ContractTable(List<string> classes, string ns, string master)
        {
            const float rowH = 18f;
            float indent = EditorGUI.indentLevel * 15f;
            var head = GUILayoutUtility.GetRect(0, rowH, GUILayout.ExpandWidth(true));
            head.xMin += indent;
            float half = head.width * 0.5f;
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(head, EditorGUIUtility.isProSkin ? new Color(0f, 0f, 0f, 0.25f) : new Color(0f, 0f, 0f, 0.1f));
            GUI.Label(new Rect(head.x + 4, head.y, half - 8, rowH), new GUIContent("Forge Toolkit", master), contractHead);
            GUI.Label(new Rect(head.x + half + 4, head.y, half - 8, rowH), new GUIContent("Replaced by", ns), contractHead);
            for (int i = 0; i < classes.Count; i++)
            {
                var r = GUILayoutUtility.GetRect(0, rowH, GUILayout.ExpandWidth(true));
                r.xMin += indent;
                if (Event.current.type == EventType.Repaint && i % 2 == 1)
                    EditorGUI.DrawRect(r, EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.04f) : new Color(0f, 0f, 0f, 0.05f));
                string from = $"{master}.{classes[i]}", to = $"{ns}.{classes[i]}";
                GUI.Label(new Rect(r.x + 4, r.y, half - 8, rowH), new GUIContent(from, from), contractCell);
                GUI.Label(new Rect(r.x + half + 4, r.y, half - 8, rowH), new GUIContent(to, to), contractCell);
            }
        }

        // ── actions ────────────────────────────────────────────────────────────────────────────────────────────

        void AddPackage()
        {
            var folder = EditorUtility.OpenFolderPanel("A plugin's package folder (it holds package.json)", "", "");
            if (string.IsNullOrEmpty(folder)) return;
            if (!Decouple.Add(folder)) { Say("No package.json in " + folder + ": that folder is not a package.", MessageType.Warning); return; }
            Say(null, MessageType.None);
            Refresh();
            var added = plugins.FirstOrDefault(p => p.Added && string.Equals(p.Path, System.IO.Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase));
            if (added != null) { ticked.Clear(); ticked.Add(added.Path); active = anchor = added.Path; }
        }

        /// <summary>Decouples each plugin with its features and namespace (its own, or guessed when new), adding the
        /// features its code uses; then copies and rewires (<see cref="Run"/>).</summary>
        void Apply(List<Decouple.Plugin> list)
        {
            var notes = new List<string>();
            var ready = new List<Decouple.Plugin>();
            foreach (var p in list)
            {
                string key = p.Path;
                var ns = namespaces.TryGetValue(key, out var n) ? n : !string.IsNullOrEmpty(p.Namespace) ? p.Namespace : Decouple.GuessNamespace(p.Path);
                var features = chosen.TryGetValue(key, out var c) ? c
                             : new HashSet<string>(!string.IsNullOrEmpty(p.Features) ? p.Features.Split(',') : new[] { "welcome", "tutorial", "support" });
                if (string.IsNullOrWhiteSpace(ns)) { notes.Add($"{p.DisplayName}: give its editor namespace first (click its row)."); continue; }
                try
                {
                    // What the plugin's code takes from the toolkit is copied too, ticked or not: decoupled means it stands alone.
                    var added = Decouple.NeededFeatures(p.Path).Where(f => !features.Contains(f)).ToList();
                    foreach (var f in added) features.Add(f);
                    if (chosen.ContainsKey(key)) foreach (var f in added) chosen[key].Add(f);
                    if (added.Count > 0) notes.Add($"{p.DisplayName}: {string.Join(", ", added)} added: its code uses {(added.Count == 1 ? "it" : "them")}.");
                    Decouple.Write(p.Path, new Decouple.Config { Namespace = ns.Trim(), Embed = Decouple.Features.Keys.Where(features.Contains).ToList() });
                    ready.Add(p);
                }
                catch (Exception e) { notes.Add($"{p.DisplayName}: {e.Message}"); }
            }
            Run(ready, notes);
        }

        void Check(List<Decouple.Plugin> list)
        {
            var lines = new List<string>();
            foreach (var p in list)
            {
                try
                {
                    var differ = Decouple.Embed(p.Path, check: true);
                    lines.Add(differ.Count == 0 ? $"{p.DisplayName}: its copies are this toolkit's." : $"{p.DisplayName}: {string.Join(", ", differ)} differ.");
                }
                catch (Exception e) { lines.Add($"{p.DisplayName}: {e.Message}"); }
            }
            Say(string.Join("\n", lines), MessageType.Info);
        }

        void Run(List<Decouple.Plugin> list, List<string> lines)
        {
            foreach (var p in list)
            {
                try
                {
                    // The copies first, then the plugin's own code rewired to them (never anything removed).
                    var written = Decouple.Embed(p.Path);
                    var ns = Decouple.Read(p.Path)?.Namespace;
                    var rewired = string.IsNullOrEmpty(ns) ? new Decouple.RewireReport() : Decouple.Rewire(p.Path, ns);
                    string line = written.Count == 0 && rewired.Changed.Count == 0 ? $"{p.DisplayName}: already up to date."
                                : $"{p.DisplayName}: {written.Count} copied file(s) written" +
                                  (rewired.Changed.Count > 0 ? $", {rewired.Changed.Count} of its own rewired to them ({string.Join(", ", rewired.Changed)})" : "") + ".";
                    if (rewired.StillToolkit.Count > 0)
                        line += $" Still using the toolkit for what is not copied: {string.Join(", ", rewired.StillToolkit)}.";
                    lines.Add(line);
                }
                catch (Exception e) { lines.Add($"{p.DisplayName}: {e.Message}"); }
            }
            Say(string.Join("\n", lines), MessageType.Info);
            Debug.Log("[Forge Toolkit] Decouple: " + string.Join(" ", lines));
            AssetDatabase.Refresh();
            Refresh();
        }
    }
}
#endif
