#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace GlitchArt.Studio
{
    /// <summary>
    /// The Scene view's camera rows. Mode: the camera in use, lit (Default is Unity's own, Scene slides on a drag and
    /// turns with Option, Orbital turns round the selection and slides with nothing selected). View: a button a
    /// view (2D, Top, Iso, 3D), the one in use lit, then Frame and Reset as icons - the toolkit's own, or a package's (a
    /// map's, square to its grid: <see cref="SceneCamera.ViewsWith"/>). Level: the way down to the selection, each name
    /// a click away, the whole way under its depth. Sky: the scene's sky. Overlay, the first row: what is laid over the
    /// view, a switch each - the shortcut line, and what packages add (<see cref="SceneShow"/>).
    /// Not a panel of its own: its rows are drawn in Unity's Cameras overlay, under its camera list and preview
    /// (<see cref="SceneCameraInCameras"/>).
    /// </summary>
    static class SceneCameraToolbar
    {
        // Every row: its name in a column, then its control, as wide in every row (Controls).
        const float LabelWidth = 66f, RowHeight = 18f;
        // The controls' width: what the panel leaves beside the names (Unity's Cameras overlay, made 310 points wide).
        static float Controls = 228f;

        /// <summary>The rows' height, all five (four of a row each and the sky's strip), with GUILayout's margins.</summary>
        public const float Height = 4f * (RowHeight + 2f) + SkyHeight + 4f;
        const string Gestures = "\n\nThe wheel zooms toward the pointer; a click selects the top object and further clicks go down into it, "
            + "Shift + click goes back up to the parent; a double click zooms in on the selection, Shift + double click backs out, "
            + "Option + Shift + double click sets the angle back (isometric, then straight down) keeping the zoom.";
        static GUIStyle rowLabel;

        static GUIStyle Segment(int i, int n) =>
            n == 1 ? EditorStyles.miniButton : i == 0 ? EditorStyles.miniButtonLeft : i == n - 1 ? EditorStyles.miniButtonRight : EditorStyles.miniButtonMid;

        // A row's name: its icon, then the word.
        static void Label(string text, string icon, string tip, float height = RowHeight)
        {
            rowLabel ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, imagePosition = ImagePosition.ImageLeft, normal = { textColor = new Color(0.66f, 0.66f, 0.66f) } };
            GUILayout.Label(new GUIContent(" " + text, Picture(icon), tip), rowLabel, GUILayout.Width(LabelWidth), GUILayout.Height(height));
        }

        // One of Unity's own pictures by name (the dark skin's when there is one), null if Unity has none.
        static Texture Picture(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Texture picture = EditorGUIUtility.isProSkin ? EditorGUIUtility.FindTexture("d_" + name) : null;
            if (picture == null) picture = EditorGUIUtility.FindTexture(name);
            if (picture == null && name.EndsWith(" Icon")) picture = EditorGUIUtility.IconContent((EditorGUIUtility.isProSkin ? "d_" : "") + name)?.image ?? EditorGUIUtility.IconContent(name)?.image;
            return picture;
        }

        // One of Unity's own icons with a tip; its name in letters if Unity has none.
        static GUIContent Icon(string name, string fallback, string tip)
        {
            var picture = Picture(name);
            return picture != null ? new GUIContent(picture, tip) : new GUIContent(fallback, tip);
        }

        // An icon and a word, the icon left of it.
        static GUIContent Both(string text, string icon, string tip)
        {
            var picture = Picture(icon);
            return picture != null ? new GUIContent(" " + text, picture, tip) : new GUIContent(text, tip);
        }

        static bool Toggle(bool on, string text, string icon, string tip, int i, int n, float width) =>
            GUILayout.Toggle(on, Both(text, icon, tip), Segment(i, n), GUILayout.Width(width / n), GUILayout.Height(RowHeight)) != on;

        /// <summary>The rows, for a Scene view, as wide as <paramref name="width"/> points.</summary>
        public static void Draw(SceneView view, float width)
        {
            if (width > 0f) Controls = UnityEngine.Mathf.Max(160f, width - LabelWidth - 8f);
            // The pictures at a row's height, not their own.
            var iconSize = EditorGUIUtility.GetIconSize();
            EditorGUIUtility.SetIconSize(new Vector2(13f, 13f));
            try { Rows(view); }
            finally { EditorGUIUtility.SetIconSize(iconSize); }
        }

        static void Rows(SceneView view)
        {
            Show();
            using (new GUILayout.HorizontalScope())
            {
                Label("Mode", "Camera Icon", "The Scene view's camera");
                Mode(SceneCameraMode.Default, "SceneViewCamera", "Default: Unity's own Scene camera.", 0);
                Mode(SceneCameraMode.Scene, "ViewToolMove", "Scene: a drag slides the view, Option + drag turns it.", 1);
                Mode(SceneCameraMode.Orbital, "ViewToolOrbit", "Orbital: a drag turns the view round the selected object, all the way round; with nothing selected a drag slides, as in Scene. Option + drag slides.", 2);
            }
            using (new GUILayout.HorizontalScope())
            {
                // Buttons, one a view, the one in use lit; then Frame and Reset as icons. (A menu hid them:
                // each is a click away.)
                Label("View", "UnityEditor.SceneView", "How the Scene view looks at the scene");
                string now = view == null ? "3D" : view.in2DMode || SceneCamera.Is2D(view) ? "2D" : !view.orthographic ? "3D"
                    : Vector3.Dot(view.rotation * Vector3.forward, Vector3.down) > 0.999f ? "Top" : "Iso";
                const float icons = 2f * 30f, gap = 4f;
                float views = Controls - icons - gap;
                void ViewButton(string name, string icon, string tip, SceneViewAction action, int i)
                {
                    bool on = now == name;
                    if (Toggle(on, name, icon, tip, i, 4, views) && (!on || action == SceneViewAction.Toggle2D)) SceneCamera.View(view, action);
                }
                ViewButton("2D", "Sprite Icon", "2D: flat, square to the scene (or to the map), rotation locked", SceneViewAction.Toggle2D, 0);
                ViewButton("Top", "GridLayoutGroup Icon", "Top: straight down", SceneViewAction.Top, 1);
                ViewButton("Iso", "SceneViewOrtho", "Iso: isometric (orthographic, 35.26 degrees down, 45 round)", SceneViewAction.Isometric, 2);
                ViewButton("3D", "PreMatCube", "3D: tilted, in perspective", SceneViewAction.Perspective, 3);
                GUILayout.Space(gap);
                if (GUILayout.Button(Icon("ViewToolZoom", "Frame", "Frame: show the selection whole; with nothing selected, the whole scene (or the map)"), EditorStyles.miniButtonLeft, GUILayout.Width(icons / 2f), GUILayout.Height(RowHeight)))
                    SceneCamera.View(view, SceneViewAction.Frame);
                if (GUILayout.Button(Icon("Refresh", "Reset", "Reset: back to a plain view of the whole scene (out of 2D, in perspective, tilted, zoomed to fit)"), EditorStyles.miniButtonRight, GUILayout.Width(icons / 2f), GUILayout.Height(RowHeight)))
                    SceneCamera.ResetView(view);
            }
            Level();
            Sky();
        }

        static readonly SceneShow.Switch Shortcuts = new()
        {
            Name = "Shortcuts", Icon = "Shortcut Icon",
            Tip = "The line in the Scene view that says what the mouse does (hold Shift or Option to see what they add). Its own x hides it too; this brings it back.",
            Get = () => SceneCamera.Hints, Set = on => SceneCamera.Hints = on,
        };

        // What is laid over the Scene view, a switch each, lit when shown: the toolkit's shortcut line, then what
        // packages add (a simulation's HUD over the view).
        static void Show()
        {
            var switches = SceneShow.Now();
            switches.Insert(0, Shortcuts);
            using (new GUILayout.HorizontalScope())
            {
                Label("Overlay", "scenevis_visible_hover", "What is laid over the Scene view: click one to hide it or bring it back");
                float each = Controls / switches.Count;   // the row's whole width, shared
                for (int i = 0; i < switches.Count; i++)
                {
                    var s = switches[i];
                    bool on = false;
                    try { on = s.Get(); } catch (System.Exception) { }
                    if (GUILayout.Toggle(on, Both(s.Name, s.Icon, s.Tip), Segment(i, switches.Count), GUILayout.Width(each), GUILayout.Height(RowHeight)) != on)
                    {
                        try { s.Set(!on); } catch (System.Exception e) { Debug.LogException(e); }
                        SceneView.RepaintAll();
                    }
                }
            }
        }

        static GUIStyle crumb, crumbHere;

        // Where the selection is in its object, as the way down to it: each name selects that object. However deep
        // (ten levels do not fit in the bar), the first control is the depth and opens the whole way, a line a level;
        // beside it the end of the way, as many names as fit. The same whatever the camera.
        static void Level()
        {
            using (new GUILayout.HorizontalScope())
            {
                Label("Level", "UnityEditor.HierarchyWindow", "The way down to the selected object. Click a name to select that object; the number opens the whole way. In the Scene view a click goes one level down, Shift + click one back up.");
                crumb ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(2, 2, 0, 0), margin = new RectOffset(0, 0, EditorStyles.miniLabel.margin.top, EditorStyles.miniLabel.margin.bottom), normal = { textColor = new Color(0.66f, 0.66f, 0.66f) }, hover = { textColor = Color.white } };
                crumbHere ??= new GUIStyle(crumb) { fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.9f, 0.9f, 0.9f) } };
                var selected = Selection.activeTransform;
                float room = Controls;
                if (selected == null) { GUILayout.Label("nothing selected", crumb, GUILayout.Width(room), GUILayout.Height(RowHeight)); return; }
                var way = new System.Collections.Generic.List<Transform>();
                for (var t = selected; t != null; t = t.parent) way.Insert(0, t);
                // The depth, opening every level.
                var depth = new GUIContent($"{way.Count - 1} ▾", "Every level of the way, the top first");
                float depthWidth = 30f;
                if (GUILayout.Button(depth, EditorStyles.miniButton, GUILayout.Width(depthWidth), GUILayout.Height(RowHeight)))
                {
                    var menu = new GenericMenu();
                    for (int i = 0; i < way.Count; i++)
                    {
                        var t = way[i];
                        menu.AddItem(new GUIContent($"{i} · {t.name.Replace('/', ' ')}"), t == selected, () => Selection.activeTransform = t);
                    }
                    menu.AddSeparator("");
                    menu.AddItem(new GUIContent("Select nothing"), false, () => Selection.activeGameObject = null);
                    menu.ShowAsContext();
                }
                room -= depthWidth + 4f;
                // The end of the way, as many names as fit (the selected one always, cut short if it must be).
                float sep = crumb.CalcSize(new GUIContent(">")).x;
                int first = way.Count - 1;
                float used = Mathf.Min(room, crumbHere.CalcSize(new GUIContent(selected.name)).x);
                while (first > 0)
                {
                    float w = crumb.CalcSize(new GUIContent(way[first - 1].name)).x + sep;
                    if (used + w > room) break;
                    used += w; first--;
                }
                GUILayout.Space(4);
                for (int i = first; i < way.Count; i++)
                {
                    bool here = i == way.Count - 1;
                    var name = new GUIContent(way[i].name, here ? "Selected" : "Select " + way[i].name);
                    float w = here ? Mathf.Min(room - (used - crumbHere.CalcSize(name).x), crumbHere.CalcSize(name).x) : crumb.CalcSize(name).x;
                    if (GUILayout.Button(name, here ? crumbHere : crumb, GUILayout.Width(w), GUILayout.Height(RowHeight)) && !here) Selection.activeTransform = way[i];
                    if (!here) GUILayout.Label(">", crumb, GUILayout.Width(sep), GUILayout.Height(RowHeight));
                }
                GUILayout.FlexibleSpace();
            }
        }

        const float SkyHeight = 28f;
        static readonly int SkyPicker = "GlitchArt.SceneCamera.SkyPicker".GetHashCode();
        static GUIStyle skyName;

        // The sky in use, as a strip of its picture: a sky material or a picture dropped on it becomes the sky, a
        // click opens the picker, and the sky follows what is pointed at there.
        static void Sky()
        {
            using (new GUILayout.HorizontalScope())
            {
                Label("Sky", "Skybox Icon", "The scene's sky. Drop a sky material or a picture here (or a picture on the Scene view's empty background); click to choose one, the sky follows as you browse.", SkyHeight);
                var strip = GUILayoutUtility.GetRect(Controls, SkyHeight, GUILayout.Width(Controls));
                var e = Event.current;
                var sky = SceneSky.Current;
                bool over = strip.Contains(e.mousePosition);
                // (Its own tip: without one the panel's name comes up under the pointer.)
                GUI.Label(strip, new GUIContent("", "Drop a sky material or a picture here; click to choose one"), GUIStyle.none);
                switch (e.type)
                {
                    case EventType.Repaint:
                        EditorGUI.DrawRect(strip, new Color(0f, 0f, 0f, 0.35f));
                        var picture = SceneSky.Preview(sky);
                        if (picture != null) GUI.DrawTexture(strip, picture, ScaleMode.ScaleAndCrop, false);
                        // (Unity draws a material's preview a moment after it is asked for: looked at again until it is there.)
                        else if (sky != null && AssetPreview.IsLoadingAssetPreviews()) SceneView.RepaintAll();
                        skyName ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.LowerLeft, padding = new RectOffset(4, 4, 0, 2), normal = { textColor = Color.white } };
                        // The name on a dark band of its own, readable over any picture.
                        string name = sky != null ? sky.name : "No sky: drop one here";
                        EditorGUI.DrawRect(new Rect(strip.x, strip.yMax - 14f, strip.width, 14f), new Color(0f, 0f, 0f, 0.55f));
                        GUI.Label(strip, name, skyName);
                        if (over && DragAndDrop.visualMode == DragAndDropVisualMode.Copy)
                            GUI.DrawTexture(strip, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, new Color(0.35f, 0.65f, 1f, 1f), 2f, 2f);
                        break;
                    case EventType.DragUpdated:
                    case EventType.DragPerform:
                        if (!over) break;
                        var dragged = DragAndDrop.objectReferences;
                        if (dragged == null || dragged.Length != 1 || !SceneSky.Accepts(dragged[0])) break;
                        DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                        if (e.type == EventType.DragPerform) { DragAndDrop.AcceptDrag(); SceneSky.Use(dragged[0]); }
                        e.Use();
                        break;
                    case EventType.MouseDown:
                        if (!over || e.button != 0) break;
                        EditorGUIUtility.ShowObjectPicker<Material>(sky, false, "sky", SkyPicker);
                        e.Use();
                        break;
                    case EventType.ExecuteCommand:
                        if (e.commandName != "ObjectSelectorUpdated" || EditorGUIUtility.GetObjectPickerControlID() != SkyPicker) break;
                        // None in the picker takes the sky away; a material that is no sky is passed over.
                        var chosen = EditorGUIUtility.GetObjectPickerObject() as Material;
                        if (chosen == null || SceneSky.IsSky(chosen)) SceneSky.Set(chosen);
                        e.Use();
                        break;
                }
            }
        }

        static void Mode(SceneCameraMode mode, string icon, string tip, int i)
        {
            bool on = SceneCamera.Mode == mode;
            // A click on the lit one leaves it lit: one camera is always in use.
            if (Toggle(on, mode.ToString(), icon, tip + Gestures, i, 3, Controls) && !on) SceneCamera.Mode = mode;
        }
    }
}
#endif
