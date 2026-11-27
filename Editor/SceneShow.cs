#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace GlitchArt.Studio
{
    /// <summary>
    /// What a package lets the Scene view show or hide, as a switch in the Cameras overlay's Overlay row (a simulation's HUD
    /// laid over the view, say). The toolkit knows nothing of what is switched: a package gives a name, a line about
    /// it, how to read it and how to set it, and may say when it has nothing to switch (the row is then without it).
    /// The toolkit's own switch, the shortcut line, comes first.
    /// <code>
    /// [InitializeOnLoadMethod] static void InTheCameraBar() =>
    ///     SceneShow.Add("HUD", "The simulation's HUD over the Scene view", () => MyHud.Shown, on => MyHud.Shown = on);
    /// </code>
    /// </summary>
    public static class SceneShow
    {
        /// <summary>A switch of the Overlay row.</summary>
        public sealed class Switch
        {
            public string Name, Tip;
            /// <summary>One of Unity's icons shown before the name (its name, as for EditorGUIUtility.IconContent); none when empty.</summary>
            public string Icon;
            public Func<bool> Get, Available;
            public Action<bool> Set;
        }

        static readonly List<Switch> switches = new();

        /// <summary>Adds a switch (one of the same name takes its place). <paramref name="available"/>: false while there is nothing to switch.</summary>
        public static void Add(string name, string tip, Func<bool> get, Action<bool> set, Func<bool> available = null)
        {
            if (string.IsNullOrEmpty(name) || get == null || set == null) return;
            switches.RemoveAll(s => s.Name == name);
            switches.Add(new Switch { Name = name, Tip = tip, Get = get, Set = set, Available = available });
        }

        /// <summary>Takes a switch away.</summary>
        public static void Remove(string name) => switches.RemoveAll(s => s.Name == name);

        /// <summary>The switches there is something to switch with now, in the order they were added.</summary>
        public static List<Switch> Now()
        {
            var now = new List<Switch>();
            foreach (var s in switches)
            {
                try { if (s.Available == null || s.Available()) now.Add(s); }
                catch (Exception) { }
            }
            return now;
        }
    }
}
#endif
