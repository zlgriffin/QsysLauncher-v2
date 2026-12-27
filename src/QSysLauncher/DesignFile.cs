using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace QSysLauncher
{
    /// <summary>Reads the Designer version a .qsys design file was saved with.</summary>
    internal static class DesignFile
    {
        // A design file starts with a serialization header naming the assembly that wrote it,
        // e.g. "Q-Sys Designer, Version=9.13.1.0", within the first hundred bytes. Reading a
        // few kilobytes is ample and keeps startup fast for large designs and network shares.
        private const int HeaderBytes = 4096;

        private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        private static readonly Regex DesignerVersion = new Regex(
            @"Q-Sys Designer, Version=(\d+(?:\.\d+)+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Fallback if the assembly name ever changes
        private static readonly Regex AnyVersion = new Regex(
            @"\bVersion=(\d+(?:\.\d+)+)", RegexOptions.CultureInvariant);

        /// <summary>
        /// Returns the version from the file's header, or null if the header has none.
        /// Throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>
        /// if the file cannot be read.
        /// </summary>
        public static Version? ReadVersion(string path)
        {
            var buffer = new byte[HeaderBytes];
            int total = 0;

            // Share generously: the file may be open in Designer already
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            {
                int read;
                while (total < buffer.Length &&
                       (read = stream.Read(buffer, total, buffer.Length - total)) > 0)
                {
                    total += read;
                }
            }

            return ParseHeader(buffer, total);
        }

        /// <summary>Finds the Designer version in the first <paramref name="count"/> bytes of a design file.</summary>
        public static Version? ParseHeader(byte[] bytes, int count)
        {
            string text = Latin1.GetString(bytes, 0, count);

            Match match = DesignerVersion.Match(text);
            if (!match.Success) match = AnyVersion.Match(text);

            return match.Success ? VersionParser.Parse(match.Groups[1].Value) : null;
        }
    }
}
