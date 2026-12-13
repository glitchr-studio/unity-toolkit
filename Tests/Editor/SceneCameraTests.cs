using GlitchArt.Studio;
using NUnit.Framework;
using UnityEngine;

public class SceneCameraTests
{
    [Test]
    public void OrbitalTurnsAndSceneSlidesAndOptionSwapsThem()
    {
        Assert.IsFalse(SceneCamera.Turns(SceneCameraMode.Scene, false));
        Assert.IsTrue(SceneCamera.Turns(SceneCameraMode.Scene, true));
        Assert.IsTrue(SceneCamera.Turns(SceneCameraMode.Orbital, false));
        Assert.IsFalse(SceneCamera.Turns(SceneCameraMode.Orbital, true));
    }

    [Test]
    public void AZoomKeepsThePointUnderThePointerWhereItIs()
    {
        var pivot = new Vector3(3f, 1f, -2f); float size = 10f;
        var point = new Vector3(7f, -1f, 4f);
        SceneCamera.ZoomAbout(pivot, size, point, 0.5f, out var newPivot, out float newSize);
        Assert.AreEqual(5f, newSize, 1e-5f);
        // The point's place in the view, in view sizes, is unchanged: it stays under the pointer.
        Assert.Less(((point - newPivot) / newSize - (point - pivot) / size).magnitude, 1e-5f);
        // In and out again is where it began.
        SceneCamera.ZoomAbout(newPivot, newSize, point, 2f, out var back, out float backSize);
        Assert.Less((back - pivot).magnitude, 1e-4f);
        Assert.AreEqual(size, backSize, 1e-4f);
    }

    [Test]
    public void CloseToAWallAZoomStepIsSmall()
    {
        // The eye 0.2 from a wall and 50 from it: the same wheel step moves the pivot a hundredth as far.
        var wall = Vector3.zero;
        SceneCamera.ZoomAbout(new Vector3(0f, 0f, -0.2f), 1f, wall, 0.9f, out var near, out _);
        SceneCamera.ZoomAbout(new Vector3(0f, 0f, -50f), 1f, wall, 0.9f, out var far, out _);
        Assert.AreEqual(0.02f, (near - new Vector3(0f, 0f, -0.2f)).magnitude, 1e-4f);
        Assert.AreEqual(5f, (far - new Vector3(0f, 0f, -50f)).magnitude, 1e-3f);
    }

    // A view looking along +z, its eye twice its size back from its pivot.
    static Vector3 EyeOf(Vector3 pivot, float size) => pivot - Vector3.forward * 2f * size;

    [Test]
    public void FarFromThePointAWheelStepIsAPlainZoom()
    {
        var pivot = new Vector3(0f, 0f, -10f); float size = 5f;
        var point = new Vector3(1f, 0f, 20f);
        SceneCamera.ZoomAbout(pivot, size, point, 0.8f, out var zoomed, out float zoomedSize);
        SceneCamera.ZoomThrough(pivot, size, Quaternion.identity, 2f * size, point, 0.8f, 0.5f, out var through, out float throughSize);
        // The eye where a plain zoom puts it: the point under the pointer as before.
        Assert.Less((EyeOf(through, throughSize) - EyeOf(zoomed, zoomedSize)).magnitude, 1e-4f);
        // The pivot at the point's depth.
        Assert.AreEqual(point.z, through.z, 1e-4f);
    }

    [Test]
    public void AWheelHeldOnGoesThroughWhatItClosesInOnToWhatIsBeyond()
    {
        // Walls ahead along z, every 100 from 0; the eye 50 before the first. A step closes in on the nearest wall
        // still ahead of the eye, as on what the pointer is on.
        var pivot = new Vector3(0f, 0f, -30f); float size = 10f;
        float last = EyeOf(pivot, size).z;
        for (int i = 0; i < 600; i++)
        {
            float eye = EyeOf(pivot, size).z;
            var point = new Vector3(0f, 0f, 100f * (Mathf.Floor(eye / 100f) + 1f));
            SceneCamera.ZoomThrough(pivot, size, Quaternion.identity, 2f * size, point, 0.87f, 0.5f, out pivot, out size);
            Assert.GreaterOrEqual(EyeOf(pivot, size).z, last - 1e-4f, "it never backs off");
            last = EyeOf(pivot, size).z;
        }
        Assert.Greater(last, 300f, "through wall after wall");
        Assert.GreaterOrEqual(size, 0.25f - 1e-4f, "the size kept from dwindling: never under the pivot's least depth over the eye's share");
    }

