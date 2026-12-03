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
    /// camera in the left column, beside the Hierarchy's eye and hand, saves a picture of the scene taken from
    /// that camera, as an SVG (<see cref="ScenePicture"/>).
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

        const float Column = 32f, Wide = 16f, Side = 13f;
        static readonly Color ColumnDark = new Color32(49, 49, 49, 255), ColumnLight = new Color32(190, 190, 190, 255);
        static Texture cameraIcon, photo;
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
                view.AlignViewToObject(camera.transform);
            }
            view.Focus();
            view.Repaint();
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
            if (!(item is GameObject line)) return;
            Event e = Event.current;
            Vector2 pointer = e.mousePosition;
            bool under = pointer.y >= row.y && pointer.y < row.yMax && pointer.x >= 0f && pointer.x <= row.xMax;
            if (e.type == EventType.Repaint)
            {
                // The Hierarchy's left column (its eye and its hand) is two places wide and both are taken: a
                // third beside them, the column's own shade, on every object's line and on down below the last.
                // (A selected line keeps its own colour there, as it does under the eye and the hand.)
                bool selected = Selection.Contains(line);
                float from = selected ? row.yMax : row.y;
                EditorGUI.DrawRect(new Rect(Column, from, Wide, row.yMax + 4000f - from), EditorGUIUtility.isProSkin ? ColumnDark : ColumnLight);
                Cube(line, row, selected, under);
            }
            bool pictured = HasPicture(line, out Camera through);
            if (through != null && e.type == EventType.MouseDown && e.button == 0 && e.clickCount == 2 && row.Contains(pointer))
            {
                SceneView view = ScenePicture.View;
                if (view != null)
                {
                    Selection.activeGameObject = line;
                    e.Use();
                    EditorApplication.delayCall += () => LookThrough(through, view);
                    return;
                }
            }
            if (pictured && under) Photo(row, pointer, through);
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

        // The picture's camera, on the line the pointer is over only (as the Hierarchy's eye is): small and faint
        // as the eye and the hand are, bright under the pointer.
        static void Photo(Rect row, Vector2 pointer, Camera through)
        {
            if (photo == null)
            {
                photo = EditorGUIUtility.IconContent(EditorGUIUtility.isProSkin ? "d_FrameCapture" : "FrameCapture").image;
                tipOfView = new GUIContent(string.Empty, "Save a picture as an SVG, as the Scene view shows it now");
                tipOfCamera = new GUIContent(string.Empty, "Save a picture of the scene as an SVG, seen from this camera");
                flat = new GUIStyle(GUIStyle.none) { alignment = TextAnchor.MiddleCenter };
            }
            SceneView view = ScenePicture.View;
            var at = new Rect(Column + 0.5f * (Wide - Side), row.y + 0.5f * (row.height - Side), Side, Side);
            Color before = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, view == null ? 0.2f : at.Contains(pointer) ? 1f : 0.45f);
            if (photo != null) GUI.DrawTexture(at, photo, ScaleMode.ScaleToFit);
            GUI.color = before;
            if (view != null && GUI.Button(at, through != null ? tipOfCamera : tipOfView, flat))
                EditorApplication.delayCall += () => ScenePicture.SaveAs(view, "svg", through);
        }
    }
}
