using UnityEditor;
using UnityEngine;
#if UNITY_6000_3_OR_NEWER
using System.Reflection;
using UnityEditor.Overlays;
using UnityEditor.Toolbars;
#endif

namespace GlitchArt.Studio
{
    /// <summary>
    /// Reset Scene Camera, in the main toolbar after the game's volume and in Tools > Forge Toolkit: the Scene view
    /// put back to a plain view of everything drawn (<see cref="SceneCamera.ResetView"/>), for when a zoom or a
    /// flight has left it where nothing is seen. The view last used, or every Scene view when none was.
    /// </summary>
    [InitializeOnLoad]
    public static class SceneCameraButton
    {
        const string Menu = "Tools/Forge Toolkit/Reset Scene Camera";
        public const string Tooltip = "Reset the Scene view's camera: everything in the scene back in view.";

        static SceneCameraButton()
        {
#if UNITY_6000_3_OR_NEWER
            EditorApplication.update += ShowOnce;
            EditorApplication.update += KeepStyled;
#endif
        }

        /// <summary>Puts the Scene view last used back on the scene (every Scene view when none was used); how many it reset.</summary>
        [MenuItem(Menu)]
        public static void ResetMenu() => Reset();

        public static int Reset()
        {
            var last = SceneView.lastActiveSceneView;
            if (last != null) { SceneCamera.ResetView(last); return 1; }
            int n = 0;
            foreach (SceneView view in SceneView.sceneViews) { SceneCamera.ResetView(view); n++; }
            return n;
        }

#if UNITY_6000_3_OR_NEWER
        const string Path = "Scene Camera/Reset", ShownKey = "GlitchArt.SceneCamera.ResetShown";

        [MainToolbarElement(Path, defaultDockPosition = MainToolbarDockPosition.Middle, defaultDockIndex = 12)]
        public static MainToolbarElement ResetButton()
        {
            var icon = EditorGUIUtility.IconContent("d_SceneViewCamera").image as Texture2D;
            return new MainToolbarButton(new MainToolbarContent(icon, Tooltip), () => Reset());
        }

        static double nextShow, nextStyle;
        static UnityEngine.UIElements.StyleSheet sheet;

        // Drawn as Play, Pause, Step and Mute are (FastPlay.uss). The toolbar builds new elements when it refreshes:
        // seen twice a second.
        static void KeepStyled()
        {
            if (EditorApplication.timeSinceStartup < nextStyle) return;
            nextStyle = EditorApplication.timeSinceStartup + 0.5;
            try
            {
                var root = FastPlay.Root(FastPlay.FindOverlay(Path));
                var strip = UnityEngine.UIElements.UQueryExtensions.Q(root, className: "unity-toolbar-overlay");
                if (strip == null) return;
                if (sheet == null) sheet = AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.StyleSheet>("Packages/io.glitchr.toolkit/Editor/FastPlay.uss");
                if (sheet != null && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
                root.EnableInClassList("glitch-art-play-style", true);
                strip.EnableInClassList("unity-editor-toolbar__button-strip", true);
                foreach (var child in strip.Children()) child.EnableInClassList("unity-editor-toolbar__button-strip-element", true);
            }
            catch (System.Exception) { /* Unity's toolbar changed: the button stays, in the toolbar's plain style. */ }
        }

        // Unity adds a new toolbar element hidden: shown once per project, after the game's volume; then the
        // toolbar's right-click menu and a drag decide.
        static void ShowOnce()
        {
            if (EditorApplication.timeSinceStartup < nextShow) return;
            nextShow = EditorApplication.timeSinceStartup + 0.5;
            if (EditorUserSettings.GetConfigValue(ShownKey) == "1") { EditorApplication.update -= ShowOnce; return; }
            try
            {
                Overlay button = FastPlay.FindOverlay(Path);
                if (button == null) return; // the toolbar can come later: tried again
                button.displayed = true;
                EditorUserSettings.SetConfigValue(ShownKey, "1");
                var after = FastPlay.FindOverlay("Game Sound/Volume") ?? FastPlay.FindOverlay("Play Mode Controls");
                var dockAfter = typeof(Overlay).GetMethod("DockAfter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (after != null && dockAfter != null) dockAfter.Invoke(button, new object[] { after });
            }
            catch (System.Exception) { EditorUserSettings.SetConfigValue(ShownKey, "1"); /* Unity's toolbar changed: right-click the toolbar > Scene Camera shows it. */ }
        }
#endif
    }
}
