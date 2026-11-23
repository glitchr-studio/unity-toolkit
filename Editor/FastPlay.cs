using UnityEditor;
using UnityEngine;
#if UNITY_6000_3_OR_NEWER
using System.Linq;
using System.Reflection;
using UnityEditor.Overlays;
using UnityEditor.Toolbars;
using UnityEngine.UIElements;
#endif

namespace GlitchArt.Studio
{
    /// <summary>
    /// Fast Play: Play without reloading the scripts or the scene, for a game that starts in a blink. Unity's Enter Play
    /// Mode Options set to "Do not reload Domain or Scene" for this one Play, then put back as they were the moment the
    /// game runs (and again as it stops, and at the next start-up if the editor quit in between), so Unity's own Play
    /// button keeps reloading. Static fields keep their values from the last run: a script that relies on them being
    /// reset resets them in a [RuntimeInitializeOnLoadMethod(SubsystemRegistration)].
    /// A Fast Play button between Unity's Play and Pause, in their strip and their style (Unity 6000.3 and newer): a
    /// lightning bolt alone (beside Play, it reads as the fast one). Also a Fast Play button in the Game view's "Not playing" shade, Edit ▸ Play Mode ▸
    /// Fast Play (⇧⌥P). The button is pressed while a Fast Play runs; clicked then, it stops.
    /// After Jonathan Tremblay's Unity Fast Play (MIT, github.com/JonathanTremblay/UnityFastPlay).
    /// </summary>
    [InitializeOnLoad]
    public static class FastPlay
    {
        const string MenuPath = "Edit/Play Mode/Fast Play #&p";
        // Per project, in UserSettings/: the options to put back, and whether Fast Play still holds them.
        const string HeldKey = "GlitchArt.FastPlay.Held", OptionsKey = "GlitchArt.FastPlay.Options", EnabledKey = "GlitchArt.FastPlay.OptionsEnabled";
        const EnterPlayModeOptions Fast = EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;

        /// <summary>The tooltip and the words the buttons share.</summary>
        public const string Tooltip = "Fast Play (⇧⌥P): Play without reloading the scripts or the scene. Static fields keep their values from the last run.";

        // Survives the run since the domain is not reloaded; read back from the settings after a reload otherwise.
        static bool running;

        /// <summary>Whether the game running now was started by Fast Play.</summary>
        public static bool Running => running && EditorApplication.isPlayingOrWillChangePlaymode;

        static bool Held
        {
            get => EditorUserSettings.GetConfigValue(HeldKey) == "1";
            set => EditorUserSettings.SetConfigValue(HeldKey, value ? "1" : null);
        }

        static FastPlay()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            // Quit or crashed during a Fast Play: Unity's Play would skip reloads from now on.
            if (Held && !EditorApplication.isPlayingOrWillChangePlaymode) Restore();
#if UNITY_6000_3_OR_NEWER
            EditorApplication.update += KeepStyled;
            EditorApplication.pauseStateChanged += _ => { StyleAsPlayButtons(); EditorApplication.delayCall += StyleAsPlayButtons; };
#endif
        }

