using System.Collections.Generic;
using System.Linq;
using Forge.Toolkit;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace GlitchArt.Studio.Tests
{
    public class SceneFindTests
    {
        GameObject lamp, bulb;
        List<GameObject> roots;

        [SetUp]
        public void SetUp()
        {
            lamp = new GameObject("Finder Lamp", typeof(Light));
            bulb = new GameObject("Bulb", typeof(BoxCollider));
            bulb.transform.SetParent(lamp.transform);
            bulb.SetActive(false);
            roots = new List<GameObject> { lamp };
        }

        [TearDown]
        public void TearDown()
        {
            SceneFind.Forget();
            Object.DestroyImmediate(lamp);
        }

        [Test]
        public void ANameIsComparedWithoutCapitalsSpacesOrUnderscores()
        {
            Assert.AreEqual("movespeed", SceneFind.Plain("Move Speed"));
            Assert.AreEqual("mmovespeed", SceneFind.Plain("m_MoveSpeed"));
            Assert.AreEqual("", SceneFind.Plain(null));
        }

        [Test]
        public void NothingTypedFindsNothing()
        {
            Assert.IsEmpty(SceneFind.Search("", roots));
            Assert.IsEmpty(SceneFind.Search("   ", roots));
        }

        [Test]
        public void AnObjectIsFoundByItsName()
        {
            var hits = SceneFind.Search("finderlamp", roots);
            Assert.AreEqual(1, hits.Count);
            Assert.AreEqual(SceneFind.Kind.Object, hits[0].Kind);
            Assert.AreSame(lamp, hits[0].Object);
        }

        [Test]
        public void AComponentIsFoundByItsTypeOnAnInactiveChildToo()
        {
            var hits = SceneFind.Search("BoxCollider", roots);
            var hit = hits.Single(h => h.Kind == SceneFind.Kind.Component);
            Assert.AreSame(bulb, hit.Object);
            Assert.IsInstanceOf<BoxCollider>(hit.Component);
            Assert.AreEqual("Box Collider", hit.Label);
        }

        [Test]
        public void AVariableIsFoundByItsInspectorNameAndByItsNameInTheCode()
        {
            var byLabel = SceneFind.Search("intensity", roots).Where(h => h.Kind == SceneFind.Kind.Variable && h.Path == "m_Intensity").ToList();
            Assert.AreEqual(1, byLabel.Count);
            Assert.IsInstanceOf<Light>(byLabel[0].Component);
            Assert.AreEqual("Intensity", byLabel[0].Label);
            Assert.AreEqual("Finder Lamp ▸ Light", byLabel[0].Where);

            Assert.IsTrue(SceneFind.Search("m_IsTrigger", roots).Any(h => h.Kind == SceneFind.Kind.Variable && h.Object == bulb));
            Assert.IsTrue(SceneFind.Search("is trigger", roots).Any(h => h.Kind == SceneFind.Kind.Variable && h.Object == bulb));
        }

        [Test]
        public void SeveralWordsMustAllBeFoundInTheMatchsNameOrInWhatItIsIn()
        {
            CollectionAssert.AreEqual(new[] { "istrigger", "bulb" }, SceneFind.Words("  Is_Trigger   BULB bulb "));
            // "intensity lamp": the lamp's Intensity; no object is named so, and the bulb has no Intensity.
            var hits = SceneFind.Search("intensity lamp", roots);
            Assert.IsTrue(hits.Any(h => h.Path == "m_Intensity" && h.Object == lamp));
            Assert.IsTrue(hits.All(h => h.Kind == SceneFind.Kind.Variable && h.Object == lamp));
            // The words in either order, and one of them the component's name.
            Assert.IsTrue(SceneFind.Search("bulb trigger collider", roots).Any(h => h.Path == "m_IsTrigger" && h.Object == bulb));
            // A word found nowhere leaves nothing; a word that is only where a match is does not make matches of all that is there.
            Assert.IsEmpty(SceneFind.Search("intensity bulb", roots));
            Assert.IsTrue(SceneFind.Search("bulb", roots).All(h => h.Kind == SceneFind.Kind.Object));
        }

        [Test]
        public void TheBarOpensWhereItWasLeftAndNeverOutsideTheEditorsWindow()
        {
            var main = new Rect(100f, 50f, 1200f, 800f);
            Assert.AreEqual(new Vector2(300f, 400f), SceneFindWindow.Inside(new Vector2(300f, 400f), main));
            Vector2 kept = SceneFindWindow.Inside(new Vector2(5000f, -900f), main);
            Assert.IsTrue(main.Contains(kept));
            Assert.LessOrEqual(kept.x + 480f, main.xMax);
        }

        [Test]
        public void MatchesComeInTheHierarchysOrderAnObjectBeforeItsVariables()
        {
            // "l": the lamp's name, its Light, variables of both objects, the bulb's name.
            var hits = SceneFind.Search("l", roots);
            Assert.AreEqual(SceneFind.Kind.Object, hits[0].Kind);
            Assert.AreSame(lamp, hits[0].Object);
            int firstOfBulb = hits.FindIndex(h => h.Object == bulb), lastOfLamp = hits.FindLastIndex(h => h.Object == lamp);
            Assert.Greater(firstOfBulb, lastOfLamp);
        }

        [Test]
        public void AVectorsPartsAndAListsItemsAreNotMatches()
        {
            var hits = SceneFind.Search("position", roots).Where(h => h.Object == lamp).ToList();
            Assert.IsTrue(hits.Any(h => h.Path == "m_LocalPosition"));
            Assert.IsFalse(hits.Any(h => h.Path != null && h.Path.StartsWith("m_LocalPosition.")));
        }

        [Test]
        public void TheMatchesObjectsAreMarkedUntilForgotten()
        {
            SceneFind.Mark(SceneFind.Search("is trigger", roots));
            Assert.IsTrue(SceneFind.Marked(bulb));
            Assert.IsFalse(SceneFind.Marked(lamp));
            SceneFind.Forget();
            Assert.IsFalse(SceneFind.Marked(bulb));
        }

        [Test]
        public void RevealSelectsTheMatchsObjectAndUnfoldsItsComponent()
        {
            // The bulb's collider, not the lamp's Light: an Inspector built for a Light (or a Camera) on an object
            // of a test, removed right after, leaves Unity asserting "targetScene != nullptr" on its next update.
            var collider = bulb.GetComponent<BoxCollider>();
            UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(collider, false);
            var hit = SceneFind.Search("is trigger", roots).First(h => h.Path == "m_IsTrigger");
            SceneFind.Reveal(hit);
            Assert.AreSame(bulb, Selection.activeGameObject);
            Assert.IsTrue(UnityEditorInternal.InternalEditorUtility.GetIsInspectorExpanded(collider));
        }

        [Test]
        public void TheShortcutIsCmdOrCtrlFInItsOwnContext()
        {
            Assert.Contains(SceneFind.ShortcutId, ShortcutManager.instance.GetAvailableShortcutIds().ToList());
            var binding = ShortcutManager.instance.GetShortcutBinding(SceneFind.ShortcutId);
            var keys = binding.keyCombinationSequence.Single();
            Assert.AreEqual(KeyCode.F, keys.keyCode);
            Assert.IsTrue(keys.action);
            Assert.IsFalse(keys.shift || keys.alt);
            Assert.IsFalse(SceneFind.Applies(null));
        }
    }
}
