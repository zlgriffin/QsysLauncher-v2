using System;
using System.IO;

namespace QSysLauncher
{
    /// <summary>Finds the design file in the launcher's command-line arguments.</summary>
    internal static class CommandLine
    {
        private const string FileOption = "--file";

        /// <summary>
        /// Returns the design file to open, as a full path, or null if none was given.
        /// Accepts a bare path to a .qsys file (how Windows passes a double-clicked file),
        /// "--file path" and "--file=path".
        /// </summary>
        public static string? GetDesignFile(string[] args)
        {
            // An explicit --file wins, whatever the file's extension
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith(FileOption + "=", StringComparison.OrdinalIgnoreCase))
                {
                    return ToFullPath(args[i].Substring(FileOption.Length + 1));
                }
                if (args[i].Equals(FileOption, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    return ToFullPath(args[i + 1]);
                }
            }

            foreach (string arg in args)
            {
                if (HasDesignExtension(arg)) return ToFullPath(arg);
            }

            return null;
        }

        /// <summary>True for paths ending in .qsys, in any letter case.</summary>
        public static bool HasDesignExtension(string path)
        {
            try
            {
                return string.Equals(Path.GetExtension(path), ".qsys", StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException)
            {
                // Not a valid path
                return false;
            }
        }

        // Windows starts the launcher in the design file's folder, so a relative
        // path must be resolved before Designer is started in a different folder
        private static string? ToFullPath(string path)
        {
            path = path.Trim().Trim('"');
            if (path.Length == 0) return null;

            try
            {
                return Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                // Leave it as given; the launcher reports it as not found
                return path;
            }
        }
    }
}
