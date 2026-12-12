using System.IO;
using Canasta.Core;
using NUnit.Framework;
using UnityEngine;

namespace Canasta.Core.Tests
{
    /// <summary>
    /// Exercises MiniSqliteReader against the real, shipped
    /// Assets/StreamingAssets/canasta.db - not a hand-rolled fixture - so this also
    /// doubles as a check that the actual bundled database still has the schema and
    /// seed row ConfigDatabase expects. Uses Application.dataPath (fine for an
    /// Editor test, even though MiniSqliteReader itself has no UnityEngine
    /// dependency - only this test needs it, to locate the file).
    /// </summary>
    public class MiniSqliteReaderTests
    {
        private static string DbPath =>
            Path.Combine(Application.dataPath, "StreamingAssets", "canasta.db");

        [Test]
        public void CanastaDb_ExistsUnderStreamingAssets()
        {
            Assert.IsTrue(File.Exists(DbPath), $"Expected to find {DbPath}");
        }

        [Test]
        public void FindRowByTextColumn_VersionKey_ReturnsSeededRow()
        {
            object[] row = MiniSqliteReader.FindRowByTextColumn(DbPath, "tblConfigs", keyColumnIndex: 1, keyValue: "version");

            Assert.IsNotNull(row, "Expected a tblConfigs row with Key = 'version'.");
            Assert.AreEqual(3, row.Length); // ID, Key, Value
            Assert.AreEqual("version", row[1]);
            Assert.AreEqual("1.0.0.0", row[2]);
        }

        [Test]
        public void FindRowByTextColumn_UnknownKey_ReturnsNull()
        {
            object[] row = MiniSqliteReader.FindRowByTextColumn(DbPath, "tblConfigs", keyColumnIndex: 1, keyValue: "this-key-does-not-exist");
            Assert.IsNull(row);
        }

        [Test]
        public void FindRowByTextColumn_UnknownTable_ReturnsNull()
        {
            object[] row = MiniSqliteReader.FindRowByTextColumn(DbPath, "tblDoesNotExist", keyColumnIndex: 1, keyValue: "version");
            Assert.IsNull(row);
        }

        [Test]
        public void FindRowByTextColumn_MissingFile_Throws()
        {
            // MiniSqliteReader itself doesn't catch I/O errors - ConfigDatabase (the
            // Unity-layer caller) is the one responsible for catching this and
            // falling back, so this just confirms the lower-level contract: a bad
            // path throws rather than silently returning null.
            string missingPath = Path.Combine(Application.dataPath, "StreamingAssets", "does-not-exist.db");
            Assert.Throws<FileNotFoundException>(() =>
                MiniSqliteReader.FindRowByTextColumn(missingPath, "tblConfigs", 1, "version"));
        }
    }
}
