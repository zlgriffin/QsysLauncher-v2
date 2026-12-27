using System.Diagnostics;
using System.IO;

namespace QSysLauncher
{
    /// <summary>Starts Q-SYS Designer, optionally opening a design file.</summary>
    internal static class DesignerLauncher
    {
        /// <summary>
        /// Starts the given Designer install. Throws <see cref="FileNotFoundException"/> if Designer
        /// or the design file is missing, and <see cref="System.ComponentModel.Win32Exception"/>
        /// if Windows cannot start the program.
        /// </summary>
        public static void Launch(DesignerInstall install, string? designFile)
        {
            if (!File.Exists(install.ExePath))
            {
                throw new FileNotFoundException("Q-SYS Designer was not found at " + install.ExePath);
            }
            if (designFile != null && !File.Exists(designFile))
            {
                throw new FileNotFoundException("The design file was not found: " + designFile);
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = install.ExePath,
                Arguments = BuildArguments(designFile),
                // Start Designer in its own folder rather than the design file's folder
                WorkingDirectory = Path.GetDirectoryName(install.ExePath) ?? string.Empty,
                UseShellExecute = false,
            };

            using (Process.Start(startInfo))
            {
                // Designer keeps running after the launcher exits
            }
        }

        /// <summary>The command-line arguments passed to Designer: the quoted design file, if any.</summary>
        public static string BuildArguments(string? designFile)
        {
            // Windows file names cannot contain quotes, so plain quoting is sufficient
            return string.IsNullOrEmpty(designFile) ? string.Empty : "\"" + designFile + "\"";
        }
    }
}
