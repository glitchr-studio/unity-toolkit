# Changelog

## 0.4.0

`GlitchArt.Studio.HierarchyIcons`: icons in the Hierarchy in place of Unity's grey cube, from rules packages register
(`HierarchyIcons.Register(go => icon or null)`), drawn over the row's own colour (selected or not, focused or not, dark
or light skin). Tile Weaver registers its WFC world's icons there when the toolkit is installed. The Hierarchy's
drawers use Unity 6000.3's EntityId lookups (`InstanceIDToObject(int)` and `Selection.Contains(int)` are obsolete
there) and 6000.5's entity-ID callback; the script drop handler and the publisher's `Client.Pack` take their
6000.5 forms from 6000.3, where the old ones are already obsolete.

## 0.3.0

Renamed `io.glitchr.toolkit` (Glitch Art Toolkit), repository `glitchr-studio/unity-toolkit`. `io.glitchr.studio` is
now the team's base package, which depends on this one. Link the package as `Packages/io.glitchr.toolkit`. The
assemblies, the `GlitchArt.Studio` namespace and the Tools ▸ Glitch Art Studio menus keep their names, so saved
layouts and preferences carry over.

## 0.2.1

The Asset Store Publishing Tools are the Asset Store's own copy when this machine has downloaded it (Package Manager >
My Assets; 12.0.5 compiles on Unity 6000.0 to 6000.5), imported into `Packages/`; otherwise 12.0.0 from GitHub as
before, which does not compile on 6000.5, where the Console says to download them instead.

## 0.2.0

Asset Store publishing: Unity's Asset Store Publishing Tools (`com.unity.asset-store-tools` 12.0.0, from GitHub) are
added to every project once, up to Unity 6000.4 (12.0.0 does not compile on 6000.5), and
`AssetStorePublisher.UploadFromCommandLine` shows a package's Asset Store draft or uploads a `.unitypackage` into it
from batch mode, only to a draft whose version name is the one given.

## 0.1.0

First public release: orbit camera and camera target selector, Scene-view TextMesh Pro editing, macOS Dock icon per
project, Scene toolbar scroll, Formation Facile tips, ProBuilder for 3D projects, project folders, studio layout,
Roslyn for MCP for Unity's `execute_code`, MCP extensions (`capture_editor_window`, `runtime_compilation`,
`editor_status`), the Obfuscator and the package publisher.
