// OrbitCamera.cs
//
// A camera that orbits a target, created on demand: right-click in the Hierarchy > Orbit Camera (or GameObject >
// Orbit Camera; the object clicked becomes its target). It moves its own transform, in the Game view and in builds;
// the Scene view keeps Unity's camera. CameraTargetSelector can hand it the object clicked in the Game view.
//
//   Drag (left or right button)          turns round the target
//   Alt (Option) + drag, or middle drag  slides the point turned round across the view
//   Wheel                                comes closer or goes back
//
// With no target it turns round the point it looks at, Distance ahead. Pitch stays within the limit, so the view
// never flips over the top. In edit mode it keeps its pose on the target, so the Game view shows the framing.

using UnityEngine;

namespace GlitchArt.Studio
{
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    [AddComponentMenu("Glitch Art Studio/Orbit Camera")]
    public sealed class OrbitCamera : MonoBehaviour
    {
        [Tooltip("What the camera turns round. Empty: the point it looks at, Distance ahead.")]
        public Transform target;
        [Tooltip("From the target's position to the point turned round (a character's head height, say). Sliding the " +
                 "view moves it.")]
        public Vector3 targetOffset;
        [Min(0.01f)] public float distance = 10f;
        [Tooltip("Closest and farthest the wheel brings it.")]
        public Vector2 distanceLimits = new Vector2(0.5f, 1000f);
        [Tooltip("Round the vertical, degrees.")] public float yaw;
        [Tooltip("Up and down, degrees (positive looks down).")] public float pitch = 20f;
        [Range(0f, 89.9f)] public float pitchLimit = 85f;
        [Tooltip("Degrees per pixel dragged.")] public float turnSpeed = 0.25f;
        [Tooltip("Share of the distance per wheel notch.")] [Range(0.01f, 0.5f)] public float zoomSpeed = 0.1f;
        [Tooltip("Read the mouse. Off: only code moves it (Turn, Slide, Zoom).")] public bool mouseControl = true;

        [SerializeField, HideInInspector] Vector3 freePivot;   // the point turned round when there is no target

        Camera cam;
        int dragButton = -1;
        bool sliding;
        Vector2 lastPointer;

        Camera Cam => cam != null ? cam : cam = GetComponent<Camera>();

        /// <summary>The point the camera turns round, in the world.</summary>
        public Vector3 Pivot => (target != null ? target.position : freePivot) + targetOffset;

        /// <summary>Turns round the point at <paramref name="pivot"/> when there is no target.</summary>
        public void SetFreePivot(Vector3 pivot) => freePivot = pivot - targetOffset;

        /// <summary>Aims at <paramref name="newTarget"/>, keeping the camera's angles and distance.</summary>
        public void SetTarget(Transform newTarget)
        {
            if (newTarget == null && target != null) freePivot = target.position;   // keep turning round where it was
            target = newTarget;
            targetOffset = Vector3.zero;
            Apply();
        }

        /// <summary>Turns the view as a drag of so many pixels does.</summary>
        public void Turn(Vector2 pixels)
        {
            yaw += pixels.x * turnSpeed;
            pitch = Mathf.Clamp(pitch - pixels.y * turnSpeed, -pitchLimit, pitchLimit);
            Apply();
        }

        /// <summary>Slides the point turned round so that what is under the pointer stays under it.</summary>
        public void Slide(Vector2 pixels)
        {
            float perPixel = Cam.orthographic
                ? 2f * Cam.orthographicSize / Mathf.Max(1, Cam.pixelHeight)
                : 2f * distance * Mathf.Tan(0.5f * Cam.fieldOfView * Mathf.Deg2Rad) / Mathf.Max(1, Cam.pixelHeight);
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            targetOffset -= (rotation * Vector3.right * pixels.x + rotation * Vector3.up * pixels.y) * perPixel;
            Apply();
        }

        /// <summary>Comes closer (positive notches) or goes back.</summary>
        public void Zoom(float notches)
        {
            float before = distance;
            distance = Mathf.Clamp(distance * Mathf.Pow(1f - zoomSpeed, notches),
                                   Mathf.Max(0.01f, distanceLimits.x), Mathf.Max(distanceLimits.x, distanceLimits.y));
            // An orthographic view does not shrink with distance: its size follows the same factor.
            if (Cam.orthographic) Cam.orthographicSize = Mathf.Max(0.01f, Cam.orthographicSize * distance / before);
            Apply();
        }

        /// <summary>Puts the camera where its angles and distance say, looking at the point it turns round.</summary>
        public void Apply()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(Pivot - rotation * Vector3.forward * distance, rotation);
        }

        void Reset()
        {
            // Added by hand to a placed camera: keep its view, turning round the point it looks at.
            Vector3 e = transform.rotation.eulerAngles;
            pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, e.x), -pitchLimit, pitchLimit);
            yaw = e.y;
            freePivot = transform.position + transform.forward * distance;
        }

        void LateUpdate()
        {
            if (Application.isPlaying && mouseControl) ReadMouse();
            Apply();
        }

        void ReadMouse()
        {
            if (!PointerInput.Available) return;
            Vector2 pointer = PointerInput.Position;
            if (dragButton < 0)
            {
                for (int b = PointerInput.Left; b <= PointerInput.Middle; b++)
                {
                    if (!PointerInput.Pressed(b) || PointerInput.OverUI) continue;
                    dragButton = b;
                    sliding = b == PointerInput.Middle || PointerInput.Alt;
                    lastPointer = pointer;
                    break;
                }
            }
            else if (!PointerInput.Held(dragButton)) dragButton = -1;
            else
            {
                Vector2 delta = pointer - lastPointer;
                lastPointer = pointer;
                if (delta != Vector2.zero)
                {
                    if (sliding) Slide(delta);
                    else Turn(delta);
                }
            }

            float wheel = PointerInput.Wheel;
            if (wheel != 0f && !PointerInput.OverUI) Zoom(wheel);
        }
    }
}