        /// <summary>Starts the game without reloading scripts or scene; stops it if it is running.</summary>
        public static void Toggle()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; return; }
            if (!Held)
            {
                EditorUserSettings.SetConfigValue(OptionsKey, ((int)EditorSettings.enterPlayModeOptions).ToString());
                EditorUserSettings.SetConfigValue(EnabledKey, EditorSettings.enterPlayModeOptionsEnabled ? "1" : "0");
                Held = true;
            }
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = Fast;
            running = true;
            EditorApplication.isPlaying = true;
            Repaint();
        }

        static void Restore()
        {
            int.TryParse(EditorUserSettings.GetConfigValue(OptionsKey), out int options);
            EditorSettings.enterPlayModeOptions = (EnterPlayModeOptions)options;
            EditorSettings.enterPlayModeOptionsEnabled = EditorUserSettings.GetConfigValue(EnabledKey) == "1";
            Held = false;
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            // Put back as soon as the game runs: what Fast Play changed only had to last for this one Play.
            if (Held && change is PlayModeStateChange.EnteredPlayMode or PlayModeStateChange.ExitingPlayMode or PlayModeStateChange.EnteredEditMode) Restore();
            if (change == PlayModeStateChange.EnteredEditMode) running = false;
            Repaint();
        }

        static void Repaint()
        {
#if UNITY_6000_3_OR_NEWER
            MainToolbar.Refresh(ToolbarPath);
#endif
            GameViewShade.Refresh();
        }

        static Texture2D icon;

        /// <summary>The icon's width in points, for a height of 16: square, as Unity's own icons are.</summary>
        public const int IconWidth = 16;

        /// <summary>
        /// A lightning bolt, drawn as Unity draws its Play icon: 16 points (32 pixels), one grey, the skin's.
        /// </summary>
        public static Texture2D Icon
        {
            get
            {
                if (icon != null) return icon;
                // The grey of Unity's PlayButton icon: 0.769 on the dark skin; the light skin's is darker.
                var grey = EditorGUIUtility.isProSkin ? new Color(0.769f, 0.769f, 0.769f) : new Color(0.333f, 0.333f, 0.333f);
                // In points, y down, 16 x 16: the bolt, 11 high about the centre, a little over Play's triangle (10).
                var bolt = new[] { new Vector2(9.5f, 1f), new Vector2(3.5f, 9f), new Vector2(7.5f, 9f), new Vector2(6.5f, 15f), new Vector2(12.5f, 7f), new Vector2(8.5f, 7f), new Vector2(10.5f, 1f) };
                for (int i = 0; i < bolt.Length; i++) bolt[i] = new Vector2(8f, 8f) + (bolt[i] - new Vector2(8f, 8f)) * 0.8f;
                bool Drawn(Vector2 p) => Inside(bolt, p);
                const int height = 32, width = IconWidth * 2, sub = 4;
                icon = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, name = "FastPlay@2x", filterMode = FilterMode.Bilinear };
                var pixels = new Color[width * height];
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int inside = 0; // 4 x 4 samples a pixel: smooth edges
                    for (int sy = 0; sy < sub; sy++)
                    for (int sx = 0; sx < sub; sx++)
                        if (Drawn(new Vector2((x + (sx + 0.5f) / sub) * 0.5f, 16f - (y + (sy + 0.5f) / sub) * 0.5f))) inside++;
                    var c = grey; c.a = inside / (float)(sub * sub);
                    pixels[y * width + x] = c;
                }
                icon.SetPixels(pixels);
                icon.Apply();
                return icon;
            }
        }

        static bool Inside(Vector2[] polygon, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
                if ((polygon[i].y > p.y) != (polygon[j].y > p.y) && p.x < (polygon[j].x - polygon[i].x) * (p.y - polygon[i].y) / (polygon[j].y - polygon[i].y) + polygon[i].x)
                    inside = !inside;
            return inside;
        }

        [MenuItem(MenuPath, false, 160)]
        static void MenuToggle() => Toggle();

