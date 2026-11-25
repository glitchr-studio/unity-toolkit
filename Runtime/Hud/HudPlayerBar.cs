using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Forge.Toolkit
{
    /// <summary>
    /// A game that can do more with its time than Unity's time scale does: pause on its own clock, and step
    /// back as well as forward. A component of the scene that has it is what the bar's buttons drive.
    /// </summary>
    public interface IHudTransport
    {
        bool Playing { get; set; }
        /// <summary>Whether a step back can be taken (no: the button is greyed).</summary>
        bool CanStepBack { get; }
        /// <summary>One step on (1) or back (-1), as large as the game finds useful to look at.</summary>
        void Step(int direction);
    }

    /// <summary>
    /// A HUD that leaves its camera where it is and asks the bar to slide the picture aside for its side panels:
    /// the main camera's picture is shifted (its projection, not its place) so the scene is in the middle of what
    /// the panels leave free, and comes back to the middle of the view as they go. Clicks follow the shift
    /// (Camera.ScreenPointToRay takes the projection as it is). A HUD that lays its view out round the panels
    /// itself (with <see cref="HudPlayerBar.Aside"/> or <see cref="HudPlayerBar.In"/>) does not take this.
    /// </summary>
    public interface IHudShiftedView { }

    /// <summary>A game whose view can be put back where it is best seen from: the bar's camera button.</summary>
    public interface IHudView
    {
        void BestView();
    }

    /// <summary>
    /// A game's player bar over its picture (from Sim Weaver): step back, play or pause, step on, and show or hide the
    /// HUD. In Play a game's panels are hidden unless <see cref="showHud"/> is ticked: the picture first, the controls when
    /// asked for (the bar's last button). Ticked, the panels come in a moment after the picture is seen. A menu
    /// of the game (a title, its rules) is always shown: Play on it leads to the game as before.
    /// Time is the game's own where the scene has an <see cref="IHudTransport"/>, Unity's time scale where it
    /// has none: pause is scale 0, a step on is one frame at the scale it had, and a step back is not offered.
    /// A scene with a HUD and no bar is given one in Play, with the HUD hidden.
    /// </summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(10000)]
    [AddComponentMenu("Forge Toolkit/HUD Player Bar")]
    public class HudPlayerBar : MonoBehaviour
    {
        [Tooltip("The game's panels are shown when Play starts (off: the picture alone, with the bar; its last button shows them).")]
        public bool showHud;
        [Tooltip("The bar itself is shown: back, play or pause, forward, HUD.")]
        public bool showBar = true;
        [Tooltip("The camera's place and facing written under the bar (for setting a shot, or telling someone where to look from).")]
        public bool showPosition;
        [Tooltip("Small axes under the bar, turned as the camera looks at the world (x red, y green, z blue, w purple in a 4D scene), and whether the scene is 2D, 3D or 4D: which way one is looking.")]
        public bool showAxes = true;
        [Tooltip("The Learn button (an open book), where the scene has a tour or a lesson: how it was built, step by step.")]
        public bool showLearn = true;
        [Tooltip("Where the bar sits, with the axes and the camera's place under it (over it at the foot of the screen).")]
        public ScreenPlace place = ScreenPlace.TopRight;
        [Tooltip("How long after Play starts the panels come in, in seconds (with Show Hud ticked).")] [Range(0f, 5f)] public float delay = 0.8f;
        [Tooltip("How long the panels take to come and go, in seconds.")] [Range(0f, 2f)] public float fade = 0.4f;

        /// <summary>Whether the panels are shown now (the bar's button; a script may set it).</summary>
        public bool HudShown { get; set; }
        /// <summary>
        /// Whether a game's panels are to be shown now: the bar's HUD button says so, or a menu is up, or there
        /// is no bar. For a HUD that lays its scene out round its panels (the camera's place) to know when they go.
        /// </summary>
        public static bool PanelsShown => current == null || !Application.isPlaying || current.menu || current.HudShown;
        /// <summary>Whether the game runs (the bar's button; a script may set it).</summary>
        public bool Playing
        {
            get => transport != null ? transport.Playing : !paused;
            set
            {
                if (transport != null) { transport.Playing = value; return; }
                if (value == !paused) return;
                if (!value) { scaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f; Time.timeScale = 0f; paused = true; }
                else { Time.timeScale = scaleBefore; paused = false; }
            }
        }
        /// <summary>Whether a step back can be taken here.</summary>
        public bool CanStepBack => transport != null && transport.CanStepBack;

        IHudTransport transport;
        bool paused; float scaleBefore = 1f; int stepFrame = -1;
        /// <summary>The bar's own document, once made (null before).</summary>
        public UIDocument Document => bar;
        UIDocument bar; VisualElement strip; Button back, play, on, eye, best, learn; bool hudBeforeLearn; readonly HashSet<VisualElement> menusHidden = new(), hudsHidden = new();
        /// <summary>The classes of a HUD's controls, hidden while the scene's tour or lesson is shown.</summary>
        public static readonly string[] LearnHides = { "side", "topbar", "controls", "view-tools" }; Label position; IHudView view; VisualElement axes, dock; ScreenPlace docked; readonly Label[] axisNames = new Label[4]; Label dimensions; IHudSpace space; readonly List<MonoBehaviour> spaces = new(), turners = new(); readonly Vector3[] axisAt = new Vector3[4]; int axisCount; Vector4 axesDrawnFor;
        float shown, since, aside; double nextLook; bool menu;
        static HudPlayerBar current;

        /// <summary>
        /// How far a scene stands aside for its panels, 0 to 1: 1 with the panels shown (or no bar), 0 with them
        /// hidden, easing between. A HUD that sets its view off the middle to clear a side panel multiplies that
        /// offset by this, so the scene is in the middle when the panels are away.
        /// </summary>
        public static float Aside => current != null && Application.isPlaying ? Mathf.SmoothStep(0f, 1f, current.aside) : 1f;
        /// <summary>Whether the bar brings the panels in and takes them out (Play, with a bar): a HUD then leaves its
        /// panels' display alone, or they would go at once instead of sliding.</summary>
        public static bool Slides => current != null && Application.isPlaying;
        /// <summary>How far a HUD's panels are in, 0 to 1, for laying its view out round them: <see cref="Aside"/>
        /// where the bar slides them, else all or nothing by the HUD's own <paramref name="hidden"/>.</summary>
        public static float In(bool hidden) => Slides ? Aside : hidden ? 0f : 1f;
        /// <summary>Whether the panels are coming or going now (this frame or the last): a HUD that lays its view
        /// out round them places it again each frame while this holds.</summary>
        public static bool Easing => Slides && current.easedAt >= Time.frameCount - 1;
        int easedAt = -10;
        readonly List<UIDocument> huds = new();
        readonly Dictionary<VisualElement, float> applied = new();

        /// <summary>One step on, or back where the game can (it is paused first).</summary>
        public void Step(int direction)
        {
            if (direction < 0 && !CanStepBack) return;
            Playing = false;
            if (transport != null) { transport.Step(direction); return; }
            // One frame at the scale it had, then still again.
            Time.timeScale = scaleBefore; stepFrame = Time.frameCount;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Hook() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }

        /// <summary>The bar given to a scene that has a HUD (an <see cref="IHudScene"/>) and no bar: this class, or a
        /// game's own kind of it.</summary>
        public static Type AutoBar = typeof(HudPlayerBar);

        // A scene with a HUD and no bar gets one, the HUD hidden.
        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (!Application.isPlaying) return;
            if (FindFirstObjectByType<HudPlayerBar>() != null) return;
            foreach (var m in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (m is IHudScene) { m.gameObject.AddComponent(AutoBar != null && typeof(HudPlayerBar).IsAssignableFrom(AutoBar) ? AutoBar : typeof(HudPlayerBar)); return; }
        }

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            HudShown = showHud; shown = 0f; aside = 0f; since = 0f; nextLook = 0; current = this;
        }

        void OnDisable()
        {
            if (!Application.isPlaying) return;
            if (current == this) current = null;
            if (paused) { Time.timeScale = scaleBefore; paused = false; }
            foreach (var pair in slid) if (pair.Key != null) pair.Key.style.translate = StyleKeyword.Null;
            foreach (var pair in pushed) if (pair.Key != null) pair.Key.style.translate = own.TryGetValue(pair.Key, out var mine) ? mine.Item1 : new StyleTranslate(StyleKeyword.Null);
            own.Clear();
            pushed.Clear();
            slid.Clear();
            foreach (var pair in applied) if (pair.Key != null) { pair.Key.style.opacity = StyleKeyword.Null; pair.Key.style.display = StyleKeyword.Null; }
            applied.Clear();
            if (bar != null) Destroy(bar.gameObject);
            bar = null; strip = null;
            if (shifted != null) shifted.ResetProjectionMatrix();
            shifted = null;
        }

        // The picture slid aside for the side panels, for a HUD that asks for it (IHudShiftedView): after every
        // script has placed the camera and set its lens for the frame.
        Camera shifted; bool shiftsView;
        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            var cam = Camera.main;
            if (shifted != null && shifted != cam) { shifted.ResetProjectionMatrix(); shifted = null; }
            if (cam == null) return;
            float by = shiftsView ? FreeMiddle() : 0f;
            if (Mathf.Abs(by) < 1e-5f)
            {
                if (shifted == cam) { cam.ResetProjectionMatrix(); shifted = null; }
                return;
            }
            // (Each frame from the lens as the camera has it: a HUD may change its field of view or its size.)
            cam.ResetProjectionMatrix();
            var p = cam.projectionMatrix;
            p.SetRow(0, p.GetRow(0) + by * p.GetRow(3));
            cam.projectionMatrix = p;
            shifted = cam;
        }

        /// <summary>Where the middle of the room left by the side panels is now, from the middle of the view, in the
        /// view's half-widths (as the projection takes it): 0 with no side panel or with the panels away.</summary>
        float FreeMiddle()
        {
            float aside = Aside, middle = 0f; bool any = false;
            foreach (var hud in huds)
            {
                var root = hud != null ? hud.rootVisualElement : null;
                if (root == null) continue;
                var box = root.worldBound;
                if (box.width <= 0f || box.height <= 0f) continue;
                float inL = box.xMin, inR = box.xMax, keptL = box.xMin, keptR = box.xMax;
                var parts = root.Query(className: PanelClass).ToList();
                var tools = root.Q(ToolsName); if (tools != null) parts.Add(tools);
                foreach (var e in parts)
                {
                    if (e.ClassListContains(MenuClass) || e.resolvedStyle.display == DisplayStyle.None) continue;
                    var at = e.worldBound;
                    if (pushed.TryGetValue(e, out var by) && !float.IsNaN(by.x)) at.position -= by;
                    if (float.IsNaN(at.x) || at.width <= 0f) continue;
                    // (A side panel: narrow and standing along a side; the view tools by the panel they go with.)
                    bool side = e == tools || at.width < 0.4f * box.width && at.height > 0.4f * box.height;
                    if (!side) continue;
                    bool kept = e.ClassListContains(KeepClass);
                    if (at.center.x < box.center.x) { inL = Mathf.Max(inL, at.xMax); if (kept) keptL = Mathf.Max(keptL, at.xMax); }
                    else { inR = Mathf.Min(inR, at.xMin); if (kept) keptR = Mathf.Min(keptR, at.xMin); }
                    any = true;
                }
                if (!any) continue;
                float l = Mathf.Lerp(keptL, inL, aside), r = Mathf.Lerp(keptR, inR, aside);
                middle = ((l + r) * 0.5f - box.center.x) / (box.width * 0.5f);
                break;
            }
            return middle;
        }

        void Update()
        {
            if (!Application.isPlaying) return;
            // (The frame after the press is the one that ran at the scale: still again from the next.)
            if (stepFrame >= 0 && Time.frameCount > stepFrame) { stepFrame = -1; if (paused) Time.timeScale = 0f; }
            since += Time.unscaledDeltaTime;
            if (Time.unscaledTimeAsDouble >= nextLook) { nextLook = Time.unscaledTimeAsDouble + 0.25; Look(); }
            // The panels: in after the delay when asked for at the start, at once when asked for by the button; a
            // menu of the game is not a panel to hide.
            bool want = menu || (HudShown && (since >= delay || !showHud));
            float step = fade <= 0f ? 1f : Time.unscaledDeltaTime / fade;
            // One after the other, never together: shown, the scene and the kept strip first go aside, then the
            // panels fade in where they have room; hidden, the panels first fade out, then the scene comes to the
            // middle. (Both at once put the strip over the side panel while it came.)
            // (Together: a panel comes in from its side and pushes the scene and the kept strip aside as it comes.)
            float before = shown;
            shown = Mathf.MoveTowards(shown, want ? 1f : 0f, step);
            if (shown != before) easedAt = Time.frameCount;
            aside = shown;
            foreach (var hud in huds)
            {
                if (hud == null) continue;
                var root = hud.rootVisualElement;
                if (root == null) continue;
                Hide(root, shown);
            }
            Slide();
            Centre();
            if (applied.Count > 400) applied.Clear();   // (panels made again leave their old parts behind)
            if (strip != null)
            {
                strip.style.display = showBar ? DisplayStyle.Flex : DisplayStyle.None;
                bool playing = Playing;
                if (play.userData is bool p ? p != playing : true) { play.userData = playing; play.tooltip = playing ? "Pause" : "Play"; play.MarkDirtyRepaint(); foreach (var c in play.Children()) c.MarkDirtyRepaint(); }
                if (eye.userData is bool h ? h != HudShown : true) { eye.userData = HudShown; eye.tooltip = HudShown ? "Hide the panels" : "Show the panels"; eye.EnableInClassList("on", HudShown); Tint(eye, HudShown); foreach (var c in eye.Children()) c.MarkDirtyRepaint(); }
                back.SetEnabled(CanStepBack);
                best.style.display = view != null ? DisplayStyle.Flex : DisplayStyle.None;
                // Learn: shown where the scene has a tour; lit while the tour is shown (Outreach shows it too).
                var tour = HudLearn.Current;
                learn.style.display = tour != null && showLearn ? DisplayStyle.Flex : DisplayStyle.None;
                bool learning = tour != null && tour.Learning;
                if (learn.userData is bool was ? was != learning : true)
                {
                    learn.userData = learning; Tint(learn, learning);
                    learn.tooltip = learning ? "Back to the scene" : "Learn: how this scene was built, step by step";
                    // (Outreach turned on from the tour: the scene's panels go as they would for Learn.)
                    if (learning && HudShown && !tour.KeepsPanels) { hudBeforeLearn = true; HudShown = false; }
                }
                position.style.display = showPosition && showBar ? DisplayStyle.Flex : DisplayStyle.None;
                int dims = Axes();
                shownDims = dims;
                bool axesShown = showAxes && showBar && dims > 0;
                axes.style.display = dimensions.style.display = axesShown ? DisplayStyle.Flex : DisplayStyle.None;
                if (docked != place) Dock();
                if (axesShown)
                {
                    var turner = Turner();
                    bool iso = dims == 3 && turner != null && turner.Iso;
                    string d = dims + "D" + (iso ? " ISO" : "");
                    if (dimensions.text != d) { dimensions.text = d; dimensions.tooltip = DimensionsTip(dims); }
                    var key = new Vector4(axisAt[0].x + axisAt[1].y * 3.1f, axisAt[2].x + axisAt[0].z * 5.3f, axisAt[1].x + axisAt[2].y * 7.7f + axisAt[3].x, axisCount + axisAt[3].y + axisAt[3].z * 2.9f);
                    if (key != axesDrawnFor) { axesDrawnFor = key; PlaceAxisNames(); axes.MarkDirtyRepaint(); }
                }
                if (showPosition && Camera.main != null)
                {
                    var eyeAt = Camera.main.transform;
                    string text = PositionText(eyeAt.position, eyeAt.eulerAngles);
                    if (position.text != text) position.text = text;
                }
            }
        }

        /// <summary>The class of a part of a HUD that is never hidden: what the game cannot be read without
        /// (a strip of readings, say). The bar's button, the Show Hud box and Tab leave it shown.</summary>
        public const string KeepClass = "hud-keep";

        /// <summary>The name of a HUD's strip of view tools: it comes and goes with the panel beside it.</summary>
        public const string ToolsName = "view-tools";
        readonly Dictionary<VisualElement, Vector2> pushed = new();
        // A panel's own translate, as the HUD set it on the panel and as it comes out in points (its style sheet's
        // or the HUD's, a part of its size made points): the slide is added to it and it is put back after.
        readonly Dictionary<VisualElement, (StyleTranslate, Vector2)> own = new();

        static Vector2 Own(VisualElement e)
        {
            var t = e.resolvedStyle.translate;
            return new Vector2(float.IsNaN(t.x) ? 0f : t.x, float.IsNaN(t.y) ? 0f : t.y);
        }

        /// <summary>How far a panel is slid out by the bar now (so a HUD that places things by a panel's bounds can take it off).</summary>
        public static Vector2 Pushed(VisualElement panel) => current != null && panel != null && current.pushed.TryGetValue(panel, out var by) ? by : Vector2.zero;

        // Each panel comes in from the side it lies on, and goes out by it: a side panel from the left or the right,
        // a wide one from the top or the foot.
        void Slide()
        {
            float left = 1f - Mathf.SmoothStep(0f, 1f, shown);
            foreach (var hud in huds)
            {
                var root = hud != null ? hud.rootVisualElement : null;
                if (root == null) continue;
                var box = root.worldBound;
                if (box.width <= 0f) continue;
                var parts = root.Query(className: PanelClass).ToList();
                var tools = root.Q(ToolsName); if (tools != null) parts.Add(tools);
                foreach (var e in parts)
                {
                    if (e.ClassListContains(KeepClass) || e.ClassListContains(MenuClass) || e.worldBound.width <= 0f) continue;
                    pushed.TryGetValue(e, out var had);
                    // (A slide not yet a number, given while the panel was first laid out, is none: it stuck.)
                    if (float.IsNaN(had.x) || float.IsNaN(had.y)) had = Vector2.zero;
                    // (Where it lies with no slide given.)
                    var at = e.worldBound; at.position -= had;
                    if (float.IsNaN(at.x) || float.IsNaN(at.y) || float.IsNaN(at.width)) continue;
                    // (Out by the nearest way: a side panel by its side, a strip along the top or the foot by
                    // that edge, whatever its width.)
                    float toLeft = at.xMax - box.xMin, toRight = box.xMax - at.xMin, toTop = at.yMax - box.yMin, toFoot = box.yMax - at.yMin;
                    float least = Mathf.Min(Mathf.Min(toLeft, toRight), Mathf.Min(toTop, toFoot));
                    Vector2 want = least == toLeft ? new Vector2(-(toLeft + 24f), 0f) : least == toRight ? new Vector2(toRight + 24f, 0f)
                        : least == toTop ? new Vector2(0f, -(toTop + 24f)) : new Vector2(0f, toFoot + 24f);
                    // (The view tools go with the side panel they stand beside, by as much: one piece.)
                    if (e == tools)
                        foreach (var p in parts)
                        {
                            if (p == tools || !pushed.TryGetValue(p, out var with) || p.ClassListContains(KeepClass)) continue;
                            var beside = p.worldBound; beside.position -= with;
                            if (beside.width <= 0.6f * box.width && beside.center.x < box.center.x == at.center.x < box.center.x && Mathf.Abs(at.xMin - beside.xMax) < 40f) { want = new Vector2(-(beside.xMax - box.xMin + 24f), 0f); break; }
                        }
                    want *= left; want = new Vector2(Mathf.Round(want.x), Mathf.Round(want.y));
                    if (want == had && pushed.ContainsKey(e)) continue;
                    // (A panel the HUD itself moves by a translate, a strip centred by -50% of its width, keeps it:
                    // the slide is added to it.)
                    if (!pushed.ContainsKey(e)) own[e] = (e.style.translate, Own(e));
                    pushed[e] = want;
                    var mine = own.TryGetValue(e, out var o) ? o : (new StyleTranslate(StyleKeyword.Null), Vector2.zero);
                    if (want == Vector2.zero) e.style.translate = mine.Item1;
                    else { var by = mine.Item2 + want; e.style.translate = new Translate(by.x, by.y); }
                }
            }
            if (pushed.Count > 200) { pushed.Clear(); own.Clear(); }
        }

        // A wide panel that is kept (a strip along the foot, set aside for the side panel) comes to the middle of
        // the view as the other panels go, and back as they come. A narrow one (a side panel kept) stays.
        readonly Dictionary<VisualElement, float> slid = new();
        void Centre()
        {
            float aside = Aside;
            foreach (var hud in huds)
            {
                var root = hud != null ? hud.rootVisualElement : null;
                if (root == null) continue;
                float wide = root.layout.width;
                if (wide <= 0f) continue;
                foreach (var kept in root.Query(className: KeepClass).ToList())
                {
                    if (kept.parent == null || kept.layout.width < 0.4f * wide) continue;
                    // (Where it is laid, without the slide already given: the middle of the view less its own.)
                    float middle = kept.parent.worldBound.x - root.worldBound.x + kept.layout.center.x;
                    float want = Mathf.Round((wide * 0.5f - middle) * (1f - aside));
                    if (slid.TryGetValue(kept, out float had) && had == want) continue;
                    slid[kept] = want;
                    kept.style.translate = new Translate(want, 0f);
                }
            }
            if (slid.Count > 60) slid.Clear();
        }

        /// <summary>The class of a HUD's panels (each gets a Keep box), and the box's name.</summary>
        public const string PanelClass = "panel", KeepBox = "hud-keep-box";

        // A small box at the foot of a panel, with "Keep" by it: ticked, the panel is kept when the panels are
        // hidden (remembered for the scene). A panel the HUD itself marks as kept starts ticked.
        void AddKeepBox(VisualElement panel, string key)
        {
            bool kept = PlayerPrefs.GetInt(key, panel.ClassListContains(KeepClass) ? 1 : 0) != 0;
            panel.EnableInClassList(KeepClass, kept);
            var row = new VisualElement { name = KeepBox, tooltip = "Keep this panel shown when the panels are hidden" };
            var s = row.style;
            s.position = Position.Absolute; s.right = 10; s.bottom = 6; s.flexDirection = FlexDirection.Row; s.alignItems = Align.Center; s.opacity = 0.6f;
            var box = new VisualElement();
            var b = box.style;
            b.width = 14; b.height = 14; b.marginRight = 5;
            b.borderLeftWidth = b.borderRightWidth = b.borderTopWidth = b.borderBottomWidth = 1.5f;
            b.borderLeftColor = b.borderRightColor = b.borderTopColor = b.borderBottomColor = new Color(1f, 1f, 1f, 0.8f);
            b.borderTopLeftRadius = b.borderTopRightRadius = b.borderBottomLeftRadius = b.borderBottomRightRadius = 3;
            var label = new Label("Keep") { pickingMode = PickingMode.Ignore };
            label.style.fontSize = 12; label.style.color = new Color(1f, 1f, 1f, 0.85f);
            label.style.marginLeft = label.style.marginRight = label.style.marginTop = label.style.marginBottom = 0;
            label.style.paddingLeft = label.style.paddingRight = label.style.paddingTop = label.style.paddingBottom = 0;
            void Show() => box.style.backgroundColor = panel.ClassListContains(KeepClass) ? new Color(1f, 1f, 1f, 0.85f) : new Color(0f, 0f, 0f, 0f);
            Show();
            row.RegisterCallback<ClickEvent>(e =>
            {
                bool now = !panel.ClassListContains(KeepClass);
                panel.EnableInClassList(KeepClass, now);
                PlayerPrefs.SetInt(key, now ? 1 : 0);
                Show(); e.StopPropagation();
            });
            row.Add(box); row.Add(label);
            panel.hierarchy.Add(row);
        }

        // A HUD shown or hidden: all of it, or, where a part of it is to be kept, everything but that part and what
        // holds it.
        void Hide(VisualElement e, float shown)
        {
            if (e.ClassListContains(KeepClass)) return;
            if (e.Q(className: KeepClass) != null)
            {
                // (What holds a kept part is itself shown, whatever it was before the part was kept.)
                if (applied.TryGetValue(e, out float held) && held < 1f) { applied[e] = 1f; e.style.opacity = 1f; e.style.display = DisplayStyle.Flex; }
                foreach (var child in e.hierarchy.Children()) Hide(child, shown);
                return;
            }
            // (Set again when a HUD has changed it meanwhile: the bar has the last word, a kept panel stays.)
            var display = shown <= 0.001f ? DisplayStyle.None : DisplayStyle.Flex;
            if (applied.TryGetValue(e, out float was) && Mathf.Approximately(was, shown) && e.style.display == display) return;
            applied[e] = shown;
            // (Seen soon: it is the slide that brings a panel in, not a slow fade.)
            e.style.opacity = Mathf.Clamp01(shown * 3f);
            e.style.display = shown <= 0.001f ? DisplayStyle.None : DisplayStyle.Flex;
        }

        // What the scene has now: its HUDs' documents, its transport, a menu up or not; the bar made when there is a
        // document to take the panel's settings from.
        void Look()
        {
            huds.Clear(); transport = null; view = null; shiftsView = false; spaces.Clear(); turners.Clear();
            foreach (var m in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                // (A lesson not being taught is not the scene's: its transport, view and axes wait until Learn.)
                if (m is IHudLearn l && l.HoldsScene && !l.Learning) continue;
                if (m is IHudShiftedView && m.isActiveAndEnabled) shiftsView = true;
                if (m is IHudTransport t && transport == null) transport = t;
                if (m is IHudView v && view == null) view = v;
                if (m is IHudSpace) spaces.Add(m);
                if (m is IHudViewTurn) turners.Add(m);
                if (m is IHudScene && m.TryGetComponent<UIDocument>(out var doc) && doc != bar && !huds.Contains(doc)) huds.Add(doc);
            }
            menu = false;
            // Learning: a game's menu screens give way to the tour (hidden, and shown again after).
            bool learning = HudLearn.Active;
            foreach (var hud in huds)
            {
                var root = hud.rootVisualElement;
                if (root == null) continue;
                // (The scene's own controls give way to the lesson, kept ones too: its side panels, its top bar and its
                // row of controls. What it draws (a picture in a panel of its own, as Sound's wave) stays to be shown.)
                if (hud.GetComponent<IHudLearn>() == null)
                    foreach (var cls in LearnHides)
                        foreach (var part in root.Query(className: cls).ToList())
                        {
                            if (learning && hudsHidden.Add(part)) part.style.visibility = Visibility.Hidden;
                            else if (!learning && hudsHidden.Remove(part)) part.style.visibility = StyleKeyword.Null;
                        }
                foreach (var screen in root.Query(className: MenuClass).ToList())
                {
                    if (learning && screen.resolvedStyle.display != DisplayStyle.None) { screen.style.display = DisplayStyle.None; menusHidden.Add(screen); }
                    if (!learning && menusHidden.Remove(screen)) screen.style.display = StyleKeyword.Null;
                }
                var shown = root.Q(className: MenuClass);
                if (!learning && shown != null && shown.resolvedStyle.display != DisplayStyle.None) menu = true;
            }
            if (bar == null && huds.Count > 0 && huds[0].panelSettings != null) Make(huds[0]);
            // Each panel of a HUD has its Keep box: ticked, the panel stays when the others are hidden.
            foreach (var hud in huds)
            {
                var root = hud.rootVisualElement;
                if (root == null) continue;
                int n = 0;
                foreach (var panel in root.Query(className: PanelClass).ToList())
                {
                    int index = n++;
                    if (panel.ClassListContains(MenuClass) || panel.hierarchy.childCount == 0) continue;
                    bool has = false;
                    foreach (var child in panel.hierarchy.Children()) if (child.name == KeepBox) { has = true; break; }
                    if (!has) AddKeepBox(panel, $"{KeepKey}.{gameObject.scene.name}.{hud.name}.{index}");
                }
            }
        }

        /// <summary>Where a panel's Keep box is remembered (PlayerPrefs), before the scene's and the panel's names.</summary>
        protected virtual string KeepKey => "Forge.Keep";

        /// <summary>The class a game's menus carry (a title, its rules): shown whatever the bar says.</summary>
        public const string MenuClass = "screen";
        /// <summary>The bar's own class, and its buttons' names: back, play, on, hud.</summary>
        public const string BarClass = "hud-player-bar";

        void Make(UIDocument like)
        {
            // (An object of its own, not a child of the HUD's: a document under another document is drawn inside
            // it, and the bar went away with the panels it is there to bring back.)
            var go = new GameObject("HUD bar");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            bar = go.AddComponent<UIDocument>();
            bar.panelSettings = like.panelSettings;
            bar.sortingOrder = like.sortingOrder + 100f;
            var root = bar.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute; root.style.left = 0; root.style.right = 0; root.style.top = 0; root.style.bottom = 0;
            strip = new VisualElement { name = BarClass };
            strip.AddToClassList(BarClass);
            var s = strip.style;
            s.flexDirection = FlexDirection.Row; s.alignItems = Align.Center;
            s.paddingLeft = s.paddingRight = 6; s.paddingTop = s.paddingBottom = 6;
            s.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 0.82f);
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 12;
            s.borderLeftWidth = s.borderRightWidth = s.borderTopWidth = s.borderBottomWidth = 1;
            s.borderLeftColor = s.borderRightColor = s.borderTopColor = s.borderBottomColor = new Color(1f, 1f, 1f, 0.12f);
            back = Icon("back", "Step back", () => Step(-1), (p, r) => { Bar(p, r, -0.34f); Triangle(p, r, 0.1f, -1f); });
            play = Icon("play", "Pause", () => Playing = !Playing, (p, r) => { if (Playing) { Bar(p, r, -0.2f, 0.16f); Bar(p, r, 0.2f, 0.16f); } else Triangle(p, r, 0.04f, 1f, 0.36f); });
            on = Icon("on", "Step on", () => Step(1), (p, r) => { Triangle(p, r, -0.1f, 1f); Bar(p, r, 0.34f); });
            var gap = new VisualElement(); gap.style.width = 1; gap.style.height = 22; gap.style.marginLeft = gap.style.marginRight = 6; gap.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            eye = Icon("hud", "Show the panels", () => { HudShown = !HudShown; since = delay; }, Panels);
            best = Icon("view", "Best view: the camera back where the scene is best seen from", () => view?.BestView(), CameraIcon);
            learn = Icon("learn", "Learn: how this scene was built, step by step", ToggleLearn, BookIcon);
            strip.Add(back); strip.Add(play); strip.Add(on); strip.Add(gap); strip.Add(best); strip.Add(learn); strip.Add(eye);
            position = new Label("") { pickingMode = PickingMode.Ignore };
            var ps = position.style;
            ps.marginTop = ps.marginBottom = 6; ps.marginLeft = ps.marginRight = 4; ps.fontSize = 13; ps.color = new Color(1f, 1f, 1f, 0.8f); ps.unityTextAlign = TextAnchor.UpperRight;
            axes = new VisualElement { name = "axes", pickingMode = PickingMode.Position, tooltip = "Which way the camera looks: the world's x (red), y (green), z (blue) and, in four dimensions, w (purple). A filled disc is an axis's + end, a ring its - end; the nearer the eye, the brighter. Click an end to look along it, the middle for iso or perspective." };
            axes.RegisterCallback<PointerDownEvent>(e => { if (AxesClicked(e.localPosition)) e.StopPropagation(); });
            // What a click would do, shown under the pointer: the end it would look along ringed, the middle lit.
            axes.RegisterCallback<PointerMoveEvent>(e => { int h = EndAt(e.localPosition, out _); if (h != hovered) { hovered = h; axes.MarkDirtyRepaint(); } });
            axes.RegisterCallback<PointerLeaveEvent>(_ => { if (hovered != -1) { hovered = -1; axes.MarkDirtyRepaint(); } });
            var xs = axes.style;
            xs.marginTop = 8; xs.width = xs.height = AxesSize;
            xs.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 0.72f);
            xs.borderTopLeftRadius = xs.borderTopRightRadius = xs.borderBottomLeftRadius = xs.borderBottomRightRadius = AxesSize * 0.5f;
            xs.borderLeftWidth = xs.borderRightWidth = xs.borderTopWidth = xs.borderBottomWidth = 1;
            xs.borderLeftColor = xs.borderRightColor = xs.borderTopColor = xs.borderBottomColor = new Color(1f, 1f, 1f, 0.14f);
            axes.generateVisualContent += DrawAxes;
            for (int i = 0; i < 4; i++)
            {
                var n = axisNames[i] = new Label("xyzw"[i].ToString()) { pickingMode = PickingMode.Ignore };
                var ns = n.style;
                ns.position = Position.Absolute; ns.width = ns.height = TipRadius * 2f; ns.marginLeft = ns.marginTop = -TipRadius;
                ns.paddingLeft = ns.paddingRight = ns.paddingTop = ns.paddingBottom = 0; ns.marginRight = ns.marginBottom = 0;
                ns.fontSize = 13; ns.unityFontStyleAndWeight = FontStyle.Bold; ns.unityTextAlign = TextAnchor.MiddleCenter; ns.color = new Color(0.05f, 0.06f, 0.08f);
                axes.Add(n);
            }
            // Whether the scene is flat, solid or four-dimensional, under the axes.
            dimensions = new Label("3D") { pickingMode = PickingMode.Position };
            dimensions.RegisterCallback<PointerDownEvent>(e => { if (ToggleIso()) e.StopPropagation(); });
            var ds = dimensions.style;
            ds.marginTop = 6; ds.marginBottom = 2; ds.fontSize = 13; ds.unityFontStyleAndWeight = FontStyle.Bold; ds.letterSpacing = 1;
            ds.color = new Color(1f, 1f, 1f, 0.92f); ds.unityTextAlign = TextAnchor.MiddleCenter;
            ds.paddingLeft = ds.paddingRight = 10; ds.paddingTop = ds.paddingBottom = 2;
            ds.backgroundColor = new Color(0.06f, 0.07f, 0.09f, 0.82f);
            ds.borderTopLeftRadius = ds.borderTopRightRadius = ds.borderBottomLeftRadius = ds.borderBottomRightRadius = 9;
            ds.borderLeftWidth = ds.borderRightWidth = ds.borderTopWidth = ds.borderBottomWidth = 1;
            ds.borderLeftColor = ds.borderRightColor = ds.borderTopColor = ds.borderBottomColor = new Color(1f, 1f, 1f, 0.14f);
            // The bar, the axes and the place in a column at the bar's place: under it, or over it at the foot.
            dock = new VisualElement { pickingMode = PickingMode.Ignore };
            dock.Add(strip); dock.Add(axes); dock.Add(dimensions); dock.Add(position);
            root.Add(dock);
            Dock();
        }

        void Dock()
        {
            docked = place;
            ScreenPlaces.Apply(dock, place, 18f);
            dock.style.flexDirection = ScreenPlaces.Row(place) == 2 ? FlexDirection.ColumnReverse : FlexDirection.Column;
            dock.style.alignItems = ScreenPlaces.Across(place);
            position.style.unityTextAlign = ScreenPlaces.Column(place) == 0 ? TextAnchor.UpperLeft : ScreenPlaces.Column(place) == 1 ? TextAnchor.UpperCenter : TextAnchor.UpperRight;
        }

        const float AxesSize = 96f, TipRadius = 9f, AxisReach = 0.34f;
        static readonly Color[] AxisColours = { new(0.96f, 0.33f, 0.33f), new(0.45f, 0.86f, 0.38f), new(0.36f, 0.58f, 1f), new(0.76f, 0.47f, 1f) };

        /// <summary>Where the world's axis <paramref name="i"/> points in the camera's picture: right and down in
        /// parts of the axes' half size, and how far toward the eye (positive: toward it, drawn over the others).</summary>
        public static Vector3 AxisInView(Quaternion camera, int i)
        {
            var v = Quaternion.Inverse(camera) * (i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward);
            return new Vector3(v.x, -v.y, -v.z);
        }

        int shownDims;
        // The end under the pointer: 0 to 2 an axis's + end, 3 to 5 its - end, 6 the middle, -1 none.
        int hovered = -1;

        int EndAt(Vector2 at, out float sign)
        {
            sign = 1f;
            if (shownDims != 3 || Turner() == null) return -1;
            var r = axes.contentRect; var c = r.center; float len = r.width * AxisReach;
            if ((at - c).magnitude < 9f) return Turner().CanIso ? 6 : -1;
            int best = -1; float bestD = TipRadius + 4f, bestDepth = float.MinValue;
            for (int i = 0; i < 3; i++)
            {
                if (axisAt[i].sqrMagnitude < 1e-4f) continue;
                foreach (float s in new[] { 1f, -1f })
                {
                    var v = axisAt[i] * s;
                    float d = (at - (c + new Vector2(v.x, v.y) * len)).magnitude;
                    // (Two ends under the pointer: the nearer the eye, as drawn on top.)
                    if (d < bestD || (d < TipRadius + 4f && Mathf.Abs(d - bestD) < 2f && v.z > bestDepth)) { best = i; sign = s; bestD = d; bestDepth = v.z; }
                }
            }
            return best < 0 ? -1 : sign > 0f ? best : best + 3;
        }

        IHudViewTurn Turner()
        {
            foreach (var m in turners) if (m != null && m.isActiveAndEnabled) return (IHudViewTurn)m;
            return null;
        }

        bool ToggleIso()
        {
            var t = Turner();
            if (t == null || !t.CanIso || shownDims != 3) return false;
            t.Iso = !t.Iso;
            axesDrawnFor = Vector4.positiveInfinity;   // (drawn again: the middle's cube or square)
            return true;
        }

        // A click on the axes: on an end (the nearest within its disc), look along that axis toward the middle; on the
        // middle, iso or perspective. The world's axes only (a 3D scene), the view the scene's own (IHudViewTurn).
        bool AxesClicked(Vector2 at)
        {
            var t = Turner();
            int end = EndAt(at, out _);
            if (t == null || end < 0) return false;
            if (end == 6) return ToggleIso();
            var axis = end % 3 == 0 ? Vector3.right : end % 3 == 1 ? Vector3.up : Vector3.forward;
            // From that end toward the middle: the + end of x is seen from +x, looking along -x.
            t.LookAlong(end < 3 ? -axis : axis);
            return true;
        }

        static string DimensionsTip(int d) => d == 2 ? "2D: a flat view (the camera is orthographic): two of the world's axes lie across the picture"
            : d == 4 ? "4D: a four-dimensional scene, seen through the slice of it the eye stands in: the w axis (purple) is the fourth way"
            : "3D: a solid scene seen in perspective";

        /// <summary>
        /// The axes to draw now (axisAt, axisCount: in the picture, right and down, toward the eye) and how many
        /// dimensions the scene has: a scene's own space where one is on, else the main camera's (2D orthographic,
        /// its two axes across the picture; 3D in perspective). 0: nothing to draw.
        /// </summary>
        int Axes()
        {
            space = null;
            foreach (var m in spaces) if (m != null && m.isActiveAndEnabled) { space = (IHudSpace)m; break; }
            if (space != null)
            {
                int d = Mathf.Clamp(space.Dimensions, 2, 4);
                axisCount = Mathf.Max(d, 3);
                for (int i = 0; i < 4; i++)
                {
                    var v = i < axisCount ? space.AxisInView(i) : Vector3.zero;
                    axisAt[i] = new Vector3(v.x, -v.y, v.z);
                }
                // (Flat: an axis along the line of sight is not drawn, as for an orthographic camera.)
                if (d == 2) for (int i = 0; i < 3; i++) if (Mathf.Abs(axisAt[i].z) > 0.95f) axisAt[i] = Vector3.zero;
                return d;
            }
            var cam = Camera.main;
            if (cam == null) { axisCount = 0; return 0; }
            var rot = cam.transform.rotation;
            axisCount = 3;
            for (int i = 0; i < 3; i++) axisAt[i] = AxisInView(rot, i);
            axisAt[3] = Vector3.zero;
            if (!cam.orthographic) return 3;
            // (Flat: an axis along the line of sight is not drawn.)
            for (int i = 0; i < 3; i++) if (Mathf.Abs(axisAt[i].z) > 0.95f) axisAt[i] = Vector3.zero;
            return 2;
        }

        // The axes from the middle: a thick line to a filled disc with the axis's letter at its + end, a ring at its
        // - end; all ends drawn farthest first, so the nearer cover the farther, and the farther are dimmer.
        void DrawAxes(MeshGenerationContext ctx)
        {
            var p = ctx.painter2D; var r = axes.contentRect; var c = r.center; float len = r.width * AxisReach;
            var ends = new List<(int axis, float sign, float depth)>();
            for (int i = 0; i < axisCount; i++)
            {
                if (axisAt[i].sqrMagnitude < 1e-4f) continue;
                ends.Add((i, 1f, axisAt[i].z)); ends.Add((i, -1f, -axisAt[i].z));
            }
            ends.Sort((a, b) => a.depth.CompareTo(b.depth));
            var back = new Color(0.06f, 0.07f, 0.09f);
            foreach (var (i, sign, depth) in ends)
            {
                var v = axisAt[i] * sign;
                var tip = c + new Vector2(v.x, v.y) * len;
                // (Farther: mixed toward the background.)
                var colour = Color.Lerp(back, AxisColours[i], Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(depth * 0.5f + 0.5f)));
                p.lineCap = LineCap.Round;
                bool lit = hovered == (sign > 0f ? i : i + 3);
                if (sign > 0f)
                {
                    p.strokeColor = colour; p.lineWidth = 4.5f;
                    p.BeginPath(); p.MoveTo(c); p.LineTo(tip); p.Stroke();
                    p.fillColor = lit ? Color.Lerp(colour, Color.white, 0.25f) : colour;
                    p.BeginPath(); p.Arc(tip, TipRadius * (lit ? 1.18f : 1f), 0f, 360f); p.Fill();
                }
                else
                {
                    p.strokeColor = new Color(colour.r, colour.g, colour.b, 0.55f); p.lineWidth = 2f;
                    p.BeginPath(); p.MoveTo(c); p.LineTo(c + (tip - c) * 0.55f); p.Stroke();
                    p.fillColor = new Color(colour.r * 0.45f, colour.g * 0.45f, colour.b * 0.45f, 0.9f);
                    p.BeginPath(); p.Arc(tip, TipRadius * 0.62f, 0f, 360f); p.Fill();
                    p.strokeColor = colour; p.lineWidth = 2f;
                    p.BeginPath(); p.Arc(tip, TipRadius * 0.62f, 0f, 360f); p.Stroke();
                }
                if (lit)
                {
                    p.strokeColor = Color.white; p.lineWidth = 2f;
                    p.BeginPath(); p.Arc(tip, TipRadius * (sign > 0f ? 1.45f : 1.05f), 0f, 360f); p.Stroke();
                }
            }
            p.fillColor = new Color(1f, 1f, 1f, 0.85f);
            // The middle: a small cube for perspective, a flat square for iso (as Unity's Scene view gizmo), to click.
            var t = Turner();
            if (t != null && t.CanIso && axisCount == 3 && axisAt[2].sqrMagnitude > 1e-4f)
            {
                float h = 5.5f;
                p.fillColor = hovered == 6 ? Color.white : new Color(0.82f, 0.84f, 0.88f, 0.95f); p.strokeColor = new Color(0.06f, 0.07f, 0.09f, 0.9f); p.lineWidth = 1.2f;
                p.BeginPath(); p.MoveTo(c + new Vector2(-h, -h)); p.LineTo(c + new Vector2(h, -h)); p.LineTo(c + new Vector2(h, h)); p.LineTo(c + new Vector2(-h, h)); p.ClosePath(); p.Fill(); p.Stroke();
                if (!t.Iso)
                {
                    // (A cube's top and side behind the square: depth, as perspective has.)
                    float o = 3f;
                    p.fillColor = new Color(0.62f, 0.65f, 0.7f, 0.95f);
                    p.BeginPath(); p.MoveTo(c + new Vector2(-h, -h)); p.LineTo(c + new Vector2(-h + o, -h - o)); p.LineTo(c + new Vector2(h + o, -h - o)); p.LineTo(c + new Vector2(h, -h)); p.ClosePath(); p.Fill(); p.Stroke();
                    p.BeginPath(); p.MoveTo(c + new Vector2(h, -h)); p.LineTo(c + new Vector2(h + o, -h - o)); p.LineTo(c + new Vector2(h + o, h - o)); p.LineTo(c + new Vector2(h, h)); p.ClosePath(); p.Fill(); p.Stroke();
                }
            }
            else { p.BeginPath(); p.Arc(c, 2.5f, 0f, 360f); p.Fill(); }
        }

        // The letters in the + ends' discs, nearer over farther (an axis along the line of sight: its disc, no line).
        void PlaceAxisNames()
        {
            float half = (AxesSize - 2f) * 0.5f, len = (AxesSize - 2f) * AxisReach;
            var order = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                bool shown = i < axisCount && axisAt[i].sqrMagnitude >= 1e-4f;
                axisNames[i].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                if (shown) order.Add(i);
            }
            order.Sort((a, b) => axisAt[a].z.CompareTo(axisAt[b].z));
            foreach (int i in order)
            {
                var v = axisAt[i];
                var name = axisNames[i];
                name.style.left = half + v.x * len; name.style.top = half + v.y * len;
                name.style.opacity = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(v.z * 0.5f + 0.5f));
                name.BringToFront();
            }
        }

        static readonly Color Ink = new(1f, 1f, 1f, 0.9f), Idle = new(0.19f, 0.21f, 0.26f, 0.95f), Lit = new(0.36f, 0.42f, 0.53f, 1f);

        static void Tint(Button b, bool on) => b.style.backgroundColor = on ? Lit : Idle;

        Button Icon(string name, string tip, Action click, Action<Painter2D, Rect> draw)
        {
            var b = new Button(click) { name = name, tooltip = tip, focusable = false, text = "" };
            var s = b.style;
            s.width = 40; s.height = 34; s.marginLeft = s.marginRight = 2; s.marginTop = s.marginBottom = 0;
            s.paddingLeft = s.paddingRight = s.paddingTop = s.paddingBottom = 0;
            s.borderLeftWidth = s.borderRightWidth = s.borderTopWidth = s.borderBottomWidth = 0;
            s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 8;
            s.backgroundColor = Idle;
            var glyph = new VisualElement { pickingMode = PickingMode.Ignore };
            glyph.style.flexGrow = 1;
            glyph.generateVisualContent += ctx => { var p = ctx.painter2D; p.fillColor = Ink; p.strokeColor = Ink; draw(p, glyph.contentRect); };
            b.Add(glyph);
            return b;
        }

        // The drawings, in parts of the button's height round its middle.
        static void Triangle(Painter2D p, Rect r, float at, float way, float size = 0.26f)
        {
            float h = r.height; var c = r.center + new Vector2(at * h, 0f);
            p.BeginPath();
            p.MoveTo(c + new Vector2(-way * size * h * 0.8f, -size * h));
            p.LineTo(c + new Vector2(way * size * h, 0f));
            p.LineTo(c + new Vector2(-way * size * h * 0.8f, size * h));
            p.ClosePath(); p.Fill();
        }

        static void Bar(Painter2D p, Rect r, float at, float width = 0.1f)
        {
            float h = r.height; var c = r.center + new Vector2(at * h, 0f);
            p.BeginPath();
            p.MoveTo(c + new Vector2(-width * h * 0.5f, -0.26f * h)); p.LineTo(c + new Vector2(width * h * 0.5f, -0.26f * h));
            p.LineTo(c + new Vector2(width * h * 0.5f, 0.26f * h)); p.LineTo(c + new Vector2(-width * h * 0.5f, 0.26f * h));
            p.ClosePath(); p.Fill();
        }

        /// <summary>A camera's place and facing as the bar writes them: metres, then degrees left or right of
        /// north (+z) and up or down.</summary>
        public static string PositionText(Vector3 at, Vector3 euler)
        {
            float yaw = Mathf.DeltaAngle(0f, euler.y), pitch = -Mathf.DeltaAngle(0f, euler.x);
            return $"Camera  x {at.x:0.0}  y {at.y:0.0}  z {at.z:0.0} m   turned {yaw:0} deg, {(pitch >= 0f ? "up" : "down")} {Mathf.Abs(pitch):0} deg";
        }

        // A camera: a body, a lens, a finder.
        static void CameraIcon(Painter2D p, Rect r)
        {
            float h = r.height; var c = r.center + new Vector2(0f, 0.03f * h); float w = 0.38f * h, t = 0.22f * h;
            p.BeginPath();
            p.MoveTo(c + new Vector2(-w, -t)); p.LineTo(c + new Vector2(-0.18f * h, -t)); p.LineTo(c + new Vector2(-0.1f * h, -t - 0.1f * h)); p.LineTo(c + new Vector2(0.1f * h, -t - 0.1f * h));
            p.LineTo(c + new Vector2(0.18f * h, -t)); p.LineTo(c + new Vector2(w, -t)); p.LineTo(c + new Vector2(w, t)); p.LineTo(c + new Vector2(-w, t));
            p.ClosePath(); p.Fill();
            p.fillColor = Idle;
            p.BeginPath(); p.Arc(c, 0.13f * h, 0f, 360f); p.Fill();
            p.fillColor = Ink;
        }

        // A panel at the left of a frame: the HUD.
        // Learn: the scene's panels give way to its tour, and come back as they were.
        void ToggleLearn()
        {
            var tour = HudLearn.Current;
            if (tour == null) return;
            bool on = !tour.Learning;
            // (A scene whose pictures are its panels keeps them: only its controls give way, by their class.)
            bool keep = tour.KeepsPanels;
            if (on) { hudBeforeLearn = HudShown; HudShown = keep; }
            else HudShown = hudBeforeLearn;
            tour.Learning = on;
            Look();   // (the menus at once, not at the next look)
        }

        // An open book: two pages from a spine.
        static void BookIcon(Painter2D p, Rect r)
        {
            float h = r.height; var c = r.center + new Vector2(0f, 0.02f * h); float w = 0.36f * h, t = 0.22f * h;
            p.lineWidth = 1.6f; p.lineJoin = LineJoin.Round;
            foreach (float side in new[] { -1f, 1f })
            {
                p.BeginPath();
                p.MoveTo(c + new Vector2(0f, -t + 0.03f * h));
                p.LineTo(c + new Vector2(side * w * 0.45f, -t - 0.04f * h)); p.LineTo(c + new Vector2(side * w, -t + 0.01f * h));
                p.LineTo(c + new Vector2(side * w, t)); p.LineTo(c + new Vector2(side * w * 0.45f, t - 0.05f * h)); p.LineTo(c + new Vector2(0f, t + 0.02f * h));
                p.ClosePath(); p.Stroke();
            }
            p.BeginPath(); p.MoveTo(c + new Vector2(0f, -t + 0.03f * h)); p.LineTo(c + new Vector2(0f, t + 0.02f * h)); p.Stroke();
        }

        static void Panels(Painter2D p, Rect r)
        {
            float h = r.height; var c = r.center; float w = 0.42f * h, t = 0.27f * h;
            p.lineWidth = 1.6f;
            p.BeginPath();
            p.MoveTo(c + new Vector2(-w, -t)); p.LineTo(c + new Vector2(w, -t)); p.LineTo(c + new Vector2(w, t)); p.LineTo(c + new Vector2(-w, t));
            p.ClosePath(); p.Stroke();
            p.BeginPath();
            p.MoveTo(c + new Vector2(-w, -t)); p.LineTo(c + new Vector2(-w * 0.3f, -t)); p.LineTo(c + new Vector2(-w * 0.3f, t)); p.LineTo(c + new Vector2(-w, t));
            p.ClosePath(); p.Fill();
        }
    }

    /// <summary>A game's HUD (a UI document with its panels): the player bar shows and hides its panels, and a scene
    /// that has one and no bar is given a bar in Play.</summary>
    public interface IHudScene { }

    /// <summary>
    /// A scene's own space, for the bar's axes: how many dimensions it has, and where each of its axes points in the
    /// picture. A component that draws a space the camera alone cannot tell (a four-dimensional room seen through
    /// its slice) has it; without one the bar takes the main camera's: 2D when it is orthographic, 3D when not.
    /// </summary>
    public interface IHudSpace
    {
        /// <summary>2, 3 or 4.</summary>
        int Dimensions { get; }
        /// <summary>The world's axis <paramref name="axis"/> (0 x, 1 y, 2 z, 3 w) in the picture: x right, y up, z
        /// toward the eye; its length is how much of it the view shows (1: all of it).</summary>
        Vector3 AxisInView(int axis);
    }

    /// <summary>
    /// A view the bar's axes can turn: a click on an axis's end looks along it (from that end toward the middle), a
    /// click on the middle (or the 2D / 3D badge) changes perspective for iso, an orthographic view, where the
    /// scene can be drawn so.
    /// </summary>
    public interface IHudViewTurn
    {
        /// <summary>Turns the view to look the way <paramref name="direction"/> goes (world space), eased.</summary>
        void LookAlong(Vector3 direction);
        /// <summary>Whether iso can be had now (a scene that cannot be drawn orthographically: no).</summary>
        bool CanIso { get; }
        /// <summary>Orthographic (iso) or perspective.</summary>
        bool Iso { get; set; }
    }

    /// <summary>
    /// A scene's step-by-step teaching, shown by the bar's Learn button: a tour (a <see cref="HudTour"/> over the
    /// scene) or a lesson of the scene's own. Registered while enabled (<see cref="HudLearn.Current"/>).
    /// </summary>
    public interface IHudLearn
    {
        /// <summary>Shown now (the scene's own panels hidden meanwhile).</summary>
        bool Learning { get; set; }
        /// <summary>Learn leaves the scene's panels shown (its pictures are in them) and hides only its controls.</summary>
        bool KeepsPanels => false;
        /// <summary>A lesson with a transport, a view and axes of its own: the bar takes them only while it is shown
        /// (a tour over the scene drives the scene's own: no).</summary>
        bool HoldsScene => true;
    }

    /// <summary>
    /// A scene that teaches through its own guide (its pages are its steps, always shown): it needs no tour and
    /// the bar shows no Learn button for it.
    /// </summary>
    public interface IHudGuide { }

    /// <summary>The open scene's teaching, if it has one.</summary>
    public static class HudLearn
    {
        public static IHudLearn Current { get; private set; }
        /// <summary>Whether the scene is being taught now (a scene's own controls give way to the lesson).</summary>
        public static bool Active => Current != null && Current.Learning;
        public static void Register(IHudLearn learn) => Current = learn;
        public static void Unregister(IHudLearn learn) { if (Current == learn) Current = null; }
    }
}
