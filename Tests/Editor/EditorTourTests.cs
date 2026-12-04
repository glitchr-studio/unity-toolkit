using System.Collections.Generic;
using System.IO;
using System.Linq;
using Forge.Toolkit;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GlitchArt.Studio.Tests
{
    public class EditorTourTests
    {
        const string Two = "{ \"id\": \"t.two\", \"title\": \"Two\", \"summary\": \"S\", \"steps\": ["
            + "{ \"title\": \"Open\", \"text\": \"The Console.\", \"window\": \"Console\", \"menu\": \"Window/General/Console\", \"until\": \"window\" },"
            + "{ \"title\": \"Clear\", \"window\": \"Console\", \"highlight\": \"Clear\" } ] }";

        string folder;

        [SetUp] public void SetUp() { folder = Path.Combine(Path.GetTempPath(), "forge-tour-" + System.Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder); }
        [TearDown] public void TearDown() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

        [Test]
        public void ATourIsReadWithItsStepsAndNextIsTheDefault()
        {
            var tour = EditorTours.Parse(Two, "Packages/x/Two.tour.json", out string error);
            Assert.IsNull(error);
            Assert.AreEqual("t.two", tour.id);
            Assert.AreEqual("Two", tour.title);
            Assert.AreEqual(2, tour.steps.Length);
            Assert.IsTrue(tour.steps[0].WaitsForWindow);
            Assert.AreEqual("Window/General/Console", tour.steps[0].menu);
            Assert.AreEqual(EditorTours.UntilNext, tour.steps[1].until);
            Assert.AreEqual("Clear", tour.steps[1].highlight);
        }

        [Test]
        public void TheFileNameGivesTheIdAndTheTitleAFileLeavesOut()
        {
            var tour = EditorTours.Parse("{ \"steps\": [ { \"text\": \"Look.\" } ] }", "Assets/Tours/My Plugin.tour.json", out string error);
            Assert.IsNull(error);
            Assert.AreEqual("My Plugin", tour.id);
            Assert.AreEqual("My Plugin", tour.title);
            Assert.AreEqual("Plain", EditorTours.IdOf("Plain"));
        }

        [Test]
        public void WhatIsNotATourSaysWhy()
        {
            Assert.IsNull(EditorTours.Parse("not json", "a.tour.json", out string error)); StringAssert.StartsWith("not JSON", error);
            Assert.IsNull(EditorTours.Parse("{ \"id\": \"a\" }", "a.tour.json", out error)); Assert.AreEqual("no step", error);
            Assert.IsNull(EditorTours.Parse("{ \"steps\": [ { \"window\": \"Console\" } ] }", "a.tour.json", out error)); StringAssert.Contains("neither title nor text", error);
            Assert.IsNull(EditorTours.Parse("{ \"steps\": [ { \"title\": \"A\", \"until\": \"click\" } ] }", "a.tour.json", out error)); StringAssert.Contains("until", error);
            Assert.IsNull(EditorTours.Parse("{ \"steps\": [ { \"title\": \"A\", \"until\": \"window\" } ] }", "a.tour.json", out error)); StringAssert.Contains("names none", error);
        }

        [Test]
        public void ARunGoesForwardBackAndIsOverAfterTheLastStep()
        {
            var run = new EditorTourRun(EditorTours.Parse(Two, "Two.tour.json", out _));
            Assert.IsTrue(run.First); Assert.IsFalse(run.Last); Assert.AreEqual("1 of 2", run.Progress);
            Assert.IsFalse(run.Back());
            Assert.IsTrue(run.Next());
            Assert.IsTrue(run.Last); Assert.AreEqual("Clear", run.Step.title); Assert.AreEqual("2 of 2", run.Progress);
            Assert.IsTrue(run.Next());
            Assert.IsTrue(run.Over); Assert.IsNull(run.Step); Assert.AreEqual("done", run.Progress);
            Assert.IsFalse(run.Next());
            Assert.IsTrue(run.Back());
            Assert.AreEqual(1, run.Index);
            Assert.AreEqual(2, new EditorTourRun(run.Tour, 9).Index, "an index past the end is over, no further");
        }

        [Test]
        public void AStepThatWaitsForItsWindowGoesOnOnceItIsOpenAndOnlyThatStep()
        {
            var run = new EditorTourRun(EditorTours.Parse(Two, "Two.tour.json", out _));
            Assert.IsFalse(run.Advance(title => false));
            Assert.AreEqual(0, run.Index);
            string asked = null;
            Assert.IsTrue(run.Advance(title => { asked = title; return true; }));
            Assert.AreEqual("Console", asked);
            Assert.AreEqual(1, run.Index);
            Assert.IsFalse(run.Advance(title => true), "the second step waits for Next");
            Assert.AreEqual(1, run.Index);
            Assert.IsFalse(new EditorTourRun(run.Tour).Advance(title => throw new System.Exception("no window")));
        }

        [Test]
        public void ATourIsFoundByItsIdWhateverTheCase()
        {
            var tours = new List<EditorTourFile> { EditorTours.Parse(Two, "Two.tour.json", out _) };
            Assert.AreSame(tours[0], EditorTours.Find(tours, " T.TWO "));
            Assert.IsNull(EditorTours.Find(tours, "t.three"));
            Assert.IsNull(EditorTours.Find(tours, ""));
        }

        [Test]
        public void ARequestIsTakenOnceAndItsFileDeleted()
        {
            Assert.IsNull(EditorTourRequest.Take(folder), "nothing asked");
            EditorTourRequest.Ask(folder, "t.two");
            Assert.IsTrue(File.Exists(Path.Combine(folder, "UserSettings", "ForgeTour.json")));
            Assert.AreEqual("t.two", EditorTourRequest.Take(folder));
            Assert.IsFalse(File.Exists(EditorTourRequest.PathIn(folder)));
            Assert.IsNull(EditorTourRequest.Take(folder));
        }

        [Test]
        public void ARequestWrittenByHandIsReadAndABrokenOneAsksForNothingKnown()
        {
            Directory.CreateDirectory(Path.Combine(folder, "UserSettings"));
            File.WriteAllText(EditorTourRequest.PathIn(folder), "{ \"tour\": \" forge-toolkit.first-steps \" }");
            Assert.AreEqual("forge-toolkit.first-steps", EditorTourRequest.Take(folder));
            File.WriteAllText(EditorTourRequest.PathIn(folder), "{ broken");
            Assert.AreEqual("", EditorTourRequest.Take(folder));
            Assert.IsFalse(File.Exists(EditorTourRequest.PathIn(folder)));
        }

        [Test]
        public void TheToolkitsOwnTourIsFoundReadAndItsMenuEntriesExist()
        {
            EditorTourGuide.Refresh();
            CollectionAssert.IsEmpty(EditorTourGuide.Problems.Where(p => p.Contains("io.glitchr.toolkit")).ToList());
            var tour = EditorTours.Find(EditorTourGuide.Tours, "forge-toolkit.first-steps");
            Assert.IsNotNull(tour, "the toolkit's tour is among the project's");
            Assert.GreaterOrEqual(tour.steps.Length, 4);
            var entries = new HashSet<string>(TypeCache.GetMethodsWithAttribute<MenuItem>().SelectMany(m => m.GetCustomAttributes(typeof(MenuItem), false).Cast<MenuItem>()).Select(m => m.menuItem));
            foreach (var step in tour.steps.Where(s => !string.IsNullOrEmpty(s.menu)))
                Assert.IsTrue(entries.Contains(step.menu), $"no menu entry \"{step.menu}\" (step \"{step.title}\")");
        }

        [Test]
        public void AnUnknownTourAskedForLeavesAMessageAndStartsNothing()
        {
            var before = EditorTourGuide.Run;
            try
            {
                EditorTourGuide.Stop();
                Assert.IsFalse(EditorTourGuide.Start("no.such.tour"));
                Assert.IsNull(EditorTourGuide.Run);
                StringAssert.Contains("no.such.tour", EditorTourGuide.Message);
                Assert.IsTrue(EditorTourGuide.Start("forge-toolkit.first-steps"));
                Assert.AreEqual(0, EditorTourGuide.Run.Index);
                Assert.IsNull(EditorTourGuide.Message);
                EditorTourGuide.Next();
                Assert.AreEqual(1, EditorTourGuide.Run.Index);
            }
            finally { EditorTourGuide.Stop(); if (before != null) EditorTourGuide.Start(before.Tour); }
        }
    }
}
