using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Forge.Toolkit
{
    /// <summary>Where on the screen a HUD part sits: a corner, the middle of an edge, or the middle.</summary>
    public enum ScreenPlace
    {
        [InspectorName("Top left")] TopLeft, [InspectorName("Top")] Top, [InspectorName("Top right")] TopRight,
        [InspectorName("Left")] Left, [InspectorName("Middle")] Middle, [InspectorName("Right")] Right,
        [InspectorName("Bottom left")] BottomLeft, [InspectorName("Bottom")] Bottom, [InspectorName("Bottom right")] BottomRight,
    }

    /// <summary>Puts a HUD part at a <see cref="ScreenPlace"/>.</summary>
    public static class ScreenPlaces
    {
        public static int Column(ScreenPlace p) => (int)p % 3;   // 0 left, 1 middle, 2 right
        public static int Row(ScreenPlace p) => (int)p / 3;      // 0 top, 1 middle, 2 bottom

        /// <summary>
        /// Lays <paramref name="e"/> out absolutely at <paramref name="place"/>, <paramref name="margin"/> points from
        /// the edges it is against; centred on the others (by a translate of half its size).
        /// </summary>
        public static void Apply(VisualElement e, ScreenPlace place, float margin)
        {
            var s = e.style;
            int c = Column(place), r = Row(place);
            s.position = Position.Absolute;
            s.left = c == 0 ? margin : c == 1 ? Length.Percent(50) : StyleKeyword.Auto;
            s.right = c == 2 ? margin : StyleKeyword.Auto;
            s.top = r == 0 ? margin : r == 1 ? Length.Percent(50) : StyleKeyword.Auto;
            s.bottom = r == 2 ? margin : StyleKeyword.Auto;
            s.translate = new Translate(Length.Percent(c == 1 ? -50 : 0), Length.Percent(r == 1 ? -50 : 0));
        }

        /// <summary>
        /// A frame over the whole screen that holds a part at <paramref name="place"/>, <paramref name="margin"/>
        /// points in from the edges, by flex alone: no translate, so nothing that sets a part's translate (a HUD that
        /// slides its panels) moves it off its place. It lets clicks through; add the part to it.
        /// </summary>
        public static VisualElement Frame(ScreenPlace place, float margin)
        {
            var f = new VisualElement { pickingMode = PickingMode.Ignore, name = "screen-place-frame" };
            var s = f.style;
            s.position = Position.Absolute; s.left = 0; s.right = 0; s.top = 0; s.bottom = 0;
            s.paddingLeft = s.paddingRight = s.paddingTop = s.paddingBottom = margin;
            s.flexDirection = FlexDirection.Column;
            int r = Row(place);
            s.justifyContent = r == 0 ? Justify.FlexStart : r == 1 ? Justify.Center : Justify.FlexEnd;
            s.alignItems = Across(place);
            return f;
        }

        /// <summary>How children line up across a column placed at <paramref name="place"/>: to its side, or centred.</summary>
        public static Align Across(ScreenPlace place) => Column(place) == 0 ? Align.FlexStart : Column(place) == 1 ? Align.Center : Align.FlexEnd;
    }

    /// <summary>One step of a <see cref="HudTour"/>: its name, what it says, the code it shows, how long it lasts.</summary>
    public sealed class TourStep
    {
        public string Title, Short;
        public string[] Bullets;
        /// <summary>Code shown under the bullets (none: null).</summary>
        public string Code;
        /// <summary>How long it lasts when the tour plays by itself, in seconds.</summary>
        public float Seconds = 14f;

        public TourStep(string title, string shortTitle, string code, params string[] bullets)
        {
            Title = title; Short = shortTitle; Code = code; Bullets = bullets;
        }
    }

    /// <summary>
    /// A scene told in steps, as a video would, for learners: a panel with the step's name, its points and its code,
    /// and a timeline with every step, the one shown lit; each step sets the scene up (<see cref="Enter"/>) and may
    /// move it every frame (<see cref="Tick"/>, with the seconds since the step began). Back, play and on buttons
    /// lead the timeline (a game that has a bar of its own leaves them out: <see cref="OwnButtons"/>); play goes on
    /// by itself, each step for its own time; a click on a step goes to it, and so do the arrow keys. Where the panel
    /// and the timeline sit is the Inspector's (<see cref="ScreenPlace"/>). Drawn in UI Toolkit with its own styles:
    /// no style sheet needed.
    /// </summary>
    [RequireComponent(typeof(UIDocument)), ExecuteAlways]
    public abstract class HudTour : MonoBehaviour
    {
        [Tooltip("The step shown (from 0).")]
        [SerializeField] int at;
        [Tooltip("The tour goes on by itself, each step for its own time.")]
        [SerializeField] bool playing;
        [Tooltip("Where the step's panel sits.")]
        public ScreenPlace panelPlace = ScreenPlace.Left;
        [Tooltip("Where the timeline sits.")]
        public ScreenPlace timelinePlace = ScreenPlace.Bottom;
        [Tooltip("How wide the step's panel is, in points.")] [Range(280f, 900f)] public float panelWidth = 540f;

        public abstract IReadOnlyList<TourStep> Steps { get; }
        /// <summary>Sets the scene up for step <paramref name="step"/>.</summary>
        protected abstract void Enter(int step);
        /// <summary>Moves the scene of step <paramref name="step"/>, <paramref name="t"/> seconds after it began.</summary>
        protected virtual void Tick(int step, float t) { }
        /// <summary>Back, play and on lead the timeline (off: a bar of the game's own drives the tour).</summary>
        protected virtual bool OwnButtons => true;
        /// <summary>Classes put on the panel and the timeline (a game's own: a part its HUD must never hide).</summary>
        protected virtual IEnumerable<string> ExtraClasses => Array.Empty<string>();

        public int At => at;
        /// <summary>Seconds since the step shown began.</summary>
        public float InStep { get; private set; }
        public bool Playing { get => playing; set { playing = value; Refresh(); } }
        public bool CanStepBack => at > 0;
        public void Step(int direction) => Go(at + direction);

        /// <summary>The panel (for a game that lays its picture out round it).</summary>
        public VisualElement Panel => panel;
        /// <summary>The timeline.</summary>
        public VisualElement Timeline => timeline;

        VisualElement root, panel, bullets, timeline, progress, buttons;
        Label count, title, code;
        Button back, play, on;
        readonly List<Button> marks = new();
        int entered = -1;
        ScreenPlace builtPanel, builtTimeline; float builtWidth;

        static readonly Color Ink = new(0.94f, 0.94f, 0.93f), Muted = new(0.71f, 0.71f, 0.68f), Accent = new(0.95f, 0.76f, 0.31f);
        static readonly Color Back = new(0.063f, 0.071f, 0.094f, 0.9f), Edge = new(1f, 1f, 1f, 0.1f), Idle = new(0.19f, 0.21f, 0.26f, 0.75f);
        static readonly Color Done = new(0.27f, 0.25f, 0.17f, 0.8f), Dark = new(0.106f, 0.078f, 0.024f);

        /// <summary>Goes to step <paramref name="step"/> (held within the tour).</summary>
        public void Go(int step)
        {
            at = Mathf.Clamp(step, 0, Steps.Count - 1);
            InStep = 0f;
            entered = at;
            Enter(at);
            Refresh();
        }

        protected virtual void OnEnable()
        {
            root = GetComponent<UIDocument>().rootVisualElement;
            if (root == null) return;
            Build();
            Go(at);
        }

        static void Box(IStyle s, Color fill, float radius)
        {
            s.backgroundColor = fill;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = radius;
            s.borderLeftWidth = s.borderRightWidth = s.borderTopWidth = s.borderBottomWidth = 1;
            s.borderLeftColor = s.borderRightColor = s.borderTopColor = s.borderBottomColor = Edge;
        }

        static void Pad(IStyle s, float v, float h) { s.paddingTop = s.paddingBottom = v; s.paddingLeft = s.paddingRight = h; }

        void Build()
        {
            root.Clear(); marks.Clear();
            builtPanel = panelPlace; builtTimeline = timelinePlace; builtWidth = panelWidth;
            var screen = new VisualElement { pickingMode = PickingMode.Ignore };
            screen.style.position = Position.Absolute; screen.style.left = 0; screen.style.right = 0; screen.style.top = 0; screen.style.bottom = 0;
            root.Add(screen);

            // The step's panel: its number, its name, its points, its code.
            panel = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            panel.AddToClassList("hud-tour-panel");
            foreach (var c in ExtraClasses) panel.AddToClassList(c);
            var panelFrame = ScreenPlaces.Frame(panelPlace, 18f);
            // (Clear of the timeline when both are along the same edge's side: the panel above or below it.)
            if (ScreenPlaces.Row(timelinePlace) == 2 && ScreenPlaces.Row(panelPlace) != 0) panelFrame.style.paddingBottom = 120f;
            if (ScreenPlaces.Row(timelinePlace) == 0 && ScreenPlaces.Row(panelPlace) != 2) panelFrame.style.paddingTop = 120f;
            var ps = panel.style;
            ps.width = panelWidth; ps.maxHeight = Length.Percent(100f); ps.flexShrink = 1;
            Box(ps, Back, 14f); Pad(ps, 14f, 18f);
            count = new Label(); count.style.fontSize = 14; count.style.letterSpacing = 2; count.style.color = Muted; count.style.unityFontStyleAndWeight = FontStyle.Bold;
            title = new Label(); title.style.fontSize = 30; title.style.unityFontStyleAndWeight = FontStyle.Bold; title.style.whiteSpace = WhiteSpace.Normal; title.style.color = Ink;
            title.style.marginTop = 2; title.style.marginBottom = 14;
            bullets = new VisualElement();
            code = new Label(); var cs = code.style;
            cs.fontSize = 15; cs.whiteSpace = WhiteSpace.Normal; cs.color = new Color(0.81f, 0.89f, 1f); Box(cs, new Color(0f, 0f, 0f, 0.45f), 8f); Pad(cs, 10f, 12f);
            cs.marginTop = 10; cs.marginBottom = 4;
            panel.Add(count); panel.Add(title); panel.Add(bullets); panel.Add(code);
            panelFrame.Add(panel);
            screen.Add(panelFrame);

            // The timeline: back, play, on, then a mark a step.
            timeline = new VisualElement();
            timeline.AddToClassList("hud-tour-timeline");
            foreach (var c in ExtraClasses) timeline.AddToClassList(c);
            var timelineFrame = ScreenPlaces.Frame(timelinePlace, 18f);
            bool across = ScreenPlaces.Row(timelinePlace) != 1 || ScreenPlaces.Column(timelinePlace) == 1;
            var ts = timeline.style;
            ts.flexDirection = across ? FlexDirection.Row : FlexDirection.Column; ts.alignItems = Align.Center;
            ts.maxWidth = Length.Percent(100f); ts.flexShrink = 0;
            Box(ts, Back, 14f); Pad(ts, 8f, 8f);
            buttons = new VisualElement(); buttons.style.flexDirection = FlexDirection.Row; buttons.style.alignItems = Align.Center;
            back = Small("Back a step", () => Step(-1), (p, r) => { Bar(p, r, -0.3f); Arrow(p, r, 0.08f, -1f); });
            play = Small("Play", () => Playing = !Playing, (p, r) => { if (playing) { Bar(p, r, -0.18f); Bar(p, r, 0.18f); } else Arrow(p, r, 0.04f, 1f); });
            on = Small("On a step", () => Step(1), (p, r) => { Arrow(p, r, -0.08f, 1f); Bar(p, r, 0.3f); });
            buttons.Add(back); buttons.Add(play); buttons.Add(on);
            buttons.style.marginRight = across ? 8 : 0; buttons.style.marginBottom = across ? 0 : 8;
            buttons.style.display = OwnButtons ? DisplayStyle.Flex : DisplayStyle.None;
            timeline.Add(buttons);
            var row = new VisualElement(); row.style.flexDirection = across ? FlexDirection.Row : FlexDirection.Column; row.style.flexWrap = Wrap.Wrap; row.style.justifyContent = Justify.Center;
            for (int i = 0; i < Steps.Count; i++)
            {
                int to = i;
                var b = new Button(() => Go(to)) { focusable = false, tooltip = Steps[i].Title, text = "" };
                var bs = b.style;
                bs.width = across ? 96 : 150; bs.height = across ? 62 : 40; bs.marginLeft = bs.marginRight = 3; bs.marginTop = bs.marginBottom = across ? 0 : 2;
                Pad(bs, 4f, 4f); bs.paddingBottom = 8;
                bs.borderLeftWidth = bs.borderRightWidth = bs.borderTopWidth = bs.borderBottomWidth = 0;
                bs.borderTopLeftRadius = bs.borderTopRightRadius = bs.borderBottomLeftRadius = bs.borderBottomRightRadius = 10;
                bs.alignItems = Align.Center; bs.justifyContent = Justify.Center; bs.flexDirection = across ? FlexDirection.Column : FlexDirection.Row;
                var n = new Label((i + 1).ToString()) { pickingMode = PickingMode.Ignore };
                n.style.fontSize = 19; n.style.unityFontStyleAndWeight = FontStyle.Bold; Pad(n.style, 0f, 0f); n.style.marginLeft = n.style.marginRight = across ? 0 : 6;
                var s = new Label(Steps[i].Short) { pickingMode = PickingMode.Ignore };
                s.style.fontSize = 12; s.style.whiteSpace = WhiteSpace.NoWrap; s.style.overflow = Overflow.Hidden; s.style.textOverflow = TextOverflow.Ellipsis; s.style.maxWidth = Length.Percent(100f); s.style.unityTextAlign = TextAnchor.MiddleCenter; Pad(s.style, 0f, 0f);
                b.Add(n); b.Add(s);
                row.Add(b); marks.Add(b);
            }
            timeline.Add(row);
            progress = new VisualElement { pickingMode = PickingMode.Ignore };
            progress.style.position = Position.Absolute; progress.style.height = 3; progress.style.backgroundColor = Dark;
            progress.style.borderTopLeftRadius = progress.style.borderTopRightRadius = progress.style.borderBottomLeftRadius = progress.style.borderBottomRightRadius = 2;
            timelineFrame.Add(timeline);
            screen.Add(timelineFrame);
            screen.Add(progress);
        }

        Button Small(string tip, Action click, Action<Painter2D, Rect> draw)
        {
            var b = new Button(click) { tooltip = tip, focusable = false, text = "" };
            var s = b.style;
            s.width = 40; s.height = 40; s.marginLeft = s.marginRight = 2; Pad(s, 0f, 0f);
            s.borderLeftWidth = s.borderRightWidth = s.borderTopWidth = s.borderBottomWidth = 0;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 8;
            s.backgroundColor = Idle;
            var glyph = new VisualElement { pickingMode = PickingMode.Ignore };
            glyph.style.flexGrow = 1;
            glyph.generateVisualContent += ctx => { var p = ctx.painter2D; p.fillColor = Ink; draw(p, glyph.contentRect); };
            b.Add(glyph);
            return b;
        }

        static void Arrow(Painter2D p, Rect r, float at, float way)
        {
            float h = r.height, z = 0.24f * h; var c = r.center + new Vector2(at * h, 0f);
            p.BeginPath();
            p.MoveTo(c + new Vector2(-way * z * 0.8f, -z)); p.LineTo(c + new Vector2(way * z, 0f)); p.LineTo(c + new Vector2(-way * z * 0.8f, z));
            p.ClosePath(); p.Fill();
        }

        static void Bar(Painter2D p, Rect r, float at)
        {
            float h = r.height, w = 0.05f * h, z = 0.24f * h; var c = r.center + new Vector2(at * h, 0f);
            p.BeginPath();
            p.MoveTo(c + new Vector2(-w, -z)); p.LineTo(c + new Vector2(w, -z)); p.LineTo(c + new Vector2(w, z)); p.LineTo(c + new Vector2(-w, z));
            p.ClosePath(); p.Fill();
        }

        void Refresh()
        {
            if (root == null || title == null || Steps.Count == 0) return;
            var s = Steps[at];
            count.text = $"STEP {at + 1} OF {Steps.Count}";
            title.text = s.Title;
            bullets.Clear();
            foreach (var line in s.Bullets)
            {
                var row = new VisualElement(); row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.FlexStart; row.style.marginBottom = 10;
                var dot = new VisualElement(); var ds = dot.style;
                ds.width = ds.height = 8; ds.borderTopLeftRadius = ds.borderTopRightRadius = ds.borderBottomLeftRadius = ds.borderBottomRightRadius = 4;
                ds.backgroundColor = Accent; ds.marginTop = 9; ds.marginRight = 12; ds.marginLeft = 2; ds.flexShrink = 0;
                var text = new Label(line); text.style.fontSize = 19; text.style.whiteSpace = WhiteSpace.Normal; text.style.flexShrink = 1; text.style.flexGrow = 1; text.style.color = Ink;
                row.Add(dot); row.Add(text);
                bullets.Add(row);
            }
            code.text = s.Code ?? "";
            code.style.display = string.IsNullOrEmpty(s.Code) ? DisplayStyle.None : DisplayStyle.Flex;
            for (int i = 0; i < marks.Count; i++)
            {
                var m = marks[i];
                m.style.backgroundColor = i == at ? Accent : i < at ? Done : Idle;
                m.style.color = i == at ? Dark : i < at ? Ink : Muted;
            }
            back?.SetEnabled(CanStepBack);
            play.tooltip = playing ? "Pause" : "Play";
            foreach (var c in play.Children()) c.MarkDirtyRepaint();
        }

        protected virtual void Update()
        {
            if (root == null) return;
            if (builtPanel != panelPlace || builtTimeline != timelinePlace || !Mathf.Approximately(builtWidth, panelWidth)) { Build(); Refresh(); }
            if (entered != at) Go(at);   // (changed in the Inspector)
            if (Application.isPlaying)
            {
                InStep += Time.unscaledDeltaTime;
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Application.isFocused)
                {
                    if (Input.GetKeyDown(KeyCode.RightArrow)) Step(1);
                    if (Input.GetKeyDown(KeyCode.LeftArrow)) Step(-1);
                }
#endif
                if (playing && InStep >= Steps[at].Seconds)
                {
                    if (at < Steps.Count - 1) Step(1); else Playing = false;
                }
            }
            Tick(at, InStep);
            // The time the step has left, under its mark, while the tour plays by itself.
            if (progress != null && at < marks.Count)
            {
                var m = marks[at].worldBound; var o = root.worldBound;
                bool shown = playing && Application.isPlaying && !float.IsNaN(m.width) && m.width > 0f;
                progress.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown)
                {
                    progress.style.left = m.x - o.x + 6f;
                    progress.style.top = m.yMax - o.y - 6f;
                    progress.style.width = Mathf.Max(0f, m.width - 12f) * Mathf.Clamp01(InStep / Steps[at].Seconds);
                }
            }
        }
    }
}