#if UNITY_6000_3_OR_NEWER
        const string ToolbarPath = "Fast Play", ShownKey = "GlitchArt.FastPlay.ButtonShown", PlacedKey = "GlitchArt.FastPlay.ButtonPlaced";

        [MainToolbarElement(ToolbarPath, defaultDockPosition = MainToolbarDockPosition.Middle, defaultDockIndex = 0)]
        public static MainToolbarElement ToolbarButton()
        {
            // Unity's look: a grey icon on the Play buttons' grey, pressed while a Fast Play runs (clicked, it stops
            // any game, as Unity's Play does).
            var content = new MainToolbarContent(Icon, Tooltip);
            EditorApplication.delayCall += StyleAsPlayButtons; // the element is built after this returns
            return new MainToolbarToggle(content, Running && EditorApplication.isPlaying, _ => Toggle());
        }

        static StyleSheet sheet;
        static double nextStyleCheck;
        static VisualElement kept; // the button now in Unity's strip

        const string ButtonName = "glitch-art-fast-play", StripElement = "unity-editor-toolbar__button-strip-element";

        internal static VisualElement Root(Overlay overlay) =>
            overlay == null ? null : typeof(Overlay).GetProperty("rootVisualElement", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(overlay) as VisualElement;

        // The button belongs right of Play, inside Unity's strip of Play, Pause and Step, and a toolbar element can only
        // sit beside that strip: the button Unity builds for this element is moved into the strip, second, where the
        // strip's own rules draw it as they draw Play, and this element's emptied overlay is taken out of sight. The toolbar builds
        // a new button when it refreshes: the new one takes the old one's place. Unity rebuilds its strip when the game
        // is paused or goes on, and the button is gone with the old strip: the same button is put back at once (seen
        // every editor tick), since a new one from the toolbar comes two checks later and the strip was seen without
        // the button, a button narrower, for up to a second at every pause. Without Unity's strip (its toolbar changed), the button stays in its own overlay, styled
        // there by FastPlay.uss.
        static void StyleAsPlayButtons()
        {
            var overlay = FindOverlay();
            var root = Root(overlay);
            var strip = root?.Q(className: "unity-toolbar-overlay");
            if (strip == null) return;
            var playStrip = Root(FindOverlay("Play Mode Controls"))?.Q(className: "unity-toolbar-overlay");
            if (playStrip != null && playStrip.childCount > 0)
            {
                var placed = playStrip.Q(ButtonName);
                var built = strip.Children().FirstOrDefault();
                if (!overlay.displayed) { placed?.RemoveFromHierarchy(); kept = null; return; } // hidden from the toolbar's menu
                if (built != null)
                {
                    placed?.RemoveFromHierarchy();
                    built.name = ButtonName;
                    built.AddToClassList(StripElement);
                    built.AddToClassList(StripElement + "--middle");
                    var image = built.Q<Image>();
                    if (image != null) image.style.width = IconWidth;
                    playStrip.Insert(1, built);
                    kept = built;
                    // (Taken out with Unity's old strip: back in the new one before the toolbar is drawn again.)
                    built.RegisterCallback<DetachFromPanelEvent>(e =>
                    {
                        // On the toolbar's own schedule (run before it draws), and at the editor's next tick should that fail.
                        e.originPanel?.visualTree?.schedule.Execute(StyleAsPlayButtons);
                        EditorApplication.delayCall += StyleAsPlayButtons;
                    });
                }
                else if (placed == null && kept != null) { kept.RemoveFromHierarchy(); playStrip.Insert(1, kept); } // Unity rebuilt its strip: the same button, back
                else if (placed == null) { MainToolbar.Refresh(ToolbarPath); return; } // no button yet: a new one
                else if (playStrip.IndexOf(placed) != 1) { placed.RemoveFromHierarchy(); playStrip.Insert(1, placed); }
                // Out of the toolbar's flow and unseen, not "display: none": that is how Unity reads an overlay as
                // hidden by the user, and the button would go with it.
                root.style.position = Position.Absolute;
                root.style.visibility = Visibility.Hidden;
                return;
            }
            root.style.position = Position.Relative;
            root.style.visibility = Visibility.Visible;
            if (sheet == null) sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>("Packages/io.glitchr.toolkit/Editor/FastPlay.uss");
            if (sheet != null && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
            if (!strip.ClassListContains("unity-editor-toolbar__button-strip")) strip.AddToClassList("unity-editor-toolbar__button-strip");
            foreach (var button in strip.Children())
            {
                if (!button.ClassListContains(StripElement)) button.AddToClassList(StripElement);
                var image = button.Q<Image>();
                if (image != null) image.style.width = IconWidth;
            }
        }

        static void KeepStyled()
        {
            // (The button out of the toolbar: Unity rebuilt its strip. Put back now, not at the next check.)
            if (kept != null && kept.panel == null) { StyleAsPlayButtons(); return; }
            if (EditorApplication.timeSinceStartup < nextStyleCheck) return;
            nextStyleCheck = EditorApplication.timeSinceStartup + 0.5;
            ShowButtonOnce(); // the toolbar can come after the first call: tried again until done
            StyleAsPlayButtons();
        }

        // Unity adds a new toolbar element hidden, and before Play: shown and put right of Play, Pause and Step once per
        // project, then the toolbar's right-click menu and a drag decide.
        static void ShowButtonOnce()
        {
            if (EditorUserSettings.GetConfigValue(ShownKey) == "1" && EditorUserSettings.GetConfigValue(PlacedKey) == "1") return;
            try
            {
                var overlay = FindOverlay();
                if (overlay == null) return;
                if (EditorUserSettings.GetConfigValue(ShownKey) != "1") overlay.displayed = true;
                EditorUserSettings.SetConfigValue(ShownKey, "1");
                var play = FindOverlay("Play Mode Controls");
                var dockAfter = typeof(Overlay).GetMethod("DockAfter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (play == null || dockAfter == null) return;
                dockAfter.Invoke(overlay, new object[] { play });
                EditorUserSettings.SetConfigValue(PlacedKey, "1");
            }
            catch (System.Exception) { /* Unity's toolbar changed: right-click the toolbar ▸ Fast Play shows it, a drag moves it. */ }
        }

        internal static Overlay FindOverlay(string id = ToolbarPath)
        {
            try
            {
                var type = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.MainToolbarWindow");
                var window = type == null ? null : Resources.FindObjectsOfTypeAll(type).FirstOrDefault();
                var canvas = window == null ? null : type.GetProperty("overlayCanvas", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(window) as OverlayCanvas;
                return canvas?.overlays?.FirstOrDefault(o => o.id == id);
            }
            catch (System.Exception) { return null; } // Unity's toolbar changed: the button stays, unstyled
        }
#endif
    }
}
