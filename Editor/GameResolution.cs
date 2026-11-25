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
    /// The game's resolution from the editor's toolbar (Unity 6000.3 and newer): one button right of the Scene camera's,
    /// showing the resolution the Game view renders at (Window, 720p, 1080p, 1440p, 4K), a click choosing another. The
    /// cost of a frame grows with its pixels: a Game view at 4K renders four times the pixels of 1080p, whatever its
    /// window's size. Window renders at the Game view's own size (Unity's Free Aspect). It is the Game view's own
    /// setting, set in every Game view open, and its own menu changes it too: the button follows.
    /// </summary>
    [InitializeOnLoad]
    public static class GameResolution
    {
        /// <summary>The resolutions offered: a name and its height (0: the window's own size); 16:9.</summary>
        public static readonly (string name, int height)[] Choices = { ("Window", 0), ("720p", 720), ("1080p", 1080), ("1440p", 1440), ("4K", 2160) };

        static GameResolution()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
#if UNITY_6000_3_OR_NEWER
            EditorApplication.update += ShowOnce;
            EditorApplication.update += Follow;
#endif
        }

        static readonly Assembly Editor = typeof(UnityEditor.Editor).Assembly;
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        /// <summary>The Game view sizes of the current platform (Unity's GameViewSizeGroup), null when Unity's inner API changed.</summary>
        static object Group()
        {
            var sizes = Editor.GetType("UnityEditor.GameViewSizes");
            var instance = sizes == null ? null : typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance")?.GetValue(null);
            return instance == null ? null : sizes.GetProperty("currentGroup", Any)?.GetValue(instance);
        }

        static Object[] GameViews()
        {
            var type = Editor.GetType("UnityEditor.GameView");
            return type == null ? new Object[0] : Resources.FindObjectsOfTypeAll(type);
        }

        /// <summary>The size a Game view renders at: (0, 0) for its window's own size; null when there is none or Unity's inner API changed.</summary>
        public static Vector2Int? Current()
        {
            try
            {
                var views = GameViews();
                if (views.Length == 0) return null;
                var size = views[0].GetType().GetProperty("currentGameViewSize", Any)?.GetValue(views[0]);
                if (size == null) return null;
                var t = size.GetType();
                bool fixedSize = t.GetProperty("sizeType", Any).GetValue(size).ToString() == "FixedResolution";
                return fixedSize ? new Vector2Int((int)t.GetProperty("width", Any).GetValue(size), (int)t.GetProperty("height", Any).GetValue(size)) : Vector2Int.zero;
            }
            catch (System.Exception) { return null; }
        }

        /// <summary>The name shown for a size: one of <see cref="Choices"/>, else its height or its two sides.</summary>
        public static string NameOf(Vector2Int? size)
        {
            if (size == null) return "Resolution";
            var s = size.Value;
            foreach (var (name, height) in Choices)
                if (height == 0 ? s == Vector2Int.zero : s.y == height && s.x == Width(height)) return name;
            return s == Vector2Int.zero ? "Aspect" : s.x == Width(s.y) ? $"{s.y}p" : $"{s.x}x{s.y}";
        }

        static int Width(int height) => Mathf.RoundToInt(height * 16f / 9f);

        /// <summary>Sets every Game view to render at a height (16:9; 0: its window's own size); the size is added to the Game view's list when it is not there. False when Unity's inner API changed.</summary>
        public static bool Set(int height)
        {
            try
            {
                var group = Group();
                if (group == null) return false;
                var g = group.GetType();
                int count = (int)g.GetMethod("GetTotalCount", Any).Invoke(group, null);
                int found = -1;
                for (int i = 0; i < count && found < 0; i++)
                {
                    var size = g.GetMethod("GetGameViewSize", Any).Invoke(group, new object[] { i });
                    var t = size.GetType();
                    bool fixedSize = t.GetProperty("sizeType", Any).GetValue(size).ToString() == "FixedResolution";
                    int w = (int)t.GetProperty("width", Any).GetValue(size), h = (int)t.GetProperty("height", Any).GetValue(size);
                    if (height == 0 ? !fixedSize && w == 0 && h == 0 : fixedSize && h == height && w == Width(height)) found = i;
                }
                if (found < 0)
                {
                    if (height == 0) return false;
                    var sizeType = Editor.GetType("UnityEditor.GameViewSizeType");
                    var size = System.Activator.CreateInstance(Editor.GetType("UnityEditor.GameViewSize"), System.Enum.Parse(sizeType, "FixedResolution"), Width(height), height, $"{height}p");
                    g.GetMethod("AddCustomSize", Any).Invoke(group, new[] { size });
                    found = count;
                }
                foreach (var view in GameViews())
                {
                    view.GetType().GetMethod("SizeSelectionCallback", Any)?.Invoke(view, new object[] { found, null });
                    ((EditorWindow)view).Repaint();
                }
                Refresh();
                return true;
            }
            catch (System.Exception e) { Debug.LogWarning($"Forge Toolkit: the Game view's resolution could not be set ({e.GetBaseException().Message}); its own menu sets it."); return false; }
        }

        static void Refresh()
        {
#if UNITY_6000_3_OR_NEWER
            shown = NameOf(Current());
            MainToolbar.Refresh(Path);
#endif
        }

#if UNITY_6000_3_OR_NEWER
        const string Path = "Game Resolution/Resolution", ShownKey = "GlitchArt.GameResolution.PlacedAfterCamera";
        static string shown;
        static double nextFollow, nextShow;

        [MainToolbarElement(Path, defaultDockPosition = MainToolbarDockPosition.Middle, defaultDockIndex = 13)]
        public static MainToolbarElement ResolutionButton()
        {
            shown = NameOf(Current());
            return new MainToolbarDropdown(new MainToolbarContent(shown, "The resolution the game renders at in the Game view: a frame costs more the more pixels it has. Window: the Game view's own size."), Menu);
        }

        static void Menu(Rect rect)
        {
            var now = NameOf(Current());
            var menu = new GenericMenu();
            foreach (var (name, height) in Choices)
            {
                var label = height == 0 ? "Window (the Game view's size)" : $"{name} ({Width(height)} x {height})";
                int h = height;
                menu.AddItem(new GUIContent(label), name == now, () => Set(h));
            }
            menu.DropDown(rect);
        }

        // The Game view's own menu changes it too: the button follows, looked at twice a second.
        static void Follow()
        {
            if (EditorApplication.timeSinceStartup < nextFollow) return;
            nextFollow = EditorApplication.timeSinceStartup + 0.5;
            var name = NameOf(Current());
            if (name != shown) { shown = name; MainToolbar.Refresh(Path); }
        }

        // Unity adds a new toolbar element hidden: shown once per project, right of the Scene camera's button (else of
        // the game's sound).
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
                var after = FastPlay.FindOverlay("Scene Camera/Reset") ?? FastPlay.FindOverlay("Game Sound/Volume") ?? FastPlay.FindOverlay("Game Sound/Mute") ?? FastPlay.FindOverlay() ?? FastPlay.FindOverlay("Play Mode Controls");
                var dockAfter = typeof(Overlay).GetMethod("DockAfter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (after != null && dockAfter != null) dockAfter.Invoke(button, new object[] { after });
            }
            catch (System.Exception) { EditorUserSettings.SetConfigValue(ShownKey, "1"); /* Unity's toolbar changed: right-click the toolbar > Game Resolution shows it. */ }
        }
#endif
    }
}
