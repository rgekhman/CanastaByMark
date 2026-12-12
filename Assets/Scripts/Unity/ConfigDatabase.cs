using System;
using Canasta.Core;
using UnityEngine;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Thin reader for the bundled SQLite config database (Assets/StreamingAssets/
    /// canasta.db -> tblConfigs: ID identity, Key varchar(100), Value varchar(1000)).
    /// Unity layer, not Core, since it needs Application.streamingAssetsPath - the
    /// actual SQLite file parsing lives in Canasta.Core.MiniSqliteReader (plain C#,
    /// no UnityEngine dependency, matching the rest of Core).
    ///
    /// Originally written against Mono.Data.Sqlite (which normally ships with Unity's
    /// Mono scripting backend with no extra plugin needed), but this project's Unity
    /// version doesn't have that assembly available ("The type or namespace name
    /// 'Data' does not exist in the namespace 'Mono'"), and adding a native sqlite3
    /// plugin binary isn't something this sandbox can do. MiniSqliteReader sidesteps
    /// both problems - it's pure managed code that parses the .db file's bytes
    /// directly, so it needs nothing beyond what's already in the project.
    /// </summary>
    public static class ConfigDatabase
    {
        private const string DbFileName = "canasta.db";
        private const string ConfigsTable = "tblConfigs";
        private const int KeyColumnIndex = 1; // schema order: ID(0), Key(1), Value(2)
        private const int ValueColumnIndex = 2;

        /// <summary>Looks up a single key in tblConfigs, or returns fallback if the
        /// key isn't found or the database can't be reached for any reason (missing
        /// file, unexpected format, etc.) - a config lookup failing shouldn't crash
        /// the game.</summary>
        public static string GetValue(string key, string fallback)
        {
            try
            {
                string dbPath = System.IO.Path.Combine(Application.streamingAssetsPath, DbFileName);
                if (!System.IO.File.Exists(dbPath))
                {
                    Debug.LogWarning($"ConfigDatabase: {dbPath} not found, using fallback for '{key}'.");
                    return fallback;
                }

                object[] row = MiniSqliteReader.FindRowByTextColumn(dbPath, ConfigsTable, KeyColumnIndex, key);
                if (row != null && ValueColumnIndex < row.Length && row[ValueColumnIndex] is string value)
                {
                    return value;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"ConfigDatabase: failed to read '{key}' ({ex.Message}), using fallback.");
            }

            return fallback;
        }
    }
}