    [Test]
    public void SteppingOutAboutAFarPointKeepsTheViewNearTheScene()
    {
        // A sky's box 400 units behind what is seen: twenty steps out once took the pivot beyond 1e8.
        var pivot = Vector3.zero; float size = 10f; var sky = new Vector3(300f, 100f, 400f);
        for (int i = 0; i < 60; i++) SceneCamera.ZoomAbout(pivot, size, sky, 2f, out pivot, out size);
        Assert.AreEqual(SceneCamera.LargestSize, size, 1f, "the size stops");
        Assert.Less(pivot.magnitude, 5f * SceneCamera.LargestSize, "and the pivot stays within a few sizes of the scene");
    }

    [Test]
    public void ATurnGoesRoundTheContactPointAtTheSameDistance()
    {
        var centre = new Vector3(2f, 0f, 5f);
        var pivot = new Vector3(0f, 3f, 0f);
        var rotation = Quaternion.Euler(30f, 20f, 0f);
        SceneCamera.TurnRound(pivot, rotation, new Vector2(120f, -40f), centre, out var newPivot, out var newRotation);
        Assert.AreEqual((pivot - centre).magnitude, (newPivot - centre).magnitude, 1e-4f);
        // The centre keeps its place in the view: its offset from the pivot, seen from the view, is the same.
        var seenBefore = Quaternion.Inverse(rotation) * (centre - pivot);
        var seenAfter = Quaternion.Inverse(newRotation) * (centre - newPivot);
        Assert.Less((seenBefore - seenAfter).magnitude, 1e-3f);
        // No roll: the view's right stays level.
        Assert.AreEqual(0f, (newRotation * Vector3.right).y, 1e-4f);
    }

    [Test]
    public void AFlatThingIsTurnedRoundItsNormal()
    {
        // A sheet lying on the ground, a wall standing, a cube: flat, flat, not flat.
        var view = Quaternion.Euler(30f, 20f, 0f);
        Assert.IsTrue(SceneCamera.FlatNormal(new Bounds(Vector3.zero, new Vector3(12f, 1.5f, 8f)), view, out var up));
        Assert.Less((up - Vector3.up).magnitude, 1e-5f);
        Assert.IsTrue(SceneCamera.FlatNormal(new Bounds(Vector3.zero, new Vector3(10f, 6f, 0f)), view, out var wall));
        Assert.Less((wall - Vector3.back).magnitude, 1e-5f, "a wall's normal is on the side the view is on");
        Assert.IsFalse(SceneCamera.FlatNormal(new Bounds(Vector3.zero, new Vector3(2f, 1.5f, 2f)), view, out _));
        // What lies is turned round its normal, what stands round the world's up (a cloth hanging, a wall).
        Assert.Less((SceneCamera.TurntableAxis(up) - Vector3.up).magnitude, 1e-5f);
        Assert.Less((SceneCamera.TurntableAxis(wall) - Vector3.up).magnitude, 1e-5f, "a standing sheet turns round the world's up");
        var tilted = Quaternion.Euler(30f, 0f, 0f) * Vector3.up;
        Assert.Less((SceneCamera.TurntableAxis(tilted) - tilted).magnitude, 1e-5f, "a board tilted 30 degrees still turns round its normal");
        // A sideways drag over the wall goes round it: the eye stays as high, the picture does not roll (its right
        // stays level), and the eye comes to the wall's side.
        var pivot = new Vector3(1f, 2f, 0f);
        var rotation = Quaternion.Euler(10f, 15f, 0f);
        Vector3 Eye(Vector3 p, Quaternion r) => p - r * Vector3.forward * 10f;
        SceneCamera.TurnRound(pivot, rotation, new Vector2(150f, 0f), Vector3.zero, out var newPivot, out var newRotation, false, SceneCamera.TurntableAxis(wall));
        Assert.AreEqual(Eye(pivot, rotation).y, Eye(newPivot, newRotation).y, 1e-3f);
        Assert.AreEqual(0f, (newRotation * Vector3.right).y, 1e-4f, "no roll");
        Assert.Greater(Mathf.Abs(Vector3.Dot(Eye(newPivot, newRotation), wall) - Vector3.Dot(Eye(pivot, rotation), wall)), 0.5f, "the eye goes round the wall");
        Assert.Greater(Quaternion.Angle(rotation, newRotation), 10f);
    }

