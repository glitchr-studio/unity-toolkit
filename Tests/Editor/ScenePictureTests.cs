using NUnit.Framework;
using Forge.Toolkit;
using UnityEngine;

namespace GlitchArt.Studio.Tests
{
    /// <summary>A picture without its background: what is taken from the view drawn on black and on white.</summary>
    public sealed class ScenePictureTests
    {
        private static readonly Color32 Black = new Color32(0, 0, 0, 255), White = new Color32(255, 255, 255, 255);

        [Test]
        public void WhatIsTheSameOnBothBackgroundsIsSolidAndWhatIsTheBackgroundIsClear()
        {
            var red = new Color32(200, 30, 20, 255);
            Color32[] picture = ScenePicture.Matte(new[] { red, Black }, new[] { red, White }, 2, 1, 1, false);
            Assert.That(picture[0], Is.EqualTo(red), "a solid pixel keeps its colour");
            Assert.That(picture[1].a, Is.EqualTo(0), "the background is clear");
        }

        [Test]
        public void WhatLetsHalfTheBackgroundThroughIsHalfThereInItsOwnColour()
        {
            // Pure green, half covering: on black half as bright, on white half the white added.
            Color32[] picture = ScenePicture.Matte(new[] { new Color32(0, 128, 0, 255) }, new[] { new Color32(127, 255, 127, 255) }, 1, 1, 1, false);
            Assert.That(picture[0].a, Is.InRange(127, 129), "half there");
            Assert.That(picture[0].g, Is.GreaterThanOrEqualTo(253), "in its full colour, not darkened by the black it was drawn on");
            Assert.That(picture[0].r, Is.LessThanOrEqualTo(2));
            Assert.That(picture[0].b, Is.LessThanOrEqualTo(2));
        }

        [Test]
        public void LightAddedToTheBackgroundIsKept()
        {
            // Additive blending: the same amount brighter on black; on white there is nothing left to add.
            Color32[] picture = ScenePicture.Matte(new[] { new Color32(0, 0, 100, 255) }, new[] { White }, 1, 1, 1, false);
            Assert.That(picture[0].a, Is.GreaterThan(0), "a glow is not lost");
            Assert.That(picture[0].b, Is.GreaterThan(picture[0].r), "and is still blue");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AnEdgeDrawnFinerIsAveragedIntoPartCover(bool linear)
        {
            // Two by two drawn for each pixel kept: the left half solid, the right half background.
            var blue = new Color32(10, 20, 220, 255);
            Color32[] onBlack = { blue, Black, blue, Black }, onWhite = { blue, White, blue, White };
            Color32[] picture = ScenePicture.Matte(onBlack, onWhite, 2, 2, 2, linear);
            Assert.That(picture.Length, Is.EqualTo(1));
            Assert.That(picture[0].a, Is.InRange(127, 129), "half covered");
            // The colour of what covers it, not mixed with either background.
            Assert.That(picture[0].r, Is.InRange(blue.r - 2, blue.r + 2));
            Assert.That(picture[0].g, Is.InRange(blue.g - 2, blue.g + 2));
            Assert.That(picture[0].b, Is.InRange(blue.b - 2, blue.b + 2));
        }

        [Test]
        public void AnSvgHoldsThePictureAtItsOwnSize()
        {
            string svg = ScenePicture.Svg(new byte[] { 1, 2, 3 }, 640, 480);
            Assert.That(svg, Does.Contain("viewBox=\"0 0 640 480\""));
            Assert.That(svg, Does.Contain("href=\"data:image/png;base64,AQID\""));
            Assert.That(() => System.Xml.Linq.XDocument.Parse(svg), Throws.Nothing, "well-formed");
        }

        [Test]
        public void WithoutAWhiteOneThePictureIsSolid()
        {
            var grey = new Color32(40, 50, 60, 255);
            Color32[] picture = ScenePicture.Matte(new[] { grey, Black }, null, 2, 1, 1, false);
            Assert.That(picture[0], Is.EqualTo(grey));
            Assert.That(picture[1], Is.EqualTo(Black), "the background as drawn");
        }

        [Test]
        public void AViewLookingThroughACameraHasItsPivotAsFarAheadAsWhatItLookedAt()
        {
            Vector3 eye = new Vector3(0f, 1f, -2f), ahead = Vector3.forward;
            Assert.That(HierarchyCameras.PivotAhead(eye, ahead, new Vector3(3f, 0f, 1f), 0.05f, 100f), Is.EqualTo(3f).Within(1e-4f), "ahead of the camera: that far along its way");
            Assert.That(HierarchyCameras.PivotAhead(eye, ahead, new Vector3(0f, 1f, -6f), 0.05f, 100f), Is.EqualTo(4f).Within(1e-4f), "behind it: as far as it is");
            Assert.That(HierarchyCameras.PivotAhead(eye, ahead, eye, 0.05f, 100f), Is.EqualTo(0.2f).Within(1e-4f), "at the camera: not there, a little ahead");
            Assert.That(HierarchyCameras.PivotAhead(eye, ahead, new Vector3(0f, 1f, 500f), 0.05f, 100f), Is.EqualTo(100f).Within(1e-4f), "no farther than the camera sees");
        }

        [Test]
        public void ACameraLookedThroughIsKnownByTheEyeBeingInItsPlaceAndLookingItsWay()
        {
            var cam = new GameObject("cam").transform; var eye = new GameObject("eye").transform;
            try
            {
                cam.SetPositionAndRotation(new Vector3(1f, 2f, 3f), Quaternion.Euler(20f, 40f, 0f));
                eye.SetPositionAndRotation(cam.position, cam.rotation);
                Assert.That(SceneCameraView.Within(cam, false, 0.05f, eye), Is.True, "in its place, its way");
                eye.position = cam.position - cam.forward * 5f;
                Assert.That(SceneCameraView.Within(cam, false, 0.05f, eye), Is.False, "behind it, with perspective: the camera is seen");
                Assert.That(SceneCameraView.Within(cam, true, 0.05f, eye), Is.True, "behind it on its line of sight, without: the same picture");
                eye.position = cam.position + cam.right * 0.5f;
                Assert.That(SceneCameraView.Within(cam, true, 0.05f, eye), Is.False, "beside it");
                eye.SetPositionAndRotation(cam.position, Quaternion.Euler(20f, 50f, 0f));
                Assert.That(SceneCameraView.Within(cam, false, 0.05f, eye), Is.False, "looking elsewhere");
            }
            finally { Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(eye.gameObject); }
        }
    }
}
