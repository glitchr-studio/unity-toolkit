#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GlitchArt.Studio
{
    /// <summary>
    /// The toolkit's own Welcome page (Tools ▸ Forge Toolkit ▸ Welcome), on the contract every Forge plugin's
    /// page follows (<see cref="WelcomeWindow"/>): the logo, the tools that have a window, which build this is, the
    /// Scene view's camera to choose (Default, Scene, Orbital), what else the toolkit adds, the Forge packages
    /// installed, and links.
    /// </summary>
    public sealed class ToolkitWelcome : WelcomeWindow
    {
        protected override string PackageName => "io.glitchr.toolkit";
        protected override string ProductName => "Forge Toolkit";
        protected override string LogoPath => "Packages/io.glitchr.toolkit/Editor/Images/ForgeToolkitLogo.png";
        protected override float LogoWidth => 300f;   // as Forge MCP's: the mark over the name, 970 wide at the source
        protected override string About => "The editor tools every Forge project shares: a Scene camera, text edited in the Scene view, publishing, and the small things that make the editor nicer to work in.";

        [MenuItem("Tools/Forge Toolkit/Welcome", false, -50)]
        public static void Open() => Open<ToolkitWelcome>();

        [MenuItem("Tools/Forge Toolkit/Report a Problem", false, -48)]
        static void ReportAProblem() => SupportWindow.Open(null);

        [InitializeOnLoadMethod]
        static void AtStartup() => ShowAtStartup<ToolkitWelcome>("io.glitchr.toolkit");

        protected override IEnumerable<WelcomeButton> Buttons => new[]
        {
            new WelcomeButton("Tutorial", "The Scene camera in four steps", ToolkitTutorial.Open),
            new WelcomeButton("Orbit Camera", "Turns round an object", "GameObject/Orbit Camera"),
            new WelcomeButton("Hierarchy Settings", "Icons and required fields", "Tools/Hierarchy Settings"),
            new WelcomeButton("Dock Icon", "This project's Dock icon", "Tools/Dock Icon Settings"),
            new WelcomeButton("Project Folders", "Art, Audio, Scenes, Scripts…", "Tools/Forge Toolkit/Create Project Folders"),
            new WelcomeButton("Apply Studio Layout", "The studio's windows", "Tools/Forge Toolkit/Apply Studio Layout"),
            new WelcomeButton("Obfuscate Assembly", "Hide a DLL's private names", "Tools/Forge Toolkit/Obfuscate Assembly..."),
            new WelcomeButton("Decouple Plugins", "Plugins that ship without the toolkit", DecoupleWindow.Open),
            new WelcomeButton("Sandboxes", "Test a package at a version", "Tools/Forge Toolkit/Sandboxes"),
        };

        protected override IEnumerable<WelcomeSection> Sections => new[]
        {
            new WelcomeSection("Scene camera", () => SceneCamera.Mode.ToString(), CameraPart),
            new WelcomeSection("Asset Store Tools", StoreToolsSummary, StoreToolsPart),
            new WelcomeSection("Also in the toolkit", () => $"{Also.Length} tools", AlsoPart),
            BuildSection(),
            LinksSection(),
        };

        static readonly string[] CameraNames = { "Default", "Scene", "Orbital" };

        void CameraPart()
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(Indent);
                GUILayout.Label("Camera", GUILayout.Width(120f));
                int was = (int)SceneCamera.Mode;
                int chosen = EditorGUILayout.Popup(was, CameraNames, GUILayout.Width(120f));
                if (chosen != was) SceneCamera.Mode = (SceneCameraMode)chosen;
                GUILayout.FlexibleSpace();
            }
            Note(SceneCamera.Mode switch
            {
                SceneCameraMode.Scene => "<b>Scene</b>, for maps and levels: drag slides, Option + drag turns.",
                SceneCameraMode.Orbital => "<b>Orbital</b>, for an object seen from all sides: drag turns, Option + drag slides.",
                _ => "<b>Default</b>: Unity's own camera and selection.",
            });
            if (SceneCamera.Mode == SceneCameraMode.Default) return;
            Note("<b>Wheel</b>: zooms toward the pointer.");
            Note("<b>Turning</b>: round the selected object (Orbital), else round what the pointer is on.");
            Note("<b>Click</b>: the top object, then one level down a click. <b>Shift + click</b>: back up. <b>Shift + drag</b>: rectangle.");
        }

        // Unity's Asset Store Publishing Tools: the version installed, the newest out, and the upgrade, here in place of
        // the window of their own they would open at every start (turned off by AssetStoreToolsInstaller).
        static string StoreToolsSummary()
        {
            string have = AssetStoreToolsInstaller.Installed;
            if (have == null) return "not installed";
            return AssetStoreToolsInstaller.Outdated ? $"{have} · {AssetStoreToolsInstaller.Latest} out" : have;
        }

        void StoreToolsPart()
        {
            string have = AssetStoreToolsInstaller.Installed, newest = AssetStoreToolsInstaller.Latest;
            Row("Installed", have ?? "not installed");
            Row("Latest", newest ?? "asking the Asset Store...");
            string downloaded = AssetStoreToolsInstaller.Downloaded;
            if (downloaded != null) Row("Downloaded", downloaded);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(Indent);
                bool outdated = AssetStoreToolsInstaller.Outdated, ready = AssetStoreToolsInstaller.DownloadIsNewer || (have == null && downloaded != null);
                string label = ready ? $"Install {downloaded}" : have == null || outdated ? $"Download {newest ?? "the tools"}" : "Up to date";
                string tip = ready ? "Imports the copy downloaded from the Asset Store into Packages/"
                                   : "Opens My Assets in the Package Manager on the tools: Download there, then Install here";
                using (new EditorGUI.DisabledScope(!ready && have != null && !outdated))
                    if (GUILayout.Button(new GUIContent(label, tip), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                        AssetStoreToolsInstaller.Upgrade();
                GUILayout.FlexibleSpace();
            }
        }

        // What has no window of its own.
        static readonly (string name, string about)[] Also =
        {
            ("Camera target selector", "A component: a click on an object in the Game view attaches the orbit or the follow camera to it."),
            ("Scene text", "Double-click a TextMesh Pro text in the Scene view to type in it; a text toolbar; drag to move, with snapping."),
            ("Scene toolbar scroll", "A docked Scene-view toolbar too long for the window scrolls."),
            ("Package publishing", "Right-click a package's folder ▸ Forge Toolkit ▸ Publish Package: raw, compiled, or compiled and obfuscated."),
            ("Asset Store", "Unity's Asset Store Publishing Tools added to the project, and a package uploaded into its draft from batch mode."),
            ("Forge MCP", "Where Forge MCP is installed, two tools of the toolkit's own: Fast Play started from an MCP client, and C# compiled without a reload."),
            ("Welcome pages", "This page's layout is a contract (WelcomeWindow) every Forge plugin's own page derives from."),
            ("Tutorials", "A plugin's first steps as a page of numbered steps that tick themselves (TutorialWindow), the same in every plugin."),
        };

        void AlsoPart()
        {
            foreach (var (name, about) in Also) Item(name, about);
        }
    }
}
#endif
