// DockIconSettings.cs - shared across the Glitch Art Publisher projects. DEV-ENVIRONMENT ONLY.
#if UNITY_EDITOR_OSX
using UnityEngine;

/// <summary>
/// Per-project override for the editor's Dock icon. Leave <see cref="icon"/>
/// empty to fall back to the largest Standalone player icon, so the editor and
/// the shipped app match by default.
///
/// Editor-only decoration: nothing here ships in a build.
/// </summary>
internal sealed class DockIconSettings : ScriptableObject
{
    [Tooltip("Image shown on the macOS Dock tile for this project's editor. " +
             "Any texture in the project works; the source file on disk is what " +
             "gets loaded, so it keeps its full resolution regardless of import " +
             "settings. Leave empty to use the Standalone player icon.")]
    public Texture2D icon;

    [Tooltip("Path to an image Unity cannot import as a texture - .ico and .icns " +
             "have no Unity importer, so they never appear in the Project window " +
             "and cannot be dropped into the field above. macOS reads them fine, " +
             "so name one here instead. Relative to the project root (the folder " +
             "containing Assets/), or absolute. Takes priority over Icon.")]
    public string iconFilePath;
}
#endif
