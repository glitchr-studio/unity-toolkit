# Changelog

## Unreleased

- The Game view's shade covers a paused game too: "Paused", with Resume and Step where Not playing has Play and
  Fast Play. Each shade carries a "Show this" box: unticked, that shade stays away (Tools > Forge Toolkit > Game View
  Shade, or Game View Shade When Paused, brings it back; both kept per user). The open scene's name can stand over
  the title: Project Settings > Forge Toolkit > Scene's name on the shade (kept with the project, on by default).
- Glitch Art MCP is the MCP for Unity fork (io.glitchr.mcp; com.coplaydev.unity-mcp where the tagged fork is still in
  use), found by reflection: the toolkit works with it or without it. The toolkit's own small MCP server is removed.
  The Welcome pages' MCP pill shows this editor connected or not and its address's port; a click disconnects it, after
  confirmation (the shared server and the other editors keep running), or connects it; without Glitch Art MCP the pill
  offers to link the local clone (Packages/io.glitchr.mcp, git-ignored), else to add it from GitHub.
- The version pill opens the Welcome page's Build part and brings it into view; the part says everything once: version,
  package, commit or folder, when the code was compiled here, Unity, the build target, the pipeline, Copy all for a bug
  report. Both pills light up under the pointer and darken while pressed.
- Project Settings > Glitch Art Toolkit (ProjectSettings/GlitchArtToolkit.json, shared with the project): the Welcome
  pages' narrowest button, the Scene camera a project opens with, and Glitch Art MCP's connection.
- The toolkit's page lists the Glitch Art plugins installed (Glitch Art MCP, Flash Weaver, Tile Weaver, Sim Weaver,
  Forge Store, Forge Seal, any other io.glitchr package), each with Open (its Welcome page, else its tutorial, or MCP's
  window); plugins not installed are not listed. A Welcome page's parts start folded.

- Welcome pages: the buttons stay two a row down to halves of 100 points (one a row below); a title or a line under
  it too long for its button wraps onto two lines.

- Fast Play (`FastPlay`): Play without reloading the scripts or the scene. A Fast Play button (a Play triangle with a small lightning bolt) beside Unity's Play,
  Pause and Step and drawn as they are (Unity 6000.3 and newer: their grey, corners, size and icon colour, from
  `FastPlay.uss`; pressed while a Fast Play runs, clicked then it stops), a Fast Play button beside Play in the Game
  view's "Not playing" shade (both with Unity's icons), and Edit ▸ Play Mode ▸ Fast Play (⇧⌥P). Unity's Enter Play Mode
  Options are set to "Do not reload Domain or Scene" for that one Play and put back as soon as the game runs (again
  at the stop, and at the next start-up after a crash), so Unity's own Play keeps reloading. Static fields keep their
  values from the last run. After Jonathan Tremblay's Unity Fast Play (MIT).

- Tutorials: TutorialWindow, the contract of a plugin's tutorial beside its Welcome page. A plugin gives its steps
  (a name, a sentence, optionally how the page knows the step is done and a button that does it); the page numbers
  them, ticks those done, opens the one to do now and says what is next at the bottom. The toolkit's own:
  Tools > Glitch Art Studio > Tutorial, and a button on its Welcome page.

- The Scene and Orbital cameras: a click on nothing selects nothing (it kept the selection, with no way to let go
  of it; the Level row's menu has "Select nothing" too), and a sideways drag turns round the world's up in both, so
  the picture never rolls nor ends upside down (a view left rolled is set level as the turn begins). Only a turn
  round a package's centre (a globe) is free.
- The Camera bar's first row is Overlay: what is laid over the Scene view, a switch each. The shortcut line is the first
  (it was the Mode row's "?"); a package adds its own with `SceneShow.Add` (a simulation's HUD over the view).
- The Game view says when the game is not running (`GameViewShade`): outside Play it is shaded, "Not playing" and a
  Play button over it, the camera's view still seen under it; in Play, running or paused, nothing (a paused
  game is there to be inspected). Only the Game view (the Scene view's camera previews are left
  alone). Tools ▸ Glitch Art Studio ▸ Game View Shade turns it off, per user.

