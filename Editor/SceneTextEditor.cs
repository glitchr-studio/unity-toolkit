// Assets/Editor/SceneTextEditor.cs
//
// Edit TextMeshPro text right in the Scene view, as a drawing program's text tool does. Standalone: drop this file into any
// project's Editor folder; it changes neither TextMeshPro nor any importer. Unity 2021.2+ (it uses a Scene view overlay).
//
//   Hover             a hand over a text that can be picked; the text cursor over the one being edited.
//   Click a text      selects that text (the TMP itself); drag it to move it, snapped to the other elements. With
//                     the Rect tool its corners and edges resize it, as Unity's own handles do.
//   Double click      edits it, the caret at the nearest character. While editing: a click moves the caret, a drag or
//                     Shift selects, a double click selects a word, Cmd/Ctrl+A everything.
//   Type              the TMP text changes as you type: Backspace, Delete, arrows (Shift: select), Home/End, Up/Down,
//                     Shift+Enter a new line, Cmd/Ctrl+C/X/V. The caret steps over rich-text tags.
//   Enter, Tab,       end the edit. Escape cancels it.
//   click out
//   Cmd/Ctrl+Z        one edit is one Undo step.
//   Text toolbar      in the Scene view while a text is selected or edited: bold, italic, underline, alignment, font,
//                     size, colour. On a selected part of the text, bold/italic/underline, size and colour wrap it in
//                     rich-text tags; otherwise they set the whole text. The font is always the whole text's.
//   Snapping          a text moved here, or with the Move or Rect tool, snaps its edges and centre to those of the
//                     other elements in view, with guide lines (Ctrl/Cmd held: no snapping).
//
// The mouse is read in SceneView.beforeSceneGui, ahead of Unity's selection and tools: from duringSceneGui, Unity had
// already taken every click (it selected the text's prefab root and framed it on a double click).
//
// Per project, under Tools > Scene Text Editor: Enabled, and Snap to Other Elements.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

[InitializeOnLoad]
static class SceneTextEditor
{
    const string MenuPath = "Tools/Scene Text Editor/Enabled";
    const string SnapMenuPath = "Tools/Scene Text Editor/Snap to Other Elements";

    static string ProjectHash
    {
        get
        {
            uint h = 2166136261;   // per project: the project path, hashed
            foreach (char c in Application.dataPath) { h ^= c; h *= 16777619; }
            return h.ToString("x8");
        }
    }

    internal static bool Enabled
    {
        get => EditorPrefs.GetBool("SceneTextEditor.Enabled." + ProjectHash, true);
        set => EditorPrefs.SetBool("SceneTextEditor.Enabled." + ProjectHash, value);
    }

    static bool SnapEnabled
    {
        get => EditorPrefs.GetBool("SceneTextEditor.Snap." + ProjectHash, true);
        set => EditorPrefs.SetBool("SceneTextEditor.Snap." + ProjectHash, value);
    }

    static TMP_Text s_Text;        // the text being edited, null when none
    static int s_Caret;            // insertion point, an index into the text (tags included)
    static int s_Anchor;           // the other end of the selection; == s_Caret when nothing is selected
    static int s_UndoGroup;
    static double s_BlinkStart;
    static bool s_Dragging;        // selecting with the mouse
    static readonly List<TMP_Text> s_Targets = new List<TMP_Text>();   // what the text toolbar acts on

    static SceneTextEditor()
    {
        SceneView.beforeSceneGui -= OnBeforeSceneGui;
        SceneView.beforeSceneGui += OnBeforeSceneGui;
        SceneView.duringSceneGui -= OnSceneGui;
        SceneView.duringSceneGui += OnSceneGui;
        Selection.selectionChanged -= OnSelectionChanged;
        Selection.selectionChanged += OnSelectionChanged;
        AssemblyReloadEvents.beforeAssemblyReload -= EndOnReload;
        AssemblyReloadEvents.beforeAssemblyReload += EndOnReload;
        EditorApplication.delayCall += () =>
        {
            Menu.SetChecked(MenuPath, Enabled); Menu.SetChecked(SnapMenuPath, SnapEnabled);
            RefreshTargets();
        };
    }

    static void EndOnReload() => End(true);   // a script reload would drop the edit half-way

    [MenuItem(MenuPath)]
    static void Toggle()
    {
        Enabled = !Enabled;
        Menu.SetChecked(MenuPath, Enabled);
        if (!Enabled) End(true);
        SceneView.RepaintAll();
    }

    [MenuItem(MenuPath, true)]
    static bool ToggleValidate() { Menu.SetChecked(MenuPath, Enabled); return true; }

    [MenuItem(SnapMenuPath)]
    static void ToggleSnap() { SnapEnabled = !SnapEnabled; Menu.SetChecked(SnapMenuPath, SnapEnabled); }

    [MenuItem(SnapMenuPath, true)]
    static bool ToggleSnapValidate() { Menu.SetChecked(SnapMenuPath, SnapEnabled); return true; }

    static void OnSelectionChanged()
    {
        // Selecting something else ends the edit (our own selection of the label is set before editing starts).
        if (s_Text != null)
        {
            var sel = Selection.activeGameObject;
            if (sel == null || sel != s_Text.gameObject) End(true);
        }
        RefreshTargets();
    }

    /// <summary>The texts the toolbar acts on: the one edited, else those of the selection - a selected text, or the
    /// texts directly inside a selected label.</summary>
    internal static List<TMP_Text> Targets
    {
        get
        {
            s_Targets.RemoveAll(t => t == null);
            if (s_Text != null && (s_Targets.Count != 1 || s_Targets[0] != s_Text)) { s_Targets.Clear(); s_Targets.Add(s_Text); }
            return s_Targets;
        }
    }

