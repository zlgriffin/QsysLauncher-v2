using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace QSysLauncher
{
    /// <summary>Finds the copies of Q-SYS Designer installed on this computer.</summary>
    internal static class DesignerLocator
    {
        private const string ExeName = "Q-Sys Designer.exe";
        private const string NamePrefix = "Q-SYS Designer";
        private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        /// <summary>Returns every installed Designer, oldest version first.</summary>
        public static IReadOnlyList<DesignerInstall> FindAll()
        {
            // The installed-programs list is the primary source: it finds Designer wherever it
            // was installed and gives a full version number. The folder scan is a fallback for
            // installs that are not registered there.
            return Merge(FromInstalledPrograms().Concat(FromProgramFiles()));
        }

        /// <summary>Removes duplicates (same executable) and sorts by version, then name.</summary>
        public static IReadOnlyList<DesignerInstall> Merge(IEnumerable<DesignerInstall> installs)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unique = new List<DesignerInstall>();

            foreach (DesignerInstall install in installs)
            {
                // Keeps the first entry for each executable, so the registry entry wins
                if (seen.Add(NormalizePath(install.ExePath))) unique.Add(install);
            }

            return unique
                .OrderBy(i => i.Version ?? new Version(0, 0))
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // Each Designer version registers itself in the Windows installed-programs list
        private static List<DesignerInstall> FromInstalledPrograms()
        {
            var found = new List<DesignerInstall>();

            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                // Designer appears in both the 64-bit and the 32-bit view of the registry
                foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                        using (RegistryKey? uninstall = baseKey.OpenSubKey(UninstallKey))
                        {
                            if (uninstall == null) continue;

                            foreach (string name in uninstall.GetSubKeyNames())
                            {
                                using (RegistryKey? entry = uninstall.OpenSubKey(name))
                                {
                                    DesignerInstall? install = FromRegistryEntry(entry);
                                    if (install != null) found.Add(install);
                                }
                            }
                        }
                    }
                    catch (Exception ex) when (ex is SecurityException || ex is UnauthorizedAccessException || ex is IOException)
                    {
                        // This part of the registry is unreadable; the other sources still apply
                    }
                }
            }

            return found;
        }

        private static DesignerInstall? FromRegistryEntry(RegistryKey? entry)
        {
            if (entry == null) return null;

            var displayName = entry.GetValue("DisplayName") as string;
            if (displayName == null || !displayName.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var location = entry.GetValue("InstallLocation") as string;
            if (string.IsNullOrWhiteSpace(location)) return null;

            // An entry can outlive a deleted install, so confirm the program is still there
            string exePath = Path.Combine(location!.Trim().Trim('"'), ExeName);
            if (!File.Exists(exePath)) return null;

            Version? version = VersionParser.Parse(entry.GetValue("DisplayVersion") as string)
                               ?? VersionParser.Parse(displayName);

            return new DesignerInstall(displayName.Trim(), version, exePath);
        }

        // Fallback: the default install folders, "Program Files\QSC\<version folder>"
        private static List<DesignerInstall> FromProgramFiles()
        {
            var found = new List<DesignerInstall>();

            foreach (string variable in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" })
            {
                string? programFiles = Environment.GetEnvironmentVariable(variable);
                if (string.IsNullOrEmpty(programFiles)) continue;

                string root = Path.Combine(programFiles, "QSC");
                try
                {
                    if (!Directory.Exists(root)) continue;

                    foreach (string folder in Directory.GetDirectories(root))
                    {
                        string exePath = Path.Combine(folder, ExeName);
                        if (!File.Exists(exePath)) continue;

                        string name = Path.GetFileName(folder);
                        found.Add(new DesignerInstall(name, VersionParser.Parse(name), exePath));
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // Folder unreadable; the other sources still apply
                }
            }

            return found;
        }

        private static string NormalizePath(string path)
        {
            try
            {
                return Path.GetFullPath(path).TrimEnd('\\');
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return path;
            }
        }
    }
}
