using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Forge.Toolkit
{
    /// <summary>
    /// The tour being followed in this editor: which one and at which step (kept through a reload of the scripts),
    /// its window brought forward and its control lit with Unity's own highlight (<see cref="Highlighter"/>), a step
    /// that waits for a window gone past once that window is open, and a tour asked for from outside
    /// (<see cref="EditorTourRequest"/>) started when the editor loads or gets the focus back.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorTourGuide
    {
        const string IdKey = "ForgeToolkit.EditorTour.Id", IndexKey = "ForgeToolkit.EditorTour.Index";
        /// <summary>How long a control is looked for before the step says it was not found, in seconds.</summary>
        public const double LooksFor = 1.5;

        public static EditorTourRun Run { get; private set; }
        /// <summary>What the step could not show (its window not open, its control not found); null when all is well.</summary>
        public static string Note { get; private set; }
        /// <summary>What the Tutorials window says when it has no tour to show (an unknown tour asked for).</summary>
        public static string Message { get; private set; }
        /// <summary>The step, the note or the message changed.</summary>
        public static event Action Changed;

        static List<EditorTourFile> tours;
        static readonly List<string> problems = new List<string>();
        static double shownAt, polled;
        static bool lit;

        static EditorTourGuide()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.update += Poll;
            EditorApplication.focusChanged += focused => { if (focused) Asked(); };
            EditorApplication.projectChanged += () => tours = null;
            EditorApplication.delayCall += () => { Resume(); Asked(); };
        }

        /// <summary>The project's folder (above Assets).</summary>
        public static string Project => Path.GetDirectoryName(Application.dataPath);

        /// <summary>Every tour of the project and its packages (the *.tour.json files), by title.</summary>
        public static IReadOnlyList<EditorTourFile> Tours
        {
            get
            {
                if (tours != null) return tours;
                tours = new List<EditorTourFile>();
                problems.Clear();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string guid in AssetDatabase.FindAssets("tour t:TextAsset", new[] { "Assets", "Packages" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(EditorTours.Extension, StringComparison.OrdinalIgnoreCase)) continue;
                    var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                    if (asset == null) continue;
                    var tour = EditorTours.Parse(asset.text, path, out string error);
                    if (tour == null) problems.Add($"{path}: {error}");
                    else if (!seen.Add(tour.id)) problems.Add($"{path}: another tour already has the id \"{tour.id}\"");
                    else tours.Add(tour);
                }
                tours.Sort((a, b) => string.Compare(a.title, b.title, StringComparison.OrdinalIgnoreCase));
                return tours;
            }
        }

        /// <summary>The tour files that could not be read, each with why.</summary>
        public static IReadOnlyList<string> Problems { get { _ = Tours; return problems; } }

        /// <summary>Looks for the tours again (a file added or changed).</summary>
        public static void Refresh() { tours = null; Changed?.Invoke(); }

        public static void Start(EditorTourFile tour)
        {
            if (tour == null) return;
            Run = new EditorTourRun(tour);
            Message = null;
            Show();
        }

        /// <summary>Starts the tour of that id; false, with a message for the Tutorials window, when there is none.</summary>
        public static bool Start(string id)
        {
            var tour = EditorTours.Find(Tours, id);
            if (tour == null)
            {
                Message = string.IsNullOrWhiteSpace(id) ? "A tutorial was asked for, without its name." : $"No tutorial named \"{id}\" in this project. It may come with a package that is not installed here.";
                Changed?.Invoke();
                return false;
            }
            Start(tour);
            return true;
        }

        public static void Next() { if (Run != null && Run.Next()) Show(); }
        public static void Back() { if (Run != null && Run.Back()) Show(); }

        public static void Stop()
        {
            Run = null;
            Note = null;
            Unlight();
            SessionState.EraseString(IdKey);
            Changed?.Invoke();
        }

        /// <summary>Opens the step's menu entry for the reader; false when the editor has no such entry.</summary>
        public static bool OpenMenu()
        {
            string menu = Run?.Step?.menu;
            if (string.IsNullOrWhiteSpace(menu)) return false;
            bool opened;
            try { opened = EditorApplication.ExecuteMenuItem(menu); } catch (Exception) { opened = false; }
            if (!opened) { Note = $"The editor has no menu entry \"{menu.Replace("/", " > ")}\"."; Changed?.Invoke(); }
            else Show();
            return opened;
        }

        /// <summary>An editor window of that tab title, null when none is open.</summary>
        public static EditorWindow Window(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return null;
            foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
                if (w != null && w.titleContent != null && string.Equals(w.titleContent.text, title.Trim(), StringComparison.OrdinalIgnoreCase)) return w;
            return null;
        }

        // The step as it opens: kept for a reload, its window in front, its control looked for from now on.
        static void Show()
        {
            Unlight();
            Note = null;
            if (Run == null) { Changed?.Invoke(); return; }
            SessionState.SetString(IdKey, Run.Tour.id);
            SessionState.SetInt(IndexKey, Run.Index);
            var step = Run.Step;
            if (step != null && !string.IsNullOrWhiteSpace(step.window))
            {
                var window = Window(step.window);
                if (window == null) { if (!step.WaitsForWindow) Note = $"The {step.window} window is not open." + (string.IsNullOrWhiteSpace(step.menu) ? "" : " \"Open it for me\" opens it."); }
                else { try { window.Show(); window.Focus(); } catch (Exception) { /* a window being closed */ } }
            }
            shownAt = EditorApplication.timeSinceStartup;
            Changed?.Invoke();
        }

        static void Unlight()
        {
            if (!lit) return;
            lit = false;
            try { Highlighter.Stop(); } catch (Exception) { /* nothing was lit */ }
        }

        // Ten times a second: a step that waits for its window, and a control not lit yet.
        static void Poll()
        {
            if (Run == null) return;
            double now = EditorApplication.timeSinceStartup;
            if (now - polled < 0.1) return;
            polled = now;
            if (Run.Advance(title => Window(title) != null)) { Show(); return; }
            var step = Run.Step;
            if (step == null || lit || string.IsNullOrWhiteSpace(step.window) || string.IsNullOrWhiteSpace(step.highlight)) return;
            if (Window(step.window) == null) return;
            bool found;
            try { found = Highlighter.Highlight(step.window.Trim(), step.highlight.Trim(), HighlightSearchMode.Auto); } catch (Exception) { found = false; }
            if (found) { lit = true; if (Note != null) { Note = null; Changed?.Invoke(); } }
            else if (Note == null && now - shownAt > LooksFor) { Note = $"\"{step.highlight}\" was not found in the {step.window} window: it may be scrolled out of sight, or folded."; Changed?.Invoke(); }
        }

        // After a reload of the scripts: the tour goes on where it was.
        static void Resume()
        {
            string id = SessionState.GetString(IdKey, "");
            if (Run != null || id.Length == 0) return;
            var tour = EditorTours.Find(Tours, id);
            if (tour == null) { SessionState.EraseString(IdKey); return; }
            Run = new EditorTourRun(tour, SessionState.GetInt(IndexKey, 0));
            Show();
        }

        /// <summary>A tour asked for from outside (<see cref="EditorTourRequest"/>): started, its file deleted. True when one was asked.</summary>
        public static bool Asked()
        {
            string id = EditorTourRequest.Take(Project);
            if (id == null) return false;
            Refresh();
            Start(id);
            if (!Application.isBatchMode) EditorTourWindow.Open();
            return true;
        }
    }
}
