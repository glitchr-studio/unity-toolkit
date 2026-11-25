using UnityEditor;
using UnityEngine;
#if UNITY_6000_3_OR_NEWER
using System.Reflection;
using UnityEditor.Overlays;
using UnityEditor.Toolbars;
using UnityEngine.UIElements;
#endif

namespace GlitchArt.Studio
{
    /// <summary>
    /// The game's sound from the editor's toolbar: a Mute button and a Volume slider right of Play, Pause and Step
    /// (Unity 6000.3 and newer), and a paused game is silent. Mute is the editor's own (the Game view's Mute Audio,
    /// <see cref="EditorUtility.audioMasterMute"/>); the volume is the listener's (<see cref="AudioListener.volume"/>),
    /// kept per user and set again each time the game starts, so a game that sets the listener's volume itself has the
    /// last word while it runs. Unity keeps a script's own sound (OnAudioFilterRead) going while the game is paused:
    /// the editor is muted for the time of the pause and no longer.
    /// </summary>
    [InitializeOnLoad]
    public static class GameSound
    {
        const string VolumeKey = "GlitchArt.GameSound.Volume", SilentPauseKey = "GlitchArt.GameSound.SilentPause", HeldKey = "GlitchArt.GameSound.HeldByPause";
        const string PauseMenu = "Tools/Forge Toolkit/Silent When Paused";

        /// <summary>The game's volume, 0 to 1 (kept per user).</summary>
        public static float Volume
        {
            get => Mathf.Clamp01(EditorPrefs.GetFloat(VolumeKey, 1f));
            set { EditorPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value)); AudioListener.volume = Volume; }
        }

        /// <summary>Whether a paused game is silent (kept per user, on by default).</summary>
        public static bool SilentWhenPaused
        {
            get => EditorPrefs.GetBool(SilentPauseKey, true);
            set { EditorPrefs.SetBool(SilentPauseKey, value); Apply(); }
        }

        // Whether the editor is muted by the pause and not by the user: taken off when the game goes on or stops.
        static bool HeldByPause
        {
            get => SessionState.GetBool(HeldKey, false);
            set => SessionState.SetBool(HeldKey, value);
        }

        /// <summary>Whether the user muted the game (a pause's silence is not counted).</summary>
        public static bool Muted
        {
            get => EditorUtility.audioMasterMute && !HeldByPause;
            set { HeldByPause = false; EditorUtility.audioMasterMute = value; Apply(); Repaint(); }
        }

        static GameSound()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            EditorApplication.playModeStateChanged += _ => Apply();
            EditorApplication.pauseStateChanged += _ => Apply();
            EditorApplication.delayCall += Apply;
#if UNITY_6000_3_OR_NEWER
            EditorApplication.update += ShowOnce;
            EditorApplication.update += KeepStyled;
#endif
        }

        /// <summary>Sets the volume, and the pause's silence as the game's state asks.</summary>
        public static void Apply()
        {
            AudioListener.volume = Volume;
            bool silent = SilentWhenPaused && EditorApplication.isPlaying && EditorApplication.isPaused;
            if (silent && !EditorUtility.audioMasterMute) { EditorUtility.audioMasterMute = true; HeldByPause = true; }
            else if (!silent && HeldByPause) { EditorUtility.audioMasterMute = false; HeldByPause = false; }
        }

        [MenuItem(PauseMenu)]
        static void TogglePause() => SilentWhenPaused = !SilentWhenPaused;

        [MenuItem(PauseMenu, true)]
        static bool TogglePauseValidate() { Menu.SetChecked(PauseMenu, SilentWhenPaused); return true; }

        static void Repaint()
        {
#if UNITY_6000_3_OR_NEWER
            // The speaker changed on the button there: rebuilt by the toolbar, it would come in the toolbar's plain
            // style, another width, until styled again, and the bar would jump.
            if (!SetIcon()) MainToolbar.Refresh(MutePath);
#endif
        }

