// StudioLayout.cs
//
// The studio editor layout:
//   Hierarchy | MCP for Unity    Scene | Game                     Inspector
//   Project | Project Settings | Console | Animation              (full height)
//
// A project that keeps a layout of its own in ProjectSettings/GlitchArtStudioLayout.wlt (the template does, so a clone
// of it starts in it) gets it applied once, the first time the editor opens. Any other project keeps its arrangement:
// Tools ▸ Forge Toolkit ▸ Apply Studio Layout loads the project's layout, or the package's when it has none, and
// Save Current Layout writes the project's. Window ▸ Layouts gives any other arrangement back.
//
// Loading and saving are PluginLayout's, the layout feature every plugin can embed.

using System.IO;
using GlitchArt.Studio;
using UnityEditor;

static class StudioLayout
{
    const string LayoutPath = "ProjectSettings/GlitchArtStudioLayout.wlt";
    const string PackageLayoutPath = "Packages/io.glitchr.toolkit/Editor/Layouts/GlitchArtStudio.wlt";
    const string AppliedKey = "GlitchArtStudio.LayoutApplied";
    const string Title = "Forge Toolkit";

    [InitializeOnLoadMethod]
    static void ApplyOnFirstOpen() => PluginLayout.ApplyOnFirstOpen(LayoutPath, Title, AppliedKey);

    [MenuItem("Tools/Forge Toolkit/Apply Studio Layout", false, 10)]
    static void ApplyMenu() => PluginLayout.Apply(File.Exists(LayoutPath) ? LayoutPath : PackageLayoutPath, Title);

    [MenuItem("Tools/Forge Toolkit/Save Current Layout as Studio Layout", false, 11)]
    static void SaveMenu() => PluginLayout.Save(LayoutPath, Title, "Save the current window arrangement as this project's layout?");
}
