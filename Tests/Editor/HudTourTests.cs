using System.Collections.Generic;
using Forge.Toolkit;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace GlitchArt.Studio.Tests
{
    /// <summary>The step tour, the JSON tour, the player bar and the Learn link between them (edit mode).</summary>
    public class HudTourTests
    {
        // A tour of three steps that records the steps it sets up.
        public class CountingTour : HudTour
        {
            public readonly List<int> Entered = new();
            static readonly TourStep[] steps =
            {
                new("One", "1", null, "a", "b"), new("Two", "2", null, "c"), new("Three", "3", "int x = 3;", "d", "e", "f"),
            };
            public override IReadOnlyList<TourStep> Steps => steps;
            protected override void Enter(int step) => Entered.Add(step);
        }

        // What a JSON tour's actions and sliders reach, by its type's name.
        public class TourTarget : MonoBehaviour
        {
            public bool flag;
            public float size = 1f;
            public int bumps;
            public void Bump(int by) => bumps += by;
        }

        sealed class PlainLesson : IHudLearn { public bool Learning { get; set; } }

        readonly List<Object> made = new();
        PanelSettings settings;
        float scale;

        [SetUp]
        public void SetUp() { settings = ScriptableObject.CreateInstance<PanelSettings>(); made.Add(settings); scale = Time.timeScale; }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) if (o != null) Object.DestroyImmediate(o);
            made.Clear();
            Time.timeScale = scale;
        }

        T Made<T>(bool behindLearn = false, TextAsset script = null) where T : HudTour
        {
            var go = new GameObject("Tour test") { hideFlags = HideFlags.DontSave };
            made.Add(go);
            go.SetActive(false);
            go.AddComponent<UIDocument>().panelSettings = settings;
            var tour = go.AddComponent<T>();
            tour.behindLearn = behindLearn;
            if (tour is HudJsonTour json) json.script = script;
            go.SetActive(true);
            return tour;
        }

        TextAsset Json(string text) { var t = new TextAsset(text); made.Add(t); return t; }

        [Test]
        public void AnAlwaysShownTourSetsUpEachStepItGoesTo()
        {
            var tour = Made<CountingTour>();
            Assert.IsTrue(tour.Learning, "not behind Learn: always shown");
            tour.Entered.Clear();
            tour.Go(2); tour.Step(-1); tour.Go(9);
            CollectionAssert.AreEqual(new[] { 2, 1, 2 }, tour.Entered, "a step past the last is the last");
            Assert.AreEqual(2, tour.At);
            Assert.IsTrue(tour.CanStepBack);
            Assert.AreEqual(-1, tour.CurrentBullet, "no point is read outside Play");
        }

        [Test]
        public void ATourBehindLearnSetsUpStepsOnlyWhileShownAndIsTheScenesTeaching()
        {
            var tour = Made<CountingTour>(behindLearn: true);
            Assert.AreSame(tour, HudLearn.Current, "registered for the bar's Learn button");
            Assert.IsFalse(tour.Learning); Assert.IsFalse(HudLearn.Active);
            tour.Entered.Clear();
            tour.Go(1);
            CollectionAssert.IsEmpty(tour.Entered, "hidden: the scene is the visitor's");
            tour.Learning = true;
            Assert.IsTrue(HudLearn.Active);
            tour.Go(1);
            CollectionAssert.AreEqual(new[] { 1 }, tour.Entered);
            tour.Learning = false;
            tour.outreach = true;
            Assert.IsTrue(tour.Learning, "Outreach shows it too");
            tour.Learning = false;
            Assert.IsFalse(tour.outreach, "hidden by Learn: Outreach is off");
            Object.DestroyImmediate(tour.gameObject);
            Assert.IsNull(HudLearn.Current, "gone with the tour");
        }

        [Test]
        public void ATourLeavesTheScenesTransportToTheSceneAndALessonDoesNot()
        {
            var tour = Made<CountingTour>();
            Assert.IsFalse(tour.HoldsScene);
            Assert.IsFalse(tour.KeepsPanels);
            IHudLearn lesson = new PlainLesson();
            Assert.IsTrue(lesson.HoldsScene, "a lesson of its own holds the scene by default");
            Assert.IsFalse(lesson.KeepsPanels);
        }

        [Test]
        public void StepsLastAsLongAsTheirTextTakesToReadUnlessTold()
        {
            var shortStep = new TourStep("A", "A", null, "one");
            var longStep = new TourStep("A", "A", null, "one two three four five six seven eight nine ten eleven twelve", "thirteen fourteen fifteen sixteen seventeen eighteen");
            Assert.Greater(longStep.Duration, shortStep.Duration);
            Assert.AreEqual(4f, new TourStep("A", "A", null, "one") { Seconds = 4f }.Duration, 1e-4f);
        }

        const string File = @"{
  ""keepPanels"": true,
  ""steps"": [
    { ""title"": ""First"", ""shortTitle"": ""1"", ""bullets"": [""a"", ""b""],
      ""sliders"": [ { ""label"": ""Size"", ""component"": ""TourTarget"", ""field"": ""size"", ""min"": 0, ""max"": 4 } ],
      ""actions"": [ { ""component"": ""TourTarget"", ""method"": ""flag"", ""argument"": ""true"" },
                     { ""component"": ""TourTarget"", ""method"": ""Bump"", ""argument"": ""3"" } ],
      ""marks"": [ { ""bullet"": 1, ""shape"": ""box"", ""screen"": [0.1, 0.1, 0.5, 0.5], ""label"": ""here"" } ] },
    { ""title"": ""Second"", ""shortTitle"": ""2"", ""bullets"": [""c""], ""seconds"": 5 }
  ]
}";

        [Test]
        public void AJsonTourReadsItsStepsSlidersAndKeepPanels()
        {
            var tour = Made<HudJsonTour>(behindLearn: true, script: Json(File));
            Assert.AreEqual(2, tour.Steps.Count);
            Assert.AreEqual("First", tour.Steps[0].Title); Assert.AreEqual("2", tour.Steps[1].Short);
            Assert.AreEqual(5f, tour.Steps[1].Duration, 1e-4f);
            Assert.AreEqual(1, tour.Steps[0].Sliders.Length); Assert.AreEqual("Size", tour.Steps[0].Sliders[0].Name);
            Assert.IsTrue(tour.KeepsPanels, "keepPanels in the file");
            Assert.AreSame(tour, HudJsonTour.Current);
        }

        [Test]
        public void AJsonTourFindsTheScenesComponentsByNameAndPutsTheirValuesBack()
        {
            var target = new GameObject("Target") { hideFlags = HideFlags.DontSave }.AddComponent<TourTarget>();
            made.Add(target.gameObject);
            var tour = Made<HudJsonTour>(behindLearn: true, script: Json(File));
            _ = tour.Steps;
            tour.NoteScene();
            Assert.IsTrue(HudJsonTour.Run("TourTarget", "flag", "true"), "a field set by an action");
            Assert.IsTrue(HudJsonTour.Run("TourTarget", "Bump", "3"), "a method called with its argument");
            target.size = 3.5f;
            Assert.IsTrue(target.flag); Assert.AreEqual(3, target.bumps);
            tour.PutSceneBack();
            Assert.IsFalse(target.flag, "the action's field put back");
            Assert.AreEqual(1f, target.size, 1e-5f, "the slider's field put back");
            Assert.AreEqual(3, target.bumps, "what a method did is not undone");
            Assert.IsFalse(HudJsonTour.Run("NoSuchComponent", "Bump", "1"));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("could not call TourTarget.Missing"));
            Assert.IsFalse(HudJsonTour.Run("TourTarget", "Missing", null));
        }

        [Test]
        public void HudLearnKnowsTheOpenScenesTeaching()
        {
            var a = new PlainLesson(); var b = new PlainLesson();
            HudLearn.Register(a);
            Assert.AreSame(a, HudLearn.Current); Assert.IsFalse(HudLearn.Active);
            a.Learning = true; Assert.IsTrue(HudLearn.Active);
            HudLearn.Unregister(b);
            Assert.AreSame(a, HudLearn.Current, "another's going leaves it");
            HudLearn.Unregister(a);
            Assert.IsNull(HudLearn.Current);
        }

        [Test]
        public void ThePlayerBarPausesUnitysTimeWithoutATransport()
        {
            var bar = new GameObject("Bar") { hideFlags = HideFlags.DontSave }.AddComponent<HudPlayerBar>();
            made.Add(bar.gameObject);
            Time.timeScale = 2f;
            Assert.IsTrue(bar.Playing);
            bar.Playing = false;
            Assert.AreEqual(0f, Time.timeScale); Assert.IsFalse(bar.Playing);
            bar.Playing = true;
            Assert.AreEqual(2f, Time.timeScale, "back at the scale it had");
            Assert.IsFalse(bar.CanStepBack, "no transport: no step back");
            Assert.AreEqual(typeof(HudPlayerBar), HudPlayerBar.AutoBar);
        }

        [Test]
        public void ThePlayerBarsAxesAndPlaceReadTheCamera()
        {
            var r = Quaternion.identity;
            Assert.AreEqual(new Vector3(1f, 0f, 0f), HudPlayerBar.AxisInView(r, 0), "x to the right");
            Assert.AreEqual(new Vector3(0f, -1f, 0f), HudPlayerBar.AxisInView(r, 1), "y up: up the picture, which runs down");
            Assert.AreEqual(new Vector3(0f, 0f, -1f), HudPlayerBar.AxisInView(r, 2), "z away from the eye");
            var turned = HudPlayerBar.AxisInView(Quaternion.Euler(0f, 90f, 0f), 2);
            Assert.AreEqual(-1f, turned.x, 1e-5f, "turned right to face +x, +z lies to the left");
            Assert.AreEqual("Camera  x 1.0  y 2.0  z 3.0 m   turned 90 deg, down 10 deg", HudPlayerBar.PositionText(new Vector3(1f, 2f, 3f), new Vector3(10f, 90f, 0f)));
        }

        [Test]
        public void TheBarTakesAGamesButtonsBeforeItsPanelsButton()
        {
            bool shown = false;
            var bar = new HudBar(() => { }, () => true, () => { }, () => { }, () => shown, () => shown = !shown);
            var learn = bar.Insert("learn", "Learn", () => { }, HudBar.BookIcon);
            var names = new List<string>();
            foreach (var c in bar.Children()) if (c is Button b) names.Add(b.name);
            CollectionAssert.AreEqual(new[] { "back", "play", "on", "learn", "hud" }, names);
            var idle = learn.style.backgroundColor.value;
            bar.Light(learn, true);
            Assert.AreNotEqual(idle, learn.style.backgroundColor.value, "lit");
        }
    }
}
