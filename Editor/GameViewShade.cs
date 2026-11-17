using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace GlitchArt.Studio
{
    /// <summary>
    /// The Game view says when the game is stopped: outside Play it is shaded, with "Not playing" and a Play button
    /// and a Fast Play button over it (the view under it is still the camera's, still seen, and so is an interface the scene shows outside
    /// Play, a HUD's preview: the shade is the same in every scene). A paused game is shaded too, with "Paused", a
    /// Resume and a Step button; running, nothing is over it. Each shade has a "Show this" box on it: unticked, that
    /// shade stays away (a paused game is then looked at bare) until the menu brings it back. The open scene's name
    /// can stand over the title (Project Settings ▸ Forge Toolkit). Only the Game view: the Scene view's camera
    /// previews are left as they are. Tools ▸ Forge Toolkit ▸ Game View Shade, and ... When Paused, turn them on and off.
    /// </summary>
    [InitializeOnLoad]
    public static class GameViewShade
    {
        const string Key = "GlitchArt.GameViewShade", Menu = "Tools/Forge Toolkit/Game View Shade", Name = "glitch-art-game-shade";
        const string PausedKey = "GlitchArt.GameViewShade.Paused", PausedMenu = "Tools/Forge Toolkit/Game View Shade When Paused";
        static readonly Type GameView = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView");
        static double next;

        /// <summary>Whether the Game view is shaded when the game is not running (kept per user).</summary>
        public static bool Enabled
        {
            get => EditorPrefs.GetBool(Key, true);
            set { EditorPrefs.SetBool(Key, value); Refresh(); }
        }

        /// <summary>Whether a paused game is shaded too (kept per user).</summary>
        public static bool PausedEnabled
        {
            get => EditorPrefs.GetBool(PausedKey, true);
            set { EditorPrefs.SetBool(PausedKey, value); Refresh(); }
        }

        /// <summary>What the Game view says now: nothing while the game runs.</summary>
        public enum State { Running, NotPlaying, Paused }

        public static State Now => !EditorApplication.isPlaying ? State.NotPlaying : EditorApplication.isPaused ? State.Paused : State.Running;

        static GameViewShade()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || GameView == null) return;
            EditorApplication.playModeStateChanged += _ => Refresh();
            EditorApplication.pauseStateChanged += _ => Refresh();
            EditorApplication.update += Tick;
        }

        [MenuItem(Menu)]
        static void Toggle() => Enabled = !Enabled;

        [MenuItem(Menu, true)]
        static bool ToggleValidate() { UnityEditor.Menu.SetChecked(Menu, Enabled); return true; }

        [MenuItem(PausedMenu)]
        static void TogglePaused() => PausedEnabled = !PausedEnabled;

        [MenuItem(PausedMenu, true)]
        static bool TogglePausedValidate() { UnityEditor.Menu.SetChecked(PausedMenu, PausedEnabled); return true; }

        // Game views opened later get theirs: looked for once a second.
        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 1.0;
            Refresh();
        }

        /// <summary>Puts the shade on every Game view open, or takes it off, as the game's state asks.</summary>
        public static void Refresh()
        {
            if (GameView == null) return;
            var state = Now;
            if (state == State.NotPlaying && !Enabled || state == State.Paused && !PausedEnabled) state = State.Running;
            foreach (var o in Resources.FindObjectsOfTypeAll(GameView))
            {
                if (o is not EditorWindow window) continue;
                var root = window.rootVisualElement;
                if (root == null) continue;
                var shade = root.Q<VisualElement>(Name);
                if (state == State.Running) { if (shade != null) shade.style.display = DisplayStyle.None; continue; }
                shade ??= Build(root);
                shade.style.display = DisplayStyle.Flex;
                Fill(shade, state);
            }
        }

        static VisualElement Build(VisualElement root)
        {
            // Over the view, under the Game view's own toolbar; clicks go through it to the view, but for its button.
            var shade = new VisualElement { name = Name, pickingMode = PickingMode.Ignore };
            shade.style.position = Position.Absolute;
            shade.style.left = 0; shade.style.right = 0; shade.style.bottom = 0; shade.style.top = 21;
            shade.style.alignItems = Align.Center; shade.style.justifyContent = Justify.Center;
            var scene = new Label { name = "scene", pickingMode = PickingMode.Ignore };
            scene.style.fontSize = 16; scene.style.marginBottom = 2;
            scene.style.color = new Color(1f, 1f, 1f, 0.7f);
            scene.style.unityTextAlign = TextAnchor.MiddleCenter;
            var title = new Label { name = "title", pickingMode = PickingMode.Ignore };
            title.style.fontSize = 54; title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = new Color(1f, 1f, 1f, 0.95f);
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            // Play, and beside it Fast Play: the same game without reloading scripts and scene (FastPlay).
            var buttons = new VisualElement { name = "buttons", pickingMode = PickingMode.Ignore };
            buttons.style.flexDirection = FlexDirection.Row; buttons.style.marginTop = 10;
            var button = new Button { name = "button" };
            // (Not playing: Play and Fast Play. Paused: Resume and Step.)
            button.clicked += () => { if (EditorApplication.isPlaying) EditorApplication.isPaused = false; else EditorApplication.isPlaying = true; };
            var fast = new Button { name = "fast" };
            fast.clicked += () => { if (EditorApplication.isPlaying) EditorApplication.Step(); else FastPlay.Toggle(); };
            foreach (var b in new[] { button, fast })
            {
                b.style.fontSize = 14; b.style.paddingLeft = 8; b.style.paddingRight = 16; b.style.height = 30; // the icon sits near the left edge
                b.style.marginLeft = b.style.marginRight = 4;
                buttons.Add(b);
            }
            var small = new Label { name = "small", pickingMode = PickingMode.Ignore };
            small.style.fontSize = 12; small.style.marginTop = 10; small.style.maxWidth = 460;
            small.style.whiteSpace = WhiteSpace.Normal;
            small.style.color = new Color(1f, 1f, 1f, 0.7f);
            small.style.unityTextAlign = TextAnchor.MiddleCenter;
            // The shade's own switch: unticked, this shade (not playing, or paused) stays away until the menu brings it back.
            var show = new Toggle("Show this") { name = "show", tooltip = "Unticked, this stays away: Tools > Forge Toolkit > Game View Shade (or ... When Paused) brings it back." };
            show.style.marginTop = 12;
            show.RegisterValueChangedCallback(e => { if (EditorApplication.isPlaying) PausedEnabled = e.newValue; else Enabled = e.newValue; });
            var showLabel = show.Q<Label>(); if (showLabel != null) { showLabel.style.minWidth = 0; showLabel.style.color = new Color(1f, 1f, 1f, 0.8f); }
            shade.Add(scene); shade.Add(title); shade.Add(buttons); shade.Add(small); shade.Add(show);
            root.Add(shade);
            return shade;
        }

        static void Fill(VisualElement shade, State state)
        {
            bool paused = state == State.Paused;
            // (The scene's name, when the project's settings ask for it.)
            var scene = shade.Q<Label>("scene");
            string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool named = ToolkitSettings.Current.shadeShowsSceneName && !string.IsNullOrEmpty(sceneName);
            scene.style.display = named ? DisplayStyle.Flex : DisplayStyle.None;
            if (named) scene.text = sceneName;
            shade.Q<Toggle>("show").SetValueWithoutNotify(true);
            string cmd = Application.platform == RuntimePlatform.OSXEditor ? "⌘" : "Ctrl+";
            // The same shade in every scene, an interface of its own (a HUD's preview) or not: it is seen through it.
            shade.style.backgroundColor = new Color(0.06f, 0.06f, 0.07f, 0.72f);
            shade.Q<Label>("title").text = paused ? "Paused" : "Not playing";
            // Unity's icons, as on its toolbar: its Play icon, and Fast Play's bolt drawn in the same grey.
            var play = shade.Q<Button>("button"); var fast = shade.Q<Button>("fast");
            play.text = paused ? " Resume" : " Play"; play.iconImage = EditorGUIUtility.IconContent("PlayButton").image as Texture2D;
            fast.text = paused ? " Step" : " Fast Play"; fast.iconImage = paused ? EditorGUIUtility.IconContent("StepButton").image as Texture2D : FastPlay.Icon;
            fast.tooltip = paused ? "One frame on" : FastPlay.Tooltip;
            // Both icons 20 points high, larger than the toolbar's 16: they are read from further, under a 54-point title.
            const int icon = 20;
            foreach (var (image, width) in new[] { (play.Q<Image>(), icon), (fast.Q<Image>(), paused ? icon : icon * FastPlay.IconWidth / 16) })
            {
                if (image == null) continue;
                image.style.width = image.style.minWidth = width; image.style.height = image.style.minHeight = icon;
                image.style.flexShrink = 0; image.style.marginLeft = 0;
            }
            shade.Q<Label>("small").text = paused
                ? $"The game is held where it was: nothing moves until it goes on. Resume ({cmd}\u21e7P), or Step one frame at a time."
                : $"This is the camera's view of the scene as it is: nothing moves and nothing answers the mouse or the keys until the game runs. Press Play ({cmd}P), or Fast Play (⇧⌥P) to start at once without reloading scripts and scene.";
        }
    }
}