    [Test]
    public void ATurnNeverRollsThePictureNorEndsUpsideDown()
    {
        // Dragged every way for a long time, the view's right stays level and its up keeps pointing up.
        var pivot = new Vector3(1f, 2f, 0f);
        var rotation = Quaternion.Euler(20f, 15f, 0f);
        var drags = new[] { new Vector2(40f, 25f), new Vector2(-15f, 60f), new Vector2(70f, -80f), new Vector2(-55f, -35f) };
        for (int i = 0; i < 400; i++)
        {
            SceneCamera.TurnRound(pivot, rotation, drags[i % drags.Length], Vector3.zero, out pivot, out rotation);
            Assert.AreEqual(0f, (rotation * Vector3.right).y, 1e-3f, "no roll");
            Assert.Greater((rotation * Vector3.up).y, 0f, "never upside down");
        }
    }

    [Test]
    public void TheSceneCameraStaysOverTheScene()
    {
        // An eye that a move would take under the floor is lifted back onto it; one over it is left alone; one already
        // under it is kept from going lower, not pushed up.
        var pivot = new Vector3(0f, 1f, 0f);
        Assert.AreEqual(1.5f, SceneCamera.KeptOver(pivot, new Vector3(0f, 2f, -5f), new Vector3(0f, -0.5f, -5f), 0f).y, 1e-5f);
        Assert.AreEqual(1f, SceneCamera.KeptOver(pivot, new Vector3(0f, 2f, -5f), new Vector3(0f, 0.5f, -5f), 0f).y, 1e-5f);
        Assert.AreEqual(1.25f, SceneCamera.KeptOver(pivot, new Vector3(0f, -1f, -5f), new Vector3(0f, -1.25f, -5f), 0f).y, 1e-5f);
        Assert.AreEqual(1f, SceneCamera.KeptOver(pivot, new Vector3(0f, -1f, -5f), new Vector3(0f, -0.5f, -5f), 0f).y, 1e-5f);
    }

