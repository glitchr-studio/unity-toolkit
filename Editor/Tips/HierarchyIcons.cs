using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GlitchArt.Studio
{
    /// <summary>
    /// Icons in the Hierarchy in place of Unity's grey cube, from rules packages register: a rule looks at a
    /// GameObject and returns its icon, or null when the object is not one of its own. The first rule with an icon
    /// wins. Drawn by the editor, nothing set on the objects or saved in the scene.
    /// <code>
    /// [InitializeOnLoad] static class MyIcons { static MyIcons() => HierarchyIcons.Register(go => ...); }
    /// </code>
    /// </summary>
    [InitializeOnLoad]
    public static class HierarchyIcons
    {
        static readonly List<Func<GameObject, Texture>> Rules = new();

        static HierarchyIcons()
        {
#if UNITY_6000_5_OR_NEWER   // instance IDs became entity IDs; the old callback is an error from 6000.5
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += (id, row) => Draw(EditorUtility.EntityIdToObject(id), row, () => Selection.Contains(id));
#elif UNITY_6000_3_OR_NEWER // the callback still gives an int, the int lookups are obsolete
            EditorApplication.hierarchyWindowItemOnGUI += (id, row) => Draw(EditorUtility.EntityIdToObject(id), row, () => Selection.Contains((EntityId)id));
#else
            EditorApplication.hierarchyWindowItemOnGUI += (id, row) => Draw(EditorUtility.InstanceIDToObject(id), row, () => Selection.Contains(id));
#endif
        }

        /// <summary>Adds a rule (once, however often it is registered: a domain reload runs the registrations again).</summary>
        public static void Register(Func<GameObject, Texture> rule)
        {
            if (rule != null && !Rules.Contains(rule)) Rules.Add(rule);
        }

        public static void Unregister(Func<GameObject, Texture> rule) => Rules.Remove(rule);

        static void Draw(Object item, Rect row, Func<bool> selected)
        {
            if (Rules.Count == 0 || Event.current.type != EventType.Repaint || item is not GameObject go) return;
            foreach (var rule in Rules)
            {
                Texture icon;
                try { icon = rule(go); }
                catch (Exception e) { Debug.LogException(e); continue; }
                if (icon == null) continue;
                DrawOverCube(row, icon, selected());
                return;
            }
        }

        /// <summary>
        /// Draws an icon where the Hierarchy draws the object's cube: the row's own colour first (selected with the
        /// window focused or not, or plain, in the dark or the light skin), so the cube does not show through.
        /// </summary>
        public static void DrawOverCube(Rect row, Texture icon, bool selected)
        {
            var at = new Rect(row.x, row.y, row.height, row.height);
            bool focused = EditorWindow.focusedWindow != null && EditorWindow.focusedWindow.GetType().Name == "SceneHierarchyWindow";
            Color back = EditorGUIUtility.isProSkin
                ? (selected ? (focused ? new Color(0.17f, 0.36f, 0.53f) : new Color(0.30f, 0.30f, 0.30f)) : new Color(0.22f, 0.22f, 0.22f))
                : (selected ? (focused ? new Color(0.23f, 0.45f, 0.69f) : new Color(0.68f, 0.68f, 0.68f)) : new Color(0.78f, 0.78f, 0.78f));
            EditorGUI.DrawRect(at, back);
            GUI.DrawTexture(at, icon, ScaleMode.ScaleToFit);
        }
    }
}
