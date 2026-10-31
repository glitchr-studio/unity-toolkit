using NUnit.Framework;

namespace GlitchArt.Studio.Tests
{
    /// <summary>The identifiers the publisher gives classes compiled into a DLL.</summary>
    public sealed class PackagePublisherTests
    {
        // Reference values from the MD4 staging script that already rewrites shipped layouts (a layout whose windows
        // resolve in installed DLL builds), for these neutral names.
        [TestCase("GlitchArt.Studio", "OrbitCamera", -403056591)]
        [TestCase("", "PackagePublisher", 2104618148)]
        public void AClassInADllGetsUnitysFileId(string ns, string className, int expected) =>
            Assert.That(PackagePublisher.ClassFileId(ns, className), Is.EqualTo(expected));

        static readonly string[] Ignore = { "# documents stay home", "Samples/", "*.psd", "Docs/Notes.md" };

        [TestCase("Samples", true)]
        [TestCase("Samples.meta", true)]
        [TestCase("Samples/Demo/Scene.unity", true)]
        [TestCase("Runtime/Art/Hero.psd", true)]
        [TestCase("Runtime/Art/Hero.psd.meta", true)]
        [TestCase("Docs/Notes.md", true)]
        [TestCase("Runtime/Docs/Notes.md", false)]
        [TestCase("Runtime/Samples.cs", false)]
        [TestCase("Runtime/Art/Hero.psdx", false)]
        [TestCase("README.md", false)]
        public void PublishIgnoreLeavesOutWhatItNames(string path, bool ignored) =>
            Assert.That(PackagePublisher.IsIgnored(path, Ignore), Is.EqualTo(ignored));

        // Every sample out but one, and work folders out even inside it: the last line that matches decides.
        static readonly string[] KeepOne = { "Samples/*", "!Samples/Demo/", "__*", "Tests", "/Assets" };

        [TestCase("Samples.meta", false)]
        [TestCase("Samples/Other.meta", true)]
        [TestCase("Samples/Other/Scene.unity", true)]
        [TestCase("Samples/Demo.meta", false)]
        [TestCase("Samples/Demo/LIBRARY/Hero.xml", false)]
        [TestCase("Samples/Demo/__import__/cache.bin", true)]
        [TestCase("Runtime/Tests/Fixture.asset", true)]
        [TestCase("Runtime/Tests.meta", true)]
        [TestCase("Runtime/TestsHelper.asset", false)]
        [TestCase("Assets.meta", true)]
        [TestCase("Assets/Card Image.png", true)]
        [TestCase("Samples/Demo/Assets/Hero.png", false)]
        public void ALaterLineTakesBackWhatAnEarlierLeftOut(string path, bool ignored) =>
            Assert.That(PackagePublisher.IsIgnored(path, KeepOne), Is.EqualTo(ignored));
    }
}
