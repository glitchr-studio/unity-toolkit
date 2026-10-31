using GlitchArt.Studio;
using NUnit.Framework;
using UnityEngine;

namespace GlitchArt.Studio.Tests
{
    /// <summary>The Orbit Camera, the right-click menu that creates it, and the selector that hands it a target.</summary>
    public sealed class OrbitCameraTests
    {
        GameObject root;

        [SetUp] public void SetUp() => root = new GameObject("__OrbitCameraTests") { hideFlags = HideFlags.DontSave };
        [TearDown] public void TearDown() => Object.DestroyImmediate(root);

        T Make<T>(string name, params System.Type[] components) where T : Component
        {
            var go = new GameObject(name, components) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(root.transform);
            return go.GetComponent<T>();
        }

        OrbitCamera Orbit(Transform target)
        {
            var orbit = Make<OrbitCamera>("Orbit Camera", typeof(Camera), typeof(OrbitCamera));
            orbit.target = target;
            orbit.distance = 10f;
            orbit.yaw = 30f;
            orbit.pitch = 20f;
            orbit.Apply();
            return orbit;
        }

        static void Near(Vector3 expected, Vector3 actual, float tolerance = 1e-3f) =>
            Assert.That((expected - actual).magnitude, Is.LessThan(tolerance), $"expected {expected}, got {actual}");

        [Test]
        public void TheCameraLooksAtTheTargetFromItsDistance()
        {
            var target = Make<Transform>("Target");
            target.position = new Vector3(3f, 1f, -2f);
            var orbit = Orbit(target);

            Assert.That(Vector3.Distance(orbit.transform.position, target.position), Is.EqualTo(10f).Within(1e-3f));
            Near((target.position - orbit.transform.position).normalized, orbit.transform.forward);
        }

        [Test]
        public void TurningKeepsTheTargetCentredAndAsFar()
        {
            var target = Make<Transform>("Target");
            target.position = new Vector3(3f, 1f, -2f);
            var orbit = Orbit(target);

            orbit.Turn(new Vector2(120f, -40f));

            Assert.That(orbit.yaw, Is.EqualTo(30f + 120f * orbit.turnSpeed).Within(1e-4f));
            Assert.That(orbit.pitch, Is.EqualTo(20f + 40f * orbit.turnSpeed).Within(1e-4f));
            Assert.That(Vector3.Distance(orbit.transform.position, target.position), Is.EqualTo(10f).Within(1e-3f));
            Near((target.position - orbit.transform.position).normalized, orbit.transform.forward);
        }

        [Test]
        public void PitchStopsAtItsLimit()
        {
            var orbit = Orbit(Make<Transform>("Target"));
            orbit.Turn(new Vector2(0f, -100000f));
            Assert.That(orbit.pitch, Is.EqualTo(orbit.pitchLimit).Within(1e-4f));
        }

        [Test]
        public void TheWheelComesCloserWithinItsLimits()
        {
            var orbit = Orbit(Make<Transform>("Target"));
            orbit.Zoom(1f);
            Assert.That(orbit.distance, Is.EqualTo(10f * (1f - orbit.zoomSpeed)).Within(1e-4f));
            orbit.Zoom(1000f);
            Assert.That(orbit.distance, Is.EqualTo(orbit.distanceLimits.x).Within(1e-4f));
        }

        [Test]
        public void SlidingMovesThePointTurnedRoundNotTheAngle()
        {
            var target = Make<Transform>("Target");
            var orbit = Orbit(target);
            Quaternion before = orbit.transform.rotation;

            orbit.Slide(new Vector2(50f, 0f));

            Assert.That(Quaternion.Angle(before, orbit.transform.rotation), Is.LessThan(1e-3f));
            Assert.That(orbit.targetOffset.magnitude, Is.GreaterThan(0f));
            Near(orbit.Pivot - orbit.transform.forward * orbit.distance, orbit.transform.position);
        }

        [Test]
        public void TheMenuCreatesACameraTurningRoundTheObjectClicked()
        {
            var target = Make<Transform>("Clicked");
            target.position = new Vector3(5f, 0f, 5f);

            OrbitCamera orbit = OrbitCameraMenu.Create(target);
            orbit.gameObject.hideFlags = HideFlags.DontSave;
            orbit.transform.SetParent(root.transform);

            Assert.That(orbit.GetComponent<Camera>(), Is.Not.Null);
            Assert.That(orbit.target, Is.SameAs(target), "the clicked object is the target");
            Assert.That(target.parent, Is.SameAs(root.transform), "and not the camera's parent");
            Near((target.position - orbit.transform.position).normalized, orbit.transform.forward);
        }

        [Test]
        public void ClickingAnObjectAttachesTheOrbitCamera()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.hideFlags = HideFlags.DontSave;
            cube.transform.SetParent(root.transform);
            cube.transform.position = new Vector3(0f, 0f, 10f);
            Physics.SyncTransforms();

            var orbit = Orbit(null);
            orbit.SetFreePivot(new Vector3(0f, 0f, 10f));
            orbit.yaw = 0f; orbit.pitch = 0f; orbit.Apply();
            var selector = Make<CameraTargetSelector>("Selector", typeof(CameraTargetSelector));
            selector.orbitCamera = orbit;
            selector.preferred = CameraTargetSelector.CameraMode.Orbit;

            Camera cam = orbit.GetComponent<Camera>();
            Vector2 onCube = cam.WorldToScreenPoint(cube.transform.position);
            Assert.That(selector.SelectAt(onCube), Is.SameAs(cube));
            Assert.That(orbit.target, Is.SameAs(cube.transform));

            Assert.That(selector.SelectAt(new Vector2(1f, 1f)), Is.Null, "a click on nothing deselects");
            Assert.That(orbit.target, Is.Null);
        }

        [Test]
        public void TheNormalCameraFollowsTheObjectAtItsOffset()
        {
            var thing = Make<Transform>("Thing");
            var cam = Make<Camera>("Normal Camera", typeof(Camera));
            cam.transform.position = new Vector3(0f, 5f, -10f);
            var selector = Make<CameraTargetSelector>("Selector", typeof(CameraTargetSelector));
            selector.normalCamera = cam;
            selector.preferred = CameraTargetSelector.CameraMode.Normal;

            selector.Select(thing.gameObject);
            thing.position += new Vector3(2f, 0f, 3f);
            selector.Follow();

            Near(new Vector3(2f, 5f, -7f), cam.transform.position);
        }
    }
}
