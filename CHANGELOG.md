# Changelog

## Unreleased

- Player bar: the Keep box drawn as the HUD's: a 16-point box, filled gold with a dark check when ticked (drawn,
  not a font's glyph), the row lighter under the pointer, "Keep" in bold and gold when ticked, its tooltip saying
  what a click does. A panel's Keep and place are remembered by its name or its first class of its own
  (`HudPlayerBar.PanelName`), no longer by its number among the HUD's panels: a panel added to a HUD took the
  number, and the Keep, of the one that had it before (a banner made a panel came in unkept). Keeps saved by number
  are not read again.
- Player bar: the view tools (`view-tools`) are always there. They went with the side panel beside them, so with the
  panels hidden the view could no longer be turned or framed; they are kept now, and as that panel goes they slide
  with it as far as the view's edge (`ToolsMargin`, 12 points), and come back with it. Learn still hides them.
- Player bar, axes: a click on an axis's end turns the view of whoever has it now: `IHudViewTurn.TurnsView`
  (default true) lets a lesson behind Learn, closed, give the clicks to the scene's own camera (they went to the
  lesson, which did not move the camera, and nothing happened). A second click on the same end, the view already
  there, looks from the other end: +y, then -y. An axis along the line of sight has its disc over the middle: a
  click there is on that end (iso is then the 3D badge's).

- Tour: the timeline's step buttons are its time. The step shown fills its button with the accent as its time
  runs (its labels dark over the fill), ringed in the accent, with a tick where each of its points begins; those
  done are dimmed in the accent, those to come grey. A click on a step plays it again from its start (with the
  scene's view, when it follows one); a drag along the buttons goes through the steps' time, held at a point's
  start within 8 points of it. A click on one of the ticks goes to that point (it stands out under the pointer).
  The time cursor under the buttons, a second bar to read, is gone.
- Tour: the step's code is folded under a "Show the code" line (`codeOpen`, off by default, shows it from the
  start); a block of code took the panel's foot on every step, and few read it. In the editor, a step whose code
  names its file (`TourStep.File`, a page's `file`, a JSON step's `file`: a project path, and after a '#' a text of
  its line) has "Open the code: <file>" instead: it opens the file in the script editor (Preferences > External
  Tools) at that line, or at the code's first line (`HudTour.OpenCode`, `HudTour.CodeAt`); Alt-click shows it in
  the panel. In a build, or without a file, it is shown in the panel.

- Tour: attract mode for every tour, in place of the Outreach button. A step that is over waits while someone is
  there (the mouse moved over the picture, a click, the wheel or a key within `idleSeconds`, now 20 s by default):
  its step on is ringed in `HudBar.Call`, the bar's through `Beckons` (now `HudTour.Waiting`) or the tour's own.
  Nobody there, it goes on after `attractHold` (6 s), and from the last step back to the first. Before, a step went
  on at its end while someone was still reading or turning the scene, and a tour went round only with the Outreach
  switch, a button over the picture. `outreach` stays, in the Inspector only (shown even behind Learn, playing from
  the start); `outreachPlace` is gone. `HudTour.Someone` says whether someone is there (`TakenOver` is the same).

- Player bar: its buttons show the pointer over them and a press (their ground lighter); a button lit stays lit
  under the pointer. Before, the ground was an inline style that a stylesheet's :hover could not change.
- Player bar: `IHudTransport.Beckons` (default false) draws the step on in `HudBar.Call` (yellow, glyph and ring) while
  the game waits for it, a part of it over; `HudBar.Beckon(bool)`.
- Player bar: a part the HUD puts away itself while the bar shows the panels (a handle, another view's part) stays
  away; the bar brings back only what it put away. It showed it again every frame, over the HUD's own parts.
- Cameras in the Hierarchy: the picture's camera is just right of the eye and the hand, the three in a row,
  not in the eye's place, so the Hierarchy's eye stays on the line under the pointer. `HierarchyCameras.Saves`: a project saves a line's
  picture itself (that object alone, a part of its HUD); the line then has the picture's camera, which calls it in
  place of the Scene view's picture, with the tooltip `SavesTip`.

## 0.7.0

- Editor tours (`Editor/Tours/`): a tutorial of the editor written as a file, `Name.tour.json`, anywhere in a
  package or under Assets: `id`, `title`, `summary` and `steps`, each with a `title`, a `text`, the `window` it is
  about (its tab's title), the control to `highlight` in it (its text or its identifier), a `menu` entry the step
  opens for the reader ("Open it for me": the menu bar's own entries cannot be lit) and `until` - "next", the
  reader's Next (the default), or "window", by itself once that window is open. Tools > Forge Toolkit > Tutorials
  lists every tour of the project and its packages, with those that could not be read and why, and shows the one
  followed a step at a time: where the reader is, Back, Next, Stop. The step's window comes forward and its control
  is lit with Unity's own highlight; a window not open, a control not found or a menu entry that does not exist is
  said in the step. The tour goes on where it was after a reload of the scripts. A tour is asked for from outside
  the editor with `UserSettings/ForgeTour.json` (`{ "tour": "<id>" }`, `EditorTourRequest`): read when the editor
  loads and when it gets the focus back, started and deleted; an unknown id opens Tutorials with a message. The
  toolkit's own tour, `forge-toolkit.first-steps`, goes through its Welcome page, Find in Scene, the keys shown and
  the Scene picture. On the Welcome page: Tutorials. The page of numbered steps written in C# (`TutorialWindow`,
  Tools > Forge Toolkit > Tutorial) stays as it is.
- Find in the scene (`SceneFind`): Cmd/Ctrl + F in the Hierarchy, the Inspector, the Scene view or the Game view
  opens a find bar (also Tools > Forge Toolkit > Find in Scene). What is typed is looked for in the open scenes, or
  the prefab being edited: objects' names, their components, and the components' variables by their Inspector name
  or their name in the code ("Move Speed", "moveSpeed" and "m_MoveSpeed" are one), inactive objects too. Every
  object with a match is tinted in the Hierarchy, and what holds one has a line at its left. Tab or Enter goes to
  the next match, Shift with them to the one before, round and round: its object is selected and shown in the
  Hierarchy, its component unfolded and its variable pointed at in the Inspector (Unity's highlight). Esc closes.
  The keys have a shortcut context of their own, so Edit > Find keeps Cmd/Ctrl + F in the other windows; they can
  be changed in Unity's Shortcuts window. A list's items and a vector's parts are not matches; 500 matches at most.
  Several words, a space between them, must all be found: in the match's own name or in the names of what it is in
  ("rotation ecal": the Rotation of the objects named Ecal); one of them at least in its own name, so a word that
  is only an object's does not list all that object holds. The bar is in the editor's colours, with the editor's
  own search field and each match's icon. It is an overlay of the Scene view ("Find in Scene"), moved, docked and
  hidden as Unity's own are, where Unity keeps it; with no Scene view open it is a window of its own, moved by its
  grip, that opens again where it was left. Tests: SceneFindTests (12).
- Scene Picture (`ScenePicture`): Tools > Forge Toolkit > Scene Picture saves a Scene view as a PNG or an SVG, on
  no background unless asked, as large as the view, twice or four times. What is see-through in the view is
  see-through in the file: the view is drawn twice, on black and on white, by a hidden camera where the view's is,
  and what differs between the two is the background showing through (right for every blending, the additive
  included). Edges are smoothed by drawing at twice the size and averaging, where that fits. The picture can be
  taken through a camera of the scene: its place and lens, the view's size and way of drawing. The SVG holds the
  PNG as one image; it is not the scene redrawn as shapes. A project sets its own drawing for a picture in
  `ScenePicture.Taking` and undoes it in `Taken` (a grid of its own left out, widths that are in pixels).
  Tests: ScenePictureTests (9).
- Cameras in the Hierarchy (`HierarchyCameras`): a camera's line has a camera before its name, in place of the
  cube. A double click on it sends the Scene view travelling to where that camera is, to see what it sees (its
  height without perspective, its angle with); so does a double click on the camera's model in the Scene view,
  where the Scene camera's own double click would only zoom in on the model. Looking through a camera with
  perspective, the view's pivot is as far ahead as what the view was looking at, so the zoom's steps stay the
  scene's; and the camera looked through is not drawn in that view (its model, what it sees, its planes' dots)
  until the view moves away, nor left selected (Unity would draw its outline and its preview over that view).
  With the pointer on the line, a small camera at the far left of the Hierarchy, in the eye's place
  (a hidden object keeps its eye), saves a picture of the scene from that camera as an SVG. A project adds lines with an icon of their own (`Icons`), lines that are pictured as the Scene view shows
  them (`Pictured`) and its own way of looking through its cameras (`Looks`).
- Camera models in the Scene view are no longer than half the way to the nearest other camera: seen from far, the
  models of cameras that stand together shrink with what they stand around, and do not pile up larger than the
  scene. A camera alone keeps its size on the screen.
- Asset Store Tools on the Welcome page: one line, the version installed and one button. The button downloads the
  newest with the Package Manager's own downloader (the account signed in to the editor) and installs it, with no
  window in between; how far the download is shows on the line, and a line says to sign in when no account is.
  My Assets is opened only where that downloader cannot be had.
- The Welcome page's Scene camera part is a table: each gesture's name, and what it does beside it.
- The Welcome page's buttons: each one's title and line stand together in its middle, 8 points clear of its sides
  (Marco). A short button's texts sat at the top of a button made tall for another's two lines, and a long title
  touched the button's sides. The rows are as far apart as the columns (4 points).
- Branding: the store pictures and texts have their `.meta` files, so a project that installs the toolkit from Git
  (an immutable package) no longer ignores them with "has no meta file, but it's in an immutable folder".
- Publishing: an adapter shipped as source keeps its other references (Newtonsoft.Json among them): only the
  assemblies shipped as DLLs are taken out of its `references`. A `.unitypackage` names no sample whose folder ends
  in `~`.

## 0.6.0

Glitch Art Toolkit is Forge Toolkit (`io.glitchr.toolkit`, the same package). Its branding is the pixel hammer: the
store images (Icon, Card, Social media, Cover) and the Welcome logo, in the hammer's copper; the Welcome logo is 600
pixels wide, twice the width the page draws it at, imported without mipmaps or compression and sampled by points,
so its pixel art stays sharp.

- The Cameras overlay without black bands, its names and buttons with icons: the preview is as high as its camera's
  picture at the panel's width (Unity letterboxed a 16:9 picture into whatever height was left), the panel as high
  as what it holds and at least 310 points wide; each row's name and each button has one of Unity's icons before its
  word (Overlay, Mode, View, Level, Sky; Default, Scene, Orbital; 2D, Top, Iso, 3D; a package's switch may name one
  in `SceneShow.Switch.Icon`). The rows go in as the overlay's button is pressed, not up to a quarter second later.
- One camera panel in the Scene view: the toolkit's rows (Overlay, Mode, View, Level, Sky) are laid in Unity's own
  Cameras overlay, under its camera list and preview, open as a panel or in the popup of its toolbar button; the
  toolkit's separate Camera overlay is gone (Marco). Unity builds that content again when the overlay opens, docks
  or is resized: the rows are looked for four times a second and put back, and the overlay is made taller by them
  so the preview keeps its height (the popup 278 points high, the preview squeezed to 60 points before). The
  rows fit the overlay's width (247 points). The Cameras overlay is shown the first time.
- The wheel zooms toward the pointer while a package's tool holds the drags: a package's yield (`YieldWhen`, a
  brush or a box tool picked) handed the wheel to Unity as well, whose zoom closes in on the view's middle (Marco,
  Tile Weaver's Box and Brush in the Scene and Orbital cameras). Yields now leave the wheel to the camera. Measured
  in Tile Weaver with its Box tool picked: a wheel step toward a point a fifth across moved the view's middle 23.8
  points and a point 0.8 across 56 points, the point under the pointer 3.8 (the sent event's own offset).
- The Welcome page's MCP button (and the same button in the toolkit's settings) asks before it changes the project:
  the dialog names the package, where it comes from and what is written (the manifest, or a link under Packages/
  and a .gitignore line). Until now one click added a git dependency to the project. The link to a local copy is a
  junction on Windows (it called `/bin/ln`, which threw there), and a link that could not be made is reported.
  Nothing is added in batch mode.

- No more "Asset Store Tools Update Check" window over the editor at start: the tools' own check is turned off
  (`AST_CheckForUpdates`) at every load. The Welcome page has an Asset Store Tools part instead: the version
  installed, the newest on the Asset Store (asked once a session), the copy downloaded on this machine, and one
  button: Download (opens My Assets searched for the tools) or, once a newer copy is downloaded, Install (imports it).

- A release profile can ship project folders beside its packages: `"assets": ["Assets/Scenes"]` copies them as they
  are, with their .meta files, into the .unitypackage (demo scenes a buyer may import or leave out), the profile's
  `exclude` and `forbid` rules applied; `"assetsNeed": ["com.unity.ugui@2.0.0"]` adds the packages those folders use
  to the manifest Unity merges on import. unitypackage only.
  The assets folders' scenes and prefabs are pointed at the packages' classes inside their DLLs, as the packages'
  own assets are (they came in with missing scripts). Folders ending in ~ stay out of a .unitypackage, which never
  imports them: only their .meta arrived, with a warning.

- The game's resolution in the editor's toolbar (`GameResolution`, Unity 6000.3 and newer): one button right of the
  Scene camera's, showing what the Game view renders at (Window, 720p, 1080p, 1440p, 4K) and choosing another, in
  every Game view open; the Game view's own menu changing it, the button follows. 720p is added to the Game view's
  sizes when it is not there.
- Mute no longer makes the bar jump: the speaker is changed on the button there, not on one the toolbar builds again
  (which came in the toolbar's plain style, another width, for up to half a second).

- The tour, its JSON form and the player bar work together in the toolkit alone:
  - `HudTour` is the bar's Learn link (`IHudLearn`, with `HudLearn` now in HudTour.cs). Behind Learn, a tour is
    shown only by the bar's Learn button or by Outreach, sets the scene up only while shown, and opens and
    closes through `LearnOpens` and `LearnCloses`. `HoldsScene` says whether it is the scene's transport itself.
  - `HudJsonTour` (Add Component > Forge Toolkit > JSON Tour) is a tour written as JSON alone (`TourFile`): steps,
    points, code, sliders on the game's fields, actions and marks, all found by name. The values its steps set
    are noted when it opens and put back when it closes (`NoteScene`, `PutSceneBack`). Components on DontSave
    objects are found too.
  - `HudPlayerBar` builds its buttons with `HudBar`, which takes a game's own buttons before its panels button
    (`Insert`, `Light`) and draws the camera and the book (`CameraIcon`, `BookIcon`).
  - The tour and playerbar features carry the same five files.
  - Tests: HudTourTests (10).
  - Sample: Step Tour.
  - README: HUD, Player bar, Step tour and Embedding.
- Player bar (`HudPlayerBar`, Runtime/Hud), from Sim Weaver: the bar over a game's picture in Play. Back, play or
  pause, on (the game's own clock through `IHudTransport`, else Unity's time scale), the camera's best view
  (`IHudView`), Learn (the scene's tour or lesson, `IHudLearn` and `HudLearn`) and the panels shown or hidden. The
  panels of the game's HUDs (`IHudScene`) slide out by their nearest edge and back; each has a Keep box; a game's
  menus stay; the picture can be shifted aside for a side panel (`IHudShiftedView`). Axes under the bar show which
  way the camera looks and whether the scene is 2D, 3D or 4D (`IHudSpace`); clicked, they look along an axis or go
  iso (`IHudViewTurn`). The camera's place can be written under it. Placed in the Inspector (`ScreenPlace`). A
  scene with a HUD and no bar is given one in Play (`AutoBar`: a game's own kind). New embeddable feature
  playerbar (it brings the step tour, for ScreenPlace); a file two features share is copied once.
- The tour's mark labels stay in view of what they name: each tries a few places beside its mark (above or below a
  circle, by or inside a box's corners, either end of a line) and takes the first that no picked UI part covers, the
  tour's own panel and timeline or a game's bar alike; kept on the screen as before. A box as wide as the screen had
  its label under the game's bar at the top right; it goes inside the box at the top left now.
- Step tour (`HudTour`, Runtime/Hud): a scene told in steps for learners, as a video would. A panel with the step's
  name, its points and its code; a timeline of every step (a click goes to it) led by back, play and on buttons;
  play goes on by itself, each step for its own time, its time left drawn under its mark; the arrow keys step. A
  subclass lists its `TourStep`s and sets the scene up for each (`Enter`), moving it every frame if it likes
  (`Tick`). A game with a bar of its own leaves the buttons out (`OwnButtons`) and can mark the panel and the
  timeline with classes of its own (`ExtraClasses`). Styled in code: no style sheet needed. Embedded with the new
  tour feature (embed_features.py and Decouple).
- `ScreenPlace` and `ScreenPlaces`: where a HUD part sits, chosen in the Inspector: a corner, the middle of an edge,
  or the middle. `ScreenPlaces.Frame` holds a part there by flex alone, in a frame over the whole screen, so a HUD
  that sets its parts' translate (sliding panels aside) does not move it; `Apply` places a part itself. The tour's
  panel and timeline take one each (left and bottom by default).
- Step tour: Outreach, for a tour on a screen at a show or an open day. It plays by itself, round and round; a
  click, a drag or the wheel on the picture makes it the visitor's (paused, theirs to play with: `TakenOver`,
  `Idle`); untouched for Idle Seconds (30 by default) it plays by itself again. "Outreach enabled" stands over the
  timeline, with the seconds left while a visitor has it. `OverUi` tells a subclass whether the pointer is on the
  tour's parts. The step's time-left line is hidden by its visibility (a HUD that sets its parts' display left it on).
- Step tour: the step's panel folds away behind an "i" tab on its side toward the middle of the screen (under or
  over it for a panel in the middle column); a click opens or closes it, `panelOpen` in the Inspector too.
- Step tour: the panel slides off by its edge of the screen (eased) and its tab is the panel's own colour; sliders
  under a step's text to try what it says (`TourStep.Sliders`, `TourSlider`); a time cursor along the timeline's
  foot running through each step's mark and on to the next; an Outreach button at the timeline's end; each step as
  long as its text takes to read (`Duration`, 12 to 35 s, unless `Seconds` is set); the bullets read in turn while
  the tour plays (grey to come, the one being read pulsing, a click on a bullet takes the step's time back or on to
  it); one theme colour, `accent`, in the Inspector for all of it.
- HUD kit: `HudBar.Bare()`, the bar without a frame of its own, its buttons as tall and of the same colours as a
  row of `HudSwitches`, for a HUD whose other controls stand free on the same line.
- HUD kit: `HudWheel`, the wheel (and two fingers on a trackpad) for a game HUD without Play. Out of Play the Game
  view took the wheel for its own Scale before the game saw it, so a HUD's lists did not scroll and its plots did
  not zoom while the whole page was scaled. A HUD that calls `HudWheel.Take(owner, handler)` is handed the wheel
  first, at the game's pixels; when it uses it the Game view never sees it and its Scale stays. Embedded with the
  hudkit feature.
- Reset Scene Camera: a button in the main toolbar, after the game's volume, and Tools > Forge Toolkit > Reset
  Scene Camera. The Scene view last used is put back to a plain view of everything drawn
  (`SceneCamera.ResetView`), for when a zoom or a flight has left it where nothing is seen.
- Scene camera: a zoom no longer throws the view away from the scene. A step out about a point far behind what is
  seen (a sky drawn on a large box) moved the pivot that far again each time, until the view stood 1e14 units off
  and showed nothing: a step now moves the pivot by at most twice the size it comes to, and the size stops at
  `SceneCamera.LargestSize` (1e6).
- The Scene and Orbital cameras: a double click always zooms. Over an object or a surface it flies in on it as
  before; over nothing it now goes half as far in toward where the pointer is (`SceneCamera.ZoomToward`). Shift +
  double click backs out by one step, twice as far, away from the pointer, where it framed the selection's parent
  and could jump a long way (`ZoomOut` is still there for a script).
- The keys pressed, shown on the screen (`KeysShown`): for a recording or a talk. With Tools > Forge Toolkit > Show
  Pressed Keys on (off by default, kept per user), each key pressed in the editor is written with its modifiers
  ("Shift + Cmd + P") in a dark tablet at the foot of the window it was pressed in, the Game view in Play
  included, and fades after 1.6 s; keys pressed in a row stand side by side, six at most. A modifier alone and a
  key held down (its repeats) are not written.
- A game's own panel from its fields (`[Hud]`, `HudPanel`, in Runtime/Hud, namespace `Forge.Toolkit`). A field
  marked `[Hud]` gets its row in the game's panel (UI Toolkit) as the Inspector gives it one, from what it already
  says: a `[Range]` makes a slider (or `Min`/`Max` on the attribute), a bool a tick box, an enum a row of buttons
  named by `[InspectorName]` or in words, a number with no reach a field to type in; the `[Tooltip]` is the row's
  hint and the `[Header]` over it its section. A field without `[Hud]` is the Inspector's alone; a colour, a text
  or an object gets no row. `HudPanel.Build` adds all the rows or one section's, so hand-made parts stand between;
  `Refresh` shows the values again after a change elsewhere; `Readout` writes one value another way ("orbit in
  12 s"); `HudClasses` names the project's own style classes. Decoupled as the `hud` feature: runtime files, whose
  copy takes the plugin's namespace without its closing ".Editor" (`Decouple.NamespaceFor`, the same in
  Tools~/embed_features.py); a master file may be in `Forge.Toolkit` or in `GlitchArt.Studio`. The rewiring of a
  plugin's own code still looks for `GlitchArt.Studio` only.
- Cameras in the Scene view (`SceneCameraView`). Each is drawn as a model in three dimensions pointing the way it
  looks, its lens where the camera is: a reflex camera with a long lens and a petal hood (Editor/Models/
  SceneCamera.obj, made by Tools~/make_camera_model.py), or a model of the project chosen in Project Settings > Forge
  Toolkit, where its size on the screen is set too (small by default). Unity's flat camera icon is off while the
  model is drawn. A selected camera's view is filled between its near and far planes: the two planes as faint blue
  sheets, the four sides fainter still, the edges brighter; a dot at the middle of each plane is dragged to move it
  (with undo), its distance written by it while the two dots are well apart on the screen. Tools > Forge Toolkit > Camera Models in the Scene and Camera Views Filled in the Scene turn the two
  off (kept per user).
- The Scene camera's zoom no longer logs "Screen position out of view frustum" in a view zoomed out over tens of
  thousands of kilometres: the ray under the pointer is worked out from the view's angle and shape, not asked of the
  camera, which refuses when its planes are that far apart (`SceneCamera.RayAt`).
- The game's sound from the toolbar (`GameSound`): a Mute button and a Volume slider right of Play, Pause and Step
  (Unity 6000.3 and newer; the volume kept per user), and a paused game is silent (Tools > Forge Toolkit > Silent
  When Paused, on by default): Unity keeps a script's own sound going through a pause.
- Fast Play's toolbar button no longer goes away for a moment at each Pause and Resume: Unity rebuilds its strip
  there, and the same button is put back at once.
- The Game view's shade reads the scene's name large and the state small under it ("Not playing", "Pausing").
  Its box is at the top right of the Game view, named Overlay, and stays there with the shade off: unticked the
  shade fades out, ticked it fades back in.
- The Game view's shade covers a paused game too: "Paused", with Resume and Step where Not playing has Play and
  Fast Play. Each shade carries a "Show this" box: unticked, that shade stays away (Tools > Forge Toolkit > Game View
  Shade, or Game View Shade When Paused, brings it back; both kept per user). The open scene's name can stand over
  the title: Project Settings > Forge Toolkit > Scene's name on the shade (kept with the project, on by default).
- The Welcome page's logo is Forge Toolkit's: a gear with a wrench and a screwdriver over the name (source in
  Branding/Source~, made with make_logo.py).
- The Optionals section is gone from the Welcome contract and every page (with its catalogue of plugins and its
  Install buttons): which plugins carry which toolkit features is the Decouple window's.
- A Welcome page is built in UI Toolkit (each IMGUI part in its own container, so the pages look as before), and
  a part may be a UI Toolkit element: WelcomeSection(title, summary, element, openByDefault, opened), opened called
  each time the part unfolds; PageBuilt() runs once the page is built. Forge MCP's window is such a page.
- Decouple Plugins (Tools > Forge Toolkit > Decouple Plugins, and a button on the Welcome page): one button copies
  the toolkit's features (welcome, layout, support) into any plugin of the project, under its namespace, so it ships
  without the toolkit; the copies are kept up to date the same way. Each decoupled plugin carries
  Editor/ForgeEmbedded.cs, constants (toolkit version, features, a stamp of the master files) by which the toolkit
  recognises a plugin added to a project and says whether its copies are this toolkit's. The copier is C#
  (Decouple); Tools~/embed_features.py writes the same bytes for CI, and PackagePublisher no longer needs Python.
- Sandboxes: test one package at one version (git tag, working tree or built .unitypackage) in a fresh project of
  its own, headless compile and EditMode tests, one by one; Tools > Forge Toolkit > Sandboxes, or
  Sandbox.RunFromCommandLine.
- The toolkit is named Forge Toolkit where users see it (its pages, Tools > Forge Toolkit, the Optionals row); its
  identifiers stay (io.glitchr.toolkit, namespace GlitchArt.Studio).
- Report a Problem can be copied into a plugin (embed_features "support"): a plugin then has its Support button
  without the toolkit. A Welcome page opens the window of its own namespace first; the window's menu is in the
  toolkit's Welcome file, so a copy adds none.
- Glitch Art MCP is named Forge MCP (its menu is Window > Forge MCP): the toolkit's pages, tools and messages say
  so; the older menu paths are still tried.
- Plugin layouts: PluginLayout applies and saves a plugin's .wlt editor layout (waits for TextMesh Pro's importer);
  the Studio layout uses it.
- Embedded features: Tools~/embed_features.py copies welcome, layout (and, on request, support) into a plugin under
  its namespace at build time, from a "glitchr" section of its package.json; PackagePublisher refuses to publish
  stale copies. Supersedes copy_welcome.py.
- Report a Problem takes a folder as a file to attach (a plugin's source can be one): it goes into the zip whole.
- Report a Problem is a checklist addressed to support@glitchr.io (never a person's address): the files the plugin
  says it needs, asked for one by one or attached without asking when the plugin knows them (SupportFiles,
  "Label|extensions|why|path"); expected and what happened; the versions and the end of the Editor log, always;
  one consent tick. The toolkit knows no file format: each plugin says its own.
- A Welcome page's Links go to the package's own README.md, CHANGELOG.md and LICENSE.md when it gives no address;
  a link with neither is not shown (no greyed buttons).
- Report a Problem (Tools > Glitch Art Studio > Report a Problem, Editor/Support/SupportWindow.cs), generalised from
  Flash Weaver's: for any Glitch Art plugin, a zip on the desktop (versions, expected and actual, the files added,
  the end of the Editor log) and a mail to the plugin's author already written. Every Welcome page has a Support
  button in Links where the toolkit is installed (found by convention: the plugins' copies need no toolkit).
- The Welcome contract offers the Glitch Art Toolkit and Glitch Art MCP while they are missing: in Optionals (the section named
  Glitch Art plugins before), a row each ("not installed") with an Install button that adds the package on the user's
  click (the toolkit from WelcomeWindow.ToolkitGitUrl, Glitch Art MCP by McpLink.Get). Every plugin's copy of the
  contract has it (copy_welcome.py).
- Glitch Art MCP knows Fast Play: the tool fast_play (Editor/MCP, there where both the toolkit and the MCP package
  are installed) starts the game with no reload of scripts or scene, so no disconnect. Only Fast Play is the
  toolkit's: the generic play buttons (play, pause, step, stop, play status) are the MCP package's own.
- capture_editor_window and editor_status (with its heartbeat file, at the same path) moved into the MCP package,
  which hosts the generic tools; the toolkit keeps fast_play and runtime_compilation (it ships the Roslyn that needs).

- The Welcome and Tutorial contract is copied into each plugin, so a plugin ships without the toolkit (the Asset
  Store installs no dependency of one asset on another): Branding/Placeholders/copy_welcome.py (in the Glitch Art
  Studio project) writes the Editor/Welcome folder (WelcomeWindow, TutorialWindow, McpLink, WelcomeSettings) into a
  package under its own namespace, headed "generated: do not edit"; --check says whether a copy is the master's. The
  folder is self-contained for it: WelcomeSettings reads the buttons' narrowest width from the project's settings file
  (the toolkit's Project Settings page still edits it), and the plugin list finds a plugin's pages by convention (a
  window under a class named WelcomeWindow or TutorialWindow that tells its PackageId), not by the toolkit's classes.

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
