#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.EditorTools;
using UnityEngine;
using UnityEngine.UIElements;

namespace GlitchArt.Studio
{
    /// <summary>Which camera the Scene view has.</summary>
    public enum SceneCameraMode
    {
        /// <summary>Unity's own, untouched.</summary>
        Default,
        /// <summary>For maps and levels: a drag slides the view, Option + drag turns it.</summary>
        Scene,
        /// <summary>For an object looked at from all sides: a drag turns the view, Option + drag slides it.</summary>
        Orbital,
    }

    /// <summary>A view the Camera toolbar sets: 2D on or off, straight down, isometric, 3D, or the scene framed.</summary>
    public enum SceneViewAction { Toggle2D, Top, Isometric, Perspective, Frame }

    /// <summary>
    /// The Scene view's camera, in two forms that mirror each other. Scene: a left drag slides the view and Option + drag
    /// turns it. Orbital: a left drag turns the view and Option + drag slides it. In both:
    /// <list type="bullet">
    /// <item>the wheel zooms toward the pointer, what is under it staying under it: toward the surface the pointer is
    /// on, else (over nothing) to the selected object's distance, else to the pivot's; it slows as it nears it, and
    /// once as near as a twentieth of that object's size (a fiftieth of the scene's over nothing) it goes on ahead at
    /// that pace, through it to what is beyond, so anything seen can be reached;</item>
    /// <item>the Orbital camera turns round the selected object's centre, all the way round; with nothing selected it is
    /// the Scene camera (a drag slides); the Scene camera's Option + drag turns round the point of contact under the
    /// pointer when the drag began (the wall faced), so a view close to a wall turns gently;</item>
    /// <item>a double click zooms in on the selection, its angle kept; Shift + double click backs out to the parent;
    /// Option + Shift + double click sets the angle back (straight down, or isometric in perspective), its zoom kept;</item>
    /// <item>a slide keeps under the pointer what is at the selected object's distance, else what the pointer is on;</item>
    /// <item>a click selects the topmost object of what is clicked (also after a click on nothing); with something
    /// selected, the child under the pointer is outlined and tinted in the Hierarchy, and a click goes one level down
    /// toward it, never into what the Hierarchy does not list; Shift + click goes back up to the parent; Shift + drag
    /// is Unity's selection rectangle.</item>
    /// </list>
    /// A drag that begins on the selected object's tool handle is the tool's, a custom editor tool (a brush, ProBuilder)
    /// keeps the mouse, and the right and middle buttons stay Unity's. Chosen per project in the Scene view's Camera
    /// toolbar or the toolkit's Welcome page; a project may ship its own in ProjectSettings/GlitchArtToolkit.json
    /// ({"sceneCamera": "Default"}).
    /// Packages join in: <see cref="OrbitRound"/>, <see cref="ContactWith"/>, <see cref="YieldWhen"/>,
    /// <see cref="LeaveClicksWhen"/>.
    /// </summary>
    [InitializeOnLoad]
    public static class SceneCamera
    {
        const string ModeKey = "GlitchArt.SceneCamera.Mode";
        const float DegreesPerPoint = 0.25f, DragSlop = 5f, ZoomPerLine = 0.045f, PoleLimit = 0.995f;
        static readonly int ControlHash = "GlitchArt.SceneCamera".GetHashCode();

        static readonly List<Func<bool>> yields = new(), clickOwners = new();
        static readonly List<Func<Vector3?>> orbitCentres = new();
        static readonly List<Func<Ray, Vector3?>> contacts = new();
        static readonly List<Func<Transform, Frame?>> framers = new();
        static readonly List<Func<Transform, Transform>> parents = new();
        static readonly List<Func<Transform, bool>> outliners = new();
        static readonly List<Func<SceneView, Vector2, bool>> nothingClicks = new();
        static Transform flatOn;

        static SceneCameraMode? cachedMode;
        static bool pending, pendingShift, turning, turningFree, handlePressed, clickOnRelease;
        static Vector3? turningAxis;
        // The Scene camera stays over the scene: the height its eye does not go under (the lowest thing drawn).
        static bool floorOn;
        static float floorHeight, floorCached, extentCached;
        static double floorReadAt = -10.0;
        static Vector2 pressedAt;
        static int heldControl;
        static Vector3 gestureCentre;
        static float gestureDepth;
        static Transform hover;
        static Vector2 lastHoverAt;
        static double nextHover;

        /// <summary>How many drags and wheel steps the camera has taken: for checking from outside.</summary>
        public static int GesturesTaken { get; private set; }

        static SceneCamera()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            SceneView.beforeSceneGui -= OnGui;
            SceneView.beforeSceneGui += OnGui;
            SceneView.duringSceneGui -= Notice;
            SceneView.duringSceneGui += Notice;
            Selection.selectionChanged -= RememberSelection;
            Selection.selectionChanged += RememberSelection;
            // The hint line follows the modifier keys as they are pressed.
            EditorApplication.modifierKeysChanged -= RepaintViews;
            EditorApplication.modifierKeysChanged += RepaintViews;
#if UNITY_6000_5_OR_NEWER
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += (id, rect) => Row(EditorUtility.EntityIdToObject(id), rect);
#elif UNITY_6000_3_OR_NEWER
            EditorApplication.hierarchyWindowItemOnGUI += (id, rect) => Row(EditorUtility.EntityIdToObject(id), rect);
#else
            EditorApplication.hierarchyWindowItemOnGUI += (id, rect) => Row(EditorUtility.InstanceIDToObject(id), rect);
#endif
        }

        // ---- Settings ---------------------------------------------------------------------------------------------

        /// <summary>This project's Scene camera: what was chosen here, else what the project ships, else Scene.</summary>
        public static SceneCameraMode Mode
        {
            get
            {
                if (cachedMode is { } m) return m;
                string chosen = EditorUserSettings.GetConfigValue(ModeKey);
                if (!Enum.TryParse(chosen, out SceneCameraMode mode)) mode = ProjectDefault();
                cachedMode = mode;
                return mode;
            }
            set
            {
                cachedMode = value;
                EditorUserSettings.SetConfigValue(ModeKey, value.ToString());
                Hover(null);
                SceneView.RepaintAll();
            }
        }

        [Serializable] class ProjectFile { public string sceneCamera; }

        static SceneCameraMode ProjectDefault()
        {
            try
            {
                const string path = "ProjectSettings/GlitchArtToolkit.json";
                if (File.Exists(path) && Enum.TryParse(JsonUtility.FromJson<ProjectFile>(File.ReadAllText(path))?.sceneCamera, true, out SceneCameraMode mode)) return mode;
            }
            catch (Exception) { /* an unreadable file is no default */ }
            return SceneCameraMode.Scene;
        }

        // ---- What packages add ------------------------------------------------------------------------------------

        /// <summary>While this is true the camera is Unity's (a brush is painting, say).</summary>
        public static void YieldWhen(Func<bool> busy) { if (busy != null) yields.Add(busy); }

        /// <summary>While this gives a point the view orbits round it, whatever the mode (a globe's centre, say).</summary>
        public static void OrbitRound(Func<Vector3?> centre) { if (centre != null) orbitCentres.Add(centre); }

        /// <summary>Where a ray meets something the scene's meshes do not show (a map's ground, say); null when it misses.</summary>
        public static void ContactWith(Func<Ray, Vector3?> contact) { if (contact != null) contacts.Add(contact); }

        /// <summary>While this is true a plain click is left alone (the package picks with it: a map's cell, say).</summary>
        public static void LeaveClicksWhen(Func<bool> owned) { if (owned != null) clickOwners.Add(owned); }

        /// <summary>What a double click frames: the middle of an object, the way its face looks (the view looks the other
        /// way, straight at it) and how wide it is.</summary>
        public struct Frame
        {
            public Vector3 centre, normal;
            public float size;
            public Frame(Vector3 centre, Vector3 normal, float size) { this.centre = centre; this.normal = normal; this.size = size; }
        }

        /// <summary>
        /// How a package's object is framed by a double click (a map's cell on a globe: its middle, the globe's up there,
        /// a cell wide); null leaves it to the next, and in the end to the object's own box and up.
        /// </summary>
        public static void FrameWith(Func<Transform, Frame?> framer) { if (framer != null) framers.Add(framer); }

        /// <summary>A click on nothing (no object under the pointer) given to a package first (a map's empty cell): true when it took it.</summary>
        public static void ClickNothingWith(Func<SceneView, Vector2, bool> click) { if (click != null) nothingClicks.Add(click); }

        /// <summary>While this is true for an object, the child under the pointer is not outlined here: the package outlines it itself (a map's cell).</summary>
        public static void OutlineLeftWhen(Func<Transform, bool> outlined) { if (outlined != null) outliners.Add(outlined); }

        static bool OutlinedElsewhere(Transform t)
        {
            foreach (var f in outliners)
            {
                try { if (f(t)) return true; }
                catch (Exception) { }
            }
            return false;
        }

        /// <summary>What Shift + click goes back to from a package's object (a map's picked cell: its map); null: the parent.</summary>
        public static void UpWith(Func<Transform, Transform> parent) { if (parent != null) parents.Add(parent); }

        /// <summary>The object a double click laid flat in front of the view: while it stays selected, drags slide.</summary>
        public static Transform FlatOn => flatOn;

        static bool Any(List<Func<bool>> list)
        {
            foreach (var f in list)
            {
                try { if (f()) return true; }
                catch (Exception) { /* a package's failure must not take the camera down */ }
            }
            return false;
        }

        static Vector3? OrbitCentre()
        {
            foreach (var f in orbitCentres)
            {
                try { if (f() is { } c) return c; }
                catch (Exception) { }
            }
            return null;
        }

        // ---- The rules, as plain functions ------------------------------------------------------------------------

