#if UNITY_EDITOR
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace GlitchArt.Studio
{
    /// <summary>
    /// The toolkit's camera rows (<see cref="SceneCameraToolbar"/>: Overlay, Mode, View, Level, Sky) laid in Unity's own
    /// Cameras overlay, under its camera list and preview, so the Scene view has one camera panel: the overlay open
    /// as a panel, or the popup its button opens when it is docked in a toolbar. Unity builds that content again when
    /// the overlay is opened, docked or resized: it is looked for a few times a second and the rows put back when they
    /// are gone (looking draws nothing). The first time, the Cameras overlay is shown.
    /// </summary>
    [InitializeOnLoad]
    static class SceneCameraInCameras
    {
        // Unity's container of the Cameras overlay's camera bar and preview, in the panel and in the popup alike.
        const string CamerasId = "SceneView/CamerasOverlay", ContentName = "Cameras Preview Overlay", RowsName = "glitchart-camera-rows";
        const string ShownOnce = "GlitchArt.SceneCamera.CamerasShown";
        static double next;
        static readonly List<VisualElement> found = new();

        static SceneCameraInCameras() => EditorApplication.update += Look;

        static void Look()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < next) return;
            next = now + 0.25;
            foreach (SceneView view in SceneView.sceneViews) Attach(view);
        }

        static void Attach(SceneView view)
        {
            if (view == null) return;
            if (!EditorPrefs.GetBool(ShownOnce, false) && view.TryGetOverlay(CamerasId, out var cameras))
            {
                EditorPrefs.SetBool(ShownOnce, true);
                cameras.displayed = true;
            }
            // The popup lives on the window's overlay canvas, not under the overlay: looked for from the top.
            var top = view.rootVisualElement;
            if (top == null) return;
            while (top.parent != null) top = top.parent;
            found.Clear();
            top.Query(ContentName).ToList(found);
            foreach (var content in found)
            {
                if (content.Q(RowsName) == null)
                {
                    var rows = new IMGUIContainer(() => SceneCameraToolbar.Draw(view, content.contentRect.width)) { name = RowsName };
                    rows.style.marginTop = 4f;
                    rows.style.height = SceneCameraToolbar.Height;
                    rows.style.flexGrow = 0f;
                    rows.style.flexShrink = 0f;
                    content.Add(rows);
                }
                Taller(content);
            }
        }

        // The overlay is as high as Unity sets it (its size, or the popup's): made taller by the rows, so the camera's
        // preview keeps its own height. Set again whenever Unity sets the height anew.
        static readonly ConditionalWeakTable<VisualElement, object> heightSet = new();

        static void Taller(VisualElement content)
        {
            var box = content;
            while (box != null && box.name != "unity-overlay") box = box.parent;
            if (box == null || box.style.height.keyword != StyleKeyword.Undefined) return;
            float now = box.style.height.value.value;
            if (heightSet.TryGetValue(box, out var set) && Mathf.Approximately((float)set, now)) return;
            float taller = now + SceneCameraToolbar.Height + 4f;
            box.style.height = taller;
            heightSet.AddOrUpdate(box, taller);
        }
    }
}
#endif