    static void RefreshTargets()
    {
        s_Targets.Clear();
        if (s_Text != null) { s_Targets.Add(s_Text); return; }
        foreach (var go in Selection.gameObjects)
        {
            if (go.TryGetComponent<TMP_Text>(out var own)) { s_Targets.Add(own); continue; }
            foreach (Transform child in go.transform)
                if (child.TryGetComponent<TMP_Text>(out var t)) s_Targets.Add(t);
        }
    }

    static int s_Id = "SceneTextEditor".GetHashCode();
    static TMP_Text s_Press;          // the text a click went down on, not edited: a drag moves it
    static Vector3 s_PressWorld, s_PressStart;
    static bool s_Moved;

    /// <summary>The mouse and the keys, before Unity's selection and tools see them.</summary>
    static void OnBeforeSceneGui(SceneView view)
    {
        if (!Enabled) return;
        var e = Event.current;
        int id = GUIUtility.GetControlID(s_Id, FocusType.Keyboard);

        if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
        {
            var text = HitText(view, e.mousePosition, out _);
            if (s_Text != null && text == s_Text)
            {
                // In the text being edited: the caret there, Shift extends the selection, a double click takes a word.
                int at = CaretAt(text, e.mousePosition);
                if (e.clickCount == 2) SelectWord(at);
                else { s_Caret = at; if (!e.shift) s_Anchor = at; }
                s_Dragging = true;
                Take(id, e);
                return;
            }
            if (s_Text != null) End(true);                     // a click anywhere else ends the edit
            if (text == null) return;                          // empty space: Unity's
            // A double click on a text always edits it, even on the Move gizmo that sits at its pivot, in its middle; a
            // single click or a drag on a gizmo or a resize handle stays Unity's.
            if (e.clickCount < 2 && OverToolHandle(view, e.mousePosition)) return;
            if (e.clickCount >= 2)
            {
                Begin(text);
                s_Caret = s_Anchor = CaretAt(text, e.mousePosition);
                s_Dragging = true;
                Take(id, e);
                return;
            }
            // ONE CLICK SELECTS THE TEXT ITSELF (Shift or Cmd/Ctrl: adds or removes it, as Unity's click does); a drag
            // from it moves it.
            if (e.shift || EditorGUI.actionKey)
            {
                var sel = new List<Object>(Selection.objects);
                if (!sel.Remove(text.gameObject)) sel.Add(text.gameObject);
                Selection.objects = sel.ToArray();
            }
            else if (Selection.activeGameObject != text.gameObject) Selection.activeGameObject = text.gameObject;
            s_Press = text; s_Moved = false;
            s_PressStart = text.transform.position;
            s_PressWorld = OnPlane(text.transform, e.mousePosition);
            Take(id, e);
            return;
        }
        if (e.type == EventType.MouseDrag && GUIUtility.hotControl == id)
        {
            if (s_Text != null && s_Dragging) s_Caret = CaretAt(s_Text, e.mousePosition);
            else if (s_Press != null) MoveText(view, s_Press, e);
            s_BlinkStart = EditorApplication.timeSinceStartup;
            e.Use();
            return;
        }
        if (e.type == EventType.MouseUp && GUIUtility.hotControl == id)
        {
            GUIUtility.hotControl = 0;
            s_Dragging = false; s_Press = null; s_Guides.Clear();
            e.Use();
            return;
        }
        if (s_Text != null && e.type == EventType.KeyDown)
        {
            // While editing, keys are ours: the Scene view's one-key shortcuts (W, E, R, F...) stay quiet.
            EditorGUIUtility.editingTextField = true;
            HandleKey(e);
        }
    }

    static void Take(int id, Event e)
    {
        s_BlinkStart = EditorApplication.timeSinceStartup;
        GUIUtility.hotControl = id;
        GUIUtility.keyboardControl = id;
        e.Use();
    }

    /// <summary>Drawing: the edited text's box, its selection and caret; snapping a text moved by Unity's tools.</summary>
    static void OnSceneGui(SceneView view)
    {
        if (!Enabled) return;
        var e = Event.current;
        Snap(view, e);
        if (e.type == EventType.Repaint)
        {
            Handles.color = new Color(1f, 0.2f, 0.8f, 1f);
            foreach (var (a, b) in s_Guides) Handles.DrawDottedLine(a, b, 4f);
        }
        if (e.type == EventType.Repaint) Cursors(view);
        if (s_Text == null) return;
        EditorGUIUtility.editingTextField = true;
        // No box of ours round the text: Unity's selection frame is already there (Marco: "why a pink frame when there
        // is the yellow one already?"). The selection and the caret only.
        if (e.type == EventType.Repaint) { DrawSelection(); DrawCaret(view); }
        view.Repaint();   // the caret blinks
    }

    // ── which text is under the mouse ────────────────────────────────────────────────────────────────────────────────

    static TMP_Text[] s_All = new TMP_Text[0];
    static double s_AllAt = -1;

    /// <summary>The texts of the open scenes (or of the prefab being edited), found again at most once a second.</summary>
    static void RefreshAll()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now - s_AllAt <= 1.0) return;
        s_AllAt = now;
        var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
        s_All = stage != null
            ? stage.prefabContentsRoot.GetComponentsInChildren<TMP_Text>()
#if UNITY_6000_5_OR_NEWER   // the sort-mode overloads are deprecated from 6000.5
            : Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude);
#else
            : Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