        /// <summary>Whether a left drag turns the view (else it slides it): Orbital turns, Scene slides, Option swaps them.</summary>
        public static bool Turns(SceneCameraMode mode, bool option) => (mode == SceneCameraMode.Orbital) != option;

        /// <summary>The largest size a zoom takes a view to: beyond it nothing of a scene is left to see.</summary>
        public const float LargestSize = 1e6f;

        /// <summary>
        /// A view zoomed by a factor (below 1 comes closer) toward a point, which stays where it is on screen: the
        /// view's pivot and size are scaled about the point.
        /// </summary>
        public static void ZoomAbout(Vector3 pivot, float size, Vector3 point, float factor, out Vector3 newPivot, out float newSize)
        {
            newSize = Mathf.Clamp(size * factor, 1e-4f, Mathf.Max(size, LargestSize));
            factor = newSize / Mathf.Max(1e-6f, size);
            newPivot = point + (pivot - point) * factor;
            // (A point far behind what is seen, a sky's box say, would throw the view away from the scene with every
            // step out: the pivot goes no further in one step than twice the size it comes to.)
            var moved = newPivot - pivot; float most = 2f * newSize;
            if (factor > 1f && moved.sqrMagnitude > most * most) newPivot = pivot + moved.normalized * most;
        }

        /// <summary>
        /// A view turned round a centre by a drag of so many points: the whole view goes round it as one piece, so the
        /// centre stays where it is on screen and as far from the eye. It never tips over the pole; turned
        /// <paramref name="free"/> (a globe, which has no up), it turns round the view's own axes, any way, past any pole.
        /// Given an <paramref name="axis"/> (a flat thing's normal), a sideways drag turns round it instead of the
        /// world's up, as a plate on a turntable, and the pole is that axis's.
        /// </summary>
        public static void TurnRound(Vector3 pivot, Quaternion rotation, Vector2 delta, Vector3 centre, out Vector3 newPivot, out Quaternion newRotation, bool free = false, Vector3? axis = null)
        {
            var up = axis is { } given && given.sqrMagnitude > 1e-8f ? given.normalized : Vector3.up;
            var yaw = Quaternion.AngleAxis(delta.x * DegreesPerPoint, free ? rotation * Vector3.up : up);
            var turn = yaw * Quaternion.AngleAxis(delta.y * DegreesPerPoint, rotation * Vector3.right);
            // Stopped short of the pole: a tilt that would take the view further toward it is dropped; one away from it
            // is kept, so a view already at the pole (laid flat on a face, say) can come back down.
            float was = Mathf.Abs(Vector3.Dot(rotation * Vector3.forward, up)), next = Mathf.Abs(Vector3.Dot(turn * rotation * Vector3.forward, up));
            if (!free && next > PoleLimit && next > was) turn = yaw;
            newPivot = centre + turn * (pivot - centre);
            newRotation = turn * rotation;
        }

        /// <summary>
        /// How near a wheel's zoom comes to what it closes in on before it goes on past it: a share of that object's size,
        /// over nothing of the scene's; never under a smaller share of the scene's, so that through a stack of small
        /// pieces it does not crawl.
        /// </summary>
        public const float NearestShare = 0.05f, NearestShareOfScene = 0.02f, LeastShareOfScene = 0.002f;

        /// <summary>
        /// A step of the wheel's zoom in perspective (a factor below 1 comes closer; <paramref name="distance"/> is the
        /// eye's from the pivot, as the view's size makes it): the eye goes along its line to the point, which stays
        /// under the pointer, closing the share 1 - factor of the way; within <paramref name="nearest"/> of the point it
        /// goes on at the pace it had there, so a wheel held on goes through what it was closing in on to what is
        /// beyond (closing a share of the way, the view only ever neared the point, by less and less: it stopped short
        /// of it and nothing further could be reached). The pivot is then put ahead of the eye at the point's depth
        /// (never nearer than <paramref name="nearest"/>), the size with it: the picture is the same, and the size
        /// does not dwindle pass after pass to where Unity's view no longer moves. Steps out are
        /// <see cref="ZoomAbout"/>'s.
        /// </summary>
        public static void ZoomThrough(Vector3 pivot, float size, Quaternion rotation, float distance, Vector3 point, float factor, float nearest, out Vector3 newPivot, out float newSize)
        {
            var forward = rotation * Vector3.forward;
            var eye = pivot - forward * distance;
            var toPoint = point - eye;
            float depth = toPoint.magnitude;
            if (factor >= 1f || depth < 1e-6f || size <= 0f || distance <= 0f)
            {
                ZoomAbout(pivot, size, point, factor, out newPivot, out newSize);
                return;
            }
            nearest = Mathf.Max(nearest, 1e-4f);
            float move = depth * factor >= nearest ? depth * (1f - factor) : nearest * (1f - factor);
            var newEye = eye + toPoint / depth * move;
            float ahead = Mathf.Max(Vector3.Dot(point - newEye, forward), nearest);
            newSize = Mathf.Clamp(ahead * size / distance, 1e-4f, LargestSize);
            newPivot = newEye + forward * (newSize * distance / size);
        }

        /// <summary>
        /// A view's pivot after a move, lifted so its eye is not under a floor: the Scene camera stays over the scene
        /// (the Default and the Orbital cameras go where they like). An eye already under it is not pushed up, only
        /// kept from going lower.
        /// </summary>
        public static Vector3 KeptOver(Vector3 pivot, Vector3 eyeBefore, Vector3 eyeAfter, float floor)
        {
            float lift = Mathf.Min(floor, eyeBefore.y) - eyeAfter.y;
            return lift > 0f ? pivot + Vector3.up * lift : pivot;
        }

        // The scene's floor: the lowest point of what is drawn in the open scenes (read at most once a second); the
        // grid's plane (height 0) when no renderer draws anything (a board drawn by hand).
        static bool Floor(out float height)
        {
            ReadScene();
            height = floorCached;
            return true;
        }

        // How big the open scenes are: the diagonal of the box round what is drawn, flat things (grids, floors) left
        // out (read with the floor); 1 when nothing is drawn.
        static float SceneExtent()
        {
            ReadScene();
            return extentCached;
        }

