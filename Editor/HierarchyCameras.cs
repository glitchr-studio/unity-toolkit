using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Forge.Toolkit
{
    /// <summary>
    /// Cameras in the Hierarchy. A camera's line has a camera before its name, in place of the cube. A double
    /// click on it sends the Scene view travelling to where that camera is, to see what it sees (Unity's own
    /// double click would only bring the camera itself into the view). With the pointer on the line, a small
    /// camera at the far left, where the Hierarchy's eye is on the other lines, saves a picture of the scene
    /// taken from that camera, as an SVG (<see cref="ScenePicture"/>). A hidden camera keeps its eye there, to
    /// be shown again; any is still hidden from the Scene view's own menus.
    ///
    /// A project adds to it: lines with a picture of their own before the name (<see cref="Icons"/>), lines
    /// that are not cameras and can be pictured all the same, as the Scene view shows them (<see cref="Pictured"/>),
    /// and its own way of looking through its cameras (<see cref="Looks"/>).
    /// </summary>
    [InitializeOnLoad]
    public static class HierarchyCameras
    {
        /// <summary>Each asked for the picture before an object's name; null from one that has none for it. The first that answers is drawn, before the camera's own.</summary>
        public static readonly List<Func<GameObject, Texture>> Icons = new List<Func<GameObject, Texture>>();

        /// <summary>Objects that are not cameras whose line has the picture's camera too: the picture is the Scene view's, as it shows now.</summary>
        public static readonly List<Func<GameObject, bool>> Pictured = new List<Func<GameObject, bool>>();

        /// <summary>A project's own way of putting a Scene view where a camera is; true from the one that did it, and the toolkit's is then not used.</summary>
        public static readonly List<Func<Camera, SceneView, bool>> Looks = new List<Func<Camera, SceneView, bool>>();

        const float Wide = 16f, Side = 13f;
        static Texture cameraIcon, photo;
        // The picture's camera as last drawn: where, through which camera, and whether it is there at all.
        static Rect shown;
        static Camera shownThrough;
        static bool showing;
        static Color[] grounds;
        static GUIContent tipOfView, tipOfCamera;
        static GUIStyle flat;

        static HierarchyCameras()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
#if UNITY_6000_5_OR_NEWER   // instance IDs became entity IDs; the old callback is an error from 6000.5
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += (id, rect) => OnItem(EditorUtility.EntityIdToObject(id), rect);
#elif UNITY_6000_3_OR_NEWER // the callback still gives an int, InstanceIDToObject is obsolete
            EditorApplication.hierarchyWindowItemOnGUI += (id, rect) => OnItem(EditorUtility.EntityIdToObject(id), rect);
#else
            EditorApplication.hierarchyWindowItemOnGUI += (id, rect) => OnItem(EditorUtility.InstanceIDToObject(id), rect);
#endif
        }

        /// <summary>Whether a camera is one of the scene's own: not the editor's hidden ones, not a preview's.</summary>
        public static bool Mine(Camera camera) => camera != null && camera.hideFlags == HideFlags.None && camera.cameraType == CameraType.Game;

        /// <summary>
        /// Sends a Scene view travelling to where a camera of the scene is, to see what it sees: its place, the way
        /// it looks, its lens (its height without perspective, its angle with). A project's own way first (<see cref="Looks"/>).
        /// </summary>
        public static void LookThrough(Camera camera, SceneView view = null)
        {
            view = view != null ? view : ScenePicture.View;
            if (camera == null || view == null) return;
            foreach (var look in Looks)
                if (look != null && look(camera, view)) return;
            // The view travels there (not there at once), so that where the camera stands is seen on the way.
            if (camera.orthographic)
            {
                // As high as the camera sees; the view's pivot ahead of it, inside what it shows.
                float ahead = Mathf.Clamp(0.5f * (camera.nearClipPlane + camera.farClipPlane), 1f, 100f);
                view.LookAt(camera.transform.position + camera.transform.forward * ahead, camera.transform.rotation, camera.orthographicSize, true, false);
            }
            else
            {
                SceneView.CameraSettings lens = view.cameraSettings;
                lens.fieldOfView = camera.fieldOfView;
                view.cameraSettings = lens;
                view.orthographic = false;
                // The view's pivot as far ahead of the camera as what the view was looking at (Unity's own
                // alignment puts it some twenty metres ahead whatever the scene: every zoom step is then
                // metres long, through all that stands near the camera).
                Vector3 eye = camera.transform.position, ahead = camera.transform.forward;
                float far = PivotAhead(eye, ahead, view.pivot, camera.nearClipPlane, camera.farClipPlane);
                view.LookAt(eye + ahead * far, camera.transform.rotation, far * Mathf.Sin(0.5f * camera.fieldOfView * Mathf.Deg2Rad), false, false);
            }
            view.Focus();
            view.Repaint();
        }

        /// <summary>
        /// How far ahead of a camera a view looking through it has its pivot: as far as the point the view was
        /// looking at is ahead of the camera, or as far as it is from it where it is behind; within what the
        /// camera sees, and not at the camera itself.
        /// </summary>
        public static float PivotAhead(Vector3 eye, Vector3 ahead, Vector3 lookedAt, float near, float far)
        {
            float along = Vector3.Dot(lookedAt - eye, ahead);
            if (along <= 0f) along = (lookedAt - eye).magnitude;
            float least = Mathf.Max(4f * near, 0.05f);
            return Mathf.Clamp(along, least, Mathf.Max(least, far));
        }

        /// <summary>
        /// A camera looked through is not left selected (the double click's first click selected it): Unity
        /// would draw its outline and its preview over the very view that shows what it sees.
        /// </summary>
        public static void Unselect(Camera camera)
        {
            if (camera == null || !Selection.Contains(camera.gameObject)) return;
            var kept = new List<UnityEngine.Object>(Selection.objects);
            kept.Remove(camera.gameObject);
            Selection.objects = kept.ToArray();
        }

        /// <summary>The picture drawn before an object's name in place of the cube; null for the cube.</summary>
        public static Texture IconOf(GameObject line)
        {
            if (line == null) return null;
            foreach (var icon in Icons)
            {
                Texture own = icon?.Invoke(line);
                if (own != null) return own;
            }
            if (!line.TryGetComponent(out Camera camera) || !Mine(camera)) return null;
            if (cameraIcon == null) cameraIcon = EditorGUIUtility.IconContent(EditorGUIUtility.isProSkin ? "d_SceneViewCamera" : "SceneViewCamera").image;
            return cameraIcon;
        }

        /// <summary>Whether an object's line has the picture's camera: a camera of the scene, or one a project named (<see cref="Pictured"/>).</summary>
        public static bool HasPicture(GameObject line, out Camera through)
        {
            through = null;
            if (line == null) return false;
            if (line.TryGetComponent(out Camera camera) && Mine(camera)) { through = camera; return true; }
            foreach (var pictured in Pictured)
                if (pictured != null && pictured(line)) return true;
            return false;
        }

        static void OnItem(UnityEngine.Object item, Rect row)
        {
            Event e = Event.current;
            Vector2 pointer = e.mousePosition;
            // The press on the picture's camera is taken here, on whichever line is drawn first: the Hierarchy's
            // eye is under it and is drawn before its own line's turn here, so on that line it has the press
            // already, and is made to let go of it.
            if (showing && e.button == 0 && shown.Contains(pointer) && (e.type == EventType.MouseDown || (e.type == EventType.Used && e.rawType == EventType.MouseDown)))
            {
                if (e.type == EventType.Used) GUIUtility.hotControl = 0; else e.Use();
                showing = false;
                SceneView into = ScenePicture.View;
                Camera from = shownThrough;
                if (into != null) EditorApplication.delayCall += () => ScenePicture.SaveAs(into, "svg", from);
                return;
            }
            if (!(item is GameObject line)) return;
            bool under = pointer.y >= row.y && pointer.y < row.yMax && pointer.x >= 0f && pointer.x <= row.xMax;
            bool selected = Selection.Contains(line);
            if (e.type == EventType.Repaint) Cube(line, row, selected, under);
            bool pictured = HasPicture(line, out Camera through);
            if (through != null && e.type == EventType.MouseDown && e.button == 0 && e.clickCount == 2 && row.Contains(pointer))
            {
                SceneView view = ScenePicture.View;
                if (view != null)
                {
                    e.Use();
                    EditorApplication.delayCall += () => { Unselect(through); LookThrough(through, view); };
                    return;
                }
            }
            if (e.type != EventType.Repaint || !under) return;
            // In the eye's place, unless the object is hidden: its eye then says so, and shows it again.
            showing = pictured && !SceneVisibilityManager.instance.IsHidden(line, false);
            if (showing) Photo(row, pointer, through, selected);
        }

        // The left column's own shades, as the Hierarchy has them: plain, under the pointer, selected, selected in a window that is not the one typed in.
        static Color Ground(int which)
        {
            if (grounds == null)
            {
                bool dark = EditorGUIUtility.isProSkin;
                grounds = new Color[]
                {
                    dark ? new Color32(49, 49, 49, 255) : new Color32(190, 190, 190, 255),
                    dark ? new Color32(64, 64, 64, 255) : new Color32(178, 178, 178, 255),
                    dark ? new Color32(52, 83, 125, 255) : new Color32(58, 114, 176, 255),
                    dark ? new Color32(66, 66, 66, 255) : new Color32(174, 174, 174, 255),
                };
                try
                {
                    Type styles = typeof(Editor).Assembly.GetType("UnityEditor.SceneVisibilityHierarchyGUI+Styles");
                    string[] names = { "backgroundColor", "hoveredBackgroundColor", "selectedBackgroundColor", "selectedNoFocusBackgroundColor" };
                    for (int i = 0; styles != null && i < names.Length; i++)
                        if (styles.GetField(names[i], System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(null) is Color own) grounds[i] = own;
                }
                catch (Exception) { }   // the editor's own, not promised: the shades above then
            }
            return grounds[which];
        }

        // The picture before the name, drawn over the cube on the line's own ground (plain, under the pointer,
        // selected). The object's icon itself is left alone: one set on it would be saved with the scene and
        // drawn in the Scene view too.
        static void Cube(GameObject line, Rect row, bool selected, bool under)
        {
            Texture drawn = IconOf(line);
            if (drawn == null) return;
            bool dark = EditorGUIUtility.isProSkin;
            bool focused = EditorWindow.focusedWindow != null && EditorWindow.focusedWindow.GetType().Name == "SceneHierarchyWindow";
            Color32 ground = selected
                ? (focused ? (dark ? new Color32(44, 93, 135, 255) : new Color32(58, 114, 176, 255)) : (dark ? new Color32(77, 77, 77, 255) : new Color32(174, 174, 174, 255)))
                : under ? (dark ? new Color32(68, 68, 68, 255) : new Color32(178, 178, 178, 255))
                : (dark ? new Color32(56, 56, 56, 255) : new Color32(200, 200, 200, 255));
            var at = new Rect(row.x, row.y, 16f, row.height);
            EditorGUI.DrawRect(at, ground);
            Color before = GUI.color;
            if (!line.activeInHierarchy) GUI.color = new Color(1f, 1f, 1f, 0.5f);
            GUI.DrawTexture(new Rect(at.x, at.y + 0.5f * (at.height - 16f), 16f, 16f), drawn, ScaleMode.ScaleToFit);
            GUI.color = before;
        }

        // The picture's camera, on the line the pointer is over only and in the eye's place, drawn over it on
        // the column's ground: small and faint as the eye and the hand are, bright under the pointer.
        static void Photo(Rect row, Vector2 pointer, Camera through, bool selected)
        {
            if (photo == null)
            {
                photo = EditorGUIUtility.IconContent(EditorGUIUtility.isProSkin ? "d_FrameCapture" : "FrameCapture").image;
                tipOfView = new GUIContent(string.Empty, "Save a picture as an SVG, as the Scene view shows it now");
                tipOfCamera = new GUIContent(string.Empty, "Save a picture of the scene as an SVG, seen from this camera");
                flat = new GUIStyle(GUIStyle.none) { alignment = TextAnchor.MiddleCenter };
            }
            SceneView view = ScenePicture.View;
            bool focused = EditorWindow.focusedWindow != null && EditorWindow.focusedWindow.GetType().Name == "SceneHierarchyWindow";
            shown = new Rect(0f, row.y, Wide, row.height);
            shownThrough = through;
            EditorGUI.DrawRect(shown, Ground(selected ? (focused ? 2 : 3) : 1));
            var at = new Rect(0.5f * (Wide - Side), row.y + 0.5f * (row.height - Side), Side, Side);
            Color before = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, view == null ? 0.2f : at.Contains(pointer) ? 1f : 0.45f);
            if (photo != null) GUI.DrawTexture(at, photo, ScaleMode.ScaleToFit);
            GUI.color = before;
            GUI.Label(shown, through != null ? tipOfCamera : tipOfView, flat);
        }
    }
}
