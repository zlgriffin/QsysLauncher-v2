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

        /// <summary>
        /// The name with the full installed version, for example "Q-SYS Designer 9.13.1"
        /// where <see cref="Name"/> only says "9.13".
        /// </summary>
        public string DisplayName
        {
            get
            {
                if (Version == null) return Name;

                string? shown = VersionParser.Parse(Name)?.ToString();
                string full = Version.ToString();
                if (shown == null || !full.StartsWith(shown + ".", StringComparison.Ordinal)) return Name;

                int at = Name.LastIndexOf(shown, StringComparison.Ordinal);
                return at < 0 ? Name : Name.Substring(0, at) + full + Name.Substring(at + shown.Length);
            }
        }

        // Shown in the version list
        public override string ToString() => DisplayName;
    }
}
