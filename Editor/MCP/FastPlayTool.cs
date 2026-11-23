#nullable disable
using GlitchArt.Studio;
using Newtonsoft.Json.Linq;
using MCPForUnity.Editor.Helpers;
using MCPForUnity.Editor.Tools;
using UnityEditor;

namespace MCPCustomTools
{
    /// <summary>
    /// The toolkit's Fast Play over MCP (the lightning bolt beside Unity's Play: the game starts without reloading the
    /// scripts or the scene, see <see cref="FastPlay"/>). An extension of Forge MCP that lives in the toolkit: it is
    /// there where both are installed. Only Fast Play is here: the generic play buttons (play, pause, step, stop, play
    /// status) are the MCP package's own, in manage_editor.
    ///
    /// Fast Play is the one to use between two runs with no script changed: nothing is compiled or reloaded, so the
    /// bridge stays connected and the game runs at once. After a script change use manage_editor's play (Unity's own,
    /// with its reload): Fast Play would run the code already loaded, and static fields keep their values from the last
    /// run.
    /// </summary>
    [McpForUnityTool(
        name: "fast_play",
        Description = "Starts the game with the toolkit's Fast Play: no reload of scripts or scene, so no disconnect and no " +
                      "wait. Use it when no script changed since the last compile; otherwise use manage_editor play. " +
                      "Pause, step, stop and play status are manage_editor's.")]
    public static class FastPlayTool
    {
        public class Parameters { }

        public static object HandleCommand(JObject @params)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return new SuccessResponse(FastPlay.Running ? "Already playing, by Fast Play." : "Already playing (Unity's own Play, not Fast Play).", State());
            if (EditorApplication.isCompiling)
                return new ErrorResponse("The scripts are compiling: Fast Play would run the code loaded before. Wait, then use manage_editor play.");
            FastPlay.Toggle();
            return new SuccessResponse("Fast Play started: no reload of scripts or scene.", State());
        }

        static object State() => new
        {
            playing = EditorApplication.isPlayingOrWillChangePlaymode,
            fastPlay = FastPlay.Running,
            paused = EditorApplication.isPaused,
        };
    }
}
