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
    /// of the objects named Ecal). The bar is moved by its grip, and opens again where it was left.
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
    /// The find bar of <see cref="SceneFind"/>: the editor's own search field, how many matches, and their list
    /// under it, in the editor's colours. Dragged by its grip (or anywhere on the bar outside the field), and
    /// opened again where it was left.
    /// </summary>
    public class SceneFindWindow : EditorWindow
    {
        const float Width = 480f, Bar = 32f, Row = 22f;
        const int Rows = 9;
        const string PlaceKey = "ForgeToolkit.SceneFind.Place";
        static Color Back => EditorGUIUtility.isProSkin ? new Color(0.22f, 0.22f, 0.22f) : new Color(0.78f, 0.78f, 0.78f);
        static Color Line => EditorGUIUtility.isProSkin ? new Color(0.1f, 0.1f, 0.1f) : new Color(0.5f, 0.5f, 0.5f);
        static Color Faint => EditorGUIUtility.isProSkin ? new Color(1f, 1f, 1f, 0.5f) : new Color(0f, 0f, 0f, 0.55f);

        [SerializeField] string query = "";
        TextField field; Label count; ListView list;
        List<SceneFind.Hit> hits = new List<SceneFind.Hit>();
        int at = -1;
        // The bar's top left corner on the screen: where it was opened or dragged to. (Kept here: a window just
        // opened does not say where it is yet, and its height changes with every search.)
        [SerializeField] Vector2 corner;

        /// <summary>The matches listed, and which one the bar is on (-1 before the first Tab).</summary>
        public IReadOnlyList<SceneFind.Hit> Hits => hits;
        public int At => at;

        /// <summary>Opens the bar where it was left, else under the top of the editor's window (or takes the keys back to it, its text selected).</summary>
        public static SceneFindWindow Open()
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
            window.TakeKeys();
            return window;
        }

        /// <summary>
        /// Where the bar opens in the editor's window: where it was last dragged to, kept inside the window (a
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

        void TakeKeys()
        {
            if (field == null) return;
            field.schedule.Execute(() => { field.Focus(); field.SelectAll(); });
        }

        void OnEnable() => EditorApplication.hierarchyChanged += Again;
        void OnDisable() { EditorApplication.hierarchyChanged -= Again; SceneFind.Forget(); }

        void CreateGUI()
        {
            var root = rootVisualElement;
            root.style.backgroundColor = Back;
            root.style.borderLeftWidth = root.style.borderRightWidth = root.style.borderTopWidth = root.style.borderBottomWidth = 1;
            root.style.borderLeftColor = root.style.borderRightColor = root.style.borderTopColor = root.style.borderBottomColor = Line;

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row; bar.style.alignItems = Align.Center;
            bar.style.height = Bar - 2f; bar.style.flexShrink = 0; bar.style.paddingLeft = 2; bar.style.paddingRight = 4;
            root.Add(bar);

            // The grip: what the bar is moved by (a popup has no title to take it by).
            var grip = new Label("\u22EE\u22EE") { tooltip = "Drag to move the find bar" };
            grip.style.color = Faint; grip.style.width = 16; grip.style.flexShrink = 0; grip.style.fontSize = 13;
            grip.style.unityTextAlign = TextAnchor.MiddleCenter; grip.style.letterSpacing = -4;
            bar.Add(grip);
            Movable(bar);

            // The editor's own search field (its magnifier, its cross that empties it), as in the Hierarchy and the Project window.
            var search = new UnityEditor.UIElements.ToolbarSearchField { value = query };
            search.style.flexGrow = 1; search.style.flexShrink = 1; search.style.width = StyleKeyword.Auto;
            search.RegisterValueChangedCallback(changed => { query = changed.newValue; Search(); });
            bar.Add(search);
            field = search.Q<TextField>();
            if (field != null) field.textEdition.placeholder = "Find an object, a component or a variable; a space between words narrows";

            count = new Label();
            count.style.color = Faint; count.style.marginLeft = 6; count.style.marginRight = 4; count.style.flexShrink = 0;
            bar.Add(count);

            var close = new Button(Close) { text = "×", tooltip = "Close (Esc)", focusable = false };
            close.style.width = 20; close.style.height = 18; close.style.fontSize = 14;
            close.style.paddingLeft = close.style.paddingRight = close.style.paddingTop = close.style.paddingBottom = 0;
            bar.Add(close);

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
            root.Add(list);

            // Before the text field or the focus ring take them: Tab and Enter walk the matches, Esc closes.
            root.RegisterCallback<KeyDownEvent>(Key, TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationMoveEvent>(Swallow, TrickleDown.TrickleDown);

            Search();
            TakeKeys();
        }

        // The bar taken by its grip, or anywhere that is not the field or a button, and dragged: the window follows
        // the pointer on the screen, and where it is let go is where it opens the next time.
        void Movable(VisualElement bar)
        {
            bool held = false;
            Vector2 grabbed = default;
            Vector2 OnScreen(Vector2 inWindow) => corner + inWindow;
            bar.RegisterCallback<PointerDownEvent>(down =>
            {
                if (down.button != 0) return;
                for (var over = down.target as VisualElement; over != null && over != bar; over = over.parent)
                    if (over is TextField || over is Button || over is UnityEditor.UIElements.ToolbarSearchField) return;
                held = true;
                grabbed = down.position;
                bar.CapturePointer(down.pointerId);
                down.StopPropagation();
            });
            bar.RegisterCallback<PointerMoveEvent>(moved =>
            {
                if (!held || !bar.HasPointerCapture(moved.pointerId)) return;
                Vector2 to = OnScreen(moved.position) - grabbed;
                var place = position;
                if ((to - place.position).sqrMagnitude < 0.25f) return;
                corner = to;
                position = new Rect(to.x, to.y, place.width, place.height);
            });
            bar.RegisterCallback<PointerUpEvent>(up =>
            {
                if (!held) return;
                held = false;
                if (bar.HasPointerCapture(up.pointerId)) bar.ReleasePointer(up.pointerId);
                Keep(corner);
                TakeKeys(false);
            });
            bar.RegisterCallback<PointerCaptureOutEvent>(_ => held = false);
        }

        void TakeKeys(bool select) { if (select) TakeKeys(); else field?.schedule.Execute(() => field.Focus()); }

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
            else if (pressed.keyCode == KeyCode.Escape) { Swallow(pressed); Close(); }
        }

        void Swallow(EventBase e)
        {
            e.StopImmediatePropagation();
            rootVisualElement.focusController?.IgnoreEvent(e);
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
            }
            float height = Bar + Mathf.Min(hits.Count, Rows) * Row + (hits.Count > 0 ? 4f : 0f);
            var place = position;
            if (!Mathf.Approximately(place.height, height) || !Mathf.Approximately(place.width, Width) || (place.position - corner).sqrMagnitude > 0.25f)
                position = new Rect(corner.x, corner.y, Width, height);
        }
    }
}
