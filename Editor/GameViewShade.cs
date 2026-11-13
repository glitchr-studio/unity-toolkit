using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace GlitchArt.Studio
{
    /// <summary>
    /// The Game view says when the game is stopped: outside Play it is shaded, with "Not playing" and a Play button
    /// over it (the view under it is still the camera's, still seen); where the scene shows an interface of its own
    /// outside Play (a HUD's preview), no shade, only a small line at the top. In Play nothing is over it, paused or not: a
    /// paused game is looked at, and Unity's own Pause button says it is paused. Only the Game view: the Scene view's
    /// camera previews are left as they are. Tools ▸ Glitch Art Studio ▸ Game View Shade turns it off.
    /// </summary>
    [InitializeOnLoad]
    public static class GameViewShade
    {
        const string Key = "GlitchArt.GameViewShade", Menu = "Tools/Glitch Art Studio/Game View Shade", Name = "glitch-art-game-shade";
        static readonly Type GameView = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView");
        static double next;

        /// <summary>Whether the Game view is shaded when the game is not running (kept per user).</summary>
        public static bool Enabled
        {
            get => EditorPrefs.GetBool(Key, true);
            set { EditorPrefs.SetBool(Key, value); Refresh(); }
        }

        /// <summary>What the Game view says now: nothing in Play, paused or not.</summary>
        public enum State { Running, NotPlaying }

        public static State Now => EditorApplication.isPlaying ? State.Running : State.NotPlaying;

        static GameViewShade()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess() || GameView == null) return;
            EditorApplication.playModeStateChanged += _ => Refresh();
            EditorApplication.update += Tick;
        }

        [MenuItem(Menu)]
        static void Toggle() => Enabled = !Enabled;

        [MenuItem(Menu, true)]
        static bool ToggleValidate() { UnityEditor.Menu.SetChecked(Menu, Enabled); return true; }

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
            var state = Enabled ? Now : State.Running;
            foreach (var o in Resources.FindObjectsOfTypeAll(GameView))
            {
                if (o is not EditorWindow window) continue;
                var root = window.rootVisualElement;
                if (root == null) continue;
                var shade = root.Q<VisualElement>(Name);
                if (state == State.Running) { if (shade != null) shade.style.display = DisplayStyle.None; continue; }
                shade ??= Build(root);
                shade.style.display = DisplayStyle.Flex;
                Fill(shade);
            }
        }

        static VisualElement Build(VisualElement root)
        {
            // Over the view, under the Game view's own toolbar; clicks go through it to the view, but for its button.
            var shade = new VisualElement { name = Name, pickingMode = PickingMode.Ignore };
            shade.style.position = Position.Absolute;
            shade.style.left = 0; shade.style.right = 0; shade.style.bottom = 0; shade.style.top = 21;
            shade.style.alignItems = Align.Center; shade.style.justifyContent = Justify.Center;
            var title = new Label { name = "title", pickingMode = PickingMode.Ignore };
            title.style.fontSize = 54; title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.color = new Color(1f, 1f, 1f, 0.95f);
            title.style.unityTextAlign = TextAnchor.MiddleCenter;
            var button = new Button { name = "button" };
            button.style.fontSize = 14; button.style.marginTop = 10; button.style.paddingLeft = 18; button.style.paddingRight = 18; button.style.height = 30;
            button.clicked += () => EditorApplication.isPlaying = true;
            var small = new Label { name = "small", pickingMode = PickingMode.Ignore };
            small.style.fontSize = 12; small.style.marginTop = 10; small.style.maxWidth = 460;
            small.style.whiteSpace = WhiteSpace.Normal;
            small.style.color = new Color(1f, 1f, 1f, 0.7f);
            small.style.unityTextAlign = TextAnchor.MiddleCenter;
            shade.Add(title); shade.Add(button); shade.Add(small);
            root.Add(shade);
            return shade;
        }

        /// <summary>
        /// Whether the scene shows an interface of its own outside Play (a UI Toolkit document with something in it: a
        /// HUD's preview): then the view is not shaded, which would hide it, and only a small line at the top says
        /// the game is not running.
        /// </summary>
        public static bool SceneHasInterface()
        {
            foreach (var document in UnityEngine.Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                if (!document.isActiveAndEnabled) continue;
                var root = document.rootVisualElement;
                if (root != null && root.childCount > 0) return true;
            }
            return false;
        }

        static void Fill(VisualElement shade)
        {
            string cmd = Application.platform == RuntimePlatform.OSXEditor ? "⌘" : "Ctrl+";
            bool small = SceneHasInterface();
            var title = shade.Q<Label>("title"); var button = shade.Q<Button>("button"); var text = shade.Q<Label>("small");
            // Shaded, the words in the middle; or, over an interface to be seen, a line at the top and nothing else.
            shade.style.backgroundColor = small ? Color.clear : new Color(0.06f, 0.06f, 0.07f, 0.72f);
            shade.style.flexDirection = small ? FlexDirection.Row : FlexDirection.Column;
            shade.style.alignItems = small ? Align.FlexStart : Align.Center;
            shade.style.paddingTop = small ? 6 : 0;
            title.text = "Not playing";
            title.style.fontSize = small ? 12 : 54;
            title.style.backgroundColor = small ? new Color(0.06f, 0.06f, 0.07f, 0.8f) : Color.clear;
            title.style.paddingLeft = title.style.paddingRight = small ? 8 : 0;
            title.style.height = small ? new StyleLength(20f) : new StyleLength(StyleKeyword.Auto);
            button.text = "▶  Play";
            button.style.fontSize = small ? 11 : 14; button.style.height = small ? 20 : 30;
            button.style.marginTop = small ? 0 : 10; button.style.marginLeft = small ? 4 : 0;
            button.style.paddingLeft = button.style.paddingRight = small ? 8 : 18;
            text.style.display = small ? DisplayStyle.None : DisplayStyle.Flex;
            text.text = $"This is the camera's view of the scene as it is: nothing moves and nothing answers the mouse or the keys until the game runs. Press Play ({cmd}P).";
        }
    }
}
