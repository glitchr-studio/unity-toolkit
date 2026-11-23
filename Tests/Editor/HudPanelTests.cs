using System.Linq;
using Forge.Toolkit;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace GlitchArt.Studio.Tests
{
    public class HudPanelTests
    {
        enum Sky { [InspectorName("Milky Way")] MilkyWay, Stars }

        class Settings
        {
            public float hidden = 1f;
            [Header("Disc")]
            [Hud] [Tooltip("How far out it reaches.")] [UnityEngine.Range(0f, 40f)] public float discOuter = 13f;
            public Color colour = Color.cyan;
            [Hud(Unit = "steps")] [UnityEngine.Range(64, 600)] public int steps = 256;
            [Hud("Doppler beaming")] public bool doppler = true;
            [Header("View")]
            [Hud] public Sky sky = Sky.MilkyWay;
            [Hud(Min = 1f)] public double mass = 30;
            [Hud] public Color tint = Color.white;
            [Hud(Section = "Disc", Order = -1)] [UnityEngine.Range(0f, 4f)] public float brightness = 1f;
        }

        [Test]
        public void OnlyMarkedFieldsAreReadUnderTheirHeadersInOrder()
        {
            var fields = HudPanel.Fields(typeof(Settings));
            CollectionAssert.AreEqual(new[] { "brightness", "discOuter", "steps", "doppler", "sky", "mass", "tint" }, fields.Select(f => f.Member).ToArray());
            Assert.AreEqual("Disc", fields[1].Section); Assert.AreEqual("Disc", fields[3].Section, "a header holds for the fields under it");
            Assert.AreEqual("View", fields[4].Section);
            Assert.AreEqual("Disc outer", fields[1].Label); Assert.AreEqual("Doppler beaming", fields[3].Label);
            Assert.AreEqual("How far out it reaches.", fields[1].Tooltip);
            Assert.IsTrue(fields[1].Ranged); Assert.AreEqual(40f, fields[1].Max);
            Assert.IsFalse(fields[5].Ranged, "a lower end alone is no slider");
        }

        [Test]
        public void RowsAreMadeByKindAndSetTheirFields()
        {
            var s = new Settings(); var root = new VisualElement(); string told = null;
            var panel = HudPanel.Build(root, s, new HudClasses { UpperCaseSections = true }, changed: m => told = m);
            Assert.AreEqual(6, panel.Count, "a colour has no row: it is the Inspector's");
            CollectionAssert.AreEqual(new[] { "DISC", "VIEW" }, root.Query<Label>(className: "hud-section").ToList().Select(l => l.text).ToArray());
            var slider = panel.Row("discOuter").Q<Slider>();
            Assert.AreEqual(13f, slider.value); Assert.AreEqual(40f, slider.highValue);
            Assert.AreEqual("13.0", panel.Row("discOuter").Q<Label>(className: "hud-value").text);
            Assert.AreEqual("256 steps", panel.Row("steps").Q<Label>(className: "hud-value").text);
            Assert.IsInstanceOf<Toggle>(panel.Row("doppler"));
            Assert.IsNotNull(panel.Row("mass").Q<FloatField>(), "no reach: a number to type");
            var buttons = panel.Row("sky").Query<Button>().ToList();
            CollectionAssert.AreEqual(new[] { "Milky Way", "Stars" }, buttons.Select(b => b.text).ToArray());
            Assert.IsTrue(buttons[0].ClassListContains("on")); Assert.IsFalse(buttons[1].ClassListContains("on"));
            // The field changed elsewhere (the Inspector): the row follows at Refresh, and a readout writes it its own way.
            s.discOuter = 20f; s.sky = Sky.Stars; s.steps = 300;
            panel.Readout("discOuter", v => $"{v:0} radii");
            Assert.AreEqual(20f, slider.value); Assert.AreEqual("20 radii", panel.Row("discOuter").Q<Label>(className: "hud-value").text);
            Assert.IsTrue(buttons[1].ClassListContains("on"));
            Assert.IsNull(told, "showing a value is not setting it");
        }

        [Test]
        public void OneSectionAloneWithoutItsName()
        {
            var root = new VisualElement();
            var panel = HudPanel.Build(root, new Settings(), section: "View", headers: false);
            Assert.AreEqual(2, panel.Count); Assert.AreEqual(0, root.Query<Label>(className: "hud-section").ToList().Count);
        }

        class Colony { [Hud(Min = 100, Max = 3000, Step = 100)] public int Population { get; set; } = 500; [Hud] public bool trails = true; public float unmarked; }

        [Test]
        public void RowsMadeOneByOneAndASliderThatSteps()
        {
            var c = new Colony(); string told = null;
            var hud = new HudPanel(c, changed: m => told = m);
            Assert.AreEqual(0, hud.Count);
            var row = hud.Make("Population");
            Assert.AreSame(row, hud.Make("Population"), "made once");
            Assert.IsNull(hud.Make("unmarked")); Assert.IsNull(hud.Make("nothing"));
            Assert.AreEqual(1, hud.Count);
            // A value between two steps goes to the nearest, and never past the ends.
            Assert.AreEqual(1200f, HudPanel.Stepped(1234f, 100f, 3000f, 100f));
            Assert.AreEqual(3000f, HudPanel.Stepped(2990f, 100f, 3000f, 100f));
            Assert.AreEqual(7.5f, HudPanel.Stepped(7.4f, 0.5f, 10f, 0.5f));
            Assert.AreEqual(1234f, HudPanel.Stepped(1234f, 100f, 3000f, 0f));
            Assert.IsNull(told);
        }

        [TestCase("discOuter", "Disc outer")]
        [TestCase("MilkyWay", "Milky way")]
        [TestCase("m_speed", "Speed")]
        [TestCase("skyHDR", "Sky HDR")]
        [TestCase("steps", "Steps")]
        public void NamesOfCodeReadAsWords(string name, string words) => Assert.AreEqual(words, HudPanel.Words(name));
    }
}
