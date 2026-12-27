using System;
using System.Collections.Generic;

namespace QSysLauncher
{
    /// <summary>Decides which installed Designer suits a design file.</summary>
    internal static class VersionMatcher
    {
        /// <summary>
        /// A design matches a Designer install when major and minor versions are equal,
        /// compared as numbers: a 9.1 file matches Designer 9.1, not 9.10 or 9.13.
        /// </summary>
        public static bool Matches(Version? fileVersion, Version? installedVersion)
        {
            return fileVersion != null
                && installedVersion != null
                && fileVersion.Major == installedVersion.Major
                && fileVersion.Minor == installedVersion.Minor;
        }

        /// <summary>
        /// Returns the install matching the file version, or null. If several installs share
        /// the same major and minor version, the last one in the list (the newest) wins.
        /// </summary>
        public static DesignerInstall? FindMatch(Version? fileVersion, IReadOnlyList<DesignerInstall> installs)
        {
            for (int i = installs.Count - 1; i >= 0; i--)
            {
                if (Matches(fileVersion, installs[i].Version)) return installs[i];
            }
            return null;
        }
    }
}
