#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace GlitchArt.Studio
{
    /// <summary>
    /// A step of a plugin's tutorial: its name, what to do in a sentence or two, and optionally how the page knows it
    /// is done (<see cref="Done"/>: read from the project, so the step ticks itself when the user does it, by the
    /// button or by hand) and a button that does it or opens where it is done. A step without <see cref="Done"/> is
    /// ticked by the user ("Done").
    /// </summary>
    public sealed class TutorialStep
    {
        public readonly string Title, About, ActionLabel;
        public readonly Func<bool> Done;
        public readonly Action Action;
        public TutorialStep(string title, string about, Func<bool> done = null, string actionLabel = null, Action action = null)
        {
            Title = title; About = about; Done = done; ActionLabel = actionLabel; Action = action;
        }
        /// <summary>A step whose button runs a menu item.</summary>
        public TutorialStep(string title, string about, Func<bool> done, string actionLabel, string menuPath)
            : this(title, about, done, actionLabel, () => EditorApplication.ExecuteMenuItem(menuPath)) { }
    }

    /// <summary>
    /// The contract of a Forge plugin's tutorial, beside its Welcome page (<see cref="WelcomeWindow"/>), so that
    /// every plugin teaches its first run the same way: numbered steps one under another, each ticked when done, the
    /// one to do now open with its text and its button, the ones after it greyed, and a line at the bottom saying
    /// what to do next. A plugin derives one class and gives only its steps:
    /// <code>
    /// public sealed class MyTutorial : TutorialWindow
    /// {
    ///     protected override string PackageName => "io.glitchr.myplugin";
    ///     protected override IEnumerable&lt;TutorialStep&gt; Steps => new[]
    ///     {
    ///         new TutorialStep("Import a file", "Drop a file on the Import window.", () => MyImport.Any, "Open Import", MyImport.Open),
    ///         new TutorialStep("Press Play", "The file plays in the Game view."),
    ///     };
    ///     [MenuItem("Tools/My Plugin/Tutorial")] public static void Open() => Open&lt;MyTutorial&gt;();
    /// }
    /// </code>
    /// On the plugin's Welcome page: <c>new WelcomeButton("Tutorial", "First steps", MyTutorial.Open)</c>.
    /// </summary>
    public abstract class TutorialWindow : EditorWindow, IHasCustomMenu
    {
        /// <summary>The plugin's package (io.glitchr....): its display name is the page's title.</summary>
        protected abstract string PackageName { get; }
        /// <summary>The package this tutorial is for (the toolkit's page finds it by it).</summary>
        public string PackageId => PackageName;
        /// <summary>The plugin's name; the package's display name unless given.</summary>
        protected virtual string ProductName
        {
            get
            {
                var p = PackageInfo.GetAllRegisteredPackages().FirstOrDefault(x => x.name == PackageName);
                return p != null && !string.IsNullOrEmpty(p.displayName) ? p.displayName : PackageName;
            }
        }
        /// <summary>A line under the title: what the tutorial gets the user to.</summary>
        protected virtual string About => null;
        /// <summary>The steps, in order.</summary>
        protected abstract IEnumerable<TutorialStep> Steps { get; }

        /// <summary>Opens a plugin's tutorial.</summary>
        public static T Open<T>() where T : TutorialWindow
        {
            var window = GetWindow<T>();
            window.titleContent = new GUIContent("Tutorial");
            window.minSize = new Vector2(300f, 320f);
            window.Show();
            return window;
        }

        TutorialStep[] steps;
        string product;
        int looked = -1;
        Vector2 scroll;
        double polled;
        // (Not kept through a reload of the scripts: Unity gives back empty styles in their place, not null, and
        // they are then never made again: the text loses its size, weight and wrapping.)
        [System.NonSerialized] GUIStyle heading, about, stepTitle, stepState, text, number, next;

        string Key(int i) => "GlitchArt.Tutorial." + PackageName + "." + i;

        /// <summary>Whether a step is done: what the project says, or the user's tick (kept with the project).</summary>
        bool IsDone(int i)
        {
            var s = steps[i];
            if (s.Done != null) { try { return s.Done(); } catch (Exception) { return false; } }
            return EditorUserSettings.GetConfigValue(Key(i)) == "1";
        }

        /// <summary>The first step not done; the count of steps when all are.</summary>
        public static int Current(IReadOnlyList<bool> done)
        {
            for (int i = 0; i < done.Count; i++) if (!done[i]) return i;
            return done.Count;
        }

        public void AddItemsToMenu(GenericMenu menu) => menu.AddItem(new GUIContent("Start over (untick the steps ticked by hand)"), false, () =>
        {
            for (int i = 0; i < (steps?.Length ?? 0); i++) EditorUserSettings.SetConfigValue(Key(i), "");
            looked = -1; Repaint();
        });

        void OnEnable() { steps = null; EditorApplication.update += Poll; }
        void OnDisable() => EditorApplication.update -= Poll;

        // Steps tick themselves as the user works elsewhere: looked at again twice a second.
        void Poll()
        {
            if (EditorApplication.timeSinceStartup - polled < 0.5) return;
            polled = EditorApplication.timeSinceStartup;
            Repaint();
        }

        void OnGUI()
        {
            steps ??= Steps.ToArray();
            product ??= ProductName;
            bool pro = EditorGUIUtility.isProSkin;
            heading ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 15, padding = new RectOffset(10, 10, 10, 0) };
            about ??= new GUIStyle(EditorStyles.wordWrappedLabel) { padding = new RectOffset(10, 10, 2, 6), normal = { textColor = pro ? new Color(0.7f, 0.7f, 0.7f) : new Color(0.3f, 0.3f, 0.3f) } };
            stepTitle ??= new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft };
            stepState ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            text ??= new GUIStyle(EditorStyles.wordWrappedLabel) { richText = true, padding = new RectOffset(34, 10, 2, 4) };
            number ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            next ??= new GUIStyle(EditorStyles.wordWrappedLabel) { padding = new RectOffset(10, 10, 6, 6) };

            var done = new bool[steps.Length];
            for (int i = 0; i < steps.Length; i++) done[i] = IsDone(i);
            int current = Current(done);
            int count = done.Count(d => d);

            GUILayout.Label($"Getting started with {product}", heading);
            GUILayout.Label(string.IsNullOrEmpty(About) ? $"{count} of {steps.Length} steps done" : $"{About}  ({count} of {steps.Length} done)", about);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            for (int i = 0; i < steps.Length; i++)
            {
                var s = steps[i];
                bool isCurrent = i == current, open = isCurrent || i == looked;
                // The step's bar: its number (green when done, blue when it is the one to do), its name, its state.
                var r = GUILayoutUtility.GetRect(1f, 24f, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(r, pro ? new Color(0.29f, 0.29f, 0.29f) : new Color(0.83f, 0.83f, 0.83f));
                var disc = new Rect(r.x + 8f, r.y + 4f, 16f, 16f);
                EditorGUI.DrawRect(disc, done[i] ? new Color(0.3f, 0.62f, 0.35f) : isCurrent ? new Color(0.25f, 0.5f, 0.85f) : new Color(0.45f, 0.45f, 0.45f));
                GUI.Label(disc, (i + 1).ToString(), number);
                using (new EditorGUI.DisabledScope(!done[i] && !isCurrent))
                {
                    GUI.Label(new Rect(r.x + 34f, r.y, r.width - 110f, r.height), s.Title, stepTitle);
                    GUI.Label(new Rect(r.xMax - 80f, r.y, 72f, r.height), done[i] ? "done" : isCurrent ? "now" : "", stepState);
                }
                if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition)) { looked = looked == i ? -1 : i; Event.current.Use(); Repaint(); }
                if (open)
                {
                    GUILayout.Label(s.About, text);
                    using (new GUILayout.HorizontalScope())
                    {
                        GUILayout.Space(34f);
                        if (s.Action != null && GUILayout.Button(s.ActionLabel ?? "Do it", GUILayout.ExpandWidth(false), GUILayout.MinWidth(90f))) s.Action();
                        if (s.Done == null)
                        {
                            bool ticked = GUILayout.Toggle(done[i], "Done", GUILayout.Width(60f));
                            if (ticked != done[i]) EditorUserSettings.SetConfigValue(Key(i), ticked ? "1" : "");
                        }
                        GUILayout.FlexibleSpace();
                    }
                    GUILayout.Space(6f);
                }
                GUILayout.Space(2f);
            }
            EditorGUILayout.EndScrollView();

            string line = current < steps.Length ? $"Next: {steps[current].Title}." : $"All done: you know your way round {product}.";
            var bar = EditorGUILayout.GetControlRect(false, next.CalcHeight(new GUIContent(line), position.width));
            bar = new Rect(0f, bar.y, position.width, bar.height);
            EditorGUI.DrawRect(bar, current < steps.Length ? new Color(0.25f, 0.5f, 0.85f, 0.18f) : new Color(0.3f, 0.62f, 0.35f, 0.25f));
            GUI.Label(bar, line, next);
        }
    }
}
#endif
