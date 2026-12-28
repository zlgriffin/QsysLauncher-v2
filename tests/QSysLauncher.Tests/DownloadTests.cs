using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Forms;
using Xunit;

namespace QSysLauncher.Tests
{
    public class DownloadCatalogTests
    {
        private const string Json = @"{ ""source"": ""x"", ""installers"": [
            { ""version"": ""9.13.3"", ""lts"": true, ""released"": ""2026-12-01"", ""url"": ""https://qscwebappclientprod01.azurewebsites.net/downloadfile?assetname=a&fn=qsys/Q-SYS_Designer_Installer_9.13.3.zip"" },
            { ""version"": ""10.5.2"", ""lts"": false, ""released"": null, ""url"": ""https://qscwebappclientprod01.azurewebsites.net/downloadfile?assetname=b&fn=qsys/Q-SYS_Designer_Installer_10.5.2.zip"" },
            { ""version"": ""9.13.1"", ""lts"": true, ""url"": ""https://www.qsys.com/files/Q-SYS_Designer_Installer_9.13.1.zip"" },
            { ""version"": ""6.6.6"", ""lts"": false, ""url"": ""https://example.com/Q-SYS_Designer_Installer_6.6.6.zip"" },
            { ""version"": ""7.7.7"", ""lts"": false, ""url"": ""http://www.qsys.com/Q-SYS_Designer_Installer_7.7.7.zip"" },
            { ""version"": ""not a version"", ""lts"": false, ""url"": ""https://www.qsys.com/x.zip"" } ] }";

        private static DesignerInstall Installed(string version) =>
            new DesignerInstall("Q-SYS Designer " + version, Version.Parse(version), @"C:\x\" + version + @"\Q-Sys Designer.exe");

        [Fact]
        public void KeepsOnlyQscLinksWithAVersionNewestFirst()
        {
            IReadOnlyList<DesignerDownload> downloads = DownloadCatalog.Parse(Json);

            Assert.Equal(new[] { "10.5.2", "9.13.3", "9.13.1" }, downloads.Select(d => d.VersionText));
            Assert.Equal("Q-SYS Designer 9.13.3 LTS", downloads[1].ToString());
            Assert.Equal("Q-SYS Designer 10.5.2", downloads[0].ToString());
        }

        [Theory]
        [InlineData("")]
        [InlineData("<html>not json</html>")]
        [InlineData("{}")]
        [InlineData("[1,2]")]
        public void SomethingThatIsNotACatalogGivesAnEmptyList(string text)
        {
            Assert.Empty(DownloadCatalog.Parse(text));
        }

        [Theory]
        [InlineData("https://qscwebappclientprod01.azurewebsites.net/downloadfile?x=1", true)]
        [InlineData("https://www.qsys.com/a.zip", true)]
        [InlineData("https://qsc.com/a.zip", true)]
        [InlineData("http://www.qsys.com/a.zip", false)]
        [InlineData("https://evilqsys.com/a.zip", false)]
        [InlineData("https://qsys.com.example.org/a.zip", false)]
        [InlineData("file:///C:/a.zip", false)]
        [InlineData("not a url", false)]
        [InlineData(null, false)]
        public void OnlySecureQscAddressesAreAccepted(string? url, bool expected)
        {
            Assert.Equal(expected, DownloadCatalog.IsQscUrl(url));
        }

        [Fact]
        public void TheBuiltInListHasQscsInstallers()
        {
            IReadOnlyList<DesignerDownload> downloads = DownloadCatalog.LoadBuiltIn();

            Assert.True(downloads.Count > 50, "expected the full list, got " + downloads.Count);
            Assert.Contains(downloads, d => d.VersionText == "9.13.1" && d.Lts);
            Assert.All(downloads, d => Assert.True(DownloadCatalog.IsQscUrl(d.Url)));
        }

        [Fact]
        public void InstalledVersionsAreLeftOut()
        {
            IReadOnlyList<DesignerDownload> available = DownloadCatalog.NotInstalled(
                DownloadCatalog.Parse(Json), new[] { Installed("9.13.1"), Installed("10.5") });

            Assert.Equal(new[] { "10.5.2", "9.13.3" }, available.Select(d => d.VersionText));
        }

        [Theory]
        [InlineData("9.13.0.0", "9.13.3")]      // newest patch of the same major.minor
        [InlineData("10.5.1.0", "10.5.2")]
        [InlineData("9.1.2.0", null)]           // 9.1 is not 9.13
        [InlineData(null, null)]
        public void TheBestDownloadForADesignFileHasTheSameMajorAndMinor(string? fileVersion, string? expected)
        {
            DesignerDownload? best = DownloadCatalog.BestFor(
                fileVersion == null ? null : Version.Parse(fileVersion), DownloadCatalog.Parse(Json));

            Assert.Equal(expected, best?.VersionText);
        }
    }

    public class InstallerPackageTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "qsl-tests-" + Guid.NewGuid().ToString("N"));

        public InstallerPackageTests() { Directory.CreateDirectory(_folder); }
        public void Dispose() { try { Directory.Delete(_folder, true); } catch (IOException) { } }

        private string MakeZip(string name, params string[] entries)
        {
            string path = Path.Combine(_folder, name);
            using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (string entry in entries)
                {
                    using (var writer = new StreamWriter(zip.CreateEntry(entry).Open())) writer.Write("content of " + entry);
                }
            }
            return path;
        }

        [Theory]
        [InlineData("Q-SYS_Designer_Installer_10.5.2.zip", "10.5.2", true)]
        [InlineData("Q-SYS Designer Installer 10.4.1.zip", "10.4.1", true)]
        [InlineData("Q-SYS_Designer_Installer_10.5.2 (1).zip", "10.5.2", true)]
        [InlineData("Q-Sys_Designer_v4.2.43.zip", "4.2.43", true)]
        [InlineData("Q-SYS_Designer_Installer_10.5.2.zip", "10.5", false)]
        [InlineData("Q-SYS_Designer_Installer_10.5.21.zip", "10.5.2", false)]
        [InlineData("Q-SYS_Designer_Installer_10.5.2.zip.crdownload", "10.5.2", false)]
        [InlineData("Other_10.5.2.zip", "10.5.2", false)]
        public void RecognisesTheInstallerZipForAVersion(string fileName, string version, bool expected)
        {
            Assert.Equal(expected, InstallerPackage.IsZipFor(fileName, version));
        }

        [Fact]
        public void FindsACompleteZipButNotOneStillBeingWritten()
        {
            Assert.Null(InstallerPackage.FindZip(_folder, "10.5.2"));

            // What a browser's partly written file looks like to a zip reader
            File.WriteAllBytes(Path.Combine(_folder, "Q-SYS_Designer_Installer_10.5.2.zip"), new byte[] { 0x50, 0x4B, 3, 4, 0, 0 });
            Assert.Null(InstallerPackage.FindZip(_folder, "10.5.2"));

            string complete = MakeZip("Q-SYS_Designer_Installer_10.5.2 (1).zip", "setup.exe");
            Assert.Equal(complete, InstallerPackage.FindZip(_folder, "10.5.2"));
            Assert.Null(InstallerPackage.FindZip(Path.Combine(_folder, "missing"), "10.5.2"));
        }

        [Fact]
        public void UnpacksAZipReplacingAnEarlierUnpack()
        {
            string zip = MakeZip("a.zip", "Q-SYS Designer Installer.exe", "docs/readme.txt");
            string target = Path.Combine(_folder, "out");
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(target, "stale.txt"), "old");

            InstallerPackage.Extract(zip, target);

            Assert.True(File.Exists(Path.Combine(target, "Q-SYS Designer Installer.exe")));
            Assert.True(File.Exists(Path.Combine(target, "docs", "readme.txt")));
            Assert.False(File.Exists(Path.Combine(target, "stale.txt")));
        }

        [Fact]
        public void RefusesAZipThatWritesOutsideItsFolder()
        {
            string zip = MakeZip("bad.zip", "ok.txt", "../escaped.txt");
            string target = Path.Combine(_folder, "out");

            Assert.Throws<InvalidDataException>(() => InstallerPackage.Extract(zip, target));
            Assert.False(File.Exists(Path.Combine(_folder, "escaped.txt")));
        }

        [Fact]
        public void PicksTheInstallerOnlyWhenTheChoiceIsObvious()
        {
            string one = Path.Combine(_folder, "one"), named = Path.Combine(_folder, "named"),
                   unclear = Path.Combine(_folder, "unclear"), none = Path.Combine(_folder, "none");
            foreach (string f in new[] { one, named, unclear, none }) Directory.CreateDirectory(f);
            File.WriteAllText(Path.Combine(one, "anything.exe"), "");
            File.WriteAllText(Path.Combine(named, "Q-SYS Designer Installer 10.5.2.exe"), "");
            File.WriteAllText(Path.Combine(named, "helper.exe"), "");
            File.WriteAllText(Path.Combine(unclear, "a.exe"), "");
            File.WriteAllText(Path.Combine(unclear, "b.exe"), "");
            File.WriteAllText(Path.Combine(none, "readme.txt"), "");

            // What QSC's zip really holds: four installers, of which only Designer is wanted
            string qsc = Path.Combine(_folder, "qsc");
            Directory.CreateDirectory(qsc);
            foreach (string name in new[] { "Q-SYS Administrator Installer 9.13.3.exe", "Q-SYS Control For MTR Installer 9.13.3.exe",
                                            "Q-SYS Designer Installer 9.13.3.exe", "Q-SYS UCI Viewer Installer 9.13.3.exe" })
            {
                File.WriteAllText(Path.Combine(qsc, name), "");
            }
            Assert.Equal(Path.Combine(qsc, "Q-SYS Designer Installer 9.13.3.exe"), InstallerPackage.FindInstaller(qsc));

            Assert.Equal(Path.Combine(one, "anything.exe"), InstallerPackage.FindInstaller(one));
            Assert.Equal(Path.Combine(named, "Q-SYS Designer Installer 10.5.2.exe"), InstallerPackage.FindInstaller(named));
            Assert.Null(InstallerPackage.FindInstaller(unclear));
            Assert.Null(InstallerPackage.FindInstaller(none));
        }

        [Fact]
        public void AnUnsignedProgramHasNoValidSigner()
        {
            string unsigned = Path.Combine(_folder, "unsigned.exe");
            File.WriteAllText(unsigned, "not a real program");

            Assert.Null(InstallerPackage.ValidSigner(unsigned));
            // This test assembly is a real program file, but nobody signed it
            Assert.Null(InstallerPackage.ValidSigner(typeof(InstallerPackageTests).Assembly.Location));
        }

        [Fact]
        public void ASignedWindowsProgramHasAValidSigner()
        {
            // Not every Windows file carries its own signature, so try a few that usually do
            string system = Environment.SystemDirectory;
            string? signer = new[] { "msiexec.exe", "WindowsPowerShell\\v1.0\\powershell.exe", "kernel32.dll", "ntdll.dll" }
                .Select(name => InstallerPackage.ValidSigner(Path.Combine(system, name)))
                .FirstOrDefault(s => s != null);

            if (signer == null) return;     // none on this machine carries its own signature
            Assert.Contains("Microsoft", signer);
            Assert.False(InstallerPackage.IsQscSigner(signer));
        }

        [Theory]
        [InlineData("QSC, LLC", true)]
        [InlineData("QSC LLC", true)]
        [InlineData("Q-SYS, LLC", true)]
        [InlineData("QSCam Software", false)]
        [InlineData("Not QSC, LLC", false)]
        [InlineData("Microsoft Corporation", false)]
        [InlineData(null, false)]
        public void OnlyQscCountsAsTheExpectedSigner(string? signer, bool expected)
        {
            Assert.Equal(expected, InstallerPackage.IsQscSigner(signer));
        }
    }

    public class DownloadFormTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "qsl-tests-" + Guid.NewGuid().ToString("N"));

        public DownloadFormTests() { Directory.CreateDirectory(_folder); }
        public void Dispose() { try { Directory.Delete(_folder, true); } catch (IOException) { } }

        private const string Base = "https://qscwebappclientprod01.azurewebsites.net/downloadfile?fn=qsys/Q-SYS_Designer_Installer_";

        private static readonly DesignerDownload[] Catalog =
        {
            new DesignerDownload { VersionText = "10.5.2", Url = Base + "10.5.2.zip" },
            new DesignerDownload { VersionText = "10.5.1", Url = Base + "10.5.1.zip" },
            new DesignerDownload { VersionText = "9.13.3", Lts = true, Url = Base + "9.13.3.zip" },
            new DesignerDownload { VersionText = "9.13.1", Lts = true, Url = Base + "9.13.1.zip" },
        };

        private static readonly DesignerInstall[] Installs =
        {
            new DesignerInstall("Q-SYS Designer 9.13", new Version(9, 13, 1), @"C:\QSC\9.13\Q-Sys Designer.exe"),
            new DesignerInstall("Q-SYS Designer 10.5", new Version(10, 5, 2), @"C:\QSC\10.5\Q-Sys Designer.exe"),
        };

        /// <summary>A stand-in for QSC: records what was asked for and lets the test decide the outcome.</summary>
        private sealed class FakeDownloader : IDownloader
        {
            public readonly List<string> Started = new List<string>();
            public int Cancelled;
            public IDownloadCallbacks? Callbacks;

            public void Start(DesignerDownload download, IDownloadCallbacks callbacks, bool inDefaultBrowser)
            {
                Started.Add(download.VersionText + (inDefaultBrowser ? " in browser" : ""));
                Callbacks = callbacks;
            }

            public void Cancel() { Cancelled++; }
            public void Dispose() { }
        }

        private sealed class Window
        {
            public DownloadForm Form = null!;
            public readonly FakeDownloader Downloader = new FakeDownloader();
            public readonly List<string> Opened = new List<string>();
            public readonly List<string> InstallersStarted = new List<string>();
            public string? ExistingZip;
            public IReadOnlyList<DesignerInstall> InstalledAfterwards = Installs;
            public Func<Process?> InstallerProcess = () => null;
            public bool StatusScreen => Form.ShowingStatusScreen;
            public string Stage(int index) => Find<Label>("stage" + index).Text;
            public string? Signer = "QSC, LLC";
            public bool Closed;

            public ListBox List => Find<ListBox>("downloads");
            public Button Download => Find<Button>("download");
            public Button CloseButton => Find<Button>("close");
            public string Status => Find<Label>("status").Text;
            public IEnumerable<string> Listed => List.Items.Cast<DesignerDownload>().Select(d => d.VersionText);
            public string? Selected => (List.SelectedItem as DesignerDownload)?.VersionText;

            private T Find<T>(string name) where T : Control => (T)Form.Controls.Find(name, true).Single();
        }

        private void WithWindow(Version? fileVersion, Action<Window> test)
        {
            ExceptionDispatchInfo? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var window = new Window();
                    var environment = new DownloadEnvironment
                    {
                        LoadBuiltIn = () => Catalog,
                        LoadLatest = null,
                        CreateDownloader = (owner, theme) => window.Downloader,
                        UnpackFolder = version => Path.Combine(_folder, "unpacked", version),
                        ValidSigner = path => window.Signer,
                        StartInstaller = (path, arguments) =>
                        {
                            window.InstallersStarted.Add(Path.GetFileName(path) + " " + arguments);
                            return window.InstallerProcess();
                        },
                        FindExistingZip = version => window.ExistingZip,
                        FindInstalls = () => window.InstalledAfterwards,
                        Open = target => window.Opened.Add(target),
                        Background = false,
                    };
                    using (var form = new DownloadForm(Installs, fileVersion, AppTheme.Dark, environment))
                    {
                        window.Form = form;
                        form.FormClosed += (sender, e) => window.Closed = true;
                        form.Show();
                        Application.DoEvents();
                        test(window);
                    }
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            failure?.Throw();
        }

        private string MakeInstallerZip(params string[] entries)
        {
            string path = Path.Combine(_folder, "Q-SYS_Designer_Installer.zip");
            using (ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (string entry in entries)
                {
                    using (var writer = new StreamWriter(zip.CreateEntry(entry).Open())) writer.Write("x");
                }
            }
            return path;
        }

        [Fact]
        public void ListsOnlyVersionsThatAreNotInstalled()
        {
            WithWindow(null, w =>
            {
                Assert.Equal(new[] { "10.5.1", "9.13.3" }, w.Listed);
                Assert.Null(w.Selected);
                Assert.False(w.Download.Enabled);
            });
        }

        [Fact]
        public void PreselectsTheVersionTheDesignFileNeeds()
        {
            WithWindow(new Version(9, 13, 0, 0), w =>
            {
                Assert.Equal("9.13.3", w.Selected);
                Assert.True(w.Download.Enabled);
            });
        }

        [Fact]
        public void DownloadingUnpacksAndStartsAnInstallerSignedByQsc()
        {
            string zip = MakeInstallerZip("Q-SYS Designer Installer 10.5.1.exe", "readme.txt");
            WithWindow(null, w =>
            {
                w.List.SelectedIndex = 0;
                w.Download.PerformClick();

                Assert.Equal(new[] { "10.5.1" }, w.Downloader.Started);
                Assert.False(w.Download.Enabled);       // one download at a time
                Assert.Equal("Cancel", w.CloseButton.Text);

                // The list gives way to the status screen
                Assert.True(w.StatusScreen);
                Assert.False(w.List.Visible);
                Assert.StartsWith("\u25CF", w.Stage(0));        // downloading now
                Assert.StartsWith("\u25CB", w.Stage(2));        // install still to come

                w.Downloader.Callbacks!.Progress(50, 200);
                Assert.Contains("Downloading", w.Status);
                Assert.Contains("25", w.Status);

                w.Downloader.Callbacks!.Completed(zip);

                // Run silently, and only the Designer installer
                Assert.Equal(new[] { "Q-SYS Designer Installer 10.5.1.exe /s" }, w.InstallersStarted);
                Assert.StartsWith("\u2713", w.Stage(0));
                Assert.StartsWith("\u2713", w.Stage(1));
                Assert.StartsWith("\u25CF", w.Stage(2));
                Assert.Equal("Close", w.CloseButton.Text);     // an install under way is not cancelled
                Assert.True(w.Form.InstallerStarted);
                Assert.True(File.Exists(Path.Combine(_folder, "unpacked", "10.5.1", "readme.txt")));
                Assert.Empty(w.Opened);
            });
        }

        [Fact]
        public void AnEarlierDownloadIsUsedInsteadOfDownloadingAgain()
        {
            string zip = MakeInstallerZip("Q-SYS Designer Installer 10.5.1.exe");
            WithWindow(null, w =>
            {
                w.ExistingZip = zip;
                w.List.SelectedIndex = 0;
                w.Download.PerformClick();

                Assert.Empty(w.Downloader.Started);
                Assert.Equal(new[] { "Q-SYS Designer Installer 10.5.1.exe /s" }, w.InstallersStarted);
            });
        }

        [Fact]
        public void TheWindowClosesWhenTheInstallerFinishesAndTheVersionIsInstalled()
        {
            string zip = MakeInstallerZip("Q-SYS Designer Installer 10.5.1.exe");
            WithWindow(null, w =>
            {
                // A stand-in installer: a real program that ends straight away
                w.InstallerProcess = () => Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { UseShellExecute = false, CreateNoWindow = true });
                w.InstalledAfterwards = Installs.Concat(new[]
                {
                    new DesignerInstall("Q-SYS Designer 10.5", new Version(10, 5, 1), @"C:\QSC\10.5.1\Q-Sys Designer.exe"),
                }).ToList();
                w.List.SelectedIndex = 0;
                w.Download.PerformClick();
                w.Downloader.Callbacks!.Completed(zip);

                for (int i = 0; i < 200 && !w.Closed; i++) { Application.DoEvents(); Thread.Sleep(25); }

                Assert.True(w.Closed);
                Assert.Equal(DialogResult.OK, w.Form.DialogResult);
                Assert.False(Directory.Exists(Path.Combine(_folder, "unpacked", "10.5.1")));    // tidied up
                Assert.True(File.Exists(zip));      // not the launcher's own download, so left alone
            });
        }