#if UNITY_6000_3_OR_NEWER
        const string MutePath = "Game Sound/Mute", VolumePath = "Game Sound/Volume", ShownKey = "GlitchArt.GameSound.ButtonsShown";

        [MainToolbarElement(MutePath, defaultDockPosition = MainToolbarDockPosition.Middle, defaultDockIndex = 10)]
        public static MainToolbarElement MuteButton()
        {
            // Unity's speaker, as on the Scene view's bar: crossed and pressed while the game is muted.
            EditorApplication.delayCall += Style; // the element is built after this returns
            return new MainToolbarToggle(new MainToolbarContent(Speaker(), "Mute: the game makes no sound (the Game view's Mute Audio)."), Muted, on => Muted = on);
        }

        static Texture2D Speaker() => EditorGUIUtility.IconContent(Muted ? "SceneViewAudio" : "SceneViewAudio On").image as Texture2D;

        /// <summary>Shows the speaker for the game's sound now, and the button pressed while muted, on the button there; false when there is none.</summary>
        static bool SetIcon()
        {
            try
            {
                var toggle = FastPlay.Root(FastPlay.FindOverlay(MutePath))?.Q<Toggle>();
                var image = toggle?.Q<Image>();
                if (image == null) return false;
                image.image = Speaker();
                toggle.SetValueWithoutNotify(Muted);
                return true;
            }
            catch (System.Exception) { return false; }
        }

        [MainToolbarElement(VolumePath, defaultDockPosition = MainToolbarDockPosition.Middle, defaultDockIndex = 11)]
        public static MainToolbarElement VolumeSlider() =>
            new MainToolbarSlider(new MainToolbarContent("Volume", "The game's volume, 0 to 100% (kept per user)."), Mathf.Round(Volume * 100f), 0f, 100f, v => Volume = v / 100f, true);

        static double nextShow, nextStyle;
        static StyleSheet sheet;

        // Mute drawn as Unity draws Play, Pause and Step (FastPlay.uss: the same grey button), with a thin bar before
        // it: the game's sound apart from the game's run. The toolbar builds new elements when it refreshes: seen
        // twice a second, and right after a refresh.
        static void KeepStyled()
        {
            if (EditorApplication.timeSinceStartup < nextStyle) return;
            nextStyle = EditorApplication.timeSinceStartup + 0.5;
            Style();
        }

        static void Style()
        {
            try
            {
                var root = FastPlay.Root(FastPlay.FindOverlay(MutePath));
                var strip = root?.Q(className: "unity-toolbar-overlay");
                if (strip == null) return;
                if (sheet == null) sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>("Packages/io.glitchr.toolkit/Editor/FastPlay.uss");
                if (sheet != null && !root.styleSheets.Contains(sheet)) root.styleSheets.Add(sheet);
                root.EnableInClassList("glitch-art-play-style", true);
                strip.EnableInClassList("unity-editor-toolbar__button-strip", true);
                foreach (var child in strip.Children())
                    if (child.name != BarName) child.EnableInClassList("unity-editor-toolbar__button-strip-element", true);
                var bar = strip.Q(BarName);
                if (bar == null) { bar = new VisualElement { name = BarName, pickingMode = PickingMode.Ignore }; bar.AddToClassList(BarName); }
                if (strip.IndexOf(bar) != 0) { bar.RemoveFromHierarchy(); strip.Insert(0, bar); }
            }
            catch (System.Exception) { /* Unity's toolbar changed: the button stays, in the toolbar's plain style. */ }
        }

        const string BarName = "glitch-art-sound-bar";

        // Unity adds a new toolbar element hidden: both are shown once per project, right of Play, Pause and Step;
        // then the toolbar's right-click menu and a drag decide.
        static void ShowOnce()
        {
            if (EditorApplication.timeSinceStartup < nextShow) return;
            nextShow = EditorApplication.timeSinceStartup + 0.5;
            if (EditorUserSettings.GetConfigValue(ShownKey) == "1") { EditorApplication.update -= ShowOnce; return; }
            try
            {
                Overlay mute = FastPlay.FindOverlay(MutePath), volume = FastPlay.FindOverlay(VolumePath), play = FastPlay.FindOverlay("Play Mode Controls");
                if (mute == null || volume == null) return; // the toolbar can come later: tried again
                mute.displayed = true; volume.displayed = true;
                EditorUserSettings.SetConfigValue(ShownKey, "1");
                var dockAfter = typeof(Overlay).GetMethod("DockAfter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (play == null || dockAfter == null) return;
                dockAfter.Invoke(mute, new object[] { FastPlay.FindOverlay() ?? play });
                dockAfter.Invoke(volume, new object[] { mute });
            }
            catch (System.Exception) { EditorUserSettings.SetConfigValue(ShownKey, "1"); /* Unity's toolbar changed: right-click the toolbar > Game Sound shows them. */ }
        }
#endif
    }
}
