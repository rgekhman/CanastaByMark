using System;
using Canasta.Core;
using UnityEngine;

namespace Canasta.UnityLayer
{
    /// <summary>
    /// Reads simple key=value settings out of Assets/StreamingAssets/canasta.config
    /// (see ConfigFileReader for the file format). Replaces the earlier
    /// SQLite-backed ConfigDatabase - no database, just a plain text file.
    /// </summary>
    public static class GameConfig
    {
        private const string ConfigFileName = "canasta.config";

        public static string GetValue(string key, string fallback)
        {
            try
            {
                string path = System.IO.Path.Combine(Application.streamingAssetsPath, ConfigFileName);
                if (!System.IO.File.Exists(path))
                {
                    Debug.LogWarning($"GameConfig: {path} not found, using fallback for '{key}'.");
                    return fallback;
                }

                string[] lines = System.IO.File.ReadAllLines(path);
                if (ConfigFileReader.TryGetValue(lines, key, out string value))
                {
                    return value;
                }

                Debug.LogWarning($"GameConfig: key '{key}' not found in {ConfigFileName}, using fallback.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"GameConfig: failed to read '{key}' ({ex.Message}), using fallback.");
            }

            return fallback;
        }
    }
}
