using System;

namespace QSysLauncher
{
    /// <summary>One installed copy of Q-SYS Designer.</summary>
    internal sealed class DesignerInstall
    {
        public DesignerInstall(string name, Version? version, string exePath)
        {
            Name = name;
            Version = version;
            ExePath = exePath;
        }

        /// <summary>Display name, for example "Q-SYS Designer 9.13".</summary>
        public string Name { get; }

        /// <summary>Installed version, or null if it could not be determined.</summary>
        public Version? Version { get; }

        /// <summary>Full path to "Q-Sys Designer.exe".</summary>
        public string ExePath { get; }

        // Shown in the version list
        public override string ToString() => Name;
    }
}
