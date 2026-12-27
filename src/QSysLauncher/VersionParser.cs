using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace QSysLauncher
{
    /// <summary>Extracts a version number from text such as "Q-SYS Designer 9.13" or "9.13.1.0".</summary>
    internal static class VersionParser
    {
        // Two to four dot-separated numbers
        private static readonly Regex Dotted = new Regex(
            @"(\d+)\.(\d+)(?:\.(\d+))?(?:\.(\d+))?", RegexOptions.CultureInvariant);

        /// <summary>Returns the first dotted version found in the text, or null if there is none.</summary>
        public static Version? Parse(string? text)
        {
            if (string.IsNullOrEmpty(text)) return null;

            Match match = Dotted.Match(text);
            if (!match.Success) return null;

            var parts = new int[4];
            int count = 0;
            for (int group = 1; group <= 4 && match.Groups[group].Success; group++)
            {
                // Rejects numbers too large for a version component
                if (!int.TryParse(match.Groups[group].Value, NumberStyles.None,
                        CultureInfo.InvariantCulture, out parts[count]))
                {
                    return null;
                }
                count++;
            }

            switch (count)
            {
                case 2: return new Version(parts[0], parts[1]);
                case 3: return new Version(parts[0], parts[1], parts[2]);
                default: return new Version(parts[0], parts[1], parts[2], parts[3]);
            }
        }
    }
}