#endif
    }

    /// <summary>The text under <paramref name="gui"/>: the nearest one whose box (its characters, or its rect when it is
    /// empty) the mouse ray crosses. Found here rather than by Unity's picking, which answers with the prefab root.</summary>
    static TMP_Text HitText(SceneView view, Vector2 gui, out float distance)
    {
        distance = float.MaxValue;
        RefreshAll();
        var ray = HandleUtility.GUIPointToWorldRay(gui);
        TMP_Text best = null;
        foreach (var t in s_All)
        {
            if (t == null || !t.isActiveAndEnabled || (t.hideFlags & HideFlags.HideInHierarchy) != 0) continue;
            var tr = t.transform;
            var plane = new Plane(tr.forward, tr.position);
            if (!plane.Raycast(ray, out float d) || d >= distance) continue;
            var local = tr.InverseTransformPoint(ray.GetPoint(d));
            var b = t.textBounds;
            Rect box = b.size.x > 0f || b.size.y > 0f
                ? new Rect(b.min.x, b.min.y, b.size.x, b.size.y)
                : t.rectTransform.rect;
            float pad = Mathf.Max(box.height * 0.1f, 1e-4f);
            box.xMin -= pad; box.xMax += pad; box.yMin -= pad; box.yMax += pad;
            if (!box.Contains(new Vector2(local.x, local.y))) continue;
            best = t; distance = d;
        }
        return best;
    }

    /// <summary>Where the mouse is on the text's own plane, in world space.</summary>
    static Vector3 OnPlane(Transform tr, Vector2 gui)
    {
        var ray = HandleUtility.GUIPointToWorldRay(gui);
        var plane = new Plane(tr.forward, tr.position);
        return plane.Raycast(ray, out float d) ? ray.GetPoint(d) : tr.position;
    }

    /// <summary>Whether the mouse is on one of Unity's own handles for the selection: the Rect tool's corners and edges
    /// (resizing), or the Move/Rotate/Scale gizmo round the pivot. Those clicks stay Unity's.</summary>
    static bool OverToolHandle(SceneView view, Vector2 mouse)
    {
        var sel = Selection.activeTransform;
        if (sel == null || Tools.current == Tool.View || Tools.current == Tool.None) return false;
        if (Tools.current == Tool.Rect || Tools.current == Tool.Transform)
        {
            if (sel is RectTransform rt)
            {
                var c = new Vector3[4];
                rt.GetWorldCorners(c);
                for (int i = 0; i < 4; i++)
                {
                    var p = HandleUtility.WorldToGUIPoint(c[i]);
                    var m = HandleUtility.WorldToGUIPoint((c[i] + c[(i + 1) % 4]) * 0.5f);
                    if (Vector2.Distance(p, mouse) < 10f || Vector2.Distance(m, mouse) < 10f) return true;
                }
            }
            if (Tools.current == Tool.Rect) return false;
        }
        // The Move, Rotate and Scale gizmos sit round the handle position, about 80 points across.
        return Vector2.Distance(HandleUtility.WorldToGUIPoint(Tools.handlePosition), mouse) < 70f;
    }

    /// <summary>A text dragged here: it follows the mouse on its own plane, snapped to the other elements.</summary>
    static void MoveText(SceneView view, TMP_Text t, Event e)
    {
        var tr = t.transform;
        var now = OnPlane(tr, e.mousePosition);
        if (!s_Moved)
        {
            if ((HandleUtility.WorldToGUIPoint(now) - HandleUtility.WorldToGUIPoint(s_PressWorld)).sqrMagnitude < 9f) return;   // a click, not yet a drag
            Undo.RecordObject(tr, "Move Text");
            s_Moved = true;
        }
        tr.position = s_PressStart + (now - s_PressWorld);
        if (SnapEnabled && !e.control && !e.command) ApplySnap(view, tr);
        else s_Guides.Clear();
    }

    static void Begin(TMP_Text text)
    {
        s_Text = text;
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Edit Text");
        s_UndoGroup = Undo.GetCurrentGroup();
        Undo.RecordObject(text, "Edit Text");
        Selection.activeGameObject = text.gameObject;
        RefreshTargets();
    }

    /// <summary>Ends the edit: kept, or undone (Escape) - through Undo, so nothing of it stays in the history.</summary>
    static void End(bool keep)
    {
        if (s_Text == null) return;
        var t = s_Text;
        s_Text = null;
        s_Dragging = false;
        EditorGUIUtility.editingTextField = false;
        if (keep) Undo.CollapseUndoOperations(s_UndoGroup);
        else { Undo.RevertAllDownToGroup(s_UndoGroup); if (t != null) t.ForceMeshUpdate(); }
        RefreshTargets();
        SceneView.RepaintAll();
    }

    // ── caret stops: between visible characters, never inside a tag ─────────────────────────────────────────────────────

    /// <summary>Where the caret can stand: before each character, and after the last one (inside a closing tag that
    /// follows it, so typing at the end keeps its style).</summary>
    static List<int> Stops(TMP_Text t)
    {
        var info = t.textInfo;
        var stops = new List<int>();
        if (info == null || info.characterCount == 0) { stops.Add(0); return stops; }
        for (int i = 0; i < info.characterCount; i++) stops.Add(info.characterInfo[i].index);
        var last = info.characterInfo[info.characterCount - 1];
        stops.Add(last.index + Mathf.Max(1, last.stringLength));
        return stops.Distinct().OrderBy(x => x).ToList();
    }

    static int Prev(TMP_Text t, int at) { var s = Stops(t); int p = s[0]; foreach (var x in s) { if (x >= at) break; p = x; } return p; }
    static int Next(TMP_Text t, int at) { var s = Stops(t); foreach (var x in s) if (x > at) return x; return s[s.Count - 1]; }

    static (int lo, int hi) Sel => (Mathf.Min(s_Caret, s_Anchor), Mathf.Max(s_Caret, s_Anchor));
    static bool HasSelection => s_Text != null && s_Caret != s_Anchor;

    /// <summary>The character whose own span starts at or after <paramref name="at"/> (forward) or before it.</summary>
    static int CharIndex(TMP_Text t, int at, bool forward)
    {
        var info = t.textInfo;
        if (info == null) return -1;
        if (forward) { for (int i = 0; i < info.characterCount; i++) if (info.characterInfo[i].index >= at) return i; return -1; }
        for (int i = info.characterCount - 1; i >= 0; i--) if (info.characterInfo[i].index < at) return i;
        return -1;
    }

    static void HandleKey(Event e)
    {
        var t = s_Text;
        string s = t.text ?? "";
        s_Caret = Mathf.Clamp(s_Caret, 0, s.Length); s_Anchor = Mathf.Clamp(s_Anchor, 0, s.Length);
        bool cmd = e.command || e.control;
        void Move(int to) { s_Caret = to; if (!e.shift) s_Anchor = to; }
        switch (e.keyCode)
        {
            case KeyCode.Return:
            case KeyCode.KeypadEnter:
                if (e.shift) { Insert("\n"); break; }
                End(true); e.Use(); return;
            case KeyCode.Tab: End(true); e.Use(); return;
            case KeyCode.Escape: End(false); e.Use(); return;
            case KeyCode.A when cmd: { var st = Stops(t); s_Anchor = st[0]; s_Caret = st[st.Count - 1]; break; }
            case KeyCode.C when cmd: if (HasSelection) EditorGUIUtility.systemCopyBuffer = Visible(t, Sel.lo, Sel.hi); break;
            case KeyCode.X when cmd: if (HasSelection) { EditorGUIUtility.systemCopyBuffer = Visible(t, Sel.lo, Sel.hi); DeleteSelection(); } break;
            case KeyCode.V when cmd:
                var paste = (EditorGUIUtility.systemCopyBuffer ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
                if (paste.Length > 0) Insert(paste);
                break;
            case KeyCode.Backspace:
                if (HasSelection) DeleteSelection();
                else { int k = CharIndex(t, s_Caret, false); if (k >= 0) RemoveChar(k); }
                break;
            case KeyCode.Delete:
                if (HasSelection) DeleteSelection();
                else { int k = CharIndex(t, s_Caret, true); if (k >= 0) RemoveChar(k); }
                break;
            case KeyCode.LeftArrow: Move(HasSelection && !e.shift ? Sel.lo : Prev(t, s_Caret)); break;
            case KeyCode.RightArrow: Move(HasSelection && !e.shift ? Sel.hi : Next(t, s_Caret)); break;
            case KeyCode.Home: Move(LineEnd(t, s_Caret, false)); break;
            case KeyCode.End: Move(LineEnd(t, s_Caret, true)); break;
            case KeyCode.UpArrow: Move(LineStep(t, s_Caret, -1)); break;
            case KeyCode.DownArrow: Move(LineStep(t, s_Caret, +1)); break;
            case KeyCode.Z when cmd:
                // Undo while editing: end the edit, then let Unity undo it as one step.
                End(true); return;
            default:
                if (cmd) return;   // other shortcuts (save...) pass through
                char c = e.character;
                if (c == '\0' || c == '\n' || c == '\r') return;
                if (!char.IsControl(c)) Insert(c.ToString());
                break;
        }
        s_BlinkStart = EditorApplication.timeSinceStartup;
        e.Use();
    }

    static void Insert(string add)
    {
        if (HasSelection) DeleteSelection();
        string s = s_Text.text ?? "";
        s_Caret = Mathf.Clamp(s_Caret, 0, s.Length);
        Apply(s_Text, s.Insert(s_Caret, add));
        s_Caret += add.Length;
        s_Anchor = s_Caret;
    }

    static void DeleteSelection()
    {
        var (lo, hi) = Sel;
        string s = s_Text.text ?? "";
        hi = Mathf.Min(hi, s.Length);
        if (hi > lo) Apply(s_Text, s.Remove(lo, hi - lo));
        s_Caret = s_Anchor = lo;
    }

    /// <summary>Removes one character, its own span only: the tags round it stay.</summary>
    static void RemoveChar(int k)
    {
        var ch = s_Text.textInfo.characterInfo[k];
        string s = s_Text.text ?? "";
        int len = Mathf.Clamp(Mathf.Max(1, ch.stringLength), 0, s.Length - ch.index);
        if (len > 0) Apply(s_Text, s.Remove(ch.index, len));
        s_Caret = s_Anchor = ch.index;
    }

    /// <summary>The characters between two stops, without their tags.</summary>
    static string Visible(TMP_Text t, int lo, int hi)
    {
        var info = t.textInfo; var sb = new System.Text.StringBuilder();
        for (int i = 0; i < info.characterCount; i++)
        {
            var ch = info.characterInfo[i];
            if (ch.index >= lo && ch.index < hi) sb.Append(ch.character);
        }
        return sb.ToString();
    }

    static void SelectWord(int at)
    {
        var info = s_Text.textInfo;
        int k = CharIndex(s_Text, at, true);
        if (k < 0) k = info.characterCount - 1;
        if (k < 0) return;
        bool Word(int i) => i >= 0 && i < info.characterCount && char.IsLetterOrDigit(info.characterInfo[i].character);
        if (!Word(k) && Word(k - 1)) k--;
        int a = k, b = k;
        while (Word(a - 1)) a--;
        while (Word(b + 1)) b++;
        s_Anchor = info.characterInfo[a].index;
        var last = info.characterInfo[b];
        s_Caret = last.index + Mathf.Max(1, last.stringLength);
    }

    /// <summary>The start or the end of the line the caret is on.</summary>
    static int LineEnd(TMP_Text t, int at, bool end)
    {
        var info = t.textInfo;
        if (info == null || info.characterCount == 0) return at;
        int k = Mathf.Clamp(CharIndex(t, at, true) < 0 ? info.characterCount - 1 : CharIndex(t, at, true), 0, info.characterCount - 1);
        var line = info.lineInfo[info.characterInfo[k].lineNumber];
        if (!end) return info.characterInfo[line.firstCharacterIndex].index;
        var last = info.characterInfo[line.lastCharacterIndex];
        return last.character == '\n' ? last.index : last.index + Mathf.Max(1, last.stringLength);
    }

    /// <summary>The stop on the line above or below nearest to the caret's x.</summary>
    static int LineStep(TMP_Text t, int at, int dir)
    {
        var info = t.textInfo;
        if (info == null || info.characterCount == 0 || info.lineCount < 2) return dir < 0 ? Stops(t)[0] : Stops(t).Last();
        var (top, _) = CaretLine(t, at);
        int k = CharIndex(t, at, true); if (k < 0) k = info.characterCount - 1;
        int line = info.characterInfo[k].lineNumber + dir;
        if (line < 0) return Stops(t)[0];
        if (line >= info.lineCount) return Stops(t).Last();
        int best = at; float bestD = float.MaxValue;
        foreach (var s in Stops(t))
        {
            int c = CharIndex(t, s, true); if (c < 0) c = info.characterCount - 1;
            if (info.characterInfo[c].lineNumber != line) continue;
            float d = Mathf.Abs(CaretLine(t, s).top.x - top.x);
            if (d < bestD) { bestD = d; best = s; }
        }
        return best;
    }

    internal static void Apply(TMP_Text t, string value)
    {
        Undo.RecordObject(t, "Edit Text");
        t.text = value;
        t.ForceMeshUpdate();
        EditorUtility.SetDirty(t);
        if (PrefabUtility.IsPartOfPrefabInstance(t)) PrefabUtility.RecordPrefabInstancePropertyModifications(t);
    }

    /// <summary>The caret stop nearest to the click.</summary>
    static int CaretAt(TMP_Text t, Vector2 guiPoint)
    {
        t.ForceMeshUpdate();
        var info = t.textInfo;
        if (info == null || info.characterCount == 0) return (t.text ?? "").Length;
        var ray = HandleUtility.GUIPointToWorldRay(guiPoint);
        var plane = new Plane(t.transform.forward, t.transform.position);
        if (!plane.Raycast(ray, out float d)) return Stops(t).Last();
        Vector3 local = t.transform.InverseTransformPoint(ray.GetPoint(d));
        int best = Stops(t).Last(); float bestDist = float.MaxValue;
        foreach (var s in Stops(t))
        {
            var (top, bottom) = CaretLine(t, s);
            float h = Mathf.Max(1e-4f, top.y - bottom.y);
            float dy = local.y > top.y ? local.y - top.y : local.y < bottom.y ? bottom.y - local.y : 0f;
            float dist = Mathf.Abs(local.x - top.x) + dy * 4f / h * h;
            if (dist < bestDist) { bestDist = dist; best = s; }
        }
        return best;
    }

    // ── drawing ──────────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>THE CURSOR SAYS WHAT A CLICK DOES: a hand over a text that can be picked, the text cursor over the one
    /// being edited (Marco: "when the text is selectable, show a hand").</summary>
    static void Cursors(SceneView view)
    {
        RefreshAll();
        var cam = new Rect(0, 0, view.position.width, view.position.height);
        Handles.BeginGUI();
        foreach (var t in s_All)
        {
            if (t == null || !t.isActiveAndEnabled) continue;
            var r = GuiRect(t);
            if (r.width <= 0f || !r.Overlaps(cam)) continue;
            EditorGUIUtility.AddCursorRect(r, t == s_Text ? MouseCursor.Text : MouseCursor.Link);
        }
        Handles.EndGUI();
    }

    /// <summary>The text's box on screen.</summary>
    static Rect GuiRect(TMP_Text t)
    {
        var b = t.textBounds;
        Rect box = b.size.x > 0f || b.size.y > 0f ? new Rect(b.min.x, b.min.y, b.size.x, b.size.y) : t.rectTransform.rect;
        var tr = t.transform;
        Vector2 a = HandleUtility.WorldToGUIPoint(tr.TransformPoint(new Vector3(box.xMin, box.yMin, 0)));
        Vector2 c = HandleUtility.WorldToGUIPoint(tr.TransformPoint(new Vector3(box.xMax, box.yMax, 0)));
        Vector2 d = HandleUtility.WorldToGUIPoint(tr.TransformPoint(new Vector3(box.xMin, box.yMax, 0)));
        Vector2 e = HandleUtility.WorldToGUIPoint(tr.TransformPoint(new Vector3(box.xMax, box.yMin, 0)));
        return Rect.MinMaxRect(Mathf.Min(a.x, c.x, d.x, e.x), Mathf.Min(a.y, c.y, d.y, e.y), Mathf.Max(a.x, c.x, d.x, e.x), Mathf.Max(a.y, c.y, d.y, e.y));
    }

    static void DrawSelection()
    {
        if (!HasSelection) return;
        var (lo, hi) = Sel;
        var info = s_Text.textInfo;
        var tr = s_Text.transform;
        for (int i = 0; i < info.characterCount; i++)
        {
            var ch = info.characterInfo[i];
            if (ch.index < lo || ch.index >= hi || ch.character == '\n') continue;
            var line = info.lineInfo[ch.lineNumber];
            float xr = Mathf.Max(ch.xAdvance, ch.bottomRight.x);
            var quad = new[]
            {
                tr.TransformPoint(new Vector3(ch.bottomLeft.x, line.descender, 0)), tr.TransformPoint(new Vector3(ch.bottomLeft.x, line.ascender, 0)),
                tr.TransformPoint(new Vector3(xr, line.ascender, 0)), tr.TransformPoint(new Vector3(xr, line.descender, 0)),
            };
            Handles.DrawSolidRectangleWithOutline(quad, new Color(0.3f, 0.6f, 1f, 0.22f), new Color(0, 0, 0, 0));   // light: the letters stay readable
        }
    }

    static void DrawCaret(SceneView view)
    {
        if (s_Text == null) return;
        if (((EditorApplication.timeSinceStartup - s_BlinkStart) % 1.0) > 0.5) return;
        var t = s_Text;
        var (top, bottom) = CaretLine(t, s_Caret);
        var a = t.transform.TransformPoint(top);
        var b = t.transform.TransformPoint(bottom);
        // Handles.DrawLine with a thickness: an AA polyline came out 1 px wide whatever its width, and the caret was lost
        // among TMP's character boxes (Marco: "the blinking cursor is missing"). ONE line, in the text's own colour, as a
        // text field's caret: a white edge under a dark line read as two lines side by side (Marco: "a double line").
        Handles.color = CaretColor(t, view);
        Handles.DrawLine(a, b, 2f);
    }

    /// <summary>THE CARET STANDS OUT FROM WHAT IS BEHIND IT: white or black, whichever contrasts more with the Scene view's
    /// background (Marco: "dark on dark background... white or black").</summary>
    static Color CaretColor(TMP_Text t, SceneView view)
    {
        var cam = view.camera;
        var bg = cam != null && (cam.clearFlags == CameraClearFlags.SolidColor || view.in2DMode)
            ? cam.backgroundColor
            : new Color(0.19f, 0.19f, 0.19f);   // the Scene view's own grey behind a skybox-less scene
        bg.a = 1f;
        return Contrast(Color.white, bg) >= Contrast(Color.black, bg) ? Color.white : Color.black;
    }

    static float Contrast(Color a, Color b)
    {
        float La = Luminance(a), Lb = Luminance(b);
        return (Mathf.Max(La, Lb) + 0.05f) / (Mathf.Min(La, Lb) + 0.05f);
    }

    static float Luminance(Color c)   // relative luminance of an sRGB colour
    {
        float Lin(float v) => v <= 0.03928f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        return 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b);
    }

    /// <summary>The caret at <paramref name="index"/>, in the text's own space: after the character before it, as tall as
    /// its line (ascender to descender), so it does not shrink beside an "r".</summary>
    static (Vector3 top, Vector3 bottom) CaretLine(TMP_Text t, int index)
    {
        var info = t.textInfo;
        if (info == null || info.characterCount == 0)
        {
            float h = t.fontSize;
            return (new Vector3(0, h * 0.5f, 0), new Vector3(0, -h * 0.5f, 0));
        }
        int i = 0;
        while (i < info.characterCount && info.characterInfo[i].index < index) i++;
        var ch = info.characterInfo[Mathf.Clamp(i == 0 ? 0 : i - 1, 0, info.characterCount - 1)];
        float x = i == 0 ? ch.bottomLeft.x : ch.xAdvance;
        int line = ch.lineNumber;
        // Just after a line break: the start of the next line.
        if (i > 0 && ch.character == '\n' && line + 1 < info.lineCount)
        {
            line++;
            var next = info.lineInfo[line];
            x = next.characterCount > 0 ? info.characterInfo[next.firstCharacterIndex].bottomLeft.x : next.lineExtents.min.x;
        }
        var li = info.lineInfo[Mathf.Clamp(line, 0, Mathf.Max(0, info.lineCount - 1))];
        return (new Vector3(x, li.ascender, 0), new Vector3(x, li.descender, 0));
    }

    // ── the text toolbar's actions ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Bold, italic or underline: on the selected part of the text being edited, as a rich-text tag; else on the
    /// whole of every target.</summary>
    internal static void ToggleStyle(FontStyles flag, string tag)
    {
        if (HasSelection) { WrapSelection("<" + tag + ">", "</" + tag + ">"); return; }
        bool on = !StyleOn(flag);
        foreach (var t in Targets) Set(t, "Text Style", x => x.fontStyle = on ? x.fontStyle | flag : x.fontStyle & ~flag);
    }

    internal static bool StyleOn(FontStyles flag) => Targets.Count > 0 && Targets.All(t => (t.fontStyle & flag) != 0);

    internal static void SetSize(float size)
    {
        if (HasSelection) { WrapSelection($"<size={size:0.##}>", "</size>", "<size="); return; }
        foreach (var t in Targets) Set(t, "Text Size", x => x.fontSize = size);
    }

    internal static void SetColor(Color c)
    {
        if (HasSelection) { WrapSelection("<color=#" + ColorUtility.ToHtmlStringRGBA(c) + ">", "</color>", "<color="); return; }
        foreach (var t in Targets) Set(t, "Text Color", x => x.color = c);
    }

    internal static void SetAlignment(TextAlignmentOptions a)
    {
        foreach (var t in Targets)
        {
            // Horizontal only: the vertical part of the alignment is kept.
            int v = (int)t.alignment & 0xFF00;
            int h = (int)a & 0xFF;
            Set(t, "Text Alignment", x => x.alignment = (TextAlignmentOptions)(v | h));
        }
    }

    internal static void SetFont(TMP_FontAsset f)
    {
        foreach (var t in Targets) Set(t, "Text Font", x => x.font = f);
    }

    static void Set(TMP_Text t, string undo, System.Action<TMP_Text> change)
    {
        Undo.RecordObject(t, undo);
        change(t);
        t.ForceMeshUpdate();
        EditorUtility.SetDirty(t);
        if (PrefabUtility.IsPartOfPrefabInstance(t)) PrefabUtility.RecordPrefabInstancePropertyModifications(t);
        SceneView.RepaintAll();
    }

    /// <summary>Wraps the selection in <paramref name="open"/>...<paramref name="close"/>; when it is wrapped in that tag
    /// already (<paramref name="kind"/> matches the opening tag), unwraps it instead, or replaces the tag's value.</summary>
    static void WrapSelection(string open, string close, string kind = null)
    {
        var (lo, hi) = Sel;
        string s = s_Text.text ?? "";
        kind ??= open;
        // Wrapped already: the opening tag ends right at lo and the closing one starts right at hi.
        int start = lo > 0 ? s.LastIndexOf('<', lo - 1) : -1;
        bool wrapped = start >= 0 && s[lo - 1] == '>' && s.Substring(start, lo - start).StartsWith(kind)
                       && hi + close.Length <= s.Length && s.Substring(hi, close.Length) == close;
        if (wrapped)
        {
            string opened = s.Substring(start, lo - start);
            s = s.Remove(hi, close.Length).Remove(start, opened.Length);
            lo -= opened.Length; hi -= opened.Length;
            if (opened != open)   // another value of the same tag (a size, a colour): set to the new one
            {
                s = s.Insert(hi, close).Insert(lo, open);
                lo += open.Length; hi += open.Length;
            }
        }
        else
        {
            s = s.Insert(hi, close).Insert(lo, open);
            lo += open.Length; hi += open.Length;
        }
        Apply(s_Text, s);
        bool caretFirst = s_Caret < s_Anchor;
        s_Caret = caretFirst ? lo : hi; s_Anchor = caretFirst ? hi : lo;
    }

    // ── snapping: a text moved by the Move or Rect tool snaps to the other elements ─────────────────────────────────────

    static List<Bounds> s_SnapTargets;
    static readonly List<(Vector3 a, Vector3 b)> s_Guides = new List<(Vector3, Vector3)>();
    static Vector2 s_LastSnapMouse = new Vector2(float.NaN, float.NaN);

    /// <summary>A text moved by Unity's Move or Rect tool: at the LAYOUT event of its drag, after the tool placed it for
    /// the mouse and before the Scene view renders it. The tool sets the position from where the drag started at each
    /// move, so the snap never accumulates and lets go when the mouse is further.</summary>
    static void Snap(SceneView view, Event e)
    {
        var moving = Selection.activeTransform;
        bool dragging = SnapEnabled && s_Text == null && s_Press == null && GUIUtility.hotControl != 0
                        && (Tools.current == Tool.Move || Tools.current == Tool.Rect || Tools.current == Tool.Transform)
                        && moving != null && moving.GetComponentInChildren<TMP_Text>() != null;
        if (!dragging)
        {
            if (s_Press == null) { s_SnapTargets = null; if (GUIUtility.hotControl == 0) s_Guides.Clear(); }
            s_LastSnapMouse = new Vector2(float.NaN, float.NaN);
            return;
        }
        if (e.type != EventType.Layout || e.control || e.command) return;
        if (e.mousePosition == s_LastSnapMouse) return;   // nothing moved since the last snap
        s_LastSnapMouse = e.mousePosition;
        ApplySnap(view, moving);
    }

    /// <summary>Moves <paramref name="moving"/> so its edges or centre meet an element's in view, within 8 pixels.</summary>
    static void ApplySnap(SceneView view, Transform moving)
    {
        if (s_SnapTargets == null)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(view.camera);
            var own = new HashSet<Transform>(moving.GetComponentsInChildren<Transform>(true));
#if UNITY_6000_5_OR_NEWER   // the sort-mode overloads are deprecated from 6000.5
            s_SnapTargets = Object.FindObjectsByType<Renderer>()
#else
            s_SnapTargets = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)
