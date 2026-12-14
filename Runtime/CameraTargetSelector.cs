// CameraTargetSelector.cs
//
// Click an object in the Game view to select it, and the preferred camera attaches to it:
//
//   Orbit    the Orbit Camera turns round it (OrbitCamera.SetTarget)
//   Normal   an ordinary camera follows it, keeping the offset it had to it when it was clicked
//
// Only a click picks (pressed and released within a few pixels), so a drag stays the Orbit Camera's. A click on
// nothing deselects: the orbit keeps turning round where it was, the normal camera stops following. The object
// clicked is the one with a collider under the pointer (3D first, then 2D); its Rigidbody's object when it has one.
// Each kind only where the project has its physics module (Physics, Physics 2D): the toolkit does not bring them,
// and a project without one would not compile the code that names it.
// The preferred camera is the one enabled when both are set. Add it to any object (Add Component > Forge
// Studio > Camera Target Selector); on a camera's own object it fills itself in.

using UnityEngine;
using UnityEngine.Events;

namespace GlitchArt.Studio
{
    [AddComponentMenu("Forge Toolkit/Camera Target Selector")]
    public sealed class CameraTargetSelector : MonoBehaviour
    {
        public enum CameraMode { Orbit, Normal }

        [Tooltip("The camera that attaches to what is clicked.")]
        public CameraMode preferred = CameraMode.Orbit;
        [Tooltip("Used when the preferred camera is Orbit.")]
        public OrbitCamera orbitCamera;
        [Tooltip("Used when the preferred camera is Normal: it follows the object clicked.")]
        public Camera normalCamera;
        [Tooltip("Which objects a click can select.")]
        public LayerMask selectable = ~0;
        [Tooltip("Pixels a press may move and still count as a click.")]
        public float clickSlop = 6f;
        [Tooltip("Called with the object selected, or null when a click deselects.")]
        public UnityEvent<GameObject> onSelected = new UnityEvent<GameObject>();

        [SerializeField] GameObject selected;
        Vector3 followOffset;
        Vector2 pressedAt;
        bool pressing;
        CameraMode applied;

        /// <summary>The object the camera is attached to, or null.</summary>
        public GameObject Selected => selected;

        /// <summary>The camera that renders and picks: the preferred one.</summary>
        public Camera ActiveCamera => preferred == CameraMode.Orbit && orbitCamera != null ? orbitCamera.GetComponent<Camera>()
                                    : normalCamera != null ? normalCamera
                                    : orbitCamera != null ? orbitCamera.GetComponent<Camera>() : Camera.main;

        void Reset()
        {
            orbitCamera = GetComponent<OrbitCamera>();
            normalCamera = orbitCamera == null ? GetComponent<Camera>() : null;
            preferred = orbitCamera != null ? CameraMode.Orbit : CameraMode.Normal;
        }

        void OnEnable() => UsePreferred();

        /// <summary>Switches the preferred camera and attaches it to the current selection.</summary>
        public void SetPreferred(CameraMode mode)
        {
            preferred = mode;
            UsePreferred();
            Select(selected);
        }

        /// <summary>Selects what is under <paramref name="screenPoint"/> (pixels), or nothing; returns it.</summary>
        public GameObject SelectAt(Vector2 screenPoint)
        {
            Select(Pick(screenPoint));
            return selected;
        }

        /// <summary>Selects <paramref name="target"/> (null: nothing) and attaches the preferred camera to it.</summary>
        public void Select(GameObject target)
        {
            selected = target;
            if (preferred == CameraMode.Orbit && orbitCamera != null)
                orbitCamera.SetTarget(target != null ? target.transform : null);
            else if (normalCamera != null && target != null)
                followOffset = normalCamera.transform.position - target.transform.position;
            onSelected.Invoke(target);
        }

        GameObject Pick(Vector2 screenPoint)
        {
            Camera cam = ActiveCamera;
            if (cam == null) return null;
            Ray ray = cam.ScreenPointToRay(screenPoint);
#if GLITCHART_STUDIO_PHYSICS
            if (Physics.Raycast(ray, out RaycastHit hit, cam.farClipPlane, selectable, QueryTriggerInteraction.Ignore))
                return hit.rigidbody != null ? hit.rigidbody.gameObject : hit.collider.gameObject;
#endif
#if GLITCHART_STUDIO_PHYSICS2D
            Collider2D hit2D = Physics2D.GetRayIntersection(ray, cam.farClipPlane, selectable).collider;
            if (hit2D != null) return hit2D.attachedRigidbody != null ? hit2D.attachedRigidbody.gameObject : hit2D.gameObject;
#endif
            return null;
        }

        void UsePreferred()
        {
            // With both cameras set, only the preferred one renders and listens to the mouse.
            applied = preferred;
            if (orbitCamera == null || normalCamera == null || normalCamera.gameObject == orbitCamera.gameObject) return;
            bool orbit = preferred == CameraMode.Orbit;
            orbitCamera.GetComponent<Camera>().enabled = orbit;
            orbitCamera.enabled = orbit;
            normalCamera.enabled = !orbit;
        }

        void Update()
        {
            // A change made in the Inspector applies here (enabling cameras from OnValidate is not allowed).
            if (applied != preferred) SetPreferred(preferred);
            if (!Application.isPlaying || !PointerInput.Available) return;
            if (PointerInput.Pressed(PointerInput.Left) && !PointerInput.OverUI)
            {
                pressing = true;
                pressedAt = PointerInput.Position;
            }
            else if (pressing && PointerInput.Released(PointerInput.Left))
            {
                pressing = false;
                if ((PointerInput.Position - pressedAt).magnitude <= clickSlop) SelectAt(PointerInput.Position);
            }
        }

        void LateUpdate() => Follow();

        /// <summary>Keeps the normal camera at its offset from the selection (each frame, after the selection moved).</summary>
        public void Follow()
        {
            if (preferred == CameraMode.Normal && normalCamera != null && selected != null)
                normalCamera.transform.position = selected.transform.position + followOffset;
        }
    }
}
