#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace GlitchArt.Studio
{
    /// <summary>
    /// The toolkit's camera rows (<see cref="SceneCameraToolbar"/>: Overlay, Mode, View, Level, Sky) laid in Unity's own
    /// Cameras overlay, under its camera list and preview, so the Scene view has one camera panel: the overlay open
    /// as a panel, or the popup its button opens when it is docked in a toolbar. Unity builds that content again when
    /// the overlay is opened, docked or resized: it is looked for a few times a second and the rows put back when they
    /// are gone (looking draws nothing); the preview is sized to its camera so nothing is letterboxed. The first time, the Cameras overlay is shown.
    /// </summary>
    [InitializeOnLoad]
    static class SceneCameraInCameras
    {
        // Unity's container of the Cameras overlay's camera bar and preview, in the panel and in the popup alike.
        const string CamerasId = "SceneView/CamerasOverlay", ContentName = "Cameras Preview Overlay", RowsName = "glitchart-camera-rows";
        const string ShownOnce = "GlitchArt.SceneCamera.CamerasShown";
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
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
            // The popup is made when the overlay's button is pressed: looked for at once then, not a quarter second later.
            if (view.TryGetOverlay(CamerasId, out var own))
            {
                var button = own.rootVisualElement?.Q<Button>();
                if (button != null && !hooked.TryGetValue(button, out _))
                {
                    hooked.Add(button, null);
                    button.RegisterCallback<PointerUpEvent>(_ => button.schedule.Execute(() => Attach(view)), TrickleDown.TrickleDown);
                    button.RegisterCallback<ClickEvent>(_ => button.schedule.Execute(() => Attach(view)), TrickleDown.TrickleDown);
                }
            }
            // The popup lives on the window's overlay canvas, not under the overlay: looked for from the top.
            var top = view.rootVisualElement;
            if (top == null) return;
            while (top.parent != null) top = top.parent;
            found.Clear();
            top.Query(ContentName).ToList(found);
            view.TryGetOverlay(CamerasId, out var overlay);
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
                    // Fitted again as soon as it is laid out (its width known), not at the next look.
                    content.RegisterCallback<GeometryChangedEvent>(_ => Fit(content, Aspect(overlay)));
                }
                Fit(content, Aspect(overlay));
            }
        }

        const float Width = 310f;
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Button, object> hooked = new();

        // The camera the overlay shows, its width over its height (the Game view's shape); 16:9 when unknown.
        static float Aspect(Overlay overlay)
        {
            Camera camera = null;
            try
            {
                var viewpoint = overlay?.GetType().GetProperty("viewpoint", Any)?.GetValue(overlay);
                camera = viewpoint?.GetType().GetProperty("TargetObject", Any)?.GetValue(viewpoint) as Camera;
            }
            catch (System.Exception) { }
            if (camera == null) camera = Camera.main;
            float aspect = camera != null ? camera.aspect : 16f / 9f;
            return float.IsNaN(aspect) || aspect < 0.2f || aspect > 5f ? 16f / 9f : aspect;
        }

        // No black bands: the preview exactly as high as the camera's picture at the panel's width, the panel as
        // high as what it holds (Unity gives it a height of its own, the preview filling the rest, letterboxed),
        // and at least Width wide so the rows' icons and words fit. Set only when they differ (setting draws again).
        static void Fit(VisualElement content, float aspect)
        {
            var box = content;
            while (box != null && box.name != "unity-overlay") box = box.parent;
            if (box == null) return;
            if (box.style.width.keyword == StyleKeyword.Undefined && box.style.width.value.value < Width) box.style.width = Width;
            if (box.style.height.keyword != StyleKeyword.Auto) box.style.height = StyleKeyword.Auto;
            float across = content.contentRect.width;
            if (float.IsNaN(across) || across <= 1f) return;
            VisualElement preview = null;
            foreach (var child in content.Children()) if (child.GetType().Name == "CameraPreview") preview = child;
            if (preview == null) return;
            float high = Mathf.Round(across / aspect);
            if (preview.style.height.keyword != StyleKeyword.Undefined || !Mathf.Approximately(preview.style.height.value.value, high))
            {
                preview.style.height = high;
                preview.style.flexGrow = 0f;
                preview.style.flexShrink = 0f;
            }
        }
    }
}
#endif
