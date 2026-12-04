using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Forge.Toolkit
{
    /// <summary>
    /// Tools > Forge Toolkit > Tutorials: every tour of the project and its packages (the *.tour.json files,
    /// <see cref="EditorTourFile"/>), and the one being followed, a step at a time: its name, what it says, where the
    /// reader is, Back, Next and Stop, and "Open it for me" when the step is about a menu entry. The step's window
    /// comes forward and its control is lit by <see cref="EditorTourGuide"/>.
    /// </summary>
    public sealed class EditorTourWindow : EditorWindow
    {
        const string Menu = "Tools/Forge Toolkit/Tutorials";

        [MenuItem(Menu, false, -47)]
        public static void Open()
        {
            var window = GetWindow<EditorTourWindow>();
            window.titleContent = new GUIContent("Tutorials");
            window.minSize = new Vector2(300f, 260f);
            window.Show();
        }

        void OnEnable() { EditorTourGuide.Changed += Draw; }
        void OnDisable() { EditorTourGuide.Changed -= Draw; }
        void CreateGUI() => Draw();

        static Label Text(string text, int size = 0, bool bold = false, bool dim = false)
        {
            var label = new Label(text) { enableRichText = true };
            label.style.whiteSpace = WhiteSpace.Normal;
            if (size > 0) label.style.fontSize = size;
            if (bold) label.style.unityFontStyleAndWeight = FontStyle.Bold;
            if (dim) label.style.opacity = 0.7f;
            label.style.marginBottom = 4f;
            return label;
        }

        static VisualElement Note(string text, Color colour)
        {
            var note = Text(text);
            note.style.backgroundColor = colour;
            note.style.paddingLeft = note.style.paddingRight = 8f;
            note.style.paddingTop = note.style.paddingBottom = 6f;
            note.style.borderTopLeftRadius = note.style.borderTopRightRadius = note.style.borderBottomLeftRadius = note.style.borderBottomRightRadius = 4f;
            note.style.marginTop = 6f;
            return note;
        }

        void Draw()
        {
            var root = rootVisualElement;
            if (root == null) return;
            root.Clear();
            root.style.paddingLeft = root.style.paddingRight = 12f;
            root.style.paddingTop = root.style.paddingBottom = 10f;
            if (EditorTourGuide.Run != null) Step(root, EditorTourGuide.Run); else List(root);
        }

        // No tour followed: every tour, each with Start.
        void List(VisualElement root)
        {
            root.Add(Text("Tutorials", 15, true));
            if (!string.IsNullOrEmpty(EditorTourGuide.Message)) root.Add(Note(EditorTourGuide.Message, new Color(0.85f, 0.55f, 0.2f, 0.25f)));
            var scroll = new ScrollView();
            scroll.style.flexGrow = 1f;
            root.Add(scroll);
            var tours = EditorTourGuide.Tours;
            if (tours.Count == 0) scroll.Add(Text("No tutorial in this project yet. A tutorial is a file named Something.tour.json, in a package or under Assets.", 0, false, true));
            foreach (var tour in tours)
            {
                var card = new VisualElement();
                card.style.marginTop = 8f;
                card.style.paddingBottom = 8f;
                card.style.borderBottomWidth = 1f;
                card.style.borderBottomColor = new Color(0.5f, 0.5f, 0.5f, 0.3f);
                card.Add(Text(tour.title, 13, true));
                if (!string.IsNullOrWhiteSpace(tour.summary)) card.Add(Text(tour.summary));
                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                var picked = tour;
                var start = new Button(() => EditorTourGuide.Start(picked)) { text = "Start" };
                start.style.marginLeft = 0f;
                row.Add(start);
                row.Add(Text(tour.steps.Length == 1 ? "1 step" : tour.steps.Length + " steps", 0, false, true));
                card.Add(row);
                scroll.Add(card);
            }
            foreach (string problem in EditorTourGuide.Problems) scroll.Add(Note("Not read: " + problem, new Color(0.85f, 0.3f, 0.3f, 0.2f)));
            var again = new Button(EditorTourGuide.Refresh) { text = "Look again" };
            again.style.alignSelf = Align.FlexStart;
            again.style.marginLeft = 0f;
            again.style.marginTop = 8f;
            root.Add(again);
        }

        // The tour followed: its step, where the reader is, and the way on.
        void Step(VisualElement root, EditorTourRun run)
        {
            root.Add(Text(run.Tour.title, 0, false, true));
            var track = new VisualElement();
            track.style.height = 4f;
            track.style.backgroundColor = new Color(0.5f, 0.5f, 0.5f, 0.3f);
            track.style.marginBottom = 10f;
            var done = new VisualElement();
            done.style.height = 4f;
            done.style.width = Length.Percent(run.Over ? 100f : 100f * (run.Index + 1) / run.Count);
            done.style.backgroundColor = new Color(0.25f, 0.5f, 0.85f);
            track.Add(done);
            root.Add(track);

            var step = run.Step;
            var body = new ScrollView();
            body.style.flexGrow = 1f;
            root.Add(body);
            if (step == null)
            {
                body.Add(Text("That is the whole of it.", 15, true));
                body.Add(Text($"You have been through the {run.Count} steps of \"{run.Tour.title}\"."));
            }
            else
            {
                body.Add(Text($"Step {run.Progress}", 0, false, true));
                if (!string.IsNullOrWhiteSpace(step.title)) body.Add(Text(step.title, 15, true));
                if (!string.IsNullOrWhiteSpace(step.text)) body.Add(Text(step.text));
                if (step.WaitsForWindow) body.Add(Text($"The tutorial goes on by itself once the {step.window} window is open.", 0, false, true));
                if (!string.IsNullOrWhiteSpace(step.menu))
                {
                    body.Add(Text("Menu: " + step.menu.Replace("/", " > "), 0, false, true));
                    var open = new Button(() => EditorTourGuide.OpenMenu()) { text = "Open it for me" };
                    open.style.alignSelf = Align.FlexStart;
                    open.style.marginLeft = 0f;
                    body.Add(open);
                }
                if (!string.IsNullOrEmpty(EditorTourGuide.Note)) body.Add(Note(EditorTourGuide.Note, new Color(0.85f, 0.55f, 0.2f, 0.25f)));
            }

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.marginTop = 8f;
            var back = new Button(EditorTourGuide.Back) { text = "Back" };
            back.SetEnabled(!run.First);
            back.style.marginLeft = 0f;
            bar.Add(back);
            if (step != null) bar.Add(new Button(EditorTourGuide.Next) { text = run.Last ? "Finish" : "Next" });
            var gap = new VisualElement();
            gap.style.flexGrow = 1f;
            bar.Add(gap);
            bar.Add(new Button(EditorTourGuide.Stop) { text = step == null ? "Close" : "Stop" });
            root.Add(bar);
        }
    }
}