#endif
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && !own.Contains(r.transform)
                            && (r.hideFlags & HideFlags.HideInHierarchy) == 0 && GeometryUtility.TestPlanesAABB(planes, r.bounds))
                .Take(4000).Select(r => r.bounds).ToList();
        }
        var rs = moving.GetComponentsInChildren<Renderer>();
        s_Guides.Clear();
        if (rs.Length == 0) return;
        var mb = rs[0].bounds; foreach (var r in rs) mb.Encapsulate(r.bounds);

        float perPx = view.camera.orthographic
            ? view.camera.orthographicSize * 2f / Mathf.Max(1f, view.camera.pixelHeight) * EditorGUIUtility.pixelsPerPoint
            : HandleUtility.GetHandleSize(mb.center) / 80f;
        float range = 8f * perPx;
        float bestX = float.MaxValue, bestY = float.MaxValue; Bounds tx = default, ty = default; float gx = 0, gy = 0;
        foreach (var tb in s_SnapTargets)
        {
            foreach (var m in new[] { mb.min.x, mb.center.x, mb.max.x })
                foreach (var v in new[] { tb.min.x, tb.center.x, tb.max.x })
                    if (Mathf.Abs(v - m) < Mathf.Abs(bestX)) { bestX = v - m; tx = tb; gx = v; }
            foreach (var m in new[] { mb.min.y, mb.center.y, mb.max.y })
                foreach (var v in new[] { tb.min.y, tb.center.y, tb.max.y })
                    if (Mathf.Abs(v - m) < Mathf.Abs(bestY)) { bestY = v - m; ty = tb; gy = v; }
        }
        var shift = new Vector3(Mathf.Abs(bestX) <= range ? bestX : 0f, Mathf.Abs(bestY) <= range ? bestY : 0f, 0f);
        if (shift == Vector3.zero) return;
        Undo.RecordObject(moving, "Move");
        moving.position += shift;
        mb.center += shift;
        if (shift.x != 0f) s_Guides.Add((new Vector3(gx, Mathf.Min(mb.min.y, tx.min.y), mb.center.z), new Vector3(gx, Mathf.Max(mb.max.y, tx.max.y), mb.center.z)));
        if (shift.y != 0f) s_Guides.Add((new Vector3(Mathf.Min(mb.min.x, ty.min.x), gy, mb.center.z), new Vector3(Mathf.Max(mb.max.x, ty.max.x), gy, mb.center.z)));
    }
}