- The hint line can be moved and hidden: dragged, it goes to the nearest of its places when let go (top middle, its
  own; bottom middle; the four corners), the places outlined while it is dragged and the one it would go to
  brighter; kept per user (`SceneCamera.HintsPlace`). A click on its × hides it (the Camera bar's ? shows it again).
  A press is tested where the line is drawn (the pointer is read before the Scene view's own GUI, which can be a
  toolbar's height off: the press missed the line). A mouse gesture is drawn with the mouse in a cap of its own and
  what goes with it (a drag's arrows, ×2) beside it, apart.

- The hint line takes the editor's own colours (the keys drawn with Unity's button style, the backdrop the overlays'
  grey, both following the dark or light skin) and draws mouse gestures as a mouse: click its left button lit, drag
  with ↔, double click with ×2. The box round the child under the pointer is drawn with depth: the edges in front of
  the scene bright, the ones behind it faint, so its back edges no longer read as another outline.

- The hint line is drawn as Blender's status bar draws it: each key and mouse gesture a light key cap with rounded
  corners (⇧ ⌥ for Shift and Option), what it does beside it in plain text, on a rounded dark backdrop (`HintsFor`).

- A hint line at the top of the Scene view says what the mouse does with the camera in use, and what Shift and Option
  add while they are held (`Hints`, the Camera bar's ?). A double click flies to what is under the pointer, its angle
  kept: a package's answer first (`FocusAtWith`: a map's cell, painted or not), else the object there, else the
  surface there. A click on nothing is offered to packages first (`ClickNothingWith`: a map's empty cell).

- The Camera bar has a second row, **View**: 2D, Top, Iso, 3D and Frame (`SceneCamera.View`). The toolkit's own: Unity's
  2D mode; Top and Iso orthographic, 3D in perspective, round the selection's middle at the zoom the view has; Frame
  shows the selection whole, or everything drawn in the scene. A package gives its own with `ViewsWith` (a map's,
  square to its grid). The bar is drawn in two labelled rows (Mode, View).

- Option + Shift + double click goes by the view's angle, not its projection: from any angle to isometric (35.26° down,
  the heading kept), and from isometric to straight down. It is centred on the selection and turned round its own up
  (a package's frame: a tile on a globe, the globe's up there). It went straight down in any orthographic view, an
  isometric one included. With the hand tool, Shift + drag is the camera's at its own speed (Unity's hand pans faster
  with Shift); with the other tools it is still the selection rectangle.

- A double click zooms in on the selection keeping the view's angle (`FocusOn`); it used to lay it flat, which on a
  flat map is a top view. `LayFlat` stays for scripts; Option + Shift + double click sets the angle back.

- Shift + double click backs out: the parent the first Shift + click selected is framed whole at the view's angle (at
  least half again as far; with nothing selected, twice as far). Option + Shift + double click sets the view's angle
  back without changing its zoom: straight down for a flat (orthographic) view, isometric in perspective, centred on
  the selection or on what the pointer is on (`ResetAngle`, `ZoomOut`).

- A view at the pole (straight down after a double click, say) can tilt back: the stop only drops a tilt that goes
  further toward the pole (it dropped every tilt there, so the view seemed locked). While something is laid flat,
  Option + drag turns freely, all the way round.

- What the camera measures is what is drawn (`DrawnBounds`: renderers on and shown): the selection's middle it turns round,
  the outline of the child under the pointer, a double click's frame. Renderers kept hidden (a flat map drawn bent
  elsewhere) pulled them off: round a planet's root the outline was a long box and the turning point off the planet.
  A click on nothing keeps the selection (a camera gesture that ends as a click no longer loses it). Shift + click
  asks packages first what to go back to (`UpWith`).

