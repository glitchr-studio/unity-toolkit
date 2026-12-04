using System;
using System.Collections.Generic;
using UnityEngine;

namespace Forge.Toolkit
{
    /// <summary>
    /// A tutorial of the editor as written in its file, <c>Name.tour.json</c>, anywhere in a package or under Assets
    /// (read by <see cref="EditorTours"/>, shown by Tools > Forge Toolkit > Tutorials):
    /// <code>
    /// { "id": "my-plugin.first-steps", "title": "First steps", "summary": "What it gets the reader to.",
    ///   "steps": [ { "title": "Open the Console", "text": "Errors are written there.",
    ///                "window": "Console", "highlight": "Clear", "menu": "Window/General/Console", "until": "window" } ] }
    /// </code>
    /// The in-game tours are <see cref="TourFile"/>'s; this one is the editor's own.
    /// </summary>
    [Serializable]
    public class EditorTourFile
    {
        /// <summary>Its name for whoever starts it from outside (<see cref="EditorTourRequest"/>); the file's name
        /// without ".tour.json" when none is written.</summary>
        public string id;
        public string title, summary;
        public EditorTourStep[] steps = Array.Empty<EditorTourStep>();
    }

    /// <summary>
    /// One step: its name and what it says; the editor window it is about, by its tab's title (<see cref="window"/>),
    /// and the control lit in it, by its text or its identifier (<see cref="highlight"/>); a menu entry the step
    /// offers to open for the reader (<see cref="menu"/>: the menu bar's own entries cannot be lit); and when it is
    /// over (<see cref="until"/>): "next", the reader's Next (the default), or "window", by itself once a window of
    /// that title is open.
    /// </summary>
    [Serializable]
    public class EditorTourStep
    {
        public string title, text, window, highlight, menu, until;

        /// <summary>Over by itself once its window is open.</summary>
        public bool WaitsForWindow => until == EditorTours.UntilWindow;
    }

    /// <summary>Reading a tour's file, and what is wrong with it.</summary>
    public static class EditorTours
    {
        public const string Extension = ".tour.json", UntilNext = "next", UntilWindow = "window";

        /// <summary>
        /// The tour of that text, null with <paramref name="error"/> when it is not one: not JSON, no step, a step
        /// with neither name nor text, an "until" that is not known, or "window" asked of a step that names none.
        /// <paramref name="name"/>, the file's, gives the id (and the title) a file leaves out.
        /// </summary>
        public static EditorTourFile Parse(string json, string name, out string error)
        {
            error = null;
            EditorTourFile file;
            try { file = JsonUtility.FromJson<EditorTourFile>(json); }
            catch (Exception e) { error = "not JSON: " + e.Message; return null; }
            if (file == null) { error = "empty"; return null; }
            file.steps ??= Array.Empty<EditorTourStep>();
            if (file.steps.Length == 0) { error = "no step"; return null; }
            string fallback = IdOf(name);
            if (string.IsNullOrWhiteSpace(file.id)) file.id = fallback;
            if (string.IsNullOrWhiteSpace(file.title)) file.title = fallback;
            if (string.IsNullOrWhiteSpace(file.id)) { error = "no id"; return null; }
            for (int i = 0; i < file.steps.Length; i++)
            {
                var s = file.steps[i];
                if (s == null || (string.IsNullOrWhiteSpace(s.title) && string.IsNullOrWhiteSpace(s.text))) { error = $"step {i + 1} has neither title nor text"; return null; }
                if (string.IsNullOrEmpty(s.until)) s.until = UntilNext;
                if (s.until != UntilNext && s.until != UntilWindow) { error = $"step {i + 1}: until is \"{s.until}\", neither \"next\" nor \"window\""; return null; }
                if (s.WaitsForWindow && string.IsNullOrWhiteSpace(s.window)) { error = $"step {i + 1} waits for a window and names none"; return null; }
            }
            return file;
        }

        /// <summary>"Packages/x/Tours/First Steps.tour.json" gives "First Steps".</summary>
        public static string IdOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string name = path.Substring(path.LastIndexOfAny(new[] { '/', '\\' }) + 1);
            return name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - Extension.Length) : name;
        }

        /// <summary>The tour of that id among those, null when none has it (the case of the letters aside).</summary>
        public static EditorTourFile Find(IEnumerable<EditorTourFile> tours, string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return null;
            foreach (var t in tours) if (t != null && string.Equals(t.id, id.Trim(), StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }
    }

    /// <summary>A tour being followed: the step the reader is at, forward, back, and over after the last one.</summary>
    public sealed class EditorTourRun
    {
        public readonly EditorTourFile Tour;
        public int Index { get; private set; }

        public EditorTourRun(EditorTourFile tour, int index = 0)
        {
            Tour = tour ?? throw new ArgumentNullException(nameof(tour));
            Index = Mathf.Clamp(index, 0, Count);
        }

        public int Count => Tour.steps.Length;
        /// <summary>Past the last step.</summary>
        public bool Over => Index >= Count;
        public EditorTourStep Step => Over ? null : Tour.steps[Index];
        public bool First => Index == 0;
        public bool Last => Index == Count - 1;
        /// <summary>"2 of 5"; "done" once over.</summary>
        public string Progress => Over ? "done" : $"{Index + 1} of {Count}";

        /// <summary>To the next step; over after the last. False when already over.</summary>
        public bool Next()
        {
            if (Over) return false;
            Index++;
            return true;
        }

        /// <summary>To the step before; from over, to the last. False on the first.</summary>
        public bool Back()
        {
            if (Index == 0) return false;
            Index--;
            return true;
        }

        /// <summary>
        /// A step that waits for its window goes on by itself once <paramref name="windowOpen"/> says a window of
        /// that title is open. True when the step changed.
        /// </summary>
        public bool Advance(Func<string, bool> windowOpen)
        {
            var s = Step;
            if (s == null || !s.WaitsForWindow || windowOpen == null) return false;
            bool open;
            try { open = windowOpen(s.window); } catch (Exception) { open = false; }
            return open && Next();
        }
    }
}