        static void ReadScene()
        {
            if (EditorApplication.timeSinceStartup - floorReadAt <= 1.0) return;
            floorReadAt = EditorApplication.timeSinceStartup;
            floorCached = float.PositiveInfinity;
            var box = new Bounds();
            bool any = false;
            // Through the loaded scenes' objects: FindObjectsByType leaves out what a package draws with objects it does
            // not save (HideFlags.DontSave: a detector's generated meshes), and found nothing in such a scene.
            for (int s = 0; s < UnityEngine.SceneManagement.SceneManager.sceneCount; s++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(s);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var r in root.GetComponentsInChildren<Renderer>())
                    {
                        if (!r.enabled || r.forceRenderingOff) continue;
                        var b = r.bounds;
                        floorCached = Mathf.Min(floorCached, b.min.y);
                        // (A flat thing, a grid or a floor laid under the scene, is no measure of how big the scene is.)
                        if (Mathf.Min(b.size.x, Mathf.Min(b.size.y, b.size.z)) < 0.01f * Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z))) continue;
                        if (!any) { box = b; any = true; } else box.Encapsulate(b);
                    }
            }
            if (float.IsInfinity(floorCached)) floorCached = 0f;
            extentCached = any && box.size.magnitude > 1e-4f ? box.size.magnitude : 1f;
        }

        // Whether this view's camera is held over the scene now: the Scene camera in 3D (not round a package's centre,
        // a globe, which has no under).
        static bool HeldOver(SceneView view, SceneCameraMode effective, out float floor)
        {
            floor = 0f;
            return Mode == SceneCameraMode.Scene && effective == SceneCameraMode.Scene && !view.in2DMode && Floor(out floor);
        }

        static Vector3 Eye(Vector3 pivot, Quaternion rotation, float distance) => pivot - rotation * Vector3.forward * distance;

        /// <summary>
        /// Whether a box is flat (a sheet, a board, a map: its thinnest side under half of the next), and then the
        /// way its face looks, on the side the view is on: the axis the Orbital camera turns it round.
        /// </summary>
        /// <summary>
        /// The axis a flat thing is turned round by a sideways drag, from its normal: the normal when it lies (a board,
        /// a map on the ground: a plate on a turntable), the world's up when it stands (a cloth hanging, a wall, a
        /// side view's map): round its own normal a standing sheet faced by the view only rolled in the picture.
        /// It lies when its normal is within 45 degrees of the world's up or down.
        /// </summary>
        public static Vector3 TurntableAxis(Vector3 normal)
        {
            normal = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
            return Mathf.Abs(normal.y) >= 0.70710678f ? normal : Vector3.up;
        }

        public static bool FlatNormal(Bounds box, Quaternion view, out Vector3 normal)
        {
            normal = Vector3.up;
            var s = box.size;
            int thin = s.x <= s.y && s.x <= s.z ? 0 : s.y <= s.z ? 1 : 2;
            float next = thin == 0 ? Mathf.Min(s.y, s.z) : thin == 1 ? Mathf.Min(s.x, s.z) : Mathf.Min(s.x, s.y);
            if (next <= 1e-6f || s[thin] >= next * 0.5f) return false;
            normal = thin == 0 ? Vector3.right : thin == 1 ? Vector3.up : Vector3.forward;
            // Toward the eye; seen edge on (neither side), toward the top of the picture.
            float side = -Vector3.Dot(normal, view * Vector3.forward);
            if (Mathf.Abs(side) < 0.05f) side = Vector3.Dot(normal, view * Vector3.up);
            if (side < 0f) normal = -normal;
            return true;
        }

        /// <summary>
        /// What a click selects: the topmost object of what was clicked; and when something is already selected, the
        /// object one level below where the selection and the clicked object part ways (a child of the selection, or
        /// the neighbouring branch). Clicking the selection's own parent selects that parent.
        /// </summary>
        public static Transform Deeper(Transform selected, Transform clicked)
        {
            clicked = Listed(clicked);
            if (clicked == null) return null;
            if (selected == null || selected.root != clicked.root) return clicked.root;
            if (clicked == selected) return selected;
            // The lowest object holding both.
            var shared = selected;
            while (shared != null && !clicked.IsChildOf(shared)) shared = shared.parent;
            if (shared == null) return clicked.root;
            if (shared == clicked) return clicked;
            var t = clicked;
            while (t.parent != shared) t = t.parent;
            return t;
        }

        /// <summary>
        /// The object a click on something stands for: itself, or the deepest object above it that the Hierarchy lists.
        /// What a package keeps out of the Hierarchy under an object it lists (HideFlags.HideInHierarchy: the meshes a
        /// detector is drawn with) is never selected, nor gone down into: a click selected them, unseen in the Hierarchy.
        /// </summary>
        public static Transform Listed(Transform clicked)
        {
            var listed = clicked;
            for (var t = clicked; t != null; t = t.parent)
                if ((t.gameObject.hideFlags & HideFlags.HideInHierarchy) != 0) listed = t.parent;
            // (An object kept out of the Hierarchy whole, to its top, is still itself.)
            return listed != null ? listed : clicked;
        }

        /// <summary>
        /// What a click selects in an object the selection has left (a click went astray, on something else): not its
        /// top again, with the whole way down to do over, but the level that was left - the object that was selected
        /// there when the click is on it or in it, else its like beside it (the tile clicked, when a tile was selected).
        /// </summary>
        public static Transform Back(Transform remembered, Transform clicked)
        {
            clicked = Listed(clicked);
            remembered = Listed(remembered);
            if (clicked == null) return null;
            if (remembered == null || remembered.root != clicked.root) return clicked.root;
            return clicked.IsChildOf(remembered) ? remembered : Deeper(remembered, clicked);
        }

        /// <summary>How far down the selected object is: 0 for a top object, 1 for its children; -1 with nothing selected.</summary>
        public static int Level(Transform selected)
        {
            if (selected == null) return -1;
            int level = 0;
            for (var t = selected.parent; t != null; t = t.parent) level++;
            return level;
        }

        /// <summary>Selects the selection's parent (a package's answer first: a map's picked cell goes back to its map): Shift + click, in one move.</summary>
        public static void SelectParent()
        {
            var selected = Selection.activeTransform;
            if (selected == null) return;
            var up = Up(selected);
            if (up != null) Selection.activeGameObject = up.gameObject;
        }

        /// <summary>Selects the top object the selection is in, whatever its level.</summary>
        public static void SelectTop()
        {
            var selected = Selection.activeTransform;
            if (selected != null) Selection.activeGameObject = selected.root.gameObject;
        }

        // The last object selected under each top object: where a click comes back to.
        static readonly Dictionary<Transform, Transform> lastSelected = new();

        static void RememberSelection()
        {
            var selected = Selection.activeTransform;
            if (selected != null && selected.gameObject.scene.IsValid()) lastSelected[selected.root] = selected;
        }

        /// <summary>What Shift + click selects: the selection's parent, a level back up (the top object stays).</summary>
        public static Transform Shallower(Transform selected) => selected != null && selected.parent != null ? selected.parent : selected;

        // What Shift + click goes back to: a package's answer first (a map's picked cell: its map), else the parent.
        static Transform Up(Transform selected)
        {
            foreach (var f in parents)
            {
                try { if (f(selected) is { } p && p != null) return p; }
                catch (Exception) { }
            }
            return Shallower(selected);
        }

        /// <summary>
        /// The box round what an object and its children draw: only renderers that are on and shown (a package may
        /// keep hidden ones, a flat map drawn bent elsewhere, say). False when it draws nothing.
        /// </summary>
        public static bool DrawnBounds(Transform t, out Bounds box)
        {
            box = default;
            bool any = false;
            if (t == null) return false;
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy) continue;
                if (!any) { box = r.bounds; any = true; } else box.Encapsulate(r.bounds);
            }
            return any;
        }

        // ---- The camera -------------------------------------------------------------------------------------------

        // (A package's yield, a brush's stroke say, is about drags: the wheel still zooms toward the pointer, so
        // <paramref name="wheel"/> leaves the yields out.)
        static bool Active(SceneView view, bool wheel = false)
        {
            if (Mode == SceneCameraMode.Default || view == null || view.camera == null) return false;
            // Someone else holds the mouse, a tool of its own is at work, or Unity flies (right button held).
            if (GUIUtility.hotControl != 0 && GUIUtility.hotControl != heldControl) return false;
            if (Tools.viewTool == ViewTool.FPS) return false;
            if (ToolManager.activeContextType != typeof(GameObjectToolContext)) return false;
            var tool = ToolManager.activeToolType;
            if (tool != null && tool.Assembly != typeof(UnityEditor.Editor).Assembly) return false;
            return wheel || !Any(yields);
        }

        static SceneCameraMode Effective(out Vector3? centre)
        {
            var selected = Selection.activeTransform;
            // Laid flat by a double click: a drag slides over it while it stays selected.
            if (flatOn != null && selected == flatOn) { centre = null; return SceneCameraMode.Scene; }
            flatOn = null;
            centre = OrbitCentre();
            return Effective(Mode, centre != null, selected != null);
        }

        /// <summary>
        /// The camera a drag gets: round a package's centre (a globe) it orbits whatever the mode; the Orbital camera
        /// orbits the selection, and with nothing selected it is the Scene camera (a drag slides).
        /// </summary>
        public static SceneCameraMode Effective(SceneCameraMode mode, bool packageCentre, bool anythingSelected)
        {
            if (packageCentre) return SceneCameraMode.Orbital;
            if (mode == SceneCameraMode.Orbital && !anythingSelected) return SceneCameraMode.Scene;
            return mode;
        }

        /// <summary>
        /// The view's turn that looks straight at a face (along the opposite of its normal), keeping as much of the view's
        /// present up as it can, so the picture turns as little as it may.
        /// </summary>
        public static Quaternion FlatRotation(Vector3 normal, Quaternion current)
        {
            var forward = -normal.normalized;
            var up = Vector3.ProjectOnPlane(current * Vector3.up, forward);
            if (up.sqrMagnitude < 1e-6f) up = Vector3.ProjectOnPlane(current * Vector3.forward, forward);
            return Quaternion.LookRotation(forward, up.normalized);
        }

        static Frame FrameOf(Transform t)
        {
            foreach (var f in framers)
            {
                try { if (f(t) is { } frame) return frame; }
                catch (Exception) { }
            }
            if (!DrawnBounds(t, out var box)) return new Frame(t.position, t.up, 2f);
            return new Frame(box.center, t.up, Mathf.Max(box.size.x, box.size.y, box.size.z));
        }

        static readonly List<Func<SceneView, Vector2, Frame?>> pointerFramers = new();

        /// <summary>
        /// What a double click flies to under the pointer, from a package (a map's cell, painted or not, at its top);
        /// null leaves it to the next, and in the end to the object under the pointer or the surface there.
        /// </summary>
        public static void FocusAtWith(Func<SceneView, Vector2, Frame?> framer) { if (framer != null) pointerFramers.Add(framer); }

        /// <summary>
        /// Flies a Scene view to what is under a point of it, its angle kept: a package's answer (a map's cell), else
        /// the object there (its middle, zoomed to it), else the surface there (zoomed in by half). A plain double
        /// click. False when the pointer is over nothing.
        /// </summary>
        public static bool FocusAt(SceneView view, Vector2 gui)
        {
            if (view == null) return false;
            Frame? frame = null;
            foreach (var f in pointerFramers)
            {
                try { if (f(view, gui) is { } found) { frame = found; break; } }
                catch (Exception) { }
            }
            if (frame == null)
            {
                var picked = Pick(view, gui);
                if (picked != null && DrawnBounds(picked.transform, out var box))
                    frame = new Frame(box.center, Vector3.up, Mathf.Max(box.size.x, box.size.y, box.size.z));
                else if (Contact(view, gui, out var hit)) frame = new Frame(hit, Vector3.up, view.size * 0.5f / 0.75f);   // half the view's size
            }
            if (frame is not { } to) return false;
            view.LookAt(to.centre, view.rotation, Mathf.Max(1e-3f, to.size * 0.75f));
            flatOn = null;
            GesturesTaken++;
            return true;
        }

        /// <summary>
        /// Zooms a Scene view in on an object, its angle kept: the object's middle in the middle of the view, filling
        /// about two thirds of it. A plain double click (Shift + double click backs out, Option + Shift + double click
        /// sets the angle back).
        /// </summary>
        public static void FocusOn(SceneView view, Transform t)
        {
            if (view == null || t == null) return;
            var frame = FrameOf(t);
            view.LookAt(frame.centre, view.rotation, Mathf.Max(1e-3f, frame.size * 0.75f));
            flatOn = null;
            GesturesTaken++;
        }

        /// <summary>
        /// Lays an object flat in front of a Scene view: looks straight at its face, its middle in the middle of the
        /// view, zoomed so it fills about two thirds of it; until something else is selected a drag slides over it.
        /// </summary>
        public static void LayFlat(SceneView view, Transform t)
        {
            if (view == null || t == null) return;
            var frame = FrameOf(t);
            view.LookAt(frame.centre, FlatRotation(frame.normal, view.rotation), Mathf.Max(1e-3f, frame.size * 0.75f));
            flatOn = t;
            GesturesTaken++;
        }

        // The ray under a point of the view, from the view's own numbers (its camera moves only when it next draws):
        // worked out from the angle of view and the window's shape, not asked of the camera, which refuses with an
        // error ("Screen position out of view frustum") when its planes are very far apart, as in a view zoomed out
        // over tens of thousands of kilometres.
        static Ray RayAt(SceneView view, Vector2 gui)
        {
            var cam = view.camera;
            float scale = EditorGUIUtility.pixelsPerPoint, w = Mathf.Max(1f, cam.pixelWidth), h = Mathf.Max(1f, cam.pixelHeight);
            float x = gui.x * scale / w * 2f - 1f, y = 1f - gui.y * scale / h * 2f, aspect = w / h;
            var eye = view.pivot - view.rotation * Vector3.forward * view.cameraDistance;
            if (cam.orthographic)
            {
                float half = cam.orthographicSize;
                return new Ray(eye + view.rotation * new Vector3(x * half * aspect, y * half, 0f), view.rotation * Vector3.forward);
            }
            float t = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            return new Ray(eye, view.rotation * new Vector3(x * t * aspect, y * t, 1f).normalized);
        }

        static MethodInfo intersectRayMesh;

        /// <summary>Where the ray under a point of the view meets the scene; false over nothing.</summary>
        public static bool Contact(SceneView view, Vector2 gui, out Vector3 point) => Contact(view, gui, out point, out _);

        /// <summary>The same, also saying the object met (null where a package's contact met it).</summary>
        public static bool Contact(SceneView view, Vector2 gui, out Vector3 point, out GameObject met)
        {
            var ray = RayAt(view, gui);
            met = null;
            foreach (var f in contacts)
            {
                try { if (f(ray) is { } p) { point = p; return true; } }
                catch (Exception) { }
            }
            point = default;
            var go = Pick(view, gui);
            met = go;
            if (go == null) return false;
            // The object's own mesh gives the exact place; otherwise the box round what it draws.
            intersectRayMesh ??= typeof(HandleUtility).GetMethod("IntersectRayMesh", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            float best = float.MaxValue;
            if (intersectRayMesh != null)
                foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
                {
                    if (filter.sharedMesh == null) continue;
                    var args = new object[] { ray, filter.sharedMesh, filter.transform.localToWorldMatrix, null };
                    try
                    {
                        if ((bool)intersectRayMesh.Invoke(null, args) && args[3] is RaycastHit hit && hit.distance < best) { best = hit.distance; point = hit.point; }
                    }
                    catch (Exception) { break; }
                }
            if (best < float.MaxValue) return true;
            foreach (var renderer in go.GetComponentsInChildren<Renderer>())
                if (renderer.enabled && !renderer.forceRenderingOff && renderer.bounds.IntersectRay(ray, out float d) && d > 0f && d < best) { best = d; point = ray.GetPoint(d); }
            return best < float.MaxValue;
        }

        static GameObject Pick(SceneView view, Vector2 gui)
        {
            var before = Camera.current;
            try
            {
                // Picking draws with the current camera: the view's, whatever was current.
                if (before != view.camera) Handles.SetCamera(view.camera);
                return HandleUtility.PickGameObject(gui, false);
            }
            catch (Exception) { return null; }
            finally { if (before != null && before != view.camera) Handles.SetCamera(before); }
        }

        // The point the pointer's ray reaches at the depth of a place ahead of the view (the pivot's over nothing,
        // the selected object's centre when there is one).
        static Vector3 AtDepthOf(SceneView view, Vector2 gui, Vector3 place)
        {
            var ray = RayAt(view, gui);
            var ahead = view.rotation * Vector3.forward;
            float along = Vector3.Dot(ray.direction, ahead);
            float depth = Vector3.Dot(place - ray.origin, ahead);
            return along > 1e-4f && depth > 0f ? ray.GetPoint(depth / along) : place;
        }

        /// <summary>
        /// The middle of what the selected object draws (its position when it draws nothing), when it is ahead of the
        /// view: what the camera measures its distance to, and what the Orbital camera turns round.
        /// </summary>
        public static bool SelectionCentre(SceneView view, out Vector3 centre)
        {
            centre = default;
            var selected = Selection.activeTransform;
            if (selected == null) return false;
            centre = DrawnBounds(selected, out var box) ? box.center : selected.position;
            var eye = view.pivot - view.rotation * Vector3.forward * view.cameraDistance;
            return Vector3.Dot(centre - eye, view.rotation * Vector3.forward) > 1e-3f;
        }

        // The place a zoom closes in on, and a slide keeps under the pointer: on the pointer's ray, at the selected
        // object's distance when there is one, else where the ray meets the scene, else at the pivot's distance.
        static Vector3 Reference(SceneView view, Vector2 gui, out Vector3 contact)
        {
            bool hit = Contact(view, gui, out contact);
            if (!hit) contact = AtDepthOf(view, gui, view.pivot);
            return SelectionCentre(view, out var centre) ? AtDepthOf(view, gui, centre) : contact;
        }

        // The place the wheel closes in on, under the pointer, and how near it comes before going on past it: the
        // surface the pointer is on (a twentieth of the object's size), else over nothing the selected object's
        // distance (a twentieth of its size), else the pivot's (a fiftieth of the scene's); never under a five
        // hundredth of the scene's. The selection's distance
        // came first: pointed at anything behind the selected object, the view stopped at the selection's depth.
        static Vector3 ZoomPoint(SceneView view, Vector2 gui, out float nearest)
        {
            float extent = SceneExtent(), scene = NearestShareOfScene * extent, least = LeastShareOfScene * extent;
            if (Contact(view, gui, out var contact, out var met))
            {
                nearest = met != null && DrawnBounds(met.transform, out var box) ? Mathf.Max(NearestShare * box.size.magnitude, least) : scene;
                return contact;
            }
            if (SelectionCentre(view, out var centre))
            {
                nearest = DrawnBounds(Selection.activeTransform, out var box) ? Mathf.Max(NearestShare * box.size.magnitude, least) : scene;
                return AtDepthOf(view, gui, centre);
            }
            nearest = scene;
            return AtDepthOf(view, gui, view.pivot);
        }

        /// <summary>
        /// Zooms a Scene view by a factor (below 1 comes closer) toward the pointer: what is under it stays under it.
        /// It closes in on what the pointer is on (over nothing, the selected object's distance), and once near it goes
        /// on past it (<see cref="ZoomThrough"/>).
        /// </summary>
        public static void ZoomAt(SceneView view, Vector2 gui, float factor)
        {
            var point = ZoomPoint(view, gui, out float nearest);
            Vector3 pivot; float size;
            // (In an orthographic view the size is the zoom and the depth shows nothing: a plain zoom about the point.)
            if (view.orthographic) ZoomAbout(view.pivot, view.size, point, factor, out pivot, out size);
            else ZoomThrough(view.pivot, view.size, view.rotation, view.cameraDistance, point, factor, nearest, out pivot, out size);
            if (HeldOver(view, Effective(out _), out float floor))
            {
                // (The eye's distance goes as the view's size.)
                float distance = view.cameraDistance;
                pivot = KeptOver(pivot, Eye(view.pivot, view.rotation, distance), Eye(pivot, view.rotation, distance * size / Mathf.Max(1e-6f, view.size)), floor);
            }
            view.LookAtDirect(pivot, view.rotation, size);
        }

        static void Begin(SceneView view, int id, Vector2 at, bool option)
        {
            var mode = Effective(out var centre);
            turning = Turns(mode, option) && !view.in2DMode && !view.isRotationLocked;
            var reference = Reference(view, at, out var contact);
            // A package's centre first (a globe's). The Orbital camera turns round the selected object; otherwise, and
            // for the Scene camera's Option + drag, the view turns round the place the pointer is on (the wall faced).
            gestureCentre = centre ?? (mode == SceneCameraMode.Orbital && SelectionCentre(view, out var selected) ? selected : contact);
            // A sideways drag turns round the world's up (or a lying board's normal, below), whatever the camera: the
            // picture never rolls and never ends upside down, a tilt stopping short of straight down and straight up.
            // (The Orbital camera turned round the view's own axes: a few drags and the scene hung at an angle, or
            // from the ceiling.) Only a turn round a package's centre (a globe, which has no up) is free.
            turningFree = centre != null;
            // A flat thing selected (a board, a sheet of water, a map) is turned as on a turntable: a sideways drag
            // goes round its normal when it lies and round the world's up when it stands (TurntableAxis), not round
            // the view's own up, which rolled the picture.
            turningAxis = null;
            if (centre == null && mode == SceneCameraMode.Orbital && DrawnBounds(Selection.activeTransform, out var drawn) && FlatNormal(drawn, view.rotation, out var normal))
            {
                turningAxis = TurntableAxis(normal);
            }
            // A view left rolled (by the free turns of before, or by Unity's own camera) is set level as the turn
            // begins, looking the way it looked: from then on it stays level.
            if (turning && !turningFree && (turningAxis == null || turningAxis.Value == Vector3.up))
            {
                var ahead = view.rotation * Vector3.forward;
                if (Mathf.Abs(ahead.y) < PoleLimit)
                {
                    var level = Quaternion.LookRotation(ahead, Vector3.up);
                    if (Quaternion.Angle(level, view.rotation) > 0.1f) view.LookAtDirect(view.pivot, level);
                }
            }
            var eye = view.pivot - view.rotation * Vector3.forward * view.cameraDistance;
            gestureDepth = Mathf.Max(1e-3f, Vector3.Dot(reference - eye, view.rotation * Vector3.forward));
            floorOn = HeldOver(view, mode, out floorHeight);
            pending = false;
            GUIUtility.hotControl = heldControl = id;
            EditorGUIUtility.SetWantsMouseJumping(1);
            Hover(null);
        }

        static void Apply(SceneView view, Vector2 delta)
        {
            if (turning)
            {
                TurnRound(view.pivot, view.rotation, delta, gestureCentre, out var pivot, out var rotation, turningFree, turningAxis);
                // The Scene camera does not turn under the scene: a tilt that would take the eye below it is dropped,
                // the turn sideways kept (it leaves the eye at its height).
                float distance = view.cameraDistance;
                if (floorOn && Eye(pivot, rotation, distance).y < Mathf.Min(floorHeight, Eye(view.pivot, view.rotation, distance).y) - 1e-4f)
                    TurnRound(view.pivot, view.rotation, new Vector2(delta.x, 0f), gestureCentre, out pivot, out rotation, turningFree, turningAxis);
                view.LookAtDirect(pivot, rotation);
            }
            else
            {
                // What was under the pointer stays under it: a point is worth what it spans at that depth.
                var cam = view.camera;
                float points = Mathf.Max(1f, cam.pixelHeight / EditorGUIUtility.pixelsPerPoint);
                float perPoint = cam.orthographic ? 2f * cam.orthographicSize / points : 2f * gestureDepth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / points;
                var r = view.rotation;
                var slid = view.pivot - r * Vector3.right * (delta.x * perPoint) + r * Vector3.up * (delta.y * perPoint);
                if (floorOn) slid = KeptOver(slid, Eye(view.pivot, r, view.cameraDistance), Eye(slid, r, view.cameraDistance), floorHeight);
                view.LookAtDirect(slid, r);
            }
            GesturesTaken++;
        }

        static void OnGui(SceneView view)
        {
            var e = Event.current;
            if (SceneSky.Drag(view, e, Pick)) return;
            if (HintBar(view, e)) return;
            bool holding = heldControl != 0 && GUIUtility.hotControl == heldControl;
            // A press on the tool's handle is the tool's, drag and all; released where it was pressed it is still a
            // click, and selects (the event is left to the handle, which lets go of the mouse itself).
            if (handlePressed && e.button == 0)
            {
                if (e.type == EventType.MouseDrag && (e.mousePosition - pressedAt).magnitude > DragSlop) handlePressed = false;
                else if (e.type == EventType.MouseUp)
                {
                    handlePressed = false;
                    if (!Any(clickOwners))
                    {
                        if (pendingShift) Selection.activeTransform = Up(Selection.activeTransform); else Click(view, e.mousePosition);
                    }
                    return;
                }
            }
            if (e.type == EventType.ScrollWheel && !holding && Active(view, wheel: true))
            {
                if (e.control || e.command) return;
                // A trackpad sends both axes: the larger is the gesture.
                float lines = Mathf.Abs(e.delta.y) >= Mathf.Abs(e.delta.x) ? e.delta.y : e.delta.x;
                ZoomAt(view, e.mousePosition, Mathf.Exp(Mathf.Clamp(lines, -30f, 30f) * ZoomPerLine));
                GesturesTaken++;
                e.Use();
                return;
            }
            if (!holding && !Active(view)) { pending = false; return; }
            int id = GUIUtility.GetControlID(ControlHash, FocusType.Passive);
            // A plain press is left to Unity until it proves a drag (then it is the camera's) or a click (a selection).
            if (pending && e.type == EventType.MouseDrag && e.button == 0 && (e.mousePosition - pressedAt).magnitude > DragSlop)
            {
                // With Shift the drag is Unity's selection rectangle; with the hand tool, which has none (Unity pans faster
                // with Shift), it is the camera's, at its own speed.
                if (pendingShift && Tools.current != Tool.View) { pending = false; return; }
                Begin(view, id, pressedAt, false);
                Apply(view, e.mousePosition - pressedAt);
                e.Use();
                return;
            }
            if (pending && e.type == EventType.MouseUp && e.button == 0)
            {
                pending = false;
                if (Any(clickOwners)) return;
                if (pendingShift) Selection.activeTransform = Up(Selection.activeTransform); else Click(view, e.mousePosition);
                Hover(null);
                GUIUtility.hotControl = 0;
                e.Use();
                return;
            }
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    pending = false;
                    // Control and Command are Unity's (snapping, toggling a selection); so are the other buttons.
                    handlePressed = false;
                    if (e.button != 0 || e.control || e.command) break;
                    // Double clicks: plain, the view zoomed in on what is under the pointer (the first click selected
                    // it), or by a step toward the pointer over nothing, its angle kept; with Shift, a step back out;
                    // with Option + Shift, the view's angle set back, its zoom kept.
                    if (e.clickCount == 2 && !Any(clickOwners))
                    {
                        // On a camera's model: the view goes to see what that camera sees, not nearer to the model.
                        if (SceneCameraView.Through(view)) break;
                        if (e.alt && e.shift) { ResetAngle(view, e.mousePosition); e.Use(); break; }
                        // (With Shift: a step back out, away from the pointer. Plain, over nothing: a step in toward
                        // where the pointer is, so a double click always goes somewhere.)
                        if (e.shift && !e.alt) { ZoomToward(view, e.mousePosition, DoubleClickOut); e.Use(); break; }
                        if (!e.alt) { if (!FocusAt(view, e.mousePosition)) ZoomToward(view, e.mousePosition, DoubleClickIn); e.Use(); break; }
                    }
                    pendingShift = e.shift && !e.alt;
                    if (OnAHandle(view, e.mousePosition)) { handlePressed = !e.alt; pressedAt = e.mousePosition; break; }
                    if (pendingShift) { pending = true; pressedAt = e.mousePosition; }
                    else if (e.alt || Tools.current == Tool.View)
                    {
                        Begin(view, id, e.mousePosition, e.alt);
                        // With the hand tool the press is the camera's at once; let go where it was pressed, it was a click.
                        clickOnRelease = !e.alt;
                        pressedAt = e.mousePosition;
                        e.Use();
                    }
                    else { pending = true; pressedAt = e.mousePosition; }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != id) break;
                    if ((e.mousePosition - pressedAt).magnitude > DragSlop) clickOnRelease = false;
                    Apply(view, e.delta);
                    e.Use();
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl != id) break;
                    GUIUtility.hotControl = 0; heldControl = 0;
                    EditorGUIUtility.SetWantsMouseJumping(0);
                    if (clickOnRelease && (e.mousePosition - pressedAt).magnitude <= DragSlop && !Any(clickOwners)) Click(view, e.mousePosition);
                    clickOnRelease = false;
                    e.Use();
                    break;
            }
        }

        // ---- Selection: from the top object down ------------------------------------------------------------------

        static void Click(SceneView view, Vector2 gui)
        {
            var picked = Pick(view, gui);
            // A click on nothing is a package's when it takes it (a map's empty cell); else it selects nothing, as in
            // Unity's own camera. (It kept the selection, and there was no way left to let go of it. A camera gesture
            // is no click: it has moved further than a click does, and never comes here.) What was selected is
            // remembered: a click back in the object comes back to that level.
            if (picked == null)
            {
                Hover(null);
                foreach (var f in nothingClicks)
                {
                    try { if (f(view, gui)) return; }
                    catch (Exception) { }
                }
                Selection.activeGameObject = null;
                return;
            }
            var selected = Selection.activeTransform;
            var clicked = picked.transform;
            // Back in an object the selection had left for another: at the level it was left at, not at its top. After a
            // click on nothing, which lets go of everything, a click starts at the top again (it came back to the level
            // left, and the whole object could no longer be selected by a click).
            var target = selected != null && selected.root != clicked.root && lastSelected.TryGetValue(clicked.root, out var left) && left != null
                ? Back(left, clicked)
                : Deeper(selected, clicked);
            Selection.activeGameObject = target != null ? target.gameObject : null;
            Hover(null);
            if (target != null && target.childCount > 0) Expand(target.gameObject);
        }

        // Opens the selected object's row in the Hierarchy, so that its children can be seen tinted.
        static void Expand(GameObject go)
        {
            try
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var type = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.SceneHierarchyWindow");
                var window = type?.GetProperty("lastInteractedHierarchyWindow", flags)?.GetValue(null);
                if (window == null) return;
                foreach (var method in type.GetMethods(flags))
                {
                    if (!method.Name.EndsWith("SetExpanded")) continue;
                    var p = method.GetParameters();
                    if (p.Length != 2 || p[1].ParameterType != typeof(bool)) continue;
                    // An instance ID up to 6000.4, an entity ID from 6000.5: whichever this editor's method takes.
                    object id = p[0].ParameterType == typeof(int)
                        ? typeof(UnityEngine.Object).GetMethod("GetInstanceID", flags)?.Invoke(go, null)
                        : typeof(UnityEngine.Object).GetMethod("GetEntityId", flags)?.Invoke(go, null);
                    if (id == null || !p[0].ParameterType.IsInstanceOfType(id)) continue;
                    method.Invoke(window, new[] { id, true });
                    return;
                }
            }
            catch (Exception) { /* the Hierarchy stays as it is */ }
        }

        /// <summary>
        /// Where a drag turns the view round, shown as a dot in a ring: while a turn is under way, its centre; otherwise,
        /// when a drag would orbit (Orbital with something selected, or a package's centre: a globe), the point it
        /// would go round. The Scene camera's Option + drag turns round what the pointer is on: shown while it turns.
        /// </summary>
        public static bool TurningPoint(SceneView view, out Vector3 point)
        {
            point = default;
            if (heldControl != 0 && GUIUtility.hotControl == heldControl)
            {
                point = gestureCentre;
                return turning;
            }
            if (!Active(view)) return false;
            var mode = Effective(out var centre);
            if (mode != SceneCameraMode.Orbital) return false;
            if (centre is { } c) { point = c; return true; }
            return SelectionCentre(view, out point);
        }

        static void RepaintViews() { if (Mode != SceneCameraMode.Default && Hints) SceneView.RepaintAll(); }

        const string HintsKey = "GlitchArt.SceneCamera.Hints";

        /// <summary>Whether the Scene view shows a line saying what the mouse does (the Shortcuts switch in the Cameras overlay).</summary>
        public static bool Hints
        {
            get => EditorPrefs.GetBool(HintsKey, true);
            set { EditorPrefs.SetBool(HintsKey, value); SceneView.RepaintAll(); }
        }

        /// <summary>One hint: the keys and mouse gestures to press (each drawn as a key cap) and what they do.</summary>
        public readonly struct Hint
        {
            public readonly string[] keys;
            public readonly string action;
            public Hint(string action, params string[] keys) { this.action = action; this.keys = keys; }
        }

        /// <summary>
        /// The hints for the camera in use and the keys held, as Blender's status bar shows them: what a drag, a click
        /// and a double click do now, and, while Shift or Option is held, what they add. None for Unity's own camera.
        /// </summary>
        public static Hint[] HintsFor(SceneCameraMode mode, bool somethingSelected, bool shift, bool option)
        {
            if (mode == SceneCameraMode.Default) return Array.Empty<Hint>();
            bool turns = Turns(Effective(mode, false, somethingSelected), false);
            if (option && shift) return new[] { new Hint("angle back: isometric, then top", "⌥", "⇧", "double click") };
            if (option) return new[] { new Hint(turns ? "slide" : "turn", "⌥", "drag"), new Hint("angle back", "⌥", "⇧", "double click") };
            if (shift) return new[] { new Hint("parent", "⇧", "click"), new Hint("zoom out", "⇧", "double click"), new Hint("select a box", "⇧", "drag") };
            return new[]
            {
                new Hint(turns ? "turn" : "slide", "drag"), new Hint("select", "click"),
                new Hint("go there", "double click"), new Hint("more", "⇧", "⌥"),
            };
        }

        /// <summary>The hints in a line of text ("⇧ click: parent · ..."), for logs and tests.</summary>
        public static string HintFor(SceneCameraMode mode, bool somethingSelected, bool shift, bool option)
        {
            var parts = new List<string>();
            foreach (var h in HintsFor(mode, somethingSelected, shift, option)) parts.Add($"{string.Join(" ", h.keys)}: {h.action}");
            return string.Join(" · ", parts);
        }

        static GUIStyle keyStyle, actionStyle;
        const float HintHeight = 26f, KeyHeight = 18f, KeyGap = 3f, KeyToAction = 6f, HintGap = 16f, HintPad = 10f, MouseWidth = 9f;

        // The editor's own colours (dark or light skin): the overlays' panel behind, Unity's buttons for the keys.
        static Color HintBack => EditorGUIUtility.isProSkin ? new Color(0.16f, 0.16f, 0.16f, 0.92f) : new Color(0.83f, 0.83f, 0.83f, 0.94f);
        static Color ActionText => EditorStyles.label.normal.textColor;

        // A rounded rectangle, filled (or its outline, with a border width).
        static void Rounded(Rect r, Color colour, float radius, float border = 0f) =>
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, colour, border, radius);

        // A mouse gesture is drawn as a mouse (its left button lit), with arrows for a drag and ×2 for a double click.
        static bool Gesture(string key, out string beside)
        {
            beside = key switch { "drag" => "↔", "double click" => "×2", _ => "" };
            return key == "click" || key == "drag" || key == "double click";
        }

        const float BesideGap = 6f;
        static GUIStyle besideStyle;

        static float KeyWidth(string key)
        {
            if (Gesture(key, out var beside))
                return 12f + MouseWidth + (beside.Length > 0 ? BesideGap + BesideStyle.CalcSize(new GUIContent(beside)).x : 0f);
            return Mathf.Max(KeyHeight + 4f, keyStyle.CalcSize(new GUIContent(key)).x);
        }

        // What goes with the mouse (a drag's arrows, a double click's ×2): plain, beside its cap.
        static GUIStyle BesideStyle
        {
            get
            {
                besideStyle ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, fontSize = 11, padding = new RectOffset(0, 0, 0, 0) };
                besideStyle.normal.textColor = ActionText;
                return besideStyle;
            }
        }

        static void DrawKey(Rect cap, string key)
        {
            var ink = keyStyle.normal.textColor;
            if (!Gesture(key, out var beside))
            {
                if (Event.current.type == EventType.Repaint) keyStyle.Draw(cap, GUIContent.none, false, false, false, false);
                GUI.Label(cap, key, keyStyle);
                return;
            }
            // The mouse in a cap of its own: its body, the line between its buttons, the left one lit.
            var mouse = new Rect(cap.x, cap.y, 12f + MouseWidth, cap.height);
            if (Event.current.type == EventType.Repaint) keyStyle.Draw(mouse, GUIContent.none, false, false, false, false);
            var body = new Rect(mouse.x + 6f, mouse.y + 3f, MouseWidth, mouse.height - 6f);
            Rounded(body, ink, 4f, 1.2f);
            Rounded(new Rect(body.x + 1f, body.y + 1f, body.width * 0.5f - 1f, body.height * 0.42f), ink, 2f);
            if (beside.Length > 0) GUI.Label(new Rect(mouse.xMax + BesideGap, cap.y, cap.xMax - mouse.xMax - BesideGap, cap.height), beside, BesideStyle);
        }

        // ---- The hint line's place: dragged, it goes to the nearest of its places when let go; its × hides it ----

        /// <summary>Where the hint line sits in the Scene view.</summary>
        public enum HintPlace { Top, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }

        const string HintPlaceKey = "GlitchArt.SceneCamera.HintsPlace";
        const float HintClose = 20f, HintEdge = 10f;
        static readonly int HintHash = "GlitchArt.SceneCamera.HintBar".GetHashCode();
        static readonly HintPlace[] HintPlaces = (HintPlace[])Enum.GetValues(typeof(HintPlace));
        static Rect hintRect;
        static float hintViewWidth, hintViewHeight;
        static bool hintMoved;
        static Vector2 hintPressedAt, hintGrab, hintPointer;
        // The same pointer read before the Scene view's own GUI and during it (where the line is drawn) can differ:
        // measured on each move, so a press is tested where the line is seen.
        static Vector2 hintBefore, hintShift;
        static int hintControl;

        /// <summary>Where the hint line sits: top middle unless it was dragged to another of its places (kept per user).</summary>
        public static HintPlace HintsPlace
        {
            get => (HintPlace)Mathf.Clamp(EditorPrefs.GetInt(HintPlaceKey, 0), 0, HintPlaces.Length - 1);
            set { EditorPrefs.SetInt(HintPlaceKey, (int)value); SceneView.RepaintAll(); }
        }

        /// <summary>The line's rectangle at one of its places, in a view so wide and high.</summary>
        public static Rect HintRectAt(HintPlace place, float width, float viewWidth, float viewHeight)
        {
            float top = 28f, bottom = viewHeight - HintHeight - HintEdge;   // under the toolbar; over the bottom edge
            float left = HintEdge, right = viewWidth - width - HintEdge, middle = (viewWidth - width) * 0.5f;
            var at = place switch
            {
                HintPlace.Bottom => new Vector2(middle, bottom),
                HintPlace.TopLeft => new Vector2(left, top),
                HintPlace.TopRight => new Vector2(right, top),
                HintPlace.BottomLeft => new Vector2(left, bottom),
                HintPlace.BottomRight => new Vector2(right, bottom),
                _ => new Vector2(middle, top),
            };
            return new Rect(Mathf.Round(at.x), Mathf.Round(at.y), Mathf.Round(width), HintHeight);
        }

        /// <summary>The place whose rectangle is nearest a point (the line's middle while it is dragged).</summary>
        public static HintPlace NearestHintPlace(Vector2 middle, float width, float viewWidth, float viewHeight)
        {
            var best = HintPlace.Top; float bd = float.MaxValue;
            foreach (var p in HintPlaces)
            {
                float d = (HintRectAt(p, width, viewWidth, viewHeight).center - middle).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        static bool HintDragging => hintMoved && hintControl != 0 && GUIUtility.hotControl == hintControl;

        /// <summary>What a mouse event does to the hint line (a drag moves it, a click on its × hides it); true when the event was its own.</summary>
        static bool HintBar(SceneView view, Event e)
        {
            int id = HintHash;   // its own number: the hold is asked for outside Unity's controls
            bool held = hintControl != 0 && GUIUtility.hotControl == hintControl;
            // (While it holds the mouse the camera is not "active": something has the mouse, and it is this.)
            if (!held && (!Hints || !Active(view))) return false;
            if (e.isMouse) hintBefore = e.mousePosition;
            var pointer = e.mousePosition + hintShift;
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (e.button != 0 || e.alt || !hintRect.Contains(pointer)) return false;
                    hintControl = id; hintMoved = false; hintPressedAt = pointer; hintGrab = pointer - hintRect.center;
                    GUIUtility.hotControl = id;
                    e.Use();
                    return true;
                case EventType.MouseDrag:
                    if (!held) return false;
                    if (hintMoved || (pointer - hintPressedAt).magnitude > DragSlop) { hintMoved = true; hintPointer = pointer; view.Repaint(); }
                    e.Use();
                    return true;
                case EventType.MouseUp:
                    if (!held) return false;
                    GUIUtility.hotControl = 0; hintControl = 0;
                    if (hintMoved) HintsPlace = NearestHintPlace(pointer - hintGrab, hintRect.width, hintViewWidth, hintViewHeight);
                    else if (pointer.x >= hintRect.xMax - HintClose) Hints = false;   // the Shortcuts switch in the Cameras overlay brings it back
                    hintMoved = false;
                    view.Repaint();
                    e.Use();
                    return true;
            }
            return false;
        }

        // The line is drawn over the Scene view, not in it: in a layer of the window's own, above the picture the
        // camera and every handle draw into. Drawn with the handles it went into that picture, where what is drawn
        // after it covers it and where a pixel's own transparency (a tile map's sprites leave some) let the scene
        // show through: the line was see-through over grass and solid over trees. The layer takes no mouse event:
        // those stay the Scene view's, where HintBar reads them.
        const string HintLayerName = "glitchart-scene-camera-hints";
        static bool hintShiftHeld, hintOptionHeld;

        static void HintLayer(SceneView view)
        {
            var root = view.rootVisualElement;
            if (root == null) return;
            var layer = root.Q<IMGUIContainer>(HintLayerName);
            if (layer == null)
            {
                layer = new IMGUIContainer(() => DrawHints(view)) { name = HintLayerName, pickingMode = PickingMode.Ignore, focusable = false };
                layer.style.position = Position.Absolute;
                layer.style.left = 0; layer.style.top = 0; layer.style.right = 0; layer.style.bottom = 0;
                root.Add(layer);
            }
            // Drawn again when what it shows has changed (never at each repaint: that would keep the view repainting).
            var shown = (Hints, Active(view), Mode, Selection.activeTransform != null, hintShiftHeld, hintOptionHeld, HintsPlace, HintDragging ? hintPointer : Vector2.zero, EditorGUIUtility.isProSkin);
            if (shown.Equals(layer.userData)) return;
            layer.userData = shown;
            layer.MarkDirtyRepaint();
        }

        static void DrawHints(SceneView view)
        {
            if (Event.current.type != EventType.Repaint || !Hints || !Active(view)) return;
            var hints = HintsFor(Mode, Selection.activeTransform != null, hintShiftHeld, hintOptionHeld);
            if (hints.Length == 0) return;
            keyStyle ??= new GUIStyle(EditorStyles.miniButton)
            {
                fontSize = 10, fixedHeight = 0f, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(6, 6, 0, 0), margin = new RectOffset(0, 0, 0, 0),
            };
            actionStyle ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, fontSize = 11, padding = new RectOffset(0, 0, 0, 0) };
            actionStyle.normal.textColor = ActionText;
            // Measure: key caps, then the action, for each hint.
            float width = HintPad * 2f - HintGap;
            foreach (var h in hints)
            {
                foreach (var k in h.keys) width += KeyWidth(k) + KeyGap;
                width += KeyToAction - KeyGap + actionStyle.CalcSize(new GUIContent(h.action)).x + HintGap;
            }
            width += HintClose - 4f;   // its ×
            // At one of its places: the top middle, under the Scene view's toolbar, unless it was dragged to another.
            // While it is dragged it follows the pointer, its places outlined, the one it would go to brighter.
            // (The GUI drawn here is the camera's area: its size, in points.)
            hintViewWidth = view.camera.pixelWidth / EditorGUIUtility.pixelsPerPoint; hintViewHeight = view.camera.pixelHeight / EditorGUIUtility.pixelsPerPoint;
            var back = HintRectAt(HintsPlace, width, hintViewWidth, hintViewHeight);
            bool dragging = HintDragging;
            if (dragging)
            {
                var middle = hintPointer - hintGrab;
                var nearest = NearestHintPlace(middle, width, hintViewWidth, hintViewHeight);
                foreach (var p in HintPlaces)
                    Rounded(HintRectAt(p, width, hintViewWidth, hintViewHeight), new Color(ActionText.r, ActionText.g, ActionText.b, p == nearest ? 0.8f : 0.25f), 7f, p == nearest ? 1.5f : 1f);
                back.center = middle;
                back.x = Mathf.Round(back.x); back.y = Mathf.Round(back.y);
            }
            hintRect = back;
            Rounded(back, HintBack, 7f);
            float x = back.x + HintPad, keyY = back.y + (HintHeight - KeyHeight) * 0.5f;
            foreach (var h in hints)
            {
                foreach (var k in h.keys)
                {
                    float kw = KeyWidth(k);
                    DrawKey(new Rect(x, keyY, kw, KeyHeight), k);
                    x += kw + KeyGap;
                }
                x += KeyToAction - KeyGap;
                float aw = actionStyle.CalcSize(new GUIContent(h.action)).x;
                GUI.Label(new Rect(x, back.y, aw, HintHeight), h.action, actionStyle);
                x += aw + HintGap;
            }
            var faint = actionStyle.normal.textColor;
            actionStyle.normal.textColor = new Color(faint.r, faint.g, faint.b, 0.55f);
            GUI.Label(new Rect(back.xMax - HintClose + 2f, back.y, HintClose - 6f, HintHeight), "×", actionStyle);
            actionStyle.normal.textColor = faint;
        }

        static readonly Color TurningColour = new(1f, 0.8f, 0.25f, 0.95f);

        static void DrawTurningPoint(SceneView view)
        {
            if (!TurningPoint(view, out var p)) return;
            float size = HandleUtility.GetHandleSize(p);
            var facing = view.camera.transform.forward;
            var colour = Handles.color;
            var zTest = Handles.zTest;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
            Handles.color = TurningColour;
            Handles.DrawSolidDisc(p, facing, size * 0.035f);
            Handles.DrawWireDisc(p, facing, size * 0.09f, 2f);
            Handles.color = colour;
            Handles.zTest = zTest;
        }

        // ---- Views: 2D, top, isometric, 3D, frame -----------------------------------------------------------------

        static readonly List<Func<SceneView, SceneViewAction, bool>> viewHandlers = new();
        static readonly List<Func<SceneView, bool?>> flatAnswers = new();

        /// <summary>
        /// A package's own views (a map's: square to its grid, framed on it): <paramref name="handle"/> does one and
        /// gives true, or false to leave it to the next and in the end to the toolkit's; <paramref name="is2D"/> says
        /// whether the view is in the package's 2D (null: not its to say).
        /// </summary>
        public static void ViewsWith(Func<SceneView, SceneViewAction, bool> handle, Func<SceneView, bool?> is2D = null)
        {
            if (handle != null) viewHandlers.Add(handle);
            if (is2D != null) flatAnswers.Add(is2D);
        }

        /// <summary>Whether a view is in 2D: a package's 2D, else Unity's.</summary>
        public static bool Is2D(SceneView view)
        {
            if (view == null) return false;
            foreach (var f in flatAnswers)
            {
                try { if (f(view) is { } answer) return answer; }
                catch (Exception) { }
            }
            return view.in2DMode;
        }

        /// <summary>The angle of a view by name: straight down, isometric (35.26° down, 45° round), or 3D (30° down, 45° round).</summary>
        public static Quaternion ViewRotation(SceneViewAction action) => action switch
        {
            SceneViewAction.Top => Quaternion.LookRotation(Vector3.down, Vector3.forward),
            SceneViewAction.Isometric => Quaternion.Euler(IsoTilt, 45f, 0f),
            _ => Quaternion.Euler(30f, 45f, 0f),
        };

        /// <summary>
        /// Does one of the Camera toolbar's views on a Scene view: a package's when it takes it, else the toolkit's -
        /// 2D is Unity's 2D mode; Top and Isometric are orthographic, 3D is in perspective, each round the selection's
        /// middle (the view's pivot with nothing selected) at the zoom the view has; Frame shows the selection whole,
        /// or everything drawn in the scene.
        /// </summary>
        public static void View(SceneView view, SceneViewAction action)
        {
            if (view == null) return;
            flatOn = null;
            GesturesTaken++;
            foreach (var f in viewHandlers)
            {
                try { if (f(view, action)) { SkyFor(view, action); view.Repaint(); return; } }
                catch (Exception) { }
            }
            var selected = Selection.activeTransform;
            switch (action)
            {
                case SceneViewAction.Toggle2D:
                    view.in2DMode = !view.in2DMode;
                    break;
                case SceneViewAction.Frame:
                    if (selected != null && DrawnBounds(selected, out var box)) view.Frame(box, false);
                    else if (SceneBounds(out var all)) view.Frame(all, false);
                    break;
                default:
                    view.in2DMode = false;
                    var centre = selected != null && DrawnBounds(selected, out var b) ? b.center : view.pivot;
                    view.LookAt(centre, ViewRotation(action), view.size, action != SceneViewAction.Perspective);
                    break;
            }
            SkyFor(view, action);
            view.Repaint();
        }

        // A view without perspective (Top, Isometric) has no horizon: Unity still draws the sky there, as a band of
        // light across the top of the picture, which reads as a perspective gone wrong. The sky is put away while
        // the view is orthographic and brought back with the perspective, if it was on.
        static readonly Dictionary<SceneView, bool> skyPutAway = new();

        static void SkyFor(SceneView view, SceneViewAction action)
        {
            var state = view.sceneViewState;
            // (What the button asks for, not what the view says: it glides to its new projection and still says the old.)
            if (state == null || action == SceneViewAction.Toggle2D || action == SceneViewAction.Frame) return;
            if (action != SceneViewAction.Perspective)
            {
                if (!state.showSkybox) return;
                skyPutAway[view] = true;
                state.showSkybox = false;
            }
            else if (skyPutAway.Remove(view)) state.showSkybox = true;
        }

        /// <summary>
        /// Puts a Scene view back to a plain view of the whole scene, whatever it was left in (a scene can open flat,
        /// in 2D, or at an odd zoom): out of 2D (a package's too), rotation free, in perspective, tilted as the 3D
        /// view is, and zoomed so that everything drawn fits; with nothing drawn, 10 m round the origin.
        /// </summary>
        public static void ResetView(SceneView view)
        {
            if (view == null) return;
            flatOn = null;
            GesturesTaken++;
            if (Is2D(view)) View(view, SceneViewAction.Toggle2D);
            view.in2DMode = false;
            view.isRotationLocked = false;
            var rotation = ViewRotation(SceneViewAction.Perspective);
            if (SceneBounds(out var all)) view.LookAt(all.center, rotation, Mathf.Max(0.5f, all.extents.magnitude) * 1.1f, false);
            else view.LookAt(Vector3.zero, rotation, 10f, false);
            SkyFor(view, SceneViewAction.Perspective);
            view.Repaint();
        }

        // The box round everything drawn in the open scenes.
        static bool SceneBounds(out Bounds box)
        {
            box = default;
            bool any = false;
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (!DrawnBounds(root.transform, out var b)) continue;
                    if (!any) { box = b; any = true; } else box.Encapsulate(b);
                }
            }
            return any;
        }

        const float IsoTilt = 35.26f;

        /// <summary>
        /// The angle a view is set back to, round a face's <paramref name="up"/> (the world's up, or a globe's up at a
        /// tile): isometric (35.26° down) from any angle; straight down (2D) when it is already isometric. The view's
        /// heading round that up is kept, so the picture does not spin.
        /// </summary>
        public static Quaternion ResetRotation(Quaternion current, Vector3 up)
        {
            up = up.sqrMagnitude > 1e-8f ? up.normalized : Vector3.up;
            var forward = current * Vector3.forward;
            var heading = Vector3.ProjectOnPlane(forward, up);
            if (heading.sqrMagnitude < 1e-6f) heading = Vector3.ProjectOnPlane(current * Vector3.up, up);
            if (heading.sqrMagnitude < 1e-6f) heading = Vector3.ProjectOnPlane(Vector3.forward, up);
            heading.Normalize();
            // Degrees below the horizon round that up.
            float tilt = Vector3.Angle(forward, heading) * (Vector3.Dot(forward, up) < 0f ? 1f : -1f);
            bool isometric = Mathf.Abs(tilt - IsoTilt) < 3f;
            if (isometric) return Quaternion.LookRotation(-up, heading);
            var iso = Quaternion.AngleAxis(IsoTilt, Vector3.Cross(up, heading)) * heading;
            return Quaternion.LookRotation(iso, up);
        }

        /// <summary>
        /// Sets a view's angle back (<see cref="ResetRotation"/>) without changing its zoom, centred on the selection
        /// (on what the pointer is on with nothing selected) and turned round its own up (a tile on a globe: the
        /// globe's up there). Option + Shift + double click; again, it goes from isometric to straight down.
        /// </summary>
        public static void ResetAngle(SceneView view, Vector2 gui)
        {
            if (view == null) return;
            var selected = Selection.activeTransform;
            Vector3 centre, up = Vector3.up;
            if (selected != null)
            {
                var frame = FrameOf(selected);
                centre = frame.centre;
                // A package's frame says the face's up (a tile on a globe); an object of its own keeps the world's up.
                if (Framed(selected)) up = frame.normal;
            }
            else centre = Contact(view, gui, out var hit) ? hit : view.pivot;
            view.LookAt(centre, ResetRotation(view.rotation, up), view.size);
            flatOn = null;
            GesturesTaken++;
        }

        static bool Framed(Transform t)
        {
            foreach (var f in framers)
            {
                try { if (f(t) != null) return true; }
                catch (Exception) { }
            }
            return false;
        }

        /// <summary>A double click's step: half as far in, twice as far out.</summary>
        public const float DoubleClickIn = 0.5f, DoubleClickOut = 2f;

        /// <summary>
        /// A step of zoom toward a point of a Scene view (factor below 1 comes closer, over 1 backs out), its angle
        /// kept and what is under the pointer staying under it, flown and not jumped. A double click over nothing,
        /// and Shift + double click anywhere.
        /// </summary>
        public static void ZoomToward(SceneView view, Vector2 gui, float factor)
        {
            if (view == null) return;
            var point = Reference(view, gui, out _);
            ZoomAbout(view.pivot, view.size, point, factor, out var pivot, out float size);
            view.LookAt(pivot, view.rotation, Mathf.Max(1e-3f, size));
            flatOn = null;
            GesturesTaken++;
        }

        /// <summary>
        /// Backs a view out: the selection (the parent a Shift + click has just gone back to) framed whole at the view's
        /// angle, at least half again as far; with nothing selected, twice as far. Shift + double click.
        /// </summary>
        public static void ZoomOut(SceneView view)
        {
            if (view == null) return;
            var selected = Selection.activeTransform;
            if (selected != null && DrawnBounds(selected, out var box))
                view.LookAt(box.center, view.rotation, Mathf.Max(box.extents.magnitude * 1.2f, view.size * 1.6f));
            else view.LookAt(view.pivot, view.rotation, view.size * 2f);
            flatOn = null;
            GesturesTaken++;
        }

        static void Hover(Transform t)
        {
            if (hover == t) return;
            hover = t;
            SceneView.RepaintAll();
            EditorApplication.RepaintHierarchyWindow();
        }

        static void Notice(SceneView view)
        {
            var e = Event.current;
            if (e.type == EventType.MouseMove) hintShift = e.mousePosition - hintBefore;
            if (e.type == EventType.MouseLeaveWindow) { Hover(null); return; }
            if (e.type == EventType.MouseMove)
            {
                var selected = Selection.activeTransform;
                if (selected == null || !Active(view) || Any(clickOwners)) { Hover(null); return; }
                // Picking draws the scene once: a few times a second, and only when the pointer has moved.
                if (EditorApplication.timeSinceStartup < nextHover || (e.mousePosition - lastHoverAt).sqrMagnitude < 4f) return;
                nextHover = EditorApplication.timeSinceStartup + 0.06;
                lastHoverAt = e.mousePosition;
                var picked = Pick(view, e.mousePosition);
                var next = picked != null ? Deeper(selected, picked.transform) : null;
                // A package that outlines the object itself (a map's cell under the pointer) keeps the one outline.
                if (next != null && OutlinedElsewhere(next)) next = null;
                Hover(next != null && next != selected && next.IsChildOf(selected) ? next : null);
                return;
            }
            hintShiftHeld = e.shift; hintOptionHeld = e.alt;
            if (e.type == EventType.Repaint) { DrawTurningPoint(view); HintLayer(view); }
            if (e.type != EventType.Repaint || hover == null) return;
            if (!DrawnBounds(hover, out var box)) return;
            // With depth: the edges behind the scene faint, the ones in front bright.
            var colour = Handles.color;
            var zTest = Handles.zTest;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.Greater;
            Handles.color = new Color(Accent.r, Accent.g, Accent.b, 0.2f);
            Handles.DrawWireCube(box.center, box.size);
            Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
            Handles.color = Accent;
            Handles.DrawWireCube(box.center, box.size);
            Handles.zTest = zTest;
            Handles.color = colour;
            Handles.Label(box.center + view.rotation * Vector3.up * box.extents.magnitude * 0.6f, hover.name, EditorStyles.whiteBoldLabel);
        }

        static readonly Color Accent = new(0.95f, 0.76f, 0.31f);

        static void Row(UnityEngine.Object item, Rect rect)
        {
            if (hover == null || Event.current.type != EventType.Repaint || item is not GameObject go || go.transform != hover) return;
            var tint = Accent; tint.a = 0.28f;
            EditorGUI.DrawRect(new Rect(0f, rect.y, rect.xMax + 16f, rect.height), tint);
        }

        // Where a world point is in the view, in GUI points, from the view's camera as it last drew.
        static Vector2 GuiPoint(SceneView view, Vector3 world, out bool ahead)
        {
            var cam = view.camera;
            var sp = cam.WorldToScreenPoint(world);
            ahead = sp.z > 0f;
            float scale = EditorGUIUtility.pixelsPerPoint;
            return new Vector2(sp.x / scale, (cam.pixelHeight - sp.y) / scale);
        }

        /// <summary>How far a point is from a segment.</summary>
        public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude < 1e-9f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + ab * t)).magnitude;
        }

        // Whether a press is on the selected object's tool handle itself (not merely near it): the arrows and the
        // middle of the Move and Scale tools, the disc of the Rotate and Transform tools, the object's rectangle for
        // the Rect tool. A drag begun there is the tool's.
        static bool OnAHandle(SceneView view, Vector2 mouse)
        {
            const float Grip = 10f;
            var tool = Tools.current;
            if (Selection.activeTransform == null || Tools.hidden || tool == Tool.View || tool == Tool.None || tool == Tool.Custom) return false;
            var centre = Tools.handlePosition;
            var at = GuiPoint(view, centre, out bool ahead);
            if (!ahead) return false;
            var before = Camera.current;
            if (before != view.camera) Handles.SetCamera(view.camera);
            float size = HandleUtility.GetHandleSize(centre);
            if (before != null && before != view.camera) Handles.SetCamera(before);
            float reach = (GuiPoint(view, centre + view.camera.transform.right * size, out _) - at).magnitude;
            float fromCentre = (mouse - at).magnitude;
            switch (tool)
            {
                case Tool.Rotate:
                case Tool.Transform:
                    return fromCentre <= reach * 1.2f;
                case Tool.Rect:
                {
                    // The rectangle round what the selected object draws.
                    if (!DrawnBounds(Selection.activeTransform, out var box)) return fromCentre <= reach * 0.3f;
                    var min = new Vector2(float.MaxValue, float.MaxValue); var max = -min;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = box.center + Vector3.Scale(box.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        var g = GuiPoint(view, corner, out _);
                        min = Vector2.Min(min, g); max = Vector2.Max(max, g);
                    }
                    return mouse.x >= min.x - Grip && mouse.x <= max.x + Grip && mouse.y >= min.y - Grip && mouse.y <= max.y + Grip;
                }
                default:
                    // Move and Scale: the middle (with Move's plane squares beside it) and the three arrows.
                    if (fromCentre <= reach * 0.35f) return true;
                    var turn = Tools.handleRotation;
                    foreach (var axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
                        if (DistanceToSegment(mouse, at, GuiPoint(view, centre + turn * axis * (size * 1.15f), out _)) <= Grip) return true;
                    return false;
            }
        }
    }
}
#endif
