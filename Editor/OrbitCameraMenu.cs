// OrbitCameraMenu.cs
//
// Right-click in the Hierarchy > Orbit Camera (also GameObject > Orbit Camera): a camera with an Orbit Camera
// component. The object right-clicked (else the selection) becomes its target, not its parent; it starts from the
// Scene view's angle and distance, so the Game view frames what the Scene view showed. One Undo step.

using GlitchArt.Studio;
using UnityEditor;
using UnityEngine;

public static class OrbitCameraMenu
{
    [MenuItem("GameObject/Orbit Camera", false, 10)]
    static void CreateMenu(MenuCommand command)
    {
        // With several objects selected, Unity calls a GameObject menu item once per object: create one camera.
        if (command.context != null && Selection.objects.Length > 1 && command.context != Selection.objects[0]) return;
        GameObject clicked = command.context as GameObject;
        Selection.activeGameObject = Create(clicked != null ? clicked.transform : Selection.activeTransform).gameObject;
    }

    /// <summary>Creates an Orbit Camera turning round <paramref name="target"/> (null: round the point the Scene view
    /// looks at), posed as the Scene view is.</summary>
    public static OrbitCamera Create(Transform target)
    {
        var go = new GameObject("Orbit Camera", typeof(Camera), typeof(OrbitCamera));
        Undo.RegisterCreatedObjectUndo(go, "Create Orbit Camera");
        var orbit = go.GetComponent<OrbitCamera>();
        orbit.target = target;

        SceneView view = SceneView.lastActiveSceneView;
        if (view != null)
        {
            Vector3 angles = view.rotation.eulerAngles;
            orbit.pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, angles.x), -orbit.pitchLimit, orbit.pitchLimit);
            orbit.yaw = angles.y;
            if (target == null) orbit.SetFreePivot(view.pivot);
            Vector3 eye = view.camera != null ? view.camera.transform.position : view.pivot - view.rotation * Vector3.forward * view.cameraDistance;
            orbit.distance = Mathf.Max(orbit.distanceLimits.x, Vector3.Distance(eye, orbit.Pivot));
        }
        else if (target == null) orbit.SetFreePivot(Vector3.zero);

        orbit.Apply();
        return orbit;
    }
}