        [Fact]
        public void AnInstallerThatFailsIsReportedAndTheListComesBack()
        {
            string zip = MakeInstallerZip("Q-SYS Designer Installer 10.5.1.exe");
            WithWindow(null, w =>
            {
                w.InstallerProcess = () => Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 3") { UseShellExecute = false, CreateNoWindow = true });
                w.List.SelectedIndex = 0;
                w.Download.PerformClick();
                w.Downloader.Callbacks!.Completed(zip);

                for (int i = 0; i < 200 && w.StatusScreen; i++) { Application.DoEvents(); Thread.Sleep(25); }

                Assert.False(w.Closed);
                Assert.False(w.StatusScreen);
                Assert.True(w.List.Visible);
                Assert.Contains("code 3", w.Status);
                Assert.True(Directory.Exists(Path.Combine(_folder, "unpacked", "10.5.1")));     // kept for a manual run
            });
        }

        [Theory]
        [InlineData(null, "no valid signature")]
        [InlineData("Somebody Else Ltd", "not QSC")]
        public void AnInstallerNotSignedByQscIsNotStarted(string? signer, string expectedStatus)
        {
            string zip = MakeInstallerZip("setup.exe");
            WithWindow(null, w =>
            {
                w.Signer = signer;
                w.List.SelectedIndex = 0;
                w.Download.PerformClick();
                w.Downloader.Callbacks!.Completed(zip);

                Assert.Empty(w.InstallersStarted);
                Assert.False(w.Form.InstallerStarted);
                Assert.Contains(expectedStatus, w.Status);
                Assert.Equal(new[] { Path.Combine(_folder, "unpacked", "10.5.1") }, w.Opened);   // folder shown instead
                Assert.True(w.Download.Enabled);        // ready to try again
            });
        }

