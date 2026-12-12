using System.Collections.Generic;

namespace Canasta.Core
{
    /// <summary>
    /// Parses a simple ".config" key=value file format: one "key=value" pair per
    /// line, blank lines ignored, lines starting with '#' treated as comments.
    /// Plain C#, no UnityEngine dependency - the Unity-layer caller (GameConfig) is
    /// responsible for locating the file on disk and handling I/O errors.
    /// </summary>
    public static class ConfigFileReader
    {
        public static Dictionary<string, string> Parse(IEnumerable<string> lines)
        {
            var result = new Dictionary<string, string>();

            foreach (var rawLine in lines)
            {
                string line = rawLine?.Trim() ?? string.Empty;
                if (line.Length == 0 || line.StartsWith("#")) continue;

                int separator = line.IndexOf('=');
                if (separator < 0) continue;

                string key = line.Substring(0, separator).Trim();
                string value = line.Substring(separator + 1).Trim();
                if (key.Length == 0) continue;

                result[key] = value;
            }

            return result;
        }

        public static bool TryGetValue(IEnumerable<string> lines, string key, out string value)
        {
            return Parse(lines).TryGetValue(key, out value);
        }
    }
}
