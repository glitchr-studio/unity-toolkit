using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Forge.Toolkit
{
    /// <summary>
    /// The keys pressed, shown on the screen: for a recording or a talk, so that who watches sees which shortcut was
    /// used. Each key pressed in the editor (with its Cmd, Ctrl, Alt and Shift) is written in a dark tablet at the
    /// foot of the window it was pressed in, the Game view in Play included, and fades after a moment; keys pressed
    /// one after another quickly stand side by side. Tools > Forge Toolkit > Show Pressed Keys turns it on (off by
    /// default, kept per user).
    /// </summary>
    [InitializeOnLoad]
    public static class KeysShown
    {
        const string Key = "ForgeToolkit.KeysShown", Menu = "Tools/Forge Toolkit/Show Pressed Keys", LayerName = "forge-keys-shown";
        /// <summary>How long a key stays, in seconds, and how long keys pressed in a row stand together.</summary>
        public const double Stays = 1.6, Together = 0.9;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(Key, false);
            set { EditorPrefs.SetBool(Key, value); if (!value) Clear(); }
        }

        [MenuItem(Menu, false, 240)] static void Toggle() => Enabled = !Enabled;
        [MenuItem(Menu, true)] static bool ToggleCheck() { UnityEditor.Menu.SetChecked(Menu, Enabled); return true; }

        static readonly List<string> shown = new List<string>();
        static VisualElement layer; static double last; static KeyCode held;

        static KeysShown()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            // Every key event of the editor, whatever window has the keys (the editor's own hook, not public).
            var field = typeof(EditorApplication).GetField("globalEventHandler", BindingFlags.Static | BindingFlags.NonPublic);
            if (field == null) return;
            var mine = (EditorApplication.CallbackFunction)Seen;
            var now = (EditorApplication.CallbackFunction)field.GetValue(null);
            field.SetValue(null, (EditorApplication.CallbackFunction)Delegate.Combine(Delegate.Remove(now, mine), mine));
            EditorApplication.update += Fade;
        }

        static void Seen()
        {
            var e = Event.current;
            if (e == null || !Enabled) return;
            if (e.type == EventType.KeyUp) { if (e.keyCode == held) held = KeyCode.None; return; }
            if (e.type != EventType.KeyDown || e.keyCode == KeyCode.None) return;
            if (e.keyCode == held) return;   // (a key held down repeats: written once)
            held = e.keyCode;
            string name = Name(e.keyCode, e.modifiers);
            if (name == null) return;
            double t = EditorApplication.timeSinceStartup;
            if (t - last > Together) shown.Clear();
            if (shown.Count >= 6) shown.RemoveAt(0);
            shown.Add(name); last = t;
            Show();
        }

        /// <summary>A key as it is written: its modifiers in the order of the Mac's menus, then the key ("Cmd + Shift + P").</summary>
        public static string Name(KeyCode key, EventModifiers modifiers)
        {
            switch (key)
            {
                case KeyCode.LeftShift: case KeyCode.RightShift: case KeyCode.LeftControl: case KeyCode.RightControl:
                case KeyCode.LeftAlt: case KeyCode.RightAlt: case KeyCode.LeftCommand: case KeyCode.RightCommand:
                case KeyCode.CapsLock: case KeyCode.None:
                    return null;   // (a modifier alone is not a shortcut)
            }
            var parts = new List<string>();
            if ((modifiers & EventModifiers.Control) != 0) parts.Add("Ctrl");
            if ((modifiers & EventModifiers.Alt) != 0) parts.Add(Application.platform == RuntimePlatform.OSXEditor ? "Option" : "Alt");
            if ((modifiers & EventModifiers.Shift) != 0) parts.Add("Shift");
            if ((modifiers & EventModifiers.Command) != 0) parts.Add(Application.platform == RuntimePlatform.OSXEditor ? "Cmd" : "Win");
            parts.Add(KeyName(key));
            return string.Join(" + ", parts);
        }

        static string KeyName(KeyCode key)
        {
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9) return ((int)(key - KeyCode.Alpha0)).ToString();
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9) return "Num " + (int)(key - KeyCode.Keypad0);
            switch (key)
            {
                case KeyCode.Return: case KeyCode.KeypadEnter: return "Enter";
                case KeyCode.Escape: return "Esc";
                case KeyCode.Backspace: return "Backspace";
                case KeyCode.Delete: return "Delete";
                case KeyCode.UpArrow: return "Up";
                case KeyCode.DownArrow: return "Down";
                case KeyCode.LeftArrow: return "Left";
                case KeyCode.RightArrow: return "Right";
                case KeyCode.PageUp: return "Page Up";
                case KeyCode.PageDown: return "Page Down";
                case KeyCode.Comma: return ",";
                case KeyCode.Period: return ".";
                case KeyCode.Slash: return "/";
                case KeyCode.Backslash: return "\\";
                case KeyCode.Minus: return "-";
                case KeyCode.Equals: return "=";
                case KeyCode.Semicolon: return ";";
                case KeyCode.Quote: return "'";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                case KeyCode.BackQuote: return "`";
            }
            return key.ToString();
        }

        static void Show()
        {
            var window = EditorWindow.focusedWindow;
            if (window == null || window.rootVisualElement == null) return;
            if (layer == null || layer.parent != window.rootVisualElement)
            {
                Clear();
                layer = new VisualElement { name = LayerName, pickingMode = PickingMode.Ignore };
                var s = layer.style;
                s.position = Position.Absolute; s.left = 0; s.right = 0; s.bottom = 28;
                s.flexDirection = FlexDirection.Row; s.justifyContent = Justify.Center; s.alignItems = Align.Center;
                window.rootVisualElement.Add(layer);
            }
            layer.Clear();
            layer.style.opacity = 1f;
            foreach (var name in shown)
            {
                var key = new Label(name) { pickingMode = PickingMode.Ignore };
                var s = key.style;
                s.fontSize = 22; s.unityFontStyleAndWeight = FontStyle.Bold; s.color = Color.white;
                s.backgroundColor = new Color(0.07f, 0.08f, 0.1f, 0.88f);
                s.paddingLeft = s.paddingRight = 16; s.paddingTop = s.paddingBottom = 8; s.marginLeft = s.marginRight = 4;
                s.borderTopLeftRadius = s.borderTopRightRadius = s.borderBottomLeftRadius = s.borderBottomRightRadius = 10;
                s.borderLeftWidth = s.borderRightWidth = s.borderTopWidth = s.borderBottomWidth = 1;
                s.borderLeftColor = s.borderRightColor = s.borderTopColor = s.borderBottomColor = new Color(1f, 1f, 1f, 0.25f);
                layer.Add(key);
            }
            layer.BringToFront();
        }

        static void Fade()
        {
            if (layer == null) return;
            double since = EditorApplication.timeSinceStartup - last;
            if (since > Stays + 0.4) { Clear(); return; }
            float want = since <= Stays ? 1f : Mathf.Clamp01(1f - (float)((since - Stays) / 0.4));
            if (!Mathf.Approximately(layer.resolvedStyle.opacity, want)) layer.style.opacity = want;
        }

        static void Clear() { layer?.RemoveFromHierarchy(); layer = null; }
    }
}
