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
            new WelcomeButton("Tutorials", "Step-by-step tours of the editor", "Tools/Forge Toolkit/Tutorials"),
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

        // The camera to choose, then what it does as the table "Also in the toolkit" is: a gesture's name in the first
        // column, what it does beside it. The popup starts where that second column does.
        void CameraPart()
        {
            GUILayout.Space(2f);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(Indent);
                GUILayout.Label("Camera", EditorStyles.boldLabel, GUILayout.Width(ItemNameWidth));
                int was = (int)SceneCamera.Mode;
                int chosen = EditorGUILayout.Popup(was, CameraNames, GUILayout.Width(120f));
                if (chosen != was) SceneCamera.Mode = (SceneCameraMode)chosen;
                GUILayout.FlexibleSpace();
            }
            GUILayout.Space(2f);
            switch (SceneCamera.Mode)
            {
                case SceneCameraMode.Scene: Item("Scene", "For maps and levels: drag slides, Option + drag turns."); break;
                case SceneCameraMode.Orbital: Item("Orbital", "For an object seen from all sides: drag turns, Option + drag slides."); break;
                default: Item("Default", "Unity's own camera and selection."); return;
            }
            Item("Wheel", "Zooms toward the pointer.");
            Item("Turning", "Round the selected object (Orbital), else round what the pointer is on.");
            Item("Click", "The top object, then one level down a click.");
            Item("Shift + click", "Back up a level.");
            Item("Shift + drag", "Selects with a rectangle.");
        }

        // Unity's Asset Store Publishing Tools: the version installed, the newest out, and the upgrade, here in place of
        // the window of their own they would open at every start (turned off by AssetStoreToolsInstaller).
        static string StoreToolsSummary()
        {
            string have = AssetStoreToolsInstaller.Installed;
            if (have == null) return "not installed";
            return AssetStoreToolsInstaller.Outdated ? $"{have} · {AssetStoreToolsInstaller.Latest} out" : have;
        }

        // One line: the version here, and the one button there is to press, if any. The downloaded copy and the
        // newest are not listed: the button says which version it installs.
        void StoreToolsPart()
        {
            string have = AssetStoreToolsInstaller.Installed, newest = AssetStoreToolsInstaller.Latest, downloaded = AssetStoreToolsInstaller.Downloaded;
            bool ready = AssetStoreToolsInstaller.DownloadIsNewer || (have == null && downloaded != null);
            bool wanted = ready || have == null || AssetStoreToolsInstaller.Outdated;
            string goal = AssetStoreToolsInstaller.Outdated || !ready ? newest : downloaded;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Space(Indent);
                GUILayout.Label("Version", EditorStyles.boldLabel, GUILayout.Width(ItemNameWidth));
                GUILayout.Label(have ?? "not installed", GUILayout.ExpandWidth(false));
                GUILayout.Space(8f);
                if (AssetStoreToolsInstaller.Upgrading)
                {
                    float done = AssetStoreToolsInstaller.Progress;
                    GUILayout.Label(done > 0f ? $"downloading {goal}, {Mathf.RoundToInt(done * 100f)} %" : $"downloading {goal}...", EditorStyles.miniLabel);
                }
                else if (wanted)
                {
                    string label = have == null ? $"Install {goal ?? "the tools"}" : $"Update to {goal ?? "the newest"}";
                    if (GUILayout.Button(new GUIContent(label, "Downloads the tools from the Asset Store, with the account signed in to the editor, and installs them into Packages/"),
                            EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                        AssetStoreToolsInstaller.Upgrade();
                }
                else GUILayout.Label(newest == null ? "" : "up to date", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
            }
            if (AssetStoreToolsInstaller.Problem != null) Note(AssetStoreToolsInstaller.Problem);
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
            ("Editor tours", "A tutorial written as a file (Name.tour.json): each step brings its window forward and lights its control. Tools ▸ Forge Toolkit ▸ Tutorials lists every one of the project and its packages."),
        };

        void AlsoPart()
        {
            foreach (var (name, about) in Also) Item(name, about);
        }
    }
}
#endif
