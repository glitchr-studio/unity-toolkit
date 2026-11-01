# Glitch Art Studio (`io.glitchr.studio`)

The editor basis Glitch Art's Unity projects share: small tools that make the editor nicer to work in, a camera to
look at a scene with, a package publisher, and extensions for [MCP for Unity](https://github.com/CoplayDev/unity-mcp).
Editor-only apart from the camera components and one attribute; nothing here ships in a build unless a scene uses it.
Unity 6000.0 or newer.

## Install

Package Manager ▸ **+** ▸ **Install package from git URL…**:

```
https://github.com/glitchr-studio/unity-studio.git#v0.2.0
```

To work on the package itself, clone it and link the clone into each project instead
(`ln -s <clone> <project>/Packages/io.glitchr.studio`): a change is in every linked project at its next refresh.

## What it adds

| | |
|---|---|
| Orbit camera | Created on demand: right-click in the Hierarchy ▸ **Orbit Camera** (also GameObject ▸ Orbit Camera) makes a camera with `Runtime/OrbitCamera.cs` turning round the object right-clicked, posed as the Scene view is. In the Game view and in builds: drag turns, Option-drag or middle drag slides, the wheel comes closer. The Scene view keeps Unity's camera. |
| Camera target selector | `Runtime/CameraTargetSelector.cs` (Add Component ▸ Glitch Art Studio ▸ Camera Target Selector): a click on an object in the Game view selects it and attaches the preferred camera, **Orbit** (the Orbit Camera turns round it) or **Normal** (an ordinary camera follows it at its offset); a click on nothing deselects; `onSelected` reports it. Works with the Input System or the Input Manager. |
| Scene text editing | `Editor/SceneTextEditor.cs`: TextMesh Pro text edited in the Scene view (double click to type, a text toolbar, drag to move with snapping). |
| Dock icon | `Editor/EditorDockIcon.cs`, `DockIconSettings.cs` and `DockIconSettingsEditor.cs`: on macOS, each editor's Dock tile shows its own project's icon, set in **Project Settings ▸ Dock Icon** (kept in the project's `DockIconSettings.asset` under `Assets/`). |
| Scene toolbar scroll | `Editor/SceneToolbarScroll.cs`: a docked Scene-view toolbar too long for the window scrolls. |
| MCP extensions | `Editor/MCP/`, compiled only where MCP for Unity is installed: `capture_editor_window` (any editor window to a PNG), `runtime_compilation` (compiles and loads C# without a domain reload) and `editor_status`, with a heartbeat file, `Library/GlitchArtStudio/EditorStatus.json`, that a background thread keeps current while the editor is blocked. A batch tool of any package can report what it is doing there by exposing a `public static string StatusLine` on one of its editor types (no dependency on this package). |
| Roslyn | `Plugins/Roslyn/`: Microsoft.CodeAnalysis 4.12 and its dependencies, editor only. MCP for Unity's `execute_code` compiles with it instead of CodeDom (C# 12 rather than C# 6), and `runtime_compilation` gets `USE_ROSLYN` from this package. |
| Obfuscation | `Editor/Obfuscator.cs`, with [Obfuscar](https://github.com/obfuscar/obfuscar): **Tools ▸ Glitch Art Studio ▸ Obfuscate Assembly…** or `Obfuscator.Run(dlls, outDir)` from a build script. Private and internal types, methods, properties and events are renamed; the public API, field names (serialized data) and every method Unity calls by name (`On*`, `Awake`, `Update`…) are kept; strings are not hidden (Obfuscar's string decryptor references a runtime Unity refuses). The obfuscated DLLs and `Mapping.txt` (keep it private: it reads obfuscated stack traces) go to `<project>/Obfuscated/`. Obfuscar is fetched once into `Library/Obfuscar` (pinned to 2.2.50, SHA-256 checked). |
| Package publishing | `Editor/PackagePublisher.cs`: right-click a package's folder in the Project window ▸ **Glitch Art Studio ▸ Publish Package ▸ Raw / Compiled / Compiled + Obfuscated**. Raw: the sources without tests. Compiled: each assembly replaced by the DLL Unity compiled here (editor ones editor-only), with GUIDs stable across releases and the package's own assets rewritten to the classes in the DLLs. Obfuscated: the same through the Obfuscator, its `Mapping.txt` beside the output, never in it. Output: `Releases/<mode>/<name>-<version>.tgz`. A `.publishignore` at the package root leaves out more (`Samples/*`, `!Samples/Demo/`, `*.psd`). A `"publish"` section in the package's `package.json` publishes it another way: a `.unitypackage` with an install root and the package.json dependencies, a GUID seed, DLL folders (`Plugins/`, `Plugins/Editor/`), files added from the project, forbidden files and DLL strings, Asset Store naming, a version constant that must match package.json (the field list is at the top of the script). Nothing is left out that it does not name, beyond tests and dot files. Every form clears layouts of the author's project path and of windows that do not ship, and refuses to publish a text asset naming a path of the machine that built it. The published package needs nothing from this one. Headless: `Unity -batchmode -quit -projectPath <project> -executeMethod PackagePublisher.PublishFromCommandLine -package <name> -mode raw\|compiled\|obfuscated [-config <file>] [-out <folder>]`. |
| Formation Facile tips | `Editor/Tips/`, from [Formation Facile](https://www.youtube.com/@F0rmati0nFacile): `[RequiredField]` (in `Runtime/`) marks a field that must be set, with an icon in the Inspector and the Hierarchy; drop a script onto the Hierarchy to add it; a right-click menu resets a field to its default; **Tools ▸ Hierarchy Settings** for the Enter Play Mode options. |
| Asset Store | `Editor/AssetStoreToolsInstaller.cs`: every project without Unity's Asset Store Publishing Tools gets them once (`com.unity.asset-store-tools` 12.0.0, from Unity's GitHub repository, pinned by commit: they are not on Unity's registry, and a package cannot depend on a git URL); removing them keeps them removed. Not from Unity 6000.5, where 12.0.0 does not compile. `Editor/AssetStore/AssetStorePublisher.cs`, compiled only with the tools 12.0.x: a `.unitypackage` into its Asset Store draft, headless, for a CI job after the package's tests: `Unity -batchmode -projectPath <project> -executeMethod AssetStorePublisher.UploadFromCommandLine -unitypackage <file> -packageId <id> -packageVersion <version> [-mode list\|upload]` (no `-quit`: the editor exits with the result). `list`, the default, logs in and prints what the server holds for the package; `upload` uploads only to a package in draft whose draft is that version. The account comes from the environment only, `ASSET_STORE_USER` and `ASSET_STORE_PASSWORD` (an account without two-step verification); `-packageId`, `-packageVersion` and `-mode` may come from `ASSET_STORE_PACKAGE_ID`, `ASSET_STORE_VERSION`, `ASSET_STORE_MODE`. The output lines start with `STORE|` and print nothing secret. Submitting for review stays on publisher.unity.com. It uses the tools' internal API, granted to an assembly named `ab-builder`, which is the name of this folder's assembly. |
| ProBuilder | `Editor/ProBuilderFor3D.cs`: a 3D project (Project Settings ▸ Editor ▸ Default Behaviour Mode) without ProBuilder gets it once. 2D projects are left alone; removing it keeps it removed. |
| Project folders | `Editor/ProjectFolders.cs`: **Tools ▸ Glitch Art Studio ▸ Create Project Folders** makes `Assets/<ProductName>/` with Art, Audio, Editor, Prefabs, Scenes, Scripts, Settings. Existing folders are left as they are. |
| Studio layout | `Editor/StudioLayout.cs`: **Tools ▸ Glitch Art Studio ▸ Apply Studio Layout** loads the project's `ProjectSettings/GlitchArtStudioLayout.wlt`, or `Editor/Layouts/GlitchArtStudio.wlt`. Only a project that has its own file gets it applied on first open. |

## Licence

MIT - see [LICENSE.md](LICENSE.md), which also lists the third-party assemblies in `Plugins/Roslyn/`.
