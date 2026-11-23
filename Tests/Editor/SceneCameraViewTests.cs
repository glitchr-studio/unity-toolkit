using GlitchArt.Studio;
using NUnit.Framework;
using UnityEngine;

namespace GlitchArt.Studio.Tests
{
    /// <summary>A camera in the Scene view: the corners of the view filled when it is selected, its planes' limits, its model.</summary>
    public sealed class SceneCameraViewTests
    {
        GameObject root;

        [SetUp] public void SetUp() => root = new GameObject("__SceneCameraViewTests", typeof(Camera)) { hideFlags = HideFlags.DontSave };
        [TearDown] public void TearDown() => Object.DestroyImmediate(root);

        [Test]
        public void AViewsCornersAreOnItsNearAndFarPlanesAndAsWideAsItsAngleSays()
        {
            var cam = root.GetComponent<Camera>();
            cam.transform.SetPositionAndRotation(new Vector3(3f, 1f, -2f), Quaternion.Euler(10f, 40f, 0f));
            cam.fieldOfView = 60f; cam.aspect = 2f; cam.nearClipPlane = 0.5f; cam.farClipPlane = 20f;
            var c = SceneCameraView.Corners(cam);
            Assert.AreEqual(8, c.Length);
            for (int i = 0; i < 8; i++)
            {
                Vector3 local = cam.transform.InverseTransformPoint(c[i]);
                float z = i < 4 ? 0.5f : 20f, half = z * Mathf.Tan(30f * Mathf.Deg2Rad);
                Assert.AreEqual(z, local.z, 1e-3f, "on its plane");
                Assert.AreEqual(half, Mathf.Abs(local.y), 1e-3f, "half its height there");
                Assert.AreEqual(half * 2f, Mathf.Abs(local.x), 2e-3f, "twice as wide as high");
            }
        }

        [Test]
        public void AViewWithNoPerspectiveIsABox()
        {
            var cam = root.GetComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = 3f; cam.aspect = 1.5f; cam.nearClipPlane = 1f; cam.farClipPlane = 9f;
            var c = SceneCameraView.Corners(cam);
            for (int i = 0; i < 4; i++)
            {
                Vector3 near = cam.transform.InverseTransformPoint(c[i]), far = cam.transform.InverseTransformPoint(c[i + 4]);
                Assert.AreEqual(near.x, far.x, 1e-4f); Assert.AreEqual(near.y, far.y, 1e-4f);
                Assert.AreEqual(3f, Mathf.Abs(near.y), 1e-4f); Assert.AreEqual(4.5f, Mathf.Abs(near.x), 1e-4f);
                Assert.AreEqual(1f, near.z, 1e-4f); Assert.AreEqual(9f, far.z, 1e-4f);
            }
        }

        [Test]
        public void AScaledCamerasViewIsNotScaled()
        {
            var cam = root.GetComponent<Camera>();
            cam.transform.localScale = new Vector3(3f, 3f, 3f); cam.nearClipPlane = 1f; cam.farClipPlane = 5f;
            var c = SceneCameraView.Corners(cam);
            Assert.AreEqual(5f, Vector3.Dot(c[4] - cam.transform.position, cam.transform.forward), 1e-4f);
        }

        [Test]
        public void APlaneDraggedStaysInFrontOfTheCameraAndTheNearBeforeTheFar()
        {
            Assert.AreEqual(SceneCameraView.Least, SceneCameraView.Near(-4f, 100f));
            Assert.AreEqual(2f, SceneCameraView.Near(2f, 100f));
            Assert.AreEqual(100f - SceneCameraView.Least, SceneCameraView.Near(500f, 100f), 1e-4f);
            Assert.AreEqual(0.3f + SceneCameraView.Least, SceneCameraView.Far(0.1f, 0.3f), 1e-5f);
            Assert.AreEqual(40f, SceneCameraView.Far(40f, 0.3f));
            Assert.AreEqual("0.3", SceneCameraView.Metres(0.3f)); Assert.AreEqual("12.5", SceneCameraView.Metres(12.52f)); Assert.AreEqual("18824", SceneCameraView.Metres(18823.69f));
        }

        [Test]
        public void TheToolkitsModelIsReadAndFitted()
        {
            var parts = SceneCameraView.Parts(SceneCameraView.DefaultModel);
            var kinds = new System.Collections.Generic.HashSet<SceneCameraView.Kind>();
            Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
            foreach (var part in parts)
            {
                kinds.Add(part.kind);
                foreach (var v in part.mesh.vertices) { var p = part.place.MultiplyPoint3x4(v); low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
            }
            Assert.AreEqual(3, kinds.Count, "a body, dark parts and glass");
            Assert.AreEqual(0f, high.z, 1e-3f, "its front where the camera is");
            Assert.AreEqual(SceneCameraView.Length, high.z - low.z, 1e-3f);
        }
    }
}