        [Fact]
        public void UseMyBrowserDownloadsThroughTheDefaultBrowser()
        {
            WithWindow(null, w =>
            {
                var inBrowser = (Button)w.Form.Controls.Find("inBrowser", true).Single();
                Assert.False(inBrowser.Enabled);        // nothing chosen yet

                w.List.SelectedIndex = 1;
                inBrowser.PerformClick();

                Assert.Equal(new[] { "9.13.3 in browser" }, w.Downloader.Started);
                Assert.False(inBrowser.Enabled);
            });
        }

        [Fact]
        public void AFailedDownloadIsReportedAndCanBeRetried()
        {
            WithWindow(null, w =>
            {
                w.List.SelectedIndex = 1;
                w.Download.PerformClick();
                w.Downloader.Callbacks!.Failed("The QSC sign-in window was closed.");

                Assert.Equal("The QSC sign-in window was closed.", w.Status);
                Assert.True(w.Download.Enabled);
                Assert.Equal("Close", w.CloseButton.Text);
                Assert.Empty(w.InstallersStarted);
                Assert.False(w.Closed);
            });
        }

        [Fact]
        public void CancelStopsTheDownloadAndKeepsTheWindowOpen()
        {
            WithWindow(null, w =>
            {
                w.List.SelectedIndex = 0;
                w.Download.PerformClick();
                w.CloseButton.PerformClick();
                Application.DoEvents();

                Assert.Equal(1, w.Downloader.Cancelled);
                Assert.False(w.Closed);
                Assert.True(w.Download.Enabled);
                Assert.False(w.StatusScreen);           // back to the list
                Assert.True(w.List.Visible);

                // A late report from the cancelled download is ignored
                w.Downloader.Callbacks!.Completed(MakeInstallerZip("setup.exe"));
                Assert.Empty(w.InstallersStarted);

                w.CloseButton.PerformClick();
                Application.DoEvents();
                Assert.True(w.Closed);
            });
        }

        [Fact]
        public void ABrokenZipIsReportedInsteadOfCrashing()
        {
            string broken = Path.Combine(_folder, "broken.zip");
            File.WriteAllText(broken, "this is not a zip file");
            WithWindow(null, w =>
            {
                w.List.SelectedIndex = 0;
                w.Download.PerformClick();
                w.Downloader.Callbacks!.Completed(broken);

                Assert.Contains("could not be unpacked", w.Status);
                Assert.Empty(w.InstallersStarted);
                Assert.True(w.Download.Enabled);
            });
        }
    }
}