/// <summary>The text toolbar: bold, italic, underline, alignment, font, size and colour of the selected or edited text.
/// Shown in the Scene view while there is one (Window > Overlays, or the Scene view's overlay menu, to move it).</summary>
[Overlay(typeof(SceneView), "scene-text-editor-toolbar", "Text")]
sealed class SceneTextToolbar : Overlay, ITransientOverlay
{
    static string[] s_FontNames;
    static TMP_FontAsset[] s_Fonts;
    static double s_FontsAt;

    public bool visible => SceneTextEditor.Enabled && SceneTextEditor.Targets.Count > 0;

    public override VisualElement CreatePanelContent() => new IMGUIContainer(Draw) { style = { minWidth = 360 } };

    static void LoadFonts()
    {
        if (s_Fonts != null && EditorApplication.timeSinceStartup - s_FontsAt < 10) return;
        s_FontsAt = EditorApplication.timeSinceStartup;
        s_Fonts = AssetDatabase.FindAssets("t:TMP_FontAsset").Select(g => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(g)))
                               .Where(f => f != null).OrderBy(f => f.name).ToArray();
        s_FontNames = s_Fonts.Select(f => f.name.Replace("/", "∕")).ToArray();
    }

    static void Draw()
    {
        var targets = SceneTextEditor.Targets;
        if (targets.Count == 0) return;
        var first = targets[0];
        using (new EditorGUILayout.HorizontalScope())
        {
            var bold = new GUIStyle(EditorStyles.miniButtonLeft) { fontStyle = FontStyle.Bold };
            var italic = new GUIStyle(EditorStyles.miniButtonMid) { fontStyle = FontStyle.Italic };
            if (GUILayout.Toggle(SceneTextEditor.StyleOn(FontStyles.Bold), new GUIContent("B", "Bold"), bold, GUILayout.Width(24)) != SceneTextEditor.StyleOn(FontStyles.Bold))
                SceneTextEditor.ToggleStyle(FontStyles.Bold, "b");
            if (GUILayout.Toggle(SceneTextEditor.StyleOn(FontStyles.Italic), new GUIContent("I", "Italic"), italic, GUILayout.Width(24)) != SceneTextEditor.StyleOn(FontStyles.Italic))
                SceneTextEditor.ToggleStyle(FontStyles.Italic, "i");
            if (GUILayout.Toggle(SceneTextEditor.StyleOn(FontStyles.Underline), new GUIContent("U", "Underline"), EditorStyles.miniButtonRight, GUILayout.Width(24)) != SceneTextEditor.StyleOn(FontStyles.Underline))
                SceneTextEditor.ToggleStyle(FontStyles.Underline, "u");
            GUILayout.Space(6);

            int h = (int)first.alignment & 0xFF;
            int cur = h == (int)HorizontalAlignmentOptions.Center ? 1 : h == (int)HorizontalAlignmentOptions.Right ? 2 : 0;
            int pick = GUILayout.Toolbar(cur, new[]
            {
                Icon("align_horizontally_left", "←", "Align left"), Icon("align_horizontally_center", "↔", "Align centre"),
                Icon("align_horizontally_right", "→", "Align right"),
            }, EditorStyles.miniButton, GUILayout.Width(78));
            if (pick != cur) SceneTextEditor.SetAlignment(pick == 0 ? TextAlignmentOptions.Left : pick == 1 ? TextAlignmentOptions.Center : TextAlignmentOptions.Right);
            GUILayout.Space(6);

            LoadFonts();
            int fi = System.Array.IndexOf(s_Fonts, first.font);
            int nf = EditorGUILayout.Popup(fi, s_FontNames, GUILayout.Width(110));
            if (nf != fi && nf >= 0) SceneTextEditor.SetFont(s_Fonts[nf]);

            float size = EditorGUILayout.DelayedFloatField(first.fontSize, GUILayout.Width(40));
            if (!Mathf.Approximately(size, first.fontSize) && size > 0f) SceneTextEditor.SetSize(size);

            var col = EditorGUILayout.ColorField(GUIContent.none, first.color, false, true, false, GUILayout.Width(36));
            if (col != first.color) SceneTextEditor.SetColor(col);
        }
    }

    static GUIContent Icon(string name, string fallback, string tip)
    {
        var tex = EditorGUIUtility.FindTexture(name);   // IconContent logs a warning for a name it lacks; this is silent
        return tex != null ? new GUIContent(tex, tip) : new GUIContent(fallback, tip);
    }
}
#endif