- The point a drag turns the view round is shown in the Scene view, a dot in a ring: where Orbital would turn (the
  selection's middle, or a package's centre: a globe's), and while any turn is under way its centre (the Scene
  camera's Option + drag: what the pointer was on). `SceneCamera.TurningPoint` says where it is.

- `SceneCamera`: round a centre a package gives (`OrbitRound`, a globe), the view turns freely, round its own axes and
  over the poles; it used to stop near the vertical, so looking down on a globe a drag up or down did nothing.
  `TurnRound` takes `free` for this. Elsewhere the view still never tips over the pole.
- The **Orbital** camera turns freely too, round whatever it turns round: a drag goes all the way round, over the top
  and under the bottom (it stopped near the vertical, so a scene looked down on seemed locked). The Scene camera's
  Option + drag still stops there, as Unity's own camera does.
- The Scene view's **Camera** toolbar is three buttons instead of a dropdown, named Default, Scene and Orbital, the one
  in use lit; each says in its tooltip what its drags do. The toolbar keeps its id, so where it was docked it stays.
- The Orbital camera orbits the selection; with nothing selected it is the Scene camera (a drag slides). A double
  click lays the selected object flat in front of the view (straight at its face, its middle in the middle, zoomed
  to it: `LayFlat`); until something else is selected a drag slides over it. Packages say how their objects are
  framed with `FrameWith` (a map's cell on a globe: its own up there). With the hand tool a click, released where it
  was pressed, selects as with the other tools.

## 0.5.0

`GlitchArt.Studio.SceneCamera`: the Scene view's camera, chosen per project in the Scene view's **Camera** toolbar or
on the Welcome page. **Scene** (the default): a left drag slides the view, Option + drag turns it. **Orbital**: a left
drag turns the view round the selected object, Option + drag slides it. **Default**: Unity's own. With Scene and
Orbital the wheel zooms toward the pointer (what is under it stays under it; the distance closed is the selected
object's, else that of the surface under the pointer, so the view never goes through a wall); with nothing selected
the view turns round the point of contact under the pointer, not round a pivot far behind a near wall; a click selects
the top object of what is clicked and further clicks go one level down toward it, the child under the pointer outlined
and tinted in the Hierarchy; Shift + click goes back up to the parent; Shift + drag is Unity's selection rectangle. A
tool's handle, a custom editor tool and the right and middle buttons keep the mouse. Packages join in with
`SceneCamera.OrbitRound` (a centre to orbit: Tile Weaver's globes), `ContactWith` (their own ground under a ray),
`YieldWhen` (a brush at work) and `LeaveClicksWhen`. A project ships its own choice in
`ProjectSettings/GlitchArtToolkit.json` (`{"sceneCamera": "Default"}`), for one that has a Scene camera of its own.

**Tools ▸ Glitch Art Studio ▸ Welcome**, and the contract behind it. `GlitchArt.Studio.WelcomeWindow` is the Welcome
page every Glitch Art plugin derives its own from, so that they all look and behave alike: the logo in a card with a
line about the plugin and its version (read from the package, with where it is installed from), a grid of buttons
("Open a window"), parts that fold, each a bar with what it holds on its right, and a tick to show the page when the
editor starts (it shows once in a project on its own). A plugin gives its package's name, its logo, its buttons and
its parts; `BuildSection`, `PackagesSection` and `LinksSection` are ready made, and `ShowAtStartup<T>` is the start-up
rule. The toolkit's own page is `ToolkitWelcome`: its tools that have a window, the Scene camera to choose, what else
it adds, which build this is, the Glitch Art packages installed, and links. Its logo, `Editor/Images/GlitchArtToolkitLogo.png`
and `-White.png` (the mark over the name, as the other plugins' logos are), is used on the light and the dark skin.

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
