using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.ShortcutManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Forge.Toolkit
{
    /// <summary>
    /// Find in the scene: Cmd/Ctrl + F in the Hierarchy, the Inspector, the Scene view or the Game view opens a find
    /// bar. What is typed is looked for in the open scenes (or the prefab being edited): the objects' names, their
    /// components and the components' variables as the Inspector names them. Several words, a space between them,
    /// must all be found: in the match's own name or in the names of what it is in ("rotation ecal": the Rotation
    /// of the objects named Ecal). The bar is an overlay of the Scene view, moved, docked and put away as Unity's
    /// own are; where no Scene view is open it is a window of its own.
    /// Every object with a match is tinted in
    /// the Hierarchy; Tab goes to the next match (Shift + Tab to the one before): its object is selected and shown
    /// in the Hierarchy, its component unfolded and its variable pointed at in the Inspector. Esc closes the bar.
    /// Also Tools > Forge Toolkit > Find in Scene; the keys can be changed in Unity's Shortcuts window.
    /// </summary>
    [InitializeOnLoad]
    public static class SceneFind
    {
        public const string ShortcutId = "Forge Toolkit/Find in Scene";
        const string Menu = "Tools/Forge Toolkit/Find in Scene";
        /// <summary>The most matches a search gives.</summary>
        public const int Most = 500;

        public enum Kind { Object, Component, Variable }

        /// <summary>One match: an object, one of its components, or one of a component's variables.</summary>
        public readonly struct Hit : IEquatable<Hit>
        {
            public readonly Kind Kind;
            public readonly GameObject Object;
            public readonly Component Component;
            /// <summary>The variable's serialized path ("m_Intensity", "limits.max"); null for an object or a component.</summary>
            public readonly string Path;
            /// <summary>The name as the editor writes it: the object's, the component's or the variable's.</summary>
            public readonly string Label;

            public Hit(Kind kind, GameObject o, Component component, string path, string label)
            { Kind = kind; Object = o; Component = component; Path = path; Label = label; }

            /// <summary>Where the match is: its object, and its component for a variable.</summary>
            public string Where => Object == null ? "" : Kind == Kind.Object ? "" : Kind == Kind.Component || Component == null
                ? Object.name : Object.name + " ▸ " + ComponentName(Component.GetType());

            public bool Equals(Hit other) => Kind == other.Kind && Object == other.Object && Component == other.Component && Path == other.Path;
            public override bool Equals(object o) => o is Hit other && Equals(other);
            public override int GetHashCode() => (Object != null ? Object.GetHashCode() : 0) ^ (Path != null ? Path.GetHashCode() : 0) ^ (int)Kind;
        }

        // ---- The search -------------------------------------------------------------------------------------------

        /// <summary>A name as it is compared: small letters, no spaces or underscores ("Move Speed", "m_MoveSpeed" and "movespeed" are one).</summary>
        public static string Plain(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var plain = new System.Text.StringBuilder(text.Length);
            foreach (char c in text) if (!char.IsWhiteSpace(c) && c != '_') plain.Append(char.ToLowerInvariant(c));
            return plain.ToString();
        }

        /// <summary>The roots looked under: the prefab being edited, or every loaded scene's.</summary>
        public static List<GameObject> Roots()
        {
            var roots = new List<GameObject>();
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null) { roots.Add(stage.prefabContentsRoot); return roots; }
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) roots.AddRange(scene.GetRootGameObjects());
            }
            return roots;
        }

        /// <summary>
        /// The matches of a text under the roots (the open scenes' when null), in the Hierarchy's order: for each
        /// object its name, then its components, then their variables. Inactive objects are looked at too.
        /// </summary>
        public static List<Hit> Search(string query, IEnumerable<GameObject> roots = null)
        {
            var hits = new List<Hit>();
            string[] words = Words(query);
            if (words.Length == 0) return hits;
            foreach (var root in roots ?? Roots())
                if (root != null && !Look(root.transform, words, hits)) break;
            return hits;
        }

        /// <summary>
        /// The words of what is typed, each as it is compared (<see cref="Plain"/>): a space sets them apart, and
        /// all must be found. "rotation ecal" is the Rotation of the objects named Ecal.
        /// </summary>
        public static string[] Words(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return Array.Empty<string>();
            var words = new List<string>();
            foreach (string part in query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                string word = Plain(part);
                if (word.Length > 0 && !words.Contains(word)) words.Add(word);
            }
            return words.ToArray();
        }

        // A match's own name (the object's, the component's, the variable's) holds one of the words at least, and
        // every word is in that name or in the names of what it is in: a variable's component and object, a
        // component's object. So one word finds what it found alone, and a second narrows it by where it is.
        static bool Matches(string[] words, string own, string around, string further)
        {
            bool inOwn = false;
            foreach (string word in words)
            {
                if (own.Contains(word)) { inOwn = true; continue; }
                if ((around == null || !around.Contains(word)) && (further == null || !further.Contains(word))) return false;
            }
            return inOwn;
        }

        static readonly List<Component> components = new List<Component>();

        static bool Look(Transform at, string[] words, List<Hit> hits)
        {
            var o = at.gameObject;
            string name = Plain(o.name);
            if (Matches(words, name, null, null)) hits.Add(new Hit(Kind.Object, o, null, null, o.name));
            o.GetComponents(components);
            // (copied: Variables may build a SerializedObject, and the shared list is used again by the children)
            foreach (var component in components.ToArray())
            {
                if (component == null) continue;   // (a missing script)
                var type = component.GetType();
                string typeName = Plain(type.Name);
                if (Matches(words, typeName, name, null)) hits.Add(new Hit(Kind.Component, o, component, null, ComponentName(type)));
                foreach (var variable in Variables(component))
                    if (Matches(words, variable.Plain, typeName, name)) hits.Add(new Hit(Kind.Variable, o, component, variable.Path, variable.Label));
            }
            if (hits.Count >= Most) { hits.RemoveRange(Most, hits.Count - Most); return false; }
            for (int i = 0; i < at.childCount; i++) if (!Look(at.GetChild(i), words, hits)) return false;
            return true;
        }

        static string ComponentName(Type type) => ObjectNames.NicifyVariableName(type.Name);

        readonly struct Variable
        {
            public readonly string Path, Label, Plain;
            public Variable(string path, string label, string plain) { Path = path; Label = label; Plain = plain; }
        }

        // A type's variables are read once, from the first component of it met: the lists (their items) and what a
        // Vector or a Color is made of are not gone into, so every component of a type has the same.
        static readonly Dictionary<Type, Variable[]> variablesOf = new Dictionary<Type, Variable[]>();

        static Variable[] Variables(Component component)
        {
            var type = component.GetType();
            if (variablesOf.TryGetValue(type, out var known)) return known;
            var found = new List<Variable>();
            using (var serialized = new SerializedObject(component))
            {
                var p = serialized.GetIterator();
                bool into = true;
                while (p.NextVisible(into))
                {
                    into = false;
                    if (p.propertyPath == "m_Script") continue;
                    // (the name in the code and the name in the Inspector, on two lines so a text never matches across them)
                    found.Add(new Variable(p.propertyPath, p.displayName, Plain(p.name) + "\n" + Plain(p.displayName)));
                    into = p.propertyType == SerializedPropertyType.Generic && !p.isArray && p.hasVisibleChildren && p.depth < 2;
                }
            }
            return variablesOf[type] = found.ToArray();
        }

        // ---- Going to a match ---------------------------------------------------------------------------------------

        static Hit pointed; static double pointFrom, pointNext;

        /// <summary>
        /// Goes to a match: its object selected and shown in the Hierarchy, its component unfolded in the Inspector
        /// and, for a variable, its row pointed at there (Unity's own highlight, until <see cref="Forget"/>).
        /// </summary>
        public static void Reveal(Hit hit)
        {
            StopPointing();
            if (hit.Object == null) return;
            Selection.activeGameObject = hit.Object;
            EditorGUIUtility.PingObject(hit.Object);
            SetCurrent(hit.Object);
            if (hit.Component == null) return;
            if (!InternalEditorUtility.GetIsInspectorExpanded(hit.Component))
            {
                InternalEditorUtility.SetIsInspectorExpanded(hit.Component, true);
                ActiveEditorTracker.sharedTracker.ForceRebuild();
            }
            if (hit.Kind != Kind.Variable) return;
            Unfold(hit.Component, hit.Path);
            // The Inspector draws the new selection a moment later: its row is asked for until it is there.
            pointed = hit; pointFrom = pointNext = EditorApplication.timeSinceStartup + 0.05;
            EditorApplication.update += Point;
        }

        /// <summary>Opens what a variable is inside ("limits" for "limits.max"), so its row is drawn.</summary>
        static void Unfold(Component component, string path)
        {
            if (path.IndexOf('.') < 0) return;
            using (var serialized = new SerializedObject(component))
                for (int dot = path.IndexOf('.'); dot > 0; dot = path.IndexOf('.', dot + 1))
                {
                    var parent = serialized.FindProperty(path.Substring(0, dot));
                    if (parent != null) parent.isExpanded = true;
                }
        }

        static void Point()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < pointNext) return;
            pointNext = now + 0.1;
            bool there = pointed.Object != null && Highlighter.Highlight("Inspector", pointed.Label, HighlightSearchMode.Auto);
            if (there || pointed.Object == null || now - pointFrom > 1.5) EditorApplication.update -= Point;
        }

        static void StopPointing()
        {
            EditorApplication.update -= Point;
            Highlighter.Stop();
        }

        // ---- The Hierarchy's tint -----------------------------------------------------------------------------------

        static readonly HashSet<GameObject> marked = new HashSet<GameObject>(), above = new HashSet<GameObject>();
        static GameObject current;
        static readonly Color Tint = new Color(1f, 0.78f, 0.2f, 0.16f), TintCurrent = new Color(1f, 0.78f, 0.2f, 0.38f),
            Edge = new Color(1f, 0.78f, 0.2f, 0.85f);

        /// <summary>The objects tinted in the Hierarchy: those of the matches. What holds a match gets a line at its left, so a folded branch tells.</summary>
        public static void Mark(IEnumerable<Hit> hits)
        {
            marked.Clear(); above.Clear(); current = null;
            if (hits != null)
                foreach (var hit in hits)
                {
                    if (hit.Object == null || !marked.Add(hit.Object)) continue;
                    for (var up = hit.Object.transform.parent; up != null && above.Add(up.gameObject); up = up.parent) { }
                }
            EditorApplication.RepaintHierarchyWindow();
        }

        /// <summary>Whether an object is tinted in the Hierarchy.</summary>
        public static bool Marked(GameObject o) => o != null && marked.Contains(o);

        static void SetCurrent(GameObject o) { current = o; EditorApplication.RepaintHierarchyWindow(); }

        /// <summary>Nothing tinted, nothing pointed at: the find bar closed.</summary>
        public static void Forget() { Mark(null); StopPointing(); }

        static SceneFind()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
