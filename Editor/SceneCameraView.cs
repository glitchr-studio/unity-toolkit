#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GlitchArt.Studio
{
    /// <summary>
    /// Cameras in the Scene view. Each is drawn as a model in three dimensions pointing the way it looks, its lens
    /// where the camera is, the same size on the screen at any distance (smaller where cameras stand close together,
    /// so that their models do not run into one another); a click on it selects the camera. The model
    /// is a file: the toolkit's own reflex camera (Editor/Models/SceneCamera.obj, made by Tools~/make_camera_model.py)
    /// or any model of the project chosen in Project Settings > Forge Toolkit, which is fitted to the same length;
    /// its size on the screen is set there too (small by default, about an icon's).
    /// Unity's flat camera icon is off while the model is drawn, as it would hide it.
    /// Selected, what the camera sees is filled between its near and far planes (a frustum with perspective, a box
    /// without): the two planes as faint blue sheets, the four sides fainter still, and a dot at the middle of each plane is dragged to move that plane (with undo);
    /// Unity's own handles on the far plane's sides still set the angle.
    /// Tools > Forge Toolkit > Camera Models in the Scene and Camera Views Filled in the Scene turn the two off
    /// (kept per user).
    /// </summary>
    [InitializeOnLoad]
    public static class SceneCameraView
    {
        public const string DefaultModel = "Packages/io.glitchr.toolkit/Editor/Models/SceneCamera.obj";
        /// <summary>A model's length once fitted, in the units a camera's model is drawn in .</summary>
        public const float Length = 1f;
        /// <summary>The nearest a near plane goes, and the least room between the two planes.</summary>
        public const float Least = 0.01f;

        const string ModelPref = "GlitchArt.Studio.SceneCameraModel", ModelMenu = "Tools/Forge Toolkit/Camera Models in the Scene";
        const string FillPref = "GlitchArt.Studio.SceneCameraFill", FillMenu = "Tools/Forge Toolkit/Camera Views Filled in the Scene";
        static readonly Color Body = new(0.74f, 0.76f, 0.8f), Dark = new(0.13f, 0.14f, 0.17f), Glass = new(0.3f, 0.62f, 1f), Picked = new(0.45f, 0.7f, 1f);
        /// <summary>The fill of a selected camera's view: its near and far planes, its four sides (fainter, the planes standing out), and its edges.</summary>
        public static readonly Color Fill = new(0.25f, 0.55f, 1f, 0.14f), Side = new(0.25f, 0.55f, 1f, 0.04f), Edge = new(0.35f, 0.65f, 1f, 0.85f);

        public static bool ModelShown { get => EditorPrefs.GetBool(ModelPref, true); set { EditorPrefs.SetBool(ModelPref, value); Icon(); SceneView.RepaintAll(); } }
        public static bool FillShown { get => EditorPrefs.GetBool(FillPref, true); set { EditorPrefs.SetBool(FillPref, value); SceneView.RepaintAll(); } }

        [MenuItem(ModelMenu, false, 215)] static void ToggleModel() => ModelShown = !ModelShown;
        [MenuItem(ModelMenu, true)] static bool ToggleModelShown() { Menu.SetChecked(ModelMenu, ModelShown); return true; }
        [MenuItem(FillMenu, false, 216)] static void ToggleFill() => FillShown = !FillShown;
        [MenuItem(FillMenu, true)] static bool ToggleFillShown() { Menu.SetChecked(FillMenu, FillShown); return true; }

        static SceneCameraView()
        {
            if (AssetDatabase.IsAssetImportWorkerProcess()) return;
            SceneView.duringSceneGui -= Handle; SceneView.duringSceneGui += Handle;
            EditorApplication.delayCall += Icon;
        }

        // Unity's flat camera icon stands where the model's lens is and hides it: off while the model is drawn, back with it off.
        static void Icon()
        {
            bool wanted = !ModelShown;
            if (GizmoUtility.TryGetGizmoInfo(typeof(Camera), out var info) && info.hasIcon && info.iconEnabled != wanted) GizmoUtility.SetIconEnabled(typeof(Camera), wanted);
        }

        /// <summary>What a part of the model is drawn as: by its name (Dark..., Glass...), the body otherwise.</summary>
        public enum Kind { Body, Dark, Glass }

        /// <summary>One mesh of a model, where it stands in the fitted model.</summary>
        public struct Part { public Mesh mesh; public Matrix4x4 place; public Kind kind; }

        static readonly List<Part> parts = new();
        static string loaded;

        /// <summary>The model's path: the project's own (Project Settings > Forge Toolkit) while it is there, the toolkit's otherwise.</summary>
        public static string ModelPath
        {
            get
            {
                string own = ToolkitSettings.Current.sceneCameraModel;
                return !string.IsNullOrEmpty(own) && AssetDatabase.LoadAssetAtPath<GameObject>(own) != null ? own : DefaultModel;
            }
        }

        /// <summary>Forgets the model read, so the next draw reads it again (after another is chosen).</summary>
        public static void Reload() { loaded = null; SceneView.RepaintAll(); }

        /// <summary>
        /// A model's meshes, fitted: turned as they are in the file, moved along z and scaled so the whole is
        /// <see cref="Length"/> long with its front at the origin. Its lens is taken to be on the file's z axis.
        /// </summary>
        public static List<Part> Parts(string path)
        {
            var found = new List<Part>();
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null) return found;
            var low = Vector3.positiveInfinity; var high = Vector3.negativeInfinity;
            var back = root.transform.worldToLocalMatrix;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var place = back * filter.transform.localToWorldMatrix;
                string name = filter.name;
                var kind = name.StartsWith("Dark", System.StringComparison.OrdinalIgnoreCase) ? Kind.Dark
                    : name.StartsWith("Glass", System.StringComparison.OrdinalIgnoreCase) ? Kind.Glass : Kind.Body;
                found.Add(new Part { mesh = mesh, place = place, kind = kind });
                var b = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = place.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1)));
                    low = Vector3.Min(low, corner); high = Vector3.Max(high, corner);
                }
            }
            if (found.Count == 0 || high.z - low.z < 1e-6f) return found;
            float scale = Length / (high.z - low.z);
            var fit = Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(new Vector3(0f, 0f, -high.z));
            for (int i = 0; i < found.Count; i++) { var p = found[i]; p.place = fit * p.place; found[i] = p; }
            return found;
        }

        /// <summary>The eight corners of a camera's view, in the world: the near plane's four, then the far plane's (each: lower left, upper left, upper right, lower right).</summary>
        public static Vector3[] Corners(Camera cam)
        {
            var corners = new Vector3[8]; var four = new Vector3[4];
            // (By the camera's place and turn alone: a camera's own view takes no account of its scale.)
            Vector3 at = cam.transform.position; Quaternion turn = cam.transform.rotation;
            for (int plane = 0; plane < 2; plane++)
            {
                float z = plane == 0 ? cam.nearClipPlane : cam.farClipPlane;
                if (cam.orthographic)
                {
                    float h = cam.orthographicSize, w = h * cam.aspect;
                    four[0] = new Vector3(-w, -h, z); four[1] = new Vector3(-w, h, z); four[2] = new Vector3(w, h, z); four[3] = new Vector3(w, -h, z);
                }
                else cam.CalculateFrustumCorners(new Rect(0f, 0f, 1f, 1f), z, Camera.MonoOrStereoscopicEye.Mono, four);
                for (int i = 0; i < 4; i++) corners[plane * 4 + i] = at + turn * four[i];
            }
            return corners;
        }

        /// <summary>The near plane's distance asked for, kept in front of the camera and before the far plane.</summary>
        public static float Near(float asked, float far) => Mathf.Clamp(asked, Least, Mathf.Max(Least, far - Least));

        /// <summary>The far plane's distance asked for, kept beyond the near plane.</summary>
        public static float Far(float asked, float near) => Mathf.Max(asked, near + Least);

        /// <summary>A distance written with the figures that matter at its size: 0.3, 12.5, 18824.</summary>
        public static string Metres(float d) => d >= 100f ? d.ToString("0") : d >= 10f ? d.ToString("0.#") : d.ToString("0.##");

        static bool Mine(Camera cam) => cam != null && cam.hideFlags == HideFlags.None && cam.cameraType == CameraType.Game;

        /// <summary>
        /// The length a camera's model may have before it would run into another camera's: half the way to the nearest
        /// one. Seen from far, the models of cameras that stand together shrink with what they stand around, and do not
        /// pile up larger than the scene itself. Without limit for a camera alone.
        /// </summary>
        static Camera[] all;
        static double allAt;

        static float Room(Camera cam)
        {
            float nearest = float.PositiveInfinity;
            Vector3 here = cam.transform.position;
            // (Every camera of the scene, the switched off too: looked up twice a second, not at every draw.)
            if (all == null || EditorApplication.timeSinceStartup - allAt > 0.5)
            {
                all = Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                allAt = EditorApplication.timeSinceStartup;
            }
            foreach (var other in all)
                if (other != null && other != cam && Mine(other)) nearest = Mathf.Min(nearest, (other.transform.position - here).magnitude);
            return nearest < 1e-4f ? float.PositiveInfinity : 0.5f * nearest; // two at one place: neither gives way
        }

        /// <summary>
        /// Whether an eye (a Scene view's camera) looks through a camera: the same way, and from its place (with
        /// perspective) or from anywhere on its line of sight (without, where how far back does not change what is seen).
        /// </summary>
        public static bool Within(Transform cam, bool orthographic, float near, Transform eye)
        {
            if (cam == null || eye == null) return false;
            if (Vector3.Dot(cam.forward, eye.forward) < 0.9999f) return false;
            Vector3 off = eye.position - cam.position;
            float along = Vector3.Dot(off, cam.forward), reach = Mathf.Max(near, 0.01f);
            if ((off - cam.forward * along).magnitude > reach) return false;
            return orthographic || Mathf.Abs(along) <= reach;
        }

        // The six faces of the view, each by four of the corners.
        static readonly int[][] Faces = { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 1, 2, 6, 5 }, new[] { 2, 3, 7, 6 }, new[] { 3, 0, 4, 7 } };

        [DrawGizmo(GizmoType.NonSelected | GizmoType.Selected | GizmoType.Pickable)]
        static void Draw(Camera cam, GizmoType type)
        {
            if (!Mine(cam)) return;
            // Looked through, a camera is not drawn: its model would be around the eye and what it sees in front of all it sees.
            if (Within(cam.transform, cam.orthographic, cam.nearClipPlane, Camera.current != null ? Camera.current.transform : null)) return;
            bool selected = (type & GizmoType.Selected) != 0;
            if (ModelShown)
            {
                string path = ModelPath;
                // (A model not read yet, as during an import, is asked for again at the next draw.)
                if (loaded != path) { parts.Clear(); parts.AddRange(Parts(path)); loaded = parts.Count > 0 ? path : null; }
                // The same size on the screen at any distance (as a handle is), its lens where the camera is.
                float size = HandleUtility.GetHandleSize(cam.transform.position) * Mathf.Clamp(ToolkitSettings.Current.sceneCameraSize, 0.05f, 2f);
                size = Mathf.Min(size, Room(cam) / Length);
                var place = Matrix4x4.TRS(cam.transform.position, cam.transform.rotation, Vector3.one * size);
                foreach (var part in parts)
                {
                    if (part.mesh == null) { loaded = null; break; }
                    Gizmos.matrix = place * part.place;
                    Gizmos.color = part.kind == Kind.Dark ? Dark : part.kind == Kind.Glass ? Glass : selected ? Picked : Body;
                    Gizmos.DrawMesh(part.mesh);
                }
                Gizmos.matrix = Matrix4x4.identity;
            }
            if (!selected || !FillShown) return;
            // What it sees, filled: the two planes faint blue sheets, the sides fainter still, the edges brighter.
            var corners = Corners(cam);
            var before = Handles.color; var test = Handles.zTest;
            Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
            var quad = new Vector3[4];
            for (int f = 0; f < Faces.Length; f++)
            {
                var face = Faces[f];
                for (int i = 0; i < 4; i++) quad[i] = corners[face[i]];
                Handles.color = f < 2 ? Fill : Side;
                Handles.DrawAAConvexPolygon(quad);
                Handles.color = Edge;
                Handles.DrawAAPolyLine(2f, quad[0], quad[1], quad[2], quad[3], quad[0]);
            }
            Handles.color = before; Handles.zTest = test;
        }

        /// <summary>
        /// The camera of the scene whose model is at a point of a Scene view: the one picked there, or else the
        /// nearest whose own place is within the model's reach of it on the screen. Null where none is.
        /// </summary>
        public static Camera At(Vector2 point)
        {
            GameObject picked = HandleUtility.PickGameObject(point, false);
            if (picked != null && picked.TryGetComponent<Camera>(out var hit) && Mine(hit)) return hit;
            Camera nearest = null;
            float reach = 28f;
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!Mine(cam)) continue;
                // (Behind the view, a camera's place on the screen is a mirror's: not there.)
                Camera eye = Camera.current;
                if (eye != null && Vector3.Dot(cam.transform.position - eye.transform.position, eye.transform.forward) <= 0f) continue;
                float away = (HandleUtility.WorldToGUIPoint(cam.transform.position) - point).magnitude;
                if (away < reach) { reach = away; nearest = cam; }
            }
            return nearest;
        }

        // A double click on a camera's model: the view travels to where that camera is, to see what it sees
        // (as a double click on its line in the Hierarchy does), and the camera is the one selected.
        // (Asked by the Scene camera too, before its own double click, which would zoom in on the model: true where it was one.)
        internal static bool Through(SceneView view)
        {
            Event e = Event.current;
            if (!ModelShown || e.type != EventType.MouseDown || e.button != 0 || e.clickCount != 2 || e.alt || e.shift) return false;
            Camera cam = At(e.mousePosition);
            if (cam == null) return false;
            e.Use();
            Selection.activeGameObject = cam.gameObject;
            EditorApplication.delayCall += () => Forge.Toolkit.HierarchyCameras.LookThrough(cam, view);
            return true;
        }

        // The selected camera's two planes, each moved by a dot at its middle, along the way the camera looks.
        static void Handle(SceneView view)
        {
            Through(view);
            if (!FillShown || Selection.activeGameObject == null) return;
            if (!Selection.activeGameObject.TryGetComponent<Camera>(out var cam) || !Mine(cam)) return;
            if (Within(cam.transform, cam.orthographic, cam.nearClipPlane, view.camera != null ? view.camera.transform : null)) return;
            Vector3 eye = cam.transform.position, ahead = cam.transform.forward;
            var before = Handles.color;
            // (The planes' distances are written by their dots only while the two are well apart on the screen: seen
            // from far, they would lie on one another and on the model.)
            Vector2 nearAt = HandleUtility.WorldToGUIPoint(eye + ahead * cam.nearClipPlane), farAt = HandleUtility.WorldToGUIPoint(eye + ahead * cam.farClipPlane);
            bool named = (nearAt - farAt).magnitude > 90f;
            for (int plane = 0; plane < 2; plane++)
            {
                float z = plane == 0 ? cam.nearClipPlane : cam.farClipPlane;
                Vector3 at = eye + ahead * z;
                float size = HandleUtility.GetHandleSize(at) * 0.06f;
                Handles.color = Edge;
                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.Slider(at, ahead, size, Handles.DotHandleCap, 0f);
                if (EditorGUI.EndChangeCheck())
                {
                    float asked = Vector3.Dot(moved - eye, ahead);
                    Undo.RecordObject(cam, plane == 0 ? "Move Camera's Near Plane" : "Move Camera's Far Plane");
                    if (plane == 0) cam.nearClipPlane = Near(asked, cam.farClipPlane); else cam.farClipPlane = Far(asked, cam.nearClipPlane);
                    EditorUtility.SetDirty(cam);
                }
                // (The far plane's above its dot, the near plane's below: apart even when the dots are close.)
                if (named) Handles.Label(at + view.camera.transform.up * size * (plane == 0 ? -2.5f : 4f), (plane == 0 ? "Near " : "Far ") + Metres(z));
            }
            Handles.color = before;
        }
    }
}
#endif
