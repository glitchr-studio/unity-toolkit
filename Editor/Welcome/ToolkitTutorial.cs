#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GlitchArt.Studio
{
    /// <summary>The toolkit's own tutorial (<see cref="TutorialWindow"/>): the Scene camera, in four steps. Tools ▸ Glitch Art Studio ▸ Tutorial.</summary>
    public sealed class ToolkitTutorial : TutorialWindow
    {
        protected override string PackageName => "io.glitchr.toolkit";
        protected override string ProductName => "Glitch Art Toolkit";
        protected override string About => "The Scene camera, in four steps.";

        [MenuItem("Tools/Glitch Art Studio/Tutorial", false, -49)]
        public static void Open() => Open<ToolkitTutorial>();

        protected override IEnumerable<TutorialStep> Steps => new[]
        {
            new TutorialStep("Choose a camera",
                "In the Scene view's <b>Camera</b> bar, Mode: <b>Scene</b> for maps and levels (a drag slides the view), <b>Orbital</b> for an object seen from all sides (a drag turns round it). Default is Unity's own.",
                () => SceneCamera.Mode != SceneCameraMode.Default, "Use the Scene camera", () => SceneCamera.Mode = SceneCameraMode.Scene),
            new TutorialStep("See what the mouse does",
                "A line at the bottom of the Scene view says what a click, a drag and the wheel do now; hold Shift or Option to see what they add.",
                () => SceneCamera.Hints, "Show the line", () => SceneCamera.Hints = true),
            new TutorialStep("Select something",
                "Click an object in the Scene view: the top object first, then one level down a click. Shift + click goes back up. The bar's <b>Level</b> row shows the way down; each name selects that object.",
                () => Selection.activeTransform != null),
            new TutorialStep("Look around it",
                "The wheel zooms toward the pointer; a double click flies to what is under it. The bar's <b>View</b> has 2D, Top, Iso, 3D, Frame and Reset."),
        };
    }
}
#endif