#if UNITY_6000_5_OR_NEWER   // instance IDs became entity IDs; the old callback is an error from 6000.5
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += (id, rect) => Draw(EditorUtility.EntityIdToObject(id), rect);
#elif UNITY_6000_3_OR_NEWER // the callback still gives an int, InstanceIDToObject is obsolete
            EditorApplication.hierarchyWindowItemOnGUI += (id, rect) => Draw(EditorUtility.EntityIdToObject(id), rect);
#else
            EditorApplication.hierarchyWindowItemOnGUI += (id, rect) => Draw(EditorUtility.InstanceIDToObject(id), rect);
#endif
            ShortcutManager.RegisterContext(context);
        }

        static void Draw(UnityEngine.Object item, Rect row)
        {
            if (marked.Count == 0 || Event.current.type != EventType.Repaint || !(item is GameObject o)) return;
            if (marked.Contains(o))
            {
                EditorGUI.DrawRect(row, o == current ? TintCurrent : Tint);
                EditorGUI.DrawRect(new Rect(row.x - 2f, row.y, 2f, row.height), Edge);
            }
            else if (above.Contains(o)) EditorGUI.DrawRect(new Rect(row.x - 2f, row.y + 3f, 2f, row.height - 6f), Edge);
        }

        // ---- Cmd/Ctrl + F -------------------------------------------------------------------------------------------

        /// <summary>
        /// Where the keys open the find bar: the windows that show the scene. A shortcut with a context of its own
        /// goes before Unity's Edit > Find while that context is active, and leaves it alone elsewhere (the Project
        /// window, the Console).
        /// </summary>
        public sealed class Context : IShortcutContext
        {
            public bool active => Applies(EditorWindow.focusedWindow);
        }

        static readonly Context context = new Context();

        /// <summary>Whether the keys open the find bar from a window: the Hierarchy, the Inspector, the Scene view, the Game view, the bar itself.</summary>
        public static bool Applies(EditorWindow window)
        {
            if (window == null) return false;
            if (window is SceneView || window is SceneFindWindow) return true;
            string type = window.GetType().Name;
            return type == "SceneHierarchyWindow" || type == "InspectorWindow" || type == "GameView" || type == "PlayModeView";
        }

        [Shortcut(ShortcutId, typeof(Context), KeyCode.F, ShortcutModifiers.Action)]
        static void Pressed(ShortcutArguments arguments) => SceneFindWindow.Open();

        [MenuItem(Menu, false, 241)] static void Open() => SceneFindWindow.Open();
    }

    /// <summary>
    /// The find bar of <see cref="SceneFind"/> itself: the editor's own search field, how many matches, and their
    /// list under it. Shown in the Scene view as an overlay (<see cref="SceneFindOverlay"/>), or in a window of
    /// its own where no Scene view is open (<see cref="SceneFindWindow"/>).
    /// </summary>
    public sealed class SceneFindBar : VisualElement
    {
        public const float Width = 480f, Bar = 32f, Row = 22f;
        public const int Rows = 9;
        internal static Color Faint => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.5f) : new Color(0f, 0f, 0f, 0.55f);
        internal static Color Line => EditorGUIUtility.isProSkin ? new Color(0.1f, 0.1f, 0.1f) : new Color(0.5f, 0.5f, 0.5f);

        string query = "";
        readonly TextField field; readonly Label count; readonly ListView list;
        List<SceneFind.Hit> hits = new List<SceneFind.Hit>();
        int at = -1;
        readonly Action close;

        /// <summary>The line of the field, the count and the close button: what a window is taken and moved by.</summary>
        public VisualElement Top { get; }

        /// <summary>The matches listed, and which one the bar is on (-1 before the first Tab).</summary>
        public IReadOnlyList<SceneFind.Hit> Hits => hits;
        public int At => at;
        /// <summary>What is typed.</summary>
        public string Query => query;
        /// <summary>How high the bar is with its list, as it is now: told when it changes.</summary>
        public float Height => Bar + Mathf.Min(hits.Count, Rows) * Row + (hits.Count > 0 ? 4f : 0f);
        public event Action<float> Resized;

        /// <param name="text">What it looks for from the start.</param>
        /// <param name="close">What its cross and Esc do.</param>
        /// <param name="grip">A grip at its left, where what holds it has none of its own to be moved by.</param>
        public SceneFindBar(string text, Action close, bool grip)
        {
            query = text ?? "";
            this.close = close;
            style.width = Width;

            Top = new VisualElement();
            Top.style.flexDirection = FlexDirection.Row; Top.style.alignItems = Align.Center;
            Top.style.height = Bar - 2f; Top.style.flexShrink = 0; Top.style.paddingLeft = 2; Top.style.paddingRight = 4;
            Add(Top);

            if (grip)
            {
                var handle = new Label("⋮⋮") { tooltip = "Drag to move the find bar" };
                handle.style.color = Faint; handle.style.width = 16; handle.style.flexShrink = 0; handle.style.fontSize = 13;
                handle.style.unityTextAlign = TextAnchor.MiddleCenter; handle.style.letterSpacing = -4;
                Top.Add(handle);
            }

            // The editor's own search field (its magnifier, its cross that empties it), as in the Hierarchy and the Project window.
            var search = new UnityEditor.UIElements.ToolbarSearchField { value = query };
            search.style.flexGrow = 1; search.style.flexShrink = 1; search.style.width = StyleKeyword.Auto;
            search.RegisterValueChangedCallback(changed => { query = changed.newValue; Search(); });
            Top.Add(search);
            field = search.Q<TextField>();
            if (field != null) field.textEdition.placeholder = "Find an object, a component or a variable; a space between words narrows";

            count = new Label();
            count.style.color = Faint; count.style.marginLeft = 6; count.style.marginRight = 4; count.style.flexShrink = 0;
            Top.Add(count);

            var cross = new Button(() => this.close?.Invoke()) { text = "×", tooltip = "Close (Esc)", focusable = false };
            cross.style.width = 20; cross.style.height = 18; cross.style.fontSize = 14;
            cross.style.paddingLeft = cross.style.paddingRight = cross.style.paddingTop = cross.style.paddingBottom = 0;
            Top.Add(cross);

            list = new ListView
            {
                fixedItemHeight = Row, selectionType = SelectionType.Single, focusable = false,
                makeItem = MakeRow, bindItem = BindRow, itemsSource = hits,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly,
            };
            list.style.flexGrow = 1;
            list.style.borderTopWidth = 1; list.style.borderTopColor = Line;
            list.selectionChanged += picked =>
            {
                if (list.selectedIndex >= 0 && list.selectedIndex != at) Go(list.selectedIndex);
                TakeKeys(false);
            };
            Add(list);

            // Before the text field or the focus ring take them: Tab and Enter walk the matches, Esc closes.
            RegisterCallback<KeyDownEvent>(Key, TrickleDown.TrickleDown);
            RegisterCallback<NavigationMoveEvent>(Swallow, TrickleDown.TrickleDown);
            // The scene changing under the bar is followed while the bar is shown.
            RegisterCallback<AttachToPanelEvent>(_ => { EditorApplication.hierarchyChanged -= Again; EditorApplication.hierarchyChanged += Again; });
            RegisterCallback<DetachFromPanelEvent>(_ => EditorApplication.hierarchyChanged -= Again);

            Search();
        }

        /// <summary>The keys go to the field; with <paramref name="select"/>, its text selected, to be typed over.</summary>
        public void TakeKeys(bool select = true)
        {
            if (field == null) return;
            field.schedule.Execute(() => { field.Focus(); if (select) field.SelectAll(); });
        }

        static VisualElement MakeRow()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row; row.style.alignItems = Align.Center; row.style.paddingLeft = 8; row.style.paddingRight = 8;
            // What the match is, by its picture: the object's, or the component's (its own for a component, and for
            // one of its variables, which is told by the component named after its object at the right).
            var kind = new Image { name = "kind", scaleMode = ScaleMode.ScaleToFit };
            kind.style.width = 16; kind.style.height = 16; kind.style.flexShrink = 0; kind.style.marginRight = 6;
            var label = new Label { name = "label" };
            label.style.unityFontStyleAndWeight = FontStyle.Bold; label.style.flexShrink = 0;
            var where = new Label { name = "where" };
            where.style.color = Faint; where.style.flexGrow = 1; where.style.flexShrink = 1; where.style.marginLeft = 8;
            where.style.overflow = Overflow.Hidden; where.style.textOverflow = TextOverflow.Ellipsis; where.style.unityTextAlign = TextAnchor.MiddleRight;
            row.Add(kind); row.Add(label); row.Add(where);
            return row;
        }

        void BindRow(VisualElement row, int index)
        {
            if (index < 0 || index >= hits.Count) return;
            var hit = hits[index];
            var kind = row.Q<Image>("kind");
            kind.image = hit.Kind == SceneFind.Kind.Object || hit.Component == null
                ? (hit.Object != null ? EditorGUIUtility.ObjectContent(hit.Object, typeof(GameObject)).image : null)
                : AssetPreview.GetMiniThumbnail(hit.Component);
            kind.tooltip = hit.Kind == SceneFind.Kind.Object ? "An object" : hit.Kind == SceneFind.Kind.Component ? "A component" : "A variable of a component";
            row.Q<Label>("label").text = hit.Label;
            row.Q<Label>("where").text = hit.Where;
        }

        void Key(KeyDownEvent pressed)
        {
            bool tab = pressed.keyCode == KeyCode.Tab || pressed.character == '\t';
            bool enter = pressed.keyCode == KeyCode.Return || pressed.keyCode == KeyCode.KeypadEnter || pressed.character == '\n' || pressed.character == '\r';
            if (tab || enter)
            {
                // (a key comes twice: with its code, then with its character; it steps once)
                if (pressed.keyCode != KeyCode.None) Step(pressed.shiftKey ? -1 : 1);
                Swallow(pressed);
            }
            else if (pressed.keyCode == KeyCode.DownArrow) { Step(1); Swallow(pressed); }
            else if (pressed.keyCode == KeyCode.UpArrow) { Step(-1); Swallow(pressed); }
            else if (pressed.keyCode == KeyCode.Escape) { Swallow(pressed); close?.Invoke(); }
        }

        void Swallow(EventBase e)
        {
            e.StopImmediatePropagation();
            focusController?.IgnoreEvent(e);
        }

        /// <summary>Looks for a text, as typing it in the bar does.</summary>
        public void Find(string text)
        {
            query = text ?? "";
            if (field != null) field.SetValueWithoutNotify(query);
            Search();
        }

        void Search()
        {
            hits = SceneFind.Search(query);
            at = -1;
            SceneFind.Mark(hits);
            Redraw();
        }

        // The scene changed under the bar (an object made, removed, renamed): the same text again, on the match it was on.
        void Again()
        {
            if (hits.Count == 0 && string.IsNullOrEmpty(query)) return;
            bool had = at >= 0 && at < hits.Count;
            var was = had ? hits[at] : default;
            hits = SceneFind.Search(query);
            at = had ? hits.IndexOf(was) : -1;
            SceneFind.Mark(hits);
            Redraw();
        }

        /// <summary>Goes on by one match (or back, -1), round and round: what Tab and Shift + Tab do.</summary>
        public void Step(int by)
        {
            if (hits.Count == 0) return;
            Go(at < 0 ? (by > 0 ? 0 : hits.Count - 1) : ((at + by) % hits.Count + hits.Count) % hits.Count);
        }

        void Go(int index)
        {
            at = index;
            SceneFind.Reveal(hits[at]);
            Redraw();
        }

        void Redraw()
        {
            if (count != null)
            {
                string all = hits.Count >= SceneFind.Most ? SceneFind.Most + "+" : hits.Count.ToString();
                count.text = string.IsNullOrWhiteSpace(query) ? "Tab: next" : hits.Count == 0 ? "Nothing found"
                    : at < 0 ? all + " found" : (at + 1) + " of " + all;
            }
            if (list != null)
            {
                list.itemsSource = hits;
                list.Rebuild();
                if (at >= 0) { list.SetSelectionWithoutNotify(new[] { at }); list.ScrollToItem(at); }
                else list.ClearSelection();
                list.style.display = hits.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
            style.height = Height;
            Resized?.Invoke(Height);
        }
    }

    /// <summary>
    /// The find bar in the Scene view, as one of its overlays: moved, docked and put away as Unity's own are (its
    /// handle, the Scene view's overlay menu), and kept where it was left with the editor's layout. Cmd/Ctrl + F
    /// shows it in the Scene view last used; Esc or its cross puts it away, and with it the Hierarchy's tint.
    /// </summary>
    [UnityEditor.Overlays.Overlay(typeof(SceneView), Id, "Find in Scene", defaultDisplay = false,
        defaultDockZone = UnityEditor.Overlays.DockZone.Floating, defaultLayout = UnityEditor.Overlays.Layout.Panel)]
    public sealed class SceneFindOverlay : UnityEditor.Overlays.Overlay
    {
        public const string Id = "forge-toolkit-find";
        SceneFindBar bar;
        string kept = "";

        /// <summary>The bar it shows, once shown.</summary>
        public SceneFindBar Bar => bar;

        public override void OnCreated()
        {
            displayedChanged += Shown;
            // Collapsed or docked in a toolbar it is the editor's magnifier, not the first letters of its name.
            collapsedIcon = EditorGUIUtility.IconContent(EditorGUIUtility.isProSkin ? "d_Search Icon" : "Search Icon").image as Texture2D;
        }
        public override void OnWillBeDestroyed() { displayedChanged -= Shown; if (displayed) SceneFind.Forget(); }

        void Shown(bool shown)
        {
            if (!shown) { if (bar != null) kept = bar.Query; SceneFind.Forget(); }
            else if (bar != null) bar.Find(bar.Query);
        }

        public override VisualElement CreatePanelContent()
        {
            // (Unity builds the content again when the overlay is shown, docked or floated: the text is kept across.)
            if (bar != null) kept = bar.Query;
            bar = new SceneFindBar(displayed ? kept : "", Close, false);
            return bar;
        }

        void Close() => displayed = false;

        /// <summary>Shows the overlay in a Scene view and gives its field the keys; false if that view has no such overlay.</summary>
        public static bool Show(SceneView view)
        {
            if (view == null || !view.TryGetOverlay(Id, out var found) || !(found is SceneFindOverlay overlay)) return false;
            overlay.displayed = true;
            overlay.collapsed = false;
            view.Focus();
            // (the content may be built at the view's next drawing)
            EditorApplication.delayCall += () => overlay.bar?.TakeKeys();
            overlay.bar?.TakeKeys();
            return true;
        }
    }

    /// <summary>
    /// The find bar in a window of its own, where there is no Scene view to show it in: dragged by its grip (or
    /// anywhere on its top line outside the field), and opened again where it was left.
    /// </summary>
    public class SceneFindWindow : EditorWindow
    {
        const float Width = SceneFindBar.Width, Bar = SceneFindBar.Bar;
        const string PlaceKey = "ForgeToolkit.SceneFind.Place";
        static Color Back => EditorGUIUtility.isProSkin ? new Color(0.22f, 0.22f, 0.22f) : new Color(0.78f, 0.78f, 0.78f);

        [SerializeField] string query = "";
        // The bar's top left corner on the screen: where it was opened or dragged to. (Kept here: a window just
        // opened does not say where it is yet, and its height changes with every search.)
        [SerializeField] Vector2 corner;
        SceneFindBar bar;

        /// <summary>The matches listed, and which one the bar is on (-1 before the first Tab).</summary>
        public IReadOnlyList<SceneFind.Hit> Hits => bar != null ? bar.Hits : Array.Empty<SceneFind.Hit>();
        public int At => bar != null ? bar.At : -1;

        /// <summary>
        /// Opens the find bar: in the Scene view last used, as its overlay; in a window of its own where there is
        /// no Scene view (then this is returned, else null).
        /// </summary>
        public static SceneFindWindow Open()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null) foreach (SceneView one in SceneView.sceneViews) { view = one; break; }
            if (SceneFindOverlay.Show(view)) return null;
            return OpenWindow();
        }

        /// <summary>The window of its own, where it was left, else under the top of the editor's window (or takes the keys back to it, its text selected).</summary>
        public static SceneFindWindow OpenWindow()
        {
            var open = Resources.FindObjectsOfTypeAll<SceneFindWindow>();
            var window = open.Length > 0 ? open[0] : null;
            if (window == null)
            {
                window = CreateInstance<SceneFindWindow>();
                window.corner = Place(EditorGUIUtility.GetMainWindowPosition());
                window.position = new Rect(window.corner, new Vector2(Width, Bar));
                window.ShowPopup();
            }
            window.Focus();
            window.bar?.TakeKeys();
            return window;
        }

        /// <summary>
        /// Where the window opens in the editor's window: where it was last dragged to, kept inside the window (a
        /// screen unplugged, the window made smaller); under the middle of its top when it was never moved.
        /// </summary>
        public static Vector2 Place(Rect main)
        {
            var place = new Vector2(Mathf.Round(main.center.x - Width / 2f), main.y + 96f);
            string[] kept = EditorPrefs.GetString(PlaceKey, "").Split(';');
            if (kept.Length == 2 && float.TryParse(kept[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                                 && float.TryParse(kept[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y))
                place = new Vector2(x, y);
            return Inside(place, main);
        }

        /// <summary>A place for the bar's top left corner that leaves the whole bar inside the editor's window.</summary>
        public static Vector2 Inside(Vector2 place, Rect main) => new Vector2(
            Mathf.Clamp(place.x, main.xMin, Mathf.Max(main.xMin, main.xMax - Width)),
            Mathf.Clamp(place.y, main.yMin, Mathf.Max(main.yMin, main.yMax - Bar)));

        static void Keep(Vector2 place) => EditorPrefs.SetString(PlaceKey,
            place.x.ToString(System.Globalization.CultureInfo.InvariantCulture) + ";" + place.y.ToString(System.Globalization.CultureInfo.InvariantCulture));

        void OnDisable() => SceneFind.Forget();

        void CreateGUI()
        {
            var root = rootVisualElement;
            root.style.backgroundColor = Back;
            root.style.borderLeftWidth = root.style.borderRightWidth = root.style.borderTopWidth = root.style.borderBottomWidth = 1;
            root.style.borderLeftColor = root.style.borderRightColor = root.style.borderTopColor = root.style.borderBottomColor = SceneFindBar.Line;
            bar = new SceneFindBar(query, Close, true);
            bar.style.width = StyleKeyword.Auto; bar.style.flexGrow = 1;
            bar.Resized += Fit;
            root.Add(bar);
            Movable(bar.Top);
            Fit(bar.Height);
            bar.TakeKeys();
        }

        void Update() { if (bar != null) query = bar.Query; }

        /// <summary>Looks for a text, as typing it in the bar does.</summary>
        public void Find(string text) { query = text ?? ""; bar?.Find(query); }

        /// <summary>Goes on by one match (or back, -1), round and round: what Tab and Shift + Tab do.</summary>
        public void Step(int by) => bar?.Step(by);

        void Fit(float height)
        {
            var place = position;
            if (!Mathf.Approximately(place.height, height) || !Mathf.Approximately(place.width, Width) || (place.position - corner).sqrMagnitude > 0.25f)
                position = new Rect(corner.x, corner.y, Width, height);
        }

        // The window taken by its grip, or anywhere on the top line that is not the field or a button, and dragged:
        // it follows the pointer on the screen, and where it is let go is where it opens the next time.
        void Movable(VisualElement top)
        {
            bool held = false;
            Vector2 grabbed = default;
            top.RegisterCallback<PointerDownEvent>(down =>
            {
                if (down.button != 0) return;
                for (var over = down.target as VisualElement; over != null && over != top; over = over.parent)
                    if (over is TextField || over is Button || over is UnityEditor.UIElements.ToolbarSearchField) return;
                held = true;
                grabbed = down.position;
                top.CapturePointer(down.pointerId);
                down.StopPropagation();
            });
            top.RegisterCallback<PointerMoveEvent>(moved =>
            {
                if (!held || !top.HasPointerCapture(moved.pointerId)) return;
                Vector2 to = corner + (Vector2)moved.position - grabbed;
                var place = position;
                if ((to - place.position).sqrMagnitude < 0.25f) return;
                corner = to;
                position = new Rect(to.x, to.y, place.width, place.height);
            });
            top.RegisterCallback<PointerUpEvent>(up =>
            {
                if (!held) return;
                held = false;
                if (top.HasPointerCapture(up.pointerId)) top.ReleasePointer(up.pointerId);
                Keep(corner);
                bar?.TakeKeys(false);
            });
            top.RegisterCallback<PointerCaptureOutEvent>(_ => held = false);
        }
    }
}
