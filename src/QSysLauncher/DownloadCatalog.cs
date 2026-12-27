using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace QSysLauncher
{
    /// <summary>One Q-SYS Designer installer that QSC offers for download.</summary>
    [DataContract]
    internal sealed class DesignerDownload
    {
        [DataMember(Name = "version")] public string VersionText { get; set; } = "";
        [DataMember(Name = "lts")] public bool Lts { get; set; }
        [DataMember(Name = "released")] public string? Released { get; set; }
        [DataMember(Name = "url")] public string Url { get; set; } = "";

        public Version? Version => VersionParser.Parse(VersionText);

        // Shown in the download list
        public override string ToString() => "Q-SYS Designer " + VersionText + (Lts ? " LTS" : "");
    }

    /// <summary>
    /// The list of Designer installers on QSC's public download and archive pages. A copy is
    /// built into the app; a newer copy is read from this project's repository when possible.
    /// </summary>
    internal static class DownloadCatalog
    {
        public const string LatestCatalogUrl =
            "https://raw.githubusercontent.com/zlgriffin/QsysLauncher-v2/main/docs/designer-downloads.json";

        [DataContract]
        private sealed class CatalogFile
        {
            [DataMember(Name = "installers")] public List<DesignerDownload>? Installers { get; set; }
        }

        /// <summary>The list built into the app.</summary>
        public static IReadOnlyList<DesignerDownload> LoadBuiltIn()
        {
            using (Stream? stream = typeof(DownloadCatalog).Assembly.GetManifestResourceStream("QSysLauncher.designer-downloads.json"))
            {
                if (stream == null) return new DesignerDownload[0];
                using (var reader = new StreamReader(stream, Encoding.UTF8)) return Parse(reader.ReadToEnd());
            }
        }

        /// <summary>The current list from the repository. Throws <see cref="WebException"/> if it cannot be read.</summary>
        public static IReadOnlyList<DesignerDownload> LoadLatest()
        {
            // The connection uses Windows' own TLS settings, so it gets the newest version available
            using (var client = new WebClient { Encoding = Encoding.UTF8 })
            {
                return Parse(client.DownloadString(LatestCatalogUrl));
            }
        }

        /// <summary>
        /// Reads a catalog file, keeping only entries with a version and a link to QSC,
        /// newest version first. Returns an empty list if the text is not a catalog.
        /// </summary>
        public static IReadOnlyList<DesignerDownload> Parse(string json)
        {
            CatalogFile? file;
            try
            {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    file = new DataContractJsonSerializer(typeof(CatalogFile)).ReadObject(stream) as CatalogFile;
                }
            }
            catch (SerializationException)
            {
                return new DesignerDownload[0];
            }

            return (file?.Installers ?? new List<DesignerDownload>())
                .Where(d => d != null && d.Version != null && IsQscUrl(d.Url))
                .OrderByDescending(d => d.Version)
                .ToList();
        }

        /// <summary>True for secure links to QSC's own sites, the only ones the launcher will open.</summary>
        public static bool IsQscUrl(string? url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps) return false;

            string host = uri.Host.ToLowerInvariant();
            return host == "qscwebappclientprod01.azurewebsites.net"
                || host == "qsc.com" || host.EndsWith(".qsc.com", StringComparison.Ordinal)
                || host == "qsys.com" || host.EndsWith(".qsys.com", StringComparison.Ordinal);
        }

        /// <summary>The downloads for versions that are not installed yet.</summary>
        public static IReadOnlyList<DesignerDownload> NotInstalled(
            IEnumerable<DesignerDownload> downloads, IEnumerable<DesignerInstall> installs)
        {
            var installed = new HashSet<Version>(installs.Where(i => i.Version != null).Select(i => ThreeParts(i.Version!)));
            return downloads.Where(d => !installed.Contains(ThreeParts(d.Version!))).ToList();
        }

        /// <summary>The newest download with the same major and minor version as a design file, if any.</summary>
        public static DesignerDownload? BestFor(Version? fileVersion, IEnumerable<DesignerDownload> downloads)
        {
            if (fileVersion == null) return null;
            return downloads
                .Where(d => d.Version!.Major == fileVersion.Major && d.Version.Minor == fileVersion.Minor)
                .OrderByDescending(d => d.Version)
                .FirstOrDefault();
        }

        // 9.13 and 9.13.0 are the same release
        private static Version ThreeParts(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }
}
