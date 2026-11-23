using Forge.Toolkit;
using NUnit.Framework;
using UnityEngine;

namespace GlitchArt.Studio.Tests
{
    public class KeysShownTests
    {
        [Test]
        public void AKeyIsWrittenWithItsModifiersAndAModifierAloneIsNot()
        {
            string cmd = Application.platform == RuntimePlatform.OSXEditor ? "Cmd" : "Win";
            Assert.AreEqual("W", KeysShown.Name(KeyCode.W, EventModifiers.None));
            Assert.AreEqual($"Shift + {cmd} + P", KeysShown.Name(KeyCode.P, EventModifiers.Command | EventModifiers.Shift));
            Assert.AreEqual("Ctrl + 2", KeysShown.Name(KeyCode.Alpha2, EventModifiers.Control));
            Assert.AreEqual("Esc", KeysShown.Name(KeyCode.Escape, EventModifiers.None));
            Assert.AreEqual("Space", KeysShown.Name(KeyCode.Space, EventModifiers.None));
            Assert.IsNull(KeysShown.Name(KeyCode.LeftShift, EventModifiers.Shift));
            Assert.IsNull(KeysShown.Name(KeyCode.LeftCommand, EventModifiers.Command));
        }
    }
}