    [Test]
    public void AClickComesBackToTheLevelThatWasLeft()
    {
        // A map, its tiles, a tile's mesh; and something else in the scene.
        var map = new GameObject("map") { hideFlags = HideFlags.HideAndDontSave }.transform;
        var other = new GameObject("other") { hideFlags = HideFlags.HideAndDontSave }.transform;
        try
        {
            Transform Child(string name, Transform parent) { var t = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave }.transform; t.SetParent(parent); return t; }
            var tiles = Child("tiles", map);
            Transform a = Child("a", tiles), b = Child("b", tiles), aMesh = Child("mesh", a), bMesh = Child("mesh", b);
            // Tile a was selected; the selection left the map. A click on a (its mesh) selects a again, one on b selects b.
            Assert.AreSame(a, SceneCamera.Back(a, aMesh));
            Assert.AreSame(b, SceneCamera.Back(a, bMesh));
            // Nothing remembered there, or remembered elsewhere: the top object, as a first click.
            Assert.AreSame(map, SceneCamera.Back(null, bMesh));
            Assert.AreSame(map, SceneCamera.Back(other, bMesh));
        }
        finally { Object.DestroyImmediate(map.gameObject); Object.DestroyImmediate(other.gameObject); }
    }

    [Test]
    public void ATurnNeverTipsOverThePole()
    {
        var rotation = Quaternion.Euler(80f, 0f, 0f);
        var pivot = Vector3.zero;
        for (int i = 0; i < 40; i++) SceneCamera.TurnRound(pivot, rotation, new Vector2(0f, 30f), Vector3.zero, out pivot, out rotation);
        Assert.Greater((rotation * Vector3.up).y, 0f, "the view is not upside down");
        Assert.Less(Mathf.Abs((rotation * Vector3.forward).y), 0.9999f);
    }

    [Test]
    public void AFreeTurnGoesAllTheWayRound()
    {
        // 360 degrees of drag upward, in steps (0.25 degree a point): over the top, under the bottom, back where it was.
        var rotation = Quaternion.Euler(30f, 20f, 0f);
        var start = rotation;
        var pivot = new Vector3(0f, 0f, -10f);
        float tilted = 0f, lowestUp = 1f;
        for (int i = 0; i < 48; i++)
        {
            SceneCamera.TurnRound(pivot, rotation, new Vector2(0f, 30f), Vector3.zero, out pivot, out rotation, free: true);
            tilted += 7.5f;
            lowestUp = Mathf.Min(lowestUp, (rotation * Vector3.up).y);
        }
        Assert.AreEqual(360f, tilted);
        Assert.Less(lowestUp, -0.9f, "it went upside down on the way round");
        Assert.Less(Quaternion.Angle(start, rotation), 0.01f, "and came back where it was");
        Assert.AreEqual(10f, pivot.magnitude, 1e-3f, "at the same distance from the centre");
    }

    [Test]
    public void AViewAtThePoleCanTiltBackDown()
    {
        // Looking straight down (as after laying a face flat): past the stop, a tilt either way.
        var down = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        var pivot = new Vector3(0f, 10f, 0f);
        SceneCamera.TurnRound(pivot, down, new Vector2(0f, 40f), Vector3.zero, out _, out var up);
        SceneCamera.TurnRound(pivot, down, new Vector2(0f, -40f), Vector3.zero, out _, out var other);
        // A 40-point drag is 10 degrees: one of the two ways leaves the pole by that much (the old stop refused both).
        float off = Mathf.Max(Vector3.Angle(up * Vector3.forward, Vector3.down), Vector3.Angle(other * Vector3.forward, Vector3.down));
        Assert.AreEqual(10f, off, 0.1f);
    }

    [Test]
    public void TheAngleIsSetBackToTopDownOrIsometric()
    {
        // From an angle of its own: isometric, the heading kept.
        var some = Quaternion.Euler(60f, 70f, 0f);
        var iso = SceneCamera.ResetRotation(some, Vector3.up);
        var forward = iso * Vector3.forward;
        Assert.AreEqual(35.26f, Vector3.Angle(forward, Vector3.ProjectOnPlane(forward, Vector3.up)), 0.05f, "35.26 degrees down");
        Assert.AreEqual(70f, Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up)).eulerAngles.y, 0.05f, "heading kept");
        Assert.AreEqual(0f, (iso * Vector3.right).y, 1e-4f, "no roll");
        // Already isometric: straight down.
        var down = SceneCamera.ResetRotation(iso, Vector3.up);
        Assert.Less(Vector3.Angle(down * Vector3.forward, Vector3.down), 0.01f);
        // Round a tilted up (a tile on a globe): isometric to that up.
        var tileUp = new Vector3(0.6f, 0.8f, 0f);
        var onTile = SceneCamera.ResetRotation(some, tileUp) * Vector3.forward;
        Assert.AreEqual(90f + 35.26f, Vector3.Angle(onTile, tileUp), 0.05f);
    }

    [Test]
    public void TheNamedViewsLookTheWayTheySay()
    {
        Assert.Less(Vector3.Angle(SceneCamera.ViewRotation(SceneViewAction.Top) * Vector3.forward, Vector3.down), 0.01f);
        var iso = SceneCamera.ViewRotation(SceneViewAction.Isometric) * Vector3.forward;
        Assert.AreEqual(35.26f, Vector3.Angle(iso, Vector3.ProjectOnPlane(iso, Vector3.up)), 0.05f);
        var tilted = SceneCamera.ViewRotation(SceneViewAction.Perspective) * Vector3.forward;
        Assert.AreEqual(30f, Vector3.Angle(tilted, Vector3.ProjectOnPlane(tilted, Vector3.up)), 0.05f);
        // A package's view is asked first, and its 2D answer is the one given.
        int asked = 0;
        SceneCamera.ViewsWith((view, action) => { asked++; return false; }, view => null);
        Assert.IsFalse(SceneCamera.Is2D(null));
        Assert.AreEqual(0, asked);
    }

    [Test]
    public void OrbitalWithNothingSelectedSlides()
    {
        Assert.AreEqual(SceneCameraMode.Scene, SceneCamera.Effective(SceneCameraMode.Orbital, false, false), "nothing selected: the Scene camera");
        Assert.AreEqual(SceneCameraMode.Orbital, SceneCamera.Effective(SceneCameraMode.Orbital, false, true), "something selected: it orbits");
        Assert.AreEqual(SceneCameraMode.Orbital, SceneCamera.Effective(SceneCameraMode.Scene, true, true), "a globe's centre: orbits whatever the mode");
        Assert.AreEqual(SceneCameraMode.Scene, SceneCamera.Effective(SceneCameraMode.Scene, false, true));
        Assert.AreEqual(SceneCameraMode.Default, SceneCamera.Effective(SceneCameraMode.Default, false, false));
    }

    [Test]
    public void LaidFlatTheViewLooksStraightAtTheFaceWithoutSpinning()
    {
        // A face tilted on a globe, seen from a view turned some other way.
        var normal = new Vector3(0.3f, 0.8f, -0.5f).normalized;
        var current = Quaternion.Euler(35f, 60f, 0f);
        var flat = SceneCamera.FlatRotation(normal, current);
        Assert.Less(Vector3.Angle(flat * Vector3.forward, -normal), 0.01f, "straight at the face");
        // Its up is the old up brought onto the face's plane: as little turn of the picture as can be.
        var expectedUp = Vector3.ProjectOnPlane(current * Vector3.up, normal).normalized;
        Assert.Less(Vector3.Angle(flat * Vector3.up, expectedUp), 0.01f);
        // Looking along the old up itself: still a valid view.
        var straightDown = SceneCamera.FlatRotation(current * Vector3.up, current);
        Assert.Less(Vector3.Angle(straightDown * Vector3.forward, -(current * Vector3.up)), 0.01f);
    }

    [Test]
    public void AClickNeverSelectsWhatTheHierarchyDoesNotList()
    {
        // A detector, a part of it, and the meshes the part is drawn with, kept out of the Hierarchy.
        var detector = new GameObject("Detector").transform;
        var part = Child(detector, "Part"); var mesh = Child(part, "Mesh");
        mesh.gameObject.hideFlags = HideFlags.HideInHierarchy;
        var hidden = new GameObject("Hidden") { hideFlags = HideFlags.HideInHierarchy }.transform; var inside = Child(hidden, "Inside");
        try
        {
            Assert.AreSame(part, SceneCamera.Listed(mesh), "the mesh stands for its part");
            Assert.AreSame(detector, SceneCamera.Deeper(null, mesh), "first the top object");
            Assert.AreSame(part, SceneCamera.Deeper(detector, mesh), "then the part");
            Assert.AreSame(part, SceneCamera.Deeper(part, mesh), "and no further: not the mesh");
            Assert.AreSame(part, SceneCamera.Back(mesh, mesh), "a mesh remembered is its part");
            Assert.AreSame(inside, SceneCamera.Listed(inside), "an object kept out whole is still itself");
        }
        finally { Object.DestroyImmediate(detector.gameObject); Object.DestroyImmediate(hidden.gameObject); }
    }

    [Test]
    public void AClickSelectsTheTopObjectThenGoesDownALevelAtATime()
    {
        var root = new GameObject("Castle").transform;
        var tower = Child(root, "Tower"); var roof = Child(tower, "Roof"); var flag = Child(roof, "Flag");
        var wall = Child(root, "Wall"); var gate = Child(wall, "Gate");
        var other = new GameObject("Tree").transform; var leaf = Child(other, "Leaf");
        try
        {
            Assert.AreSame(root, SceneCamera.Deeper(null, flag), "nothing selected: the top object");
            Assert.AreSame(tower, SceneCamera.Deeper(root, flag), "then one level down");
            Assert.AreSame(roof, SceneCamera.Deeper(tower, flag));
            Assert.AreSame(flag, SceneCamera.Deeper(roof, flag));
            Assert.AreSame(flag, SceneCamera.Deeper(flag, flag), "the lowest stays");
            Assert.AreSame(wall, SceneCamera.Deeper(roof, gate), "another branch: the neighbour where they part");
            Assert.AreSame(tower, SceneCamera.Deeper(flag, tower), "the selection's own parent");
            Assert.AreSame(other, SceneCamera.Deeper(flag, leaf), "another object: its top");
            Assert.IsNull(SceneCamera.Deeper(flag, null));
            Assert.AreSame(roof, SceneCamera.Shallower(flag), "Shift + click: back up a level");
            Assert.AreSame(root, SceneCamera.Shallower(tower));
            Assert.AreSame(root, SceneCamera.Shallower(root), "the top object stays");
            Assert.IsNull(SceneCamera.Shallower(null));
        }
        finally { Object.DestroyImmediate(root.gameObject); Object.DestroyImmediate(other.gameObject); }
    }

    [Test]
    public void APointIsMeasuredFromASegmentNotItsLine()
    {
        Assert.AreEqual(3f, SceneCamera.DistanceToSegment(new Vector2(5f, 3f), Vector2.zero, new Vector2(10f, 0f)), 1e-5f);
        Assert.AreEqual(5f, SceneCamera.DistanceToSegment(new Vector2(13f, 4f), Vector2.zero, new Vector2(10f, 0f)), 1e-5f);
        Assert.AreEqual(2f, SceneCamera.DistanceToSegment(new Vector2(0f, 2f), Vector2.zero, Vector2.zero), 1e-5f);
    }

    [Test]
    public void TheWelcomePageHasItsLogoForBothSkinsAndNamesASource()
    {
        const string logo = "Packages/io.glitchr.toolkit/Editor/Images/GlitchArtToolkitLogo";
        Assert.IsNotNull(UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(logo + ".png"));
        Assert.IsNotNull(UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(logo + "-White.png"));
        Assert.AreEqual("unknown", WelcomeWindow.Source(null));
        Assert.IsTrue(typeof(WelcomeWindow).IsAssignableFrom(typeof(ToolkitWelcome)));
    }

    static Transform Child(Transform parent, string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }
}
