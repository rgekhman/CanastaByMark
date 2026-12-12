using Canasta.Core;
using NUnit.Framework;

namespace Canasta.Core.Tests
{
    public class ConfigFileReaderTests
    {
        [Test]
        public void Parse_ReadsKeyValuePairs()
        {
            var lines = new[] { "version=1.0.0.0", "mode=release" };
            var result = ConfigFileReader.Parse(lines);

            Assert.AreEqual(2, result.Count);
            Assert.AreEqual("1.0.0.0", result["version"]);
            Assert.AreEqual("release", result["mode"]);
        }

        [Test]
        public void Parse_SkipsBlankLinesAndComments()
        {
            var lines = new[]
            {
                "# this is a comment",
                "",
                "   ",
                "version=1.0.0.0",
                "# version=9.9.9.9 (commented out, should not win)"
            };

            var result = ConfigFileReader.Parse(lines);

            Assert.AreEqual(1, result.Count);
            Assert.AreEqual("1.0.0.0", result["version"]);
        }

        [Test]
        public void Parse_TrimsWhitespaceAroundKeyAndValue()
        {
            var lines = new[] { "  version   =   1.0.0.0  " };
            var result = ConfigFileReader.Parse(lines);

            Assert.AreEqual("1.0.0.0", result["version"]);
        }

        [Test]
        public void Parse_LastValueWins_WhenKeyRepeated()
        {
            var lines = new[] { "version=1.0.0.0", "version=2.0.0.0" };
            var result = ConfigFileReader.Parse(lines);

            Assert.AreEqual("2.0.0.0", result["version"]);
        }

        [Test]
        public void Parse_IgnoresLineWithNoEqualsSign()
        {
            var lines = new[] { "not a key value line", "version=1.0.0.0" };
            var result = ConfigFileReader.Parse(lines);

            Assert.AreEqual(1, result.Count);
            Assert.AreEqual("1.0.0.0", result["version"]);
        }

        [Test]
        public void Parse_ValueCanContainEqualsSigns()
        {
            // Only the first '=' is a separator - everything after it is the value.
            var lines = new[] { "formula=a=b+c" };
            var result = ConfigFileReader.Parse(lines);

            Assert.AreEqual("a=b+c", result["formula"]);
        }

        [Test]
        public void TryGetValue_ReturnsFalse_WhenKeyMissing()
        {
            var lines = new[] { "version=1.0.0.0" };
            bool found = ConfigFileReader.TryGetValue(lines, "missing-key", out string value);

            Assert.IsFalse(found);
            Assert.IsNull(value);
        }

        [Test]
        public void TryGetValue_ReturnsTrueAndValue_WhenKeyPresent()
        {
            var lines = new[] { "version=1.0.0.0" };
            bool found = ConfigFileReader.TryGetValue(lines, "version", out string value);

            Assert.IsTrue(found);
            Assert.AreEqual("1.0.0.0", value);
        }
    }
}
