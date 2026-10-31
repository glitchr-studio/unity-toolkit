// Assets/Editor/SceneToolbarScroll.cs
//
// Scroll the Scene view's docked toolbars when they do not fit. Standalone: drop this file into any project's Editor
// folder; it changes nothing else.
//
// Unity lays a docked toolbar out at its full length and cuts it at the window's edges: with the Scene view narrower
// than its buttons, those past either end cannot be reached. Over a toolbar, a swipe along it now slides it - left and
// right for the top and bottom bars, up and down for the side ones (Shift + wheel for left and right on a mouse) -
// never further than its ends.
//
// On or off per project: Tools > Scene Toolbar Scroll > Enabled.
#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

[InitializeOnLoad]
static class SceneToolbarScroll
{
    const string MenuPath = "Tools/Scene Toolbar Scroll/Enabled";
    const string ToolbarClass = "overlay-toolbar-area";   // Unity's docked toolbar containers (overlay-toolbar__top, __left...)
    const string HorizontalClass = "unity-overlay-container-horizontal";
    const float PixelsPerLine = 12f;                      // a wheel notch is about 3 lines

    static readonly HashSet<VisualElement> s_Hooked = new HashSet<VisualElement>();
    static readonly Dictionary<VisualElement, float> s_Offset = new Dictionary<VisualElement, float>();
    static double s_NextScan;

    static string PrefKey
    {
        get
        {
            uint h = 2166136261;   // per project: the project path, hashed
            foreach (char c in Application.dataPath) { h ^= c; h *= 16777619; }
            return "SceneToolbarScroll.Enabled." + h.ToString("x8");
        }
    }

    static bool Enabled
    {
        get => EditorPrefs.GetBool(PrefKey, true);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    static SceneToolbarScroll()
    {
        EditorApplication.update -= Scan;
        EditorApplication.update += Scan;
        EditorApplication.delayCall += () => Menu.SetChecked(MenuPath, Enabled);
    }

    [MenuItem(MenuPath)]
    static void Toggle()
    {
        Enabled = !Enabled;
        Menu.SetChecked(MenuPath, Enabled);
        if (!Enabled)
            foreach (var bar in s_Hooked) Apply(bar, 0f);   // back where Unity put it
    }

    [MenuItem(MenuPath, true)]
    static bool ToggleValidate() { Menu.SetChecked(MenuPath, Enabled); return true; }

    /// <summary>Twice a second, hooks the toolbars of Scene views opened or rebuilt since (a docked toolbar's container
    /// is rebuilt with its window).</summary>
    static void Scan()
    {
        if (EditorApplication.timeSinceStartup < s_NextScan) return;
        s_NextScan = EditorApplication.timeSinceStartup + 0.5;
        s_Hooked.RemoveWhere(e => e.panel == null);
        foreach (var key in new List<VisualElement>(s_Offset.Keys)) if (key.panel == null) s_Offset.Remove(key);
        foreach (SceneView view in SceneView.sceneViews)
        {
            var root = view.rootVisualElement;
            while (root.parent != null) root = root.parent;
            root.Query(className: ToolbarClass).ForEach(Hook);
        }
    }

    static void Hook(VisualElement bar)
    {
        if (!s_Hooked.Add(bar)) return;
        bar.RegisterCallback<WheelEvent>(e => OnWheel(bar, e), TrickleDown.TrickleDown);
        bar.RegisterCallback<GeometryChangedEvent>(_ => Apply(bar, Offset(bar)));   // resized: stay within its ends
    }

    static bool Horizontal(VisualElement bar) => bar.ClassListContains(HorizontalClass);

    static float Offset(VisualElement bar) => s_Offset.TryGetValue(bar, out var o) ? o : 0f;

    static void OnWheel(VisualElement bar, WheelEvent e)
    {
        if (!Enabled || !Range(bar, out _, out _)) return;   // it fits: the wheel does what it did
        // Along the bar only: left/right (x) for a top or bottom bar, up/down (y) for a side one. The other axis passes
        // through. A mouse wheel gives x with Shift held.
        float d = Horizontal(bar) ? e.delta.x : e.delta.y;
        if (Mathf.Approximately(d, 0f)) return;
        Apply(bar, Offset(bar) - d * PixelsPerLine);
        e.StopImmediatePropagation();   // not the Scene view's zoom
    }

    /// <summary>How far the toolbar's content may slide: from its far end at the bar's far edge to its near end at
    /// the near edge. False when the content fits.</summary>
    static bool Range(VisualElement bar, out float min, out float max)
    {
        bool h = Horizontal(bar);
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (var child in bar.Children())
        {
            var r = child.layout;   // laid out before our translation
            if (float.IsNaN(r.width) || float.IsNaN(r.height)) continue;
            lo = Mathf.Min(lo, h ? r.xMin : r.yMin);
            hi = Mathf.Max(hi, h ? r.xMax : r.yMax);
        }
        float size = h ? bar.layout.width : bar.layout.height;
        min = Mathf.Min(0f, size - hi);
        max = Mathf.Max(0f, -lo);
        return lo < hi && hi - lo > size + 0.5f;
    }

    static void Apply(VisualElement bar, float offset)
    {
        if (Range(bar, out float min, out float max)) offset = Mathf.Clamp(offset, min, max);
        else offset = 0f;
        s_Offset[bar] = offset;
        bool h = Horizontal(bar);
        foreach (var child in bar.Children())
            child.style.translate = new Translate(h ? offset : 0f, h ? 0f : offset);
    }
}
#endif
