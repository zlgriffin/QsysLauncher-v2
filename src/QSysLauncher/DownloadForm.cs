using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QSysLauncher
{
    /// <summary>The outside world as the download window sees it; tests replace parts of it.</summary>
    internal sealed class DownloadEnvironment
    {
        public Func<IReadOnlyList<DesignerDownload>> LoadBuiltIn = DownloadCatalog.LoadBuiltIn;
        /// <summary>Reads the newest list in the background; null to skip.</summary>
        public Func<IReadOnlyList<DesignerDownload>>? LoadLatest = DownloadCatalog.LoadLatest;
        public Func<Form, AppTheme, IDownloader> CreateDownloader = (owner, theme) => new QscDownloader(owner, theme);
        /// <summary>A zip for a version that was downloaded earlier, so it need not be fetched again.</summary>
        public Func<string, string?> FindExistingZip = InstallerPackage.FindExistingZip;
        public Func<string, string> UnpackFolder = InstallerPackage.UnpackFolder;
        public Func<string, string?> ValidSigner = InstallerPackage.ValidSigner;
        /// <summary>Starts an installer with the given arguments.</summary>
        public Func<string, string, Process?> StartInstaller = InstallerPackage.Start;
        public Func<IReadOnlyList<DesignerInstall>> FindInstalls = DesignerLocator.FindAll;
        public Action<string> Open = InstallerPackage.Open;
        /// <summary>False runs the unpacking on the window's own thread, for tests.</summary>
        public bool Background = true;
    }

    /// <summary>
    /// Lists the Designer versions that are not installed. Once one is chosen, the list gives
    /// way to a status screen while the launcher downloads it from QSC, unpacks it and runs
    /// QSC's installer silently.
    /// </summary>
    internal sealed class DownloadForm : Form, IDownloadCallbacks
    {
        private enum Stage { Download, Unpack, Install }

        private static readonly string[] StageNames = { "Download from QSC", "Unpack", "Install" };

        private readonly IReadOnlyList<DesignerInstall> _installs;
        private readonly Version? _fileVersion;
        private readonly AppTheme _theme;
        private readonly DownloadEnvironment _environment;

        private readonly Label _title = new Label();
        private readonly Label _subtitle = new Label();
        private readonly VersionListBox _versions = new VersionListBox();
        private readonly CardPanel _statusCard = new CardPanel();
        private readonly Label _statusVersion = new Label();
        private readonly Label[] _stageLabels = { new Label(), new Label(), new Label() };
        private readonly Label _status = new Label();
        private readonly Panel _progressTrack = new Panel();
        private readonly Panel _progressBar = new Panel();
        private readonly Panel _separator = new Panel();
        private readonly FluentButton _download = new FluentButton { Kind = ButtonKind.Primary };
        private readonly FluentButton _close = new FluentButton { Kind = ButtonKind.Secondary };
        private readonly FluentButton _inBrowser = new FluentButton { Kind = ButtonKind.Secondary };
        private readonly ToolTip _toolTip = new ToolTip();

        // Moves the progress bar while a step has no percentage to show, and counts the time
        private readonly Timer _ticker = new Timer { Interval = 40 };
        private readonly Stopwatch _stepTime = new Stopwatch();
        private bool _indeterminate;
        private double _marquee;

        private IDownloader? _downloader;
        private DesignerDownload? _current;
        private string? _zipPath;
        private bool _busy;
        private bool _installing;

        public DownloadForm(IReadOnlyList<DesignerInstall> installs, Version? fileVersion, AppTheme theme)
            : this(installs, fileVersion, theme, new DownloadEnvironment())
        {
        }

        internal DownloadForm(IReadOnlyList<DesignerInstall> installs, Version? fileVersion, AppTheme theme, DownloadEnvironment environment)
        {
            _installs = installs;
            _fileVersion = fileVersion;
            _theme = theme;
            _environment = environment;
            BuildLayout();
            ApplyTheme();
            _ticker.Tick += (sender, e) => OnTick();
        }

        /// <summary>True once an installer has been started, so the caller knows to look for new versions.</summary>
        internal bool InstallerStarted { get; private set; }

        /// <summary>True while the status screen is shown in place of the list.</summary>
        internal bool ShowingStatusScreen => _statusCard.Visible;

        private void BuildLayout()
        {
            SuspendLayout();

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10.5F);
            Text = "Download Q-SYS Designer";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(440, 540);

            var semibold = new Font("Segoe UI Semibold", 10.5F);

            _title.Text = "Download Q-SYS Designer";
            _title.Font = new Font("Segoe UI Semibold", 13.5F);
            _title.AutoSize = true;
            _title.Margin = new Padding(0, 0, 0, 8);

            _subtitle.Name = "subtitle";
            _subtitle.Text = "Versions you do not have installed. They come from QSC, which asks you to sign in with your QSC account.";
            _subtitle.AutoSize = true;
            _subtitle.MaximumSize = new Size(408, 0);
            _subtitle.Margin = new Padding(0, 0, 0, 12);

            _versions.Name = "downloads";
            _versions.AccessibleName = "Q-SYS Designer versions available to download";
            _versions.Dock = DockStyle.Fill;
            _versions.Font = new Font("Segoe UI Semibold", 12F);
            _versions.TabIndex = 0;
            _versions.SelectedIndexChanged += (sender, e) => UpdateButtons();
            _versions.MouseDoubleClick += (sender, e) =>
            {
                if (e.Button == MouseButtons.Left && _versions.RowAt(e.Location) >= 0) StartDownload(false);
            };

            // Status screen: the version, the three steps, and the progress of the current one
            _statusVersion.Name = "statusVersion";
            _statusVersion.Font = new Font("Segoe UI Semibold", 13.5F);
            _statusVersion.AutoSize = true;
            _statusVersion.Dock = DockStyle.Top;
            _statusVersion.Padding = new Padding(0, 0, 0, 12);

            for (int i = 0; i < _stageLabels.Length; i++)
            {
                _stageLabels[i].Name = "stage" + i;
                _stageLabels[i].AutoSize = true;
                _stageLabels[i].Dock = DockStyle.Top;
                _stageLabels[i].Padding = new Padding(0, 0, 0, 8);
            }

            _progressTrack.Name = "progress";
            _progressTrack.Height = 6;
            _progressTrack.Dock = DockStyle.Top;
            _progressTrack.Controls.Add(_progressBar);

            var progressGap = new Panel { Height = 12, Dock = DockStyle.Top };

            _statusCard.Name = "statusCard";
            _statusCard.Dock = DockStyle.Fill;
            _statusCard.Padding = new Padding(20);
            _statusCard.Visible = false;
            // Docking runs from the last control added to the first
            _statusCard.Controls.Add(_progressTrack);
            _statusCard.Controls.Add(progressGap);
            for (int i = _stageLabels.Length - 1; i >= 0; i--) _statusCard.Controls.Add(_stageLabels[i]);
            _statusCard.Controls.Add(_statusVersion);

            var content = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
            content.Controls.Add(_versions);
            content.Controls.Add(_statusCard);

            _status.Name = "status";
            _status.Font = new Font("Segoe UI", 9F);
            _status.AutoSize = true;
            _status.MaximumSize = new Size(408, 0);
            _status.Margin = new Padding(0, 0, 0, 10);
            _status.Visible = false;

            _separator.Height = 1;
            _separator.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _separator.Margin = new Padding(0, 0, 0, 12);

            _download.Name = "download";
            _download.Text = "Download";
            _download.Font = semibold;
            _download.Size = new Size(96, 32);
            _download.Margin = new Padding(8, 0, 0, 0);
            _download.TabIndex = 1;
            _download.Click += (sender, e) => StartDownload(false);

            _close.Name = "close";
            _close.Text = "Close";
            _close.Font = semibold;
            _close.Size = new Size(80, 32);
            _close.Margin = new Padding(0);
            _close.TabIndex = 2;
            _close.Click += (sender, e) => CancelOrClose();

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0),
            };
            buttons.Controls.AddRange(new Control[] { _download, _close });

            // For people whose password manager lives in their own browser
            _inBrowser.Name = "inBrowser";
            _inBrowser.Text = "Use my browser";
            _inBrowser.Font = semibold;
            _inBrowser.Size = new Size(136, 32);
            _inBrowser.Margin = new Padding(0);
            _inBrowser.Anchor = AnchorStyles.Left;
            _inBrowser.TabIndex = 3;
            _inBrowser.Click += (sender, e) => StartDownload(true);
            _toolTip.SetToolTip(_inBrowser, "Sign in and download with your own browser and its password manager. The launcher picks the file up from your Downloads folder.");

            var footer = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                Height = 32,
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Margin = new Padding(0),
            };
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footer.Controls.Add(_inBrowser, 0, 0);
            footer.Controls.Add(buttons, 1, 0);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(16) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // title
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // subtitle
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // list, or the status screen
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // status line
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // separator
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // buttons
            root.Controls.Add(_title, 0, 0);
            root.Controls.Add(_subtitle, 0, 1);
            root.Controls.Add(content, 0, 2);
            root.Controls.Add(_status, 0, 3);
            root.Controls.Add(_separator, 0, 4);
            root.Controls.Add(footer, 0, 5);
            Controls.Add(root);

            AcceptButton = _download;
            CancelButton = _close;
            // Escape and Close go through CancelOrClose, which decides whether the window may close
            _close.DialogResult = DialogResult.None;

            ResumeLayout(false);
            PerformLayout();
        }

        private void ApplyTheme()
        {
            Palette p = Palette.For(_theme);
            BackColor = p.Background;
            ForeColor = p.Text;
            _title.ForeColor = p.Text;
            _subtitle.ForeColor = p.TextSecondary;
            _versions.Palette = p;
            _versions.ForeColor = p.Text;
            _statusCard.BackColor = p.BackgroundAlt;
            _statusCard.BorderColor = p.StrokeSubtle;
            _statusVersion.ForeColor = p.Text;
            _status.ForeColor = p.TextSecondary;
            _progressTrack.BackColor = p.StrokeSubtle;
            _progressBar.BackColor = p.BrandStroke;
            _separator.BackColor = p.StrokeSubtle;
            _download.Palette = p;
            _close.Palette = p;
            _inBrowser.Palette = p;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.SetTitleBarTheme(Handle, _theme == AppTheme.Dark);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ShowDownloads(_environment.LoadBuiltIn());
            RefreshInBackground();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _versions.Focus();
        }

        private void ShowDownloads(IReadOnlyList<DesignerDownload> all)
        {
            IReadOnlyList<DesignerDownload> available = DownloadCatalog.NotInstalled(all, _installs);
            string? selected = (_versions.SelectedItem as DesignerDownload)?.VersionText;

            _versions.BeginUpdate();
            _versions.Items.Clear();
            foreach (DesignerDownload download in available) _versions.Items.Add(download);
            _versions.EndUpdate();

            // Keep the user's choice; otherwise point at the version the design file needs
            DesignerDownload? choose = available.FirstOrDefault(d => d.VersionText == selected);
            DesignerDownload? best = DownloadCatalog.BestFor(_fileVersion, available);
            _versions.MatchedItem = best;
            _versions.SelectedItem = choose ?? best;

            UpdateButtons();
        }

        // The list built into the app can be out of date; the repository has the newest one
        private void RefreshInBackground()
        {
            Func<IReadOnlyList<DesignerDownload>>? load = _environment.LoadLatest;
            if (load == null) return;

            Task.Run(() =>
            {
                try { return load(); }
                catch (Exception ex) when (ex is WebException || ex is IOException) { return null; }
            }).ContinueWith(task =>
            {
                IReadOnlyList<DesignerDownload>? latest = task.Status == TaskStatus.RanToCompletion ? task.Result : null;
                if (latest == null || latest.Count == 0) return;
                OnWindowThread(() => { if (!_busy) ShowDownloads(latest); });
            });
        }

        private void StartDownload(bool inDefaultBrowser)
        {
            var download = _versions.SelectedItem as DesignerDownload;
            if (_busy || download == null) return;

            _busy = true;
            _installing = false;
            _current = download;
            _zipPath = null;
            ShowStatusScreen(true);
            SetStage(Stage.Download);
            UpdateButtons();

            // A copy downloaded earlier saves fetching about 2 GB again
            string? existing = _environment.FindExistingZip(download.VersionText);
            if (existing != null)
            {
                ((IDownloadCallbacks)this).Completed(existing);
                return;
            }

            ShowIndeterminate();
            if (_downloader == null) _downloader = _environment.CreateDownloader(this, _theme);
            _downloader.Start(download, this, inDefaultBrowser);
        }

        void IDownloadCallbacks.Status(string message)
        {
            if (_busy) ShowStatus(message);
        }

        void IDownloadCallbacks.Progress(long received, long? total)
        {
            if (!_busy || _zipPath != null) return;
            const double MB = 1024 * 1024;
            if (total.HasValue && total.Value > 0)
            {
                ShowProgress((double)received / total.Value);
                ShowStatus(string.Format("Downloading\u2026 {0:N0} of {1:N0} MB ({2:P0})", received / MB, total.Value / MB, (double)received / total.Value));
            }
            else
            {
                ShowStatus(string.Format("Downloading\u2026 {0:N0} MB", received / MB));
            }
        }

        void IDownloadCallbacks.Failed(string message)
        {
            if (_busy && _zipPath == null) Finish(message);
        }

        void IDownloadCallbacks.Completed(string zipPath)
        {
            DesignerDownload? download = _current;
            if (!_busy || download == null || _zipPath != null) return;

            _zipPath = zipPath;
            SetStage(Stage.Unpack);
            ShowProgress(0);
            ShowStatus("Unpacking\u2026");
            string folder = _environment.UnpackFolder(download.VersionText);

            if (!_environment.Background)
            {
                try
                {
                    InstallerPackage.Extract(zipPath, folder);
                    RunInstaller(download, folder, InstallerPackage.FindInstaller(folder));
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
                {
                    Finish("The download could not be unpacked: " + ex.Message);
                }
                return;
            }

            Task.Run(() =>
            {
                InstallerPackage.Extract(zipPath, folder, fraction => OnWindowThread(() =>
                {
                    if (!_busy || _current != download || _installing) return;
                    ShowProgress(fraction);
                    ShowStatus(string.Format("Unpacking\u2026 {0:P0}", fraction));
                }));
                return InstallerPackage.FindInstaller(folder);
            }).ContinueWith(task => OnWindowThread(() =>
            {
                if (!_busy || _current != download) return;
                if (task.Status == TaskStatus.RanToCompletion) RunInstaller(download, folder, task.Result);
                else Finish("The download could not be unpacked: " + task.Exception?.GetBaseException().Message);
            }));
        }

        private void RunInstaller(DesignerDownload download, string folder, string? installer)
        {
            if (installer == null)
            {
                _environment.Open(folder);
                Finish("The download was unpacked, but it is not clear which file is the installer. The folder is open so you can run it yourself.");
                return;
            }

            // Only a program signed by QSC is started
            string? signer = _environment.ValidSigner(installer);
            if (!InstallerPackage.IsQscSigner(signer))
            {
                _environment.Open(folder);
                Finish(signer == null
                    ? "The installer has no valid signature, so it was not started. The folder is open if you want to run it yourself."
                    : "The installer is signed by \"" + signer + "\", not QSC, so it was not started. The folder is open if you want to run it yourself.");
                return;
            }

            SetStage(Stage.Install);
            ShowIndeterminate();
            ShowStatus("Starting QSC's installer (signed by " + signer + "). Approve the Windows prompt to continue.");

            Process? process;
            try
            {
                process = _environment.StartInstaller(installer, InstallerPackage.SilentArguments);
            }
            catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is InvalidOperationException)
            {
                Finish("The installer was not started: " + ex.Message);
                return;
            }

            InstallerStarted = true;
            _installing = true;
            UpdateButtons();

            if (process == null)
            {
                // Windows gave no handle to watch, so the end of the install cannot be seen
                ShowStatus("QSC's installer is running in the background. Close this window when it has finished.");
                return;
            }

            process.EnableRaisingEvents = true;
            process.Exited += (sender, e) =>
            {
                int code = process.ExitCode;
                process.Dispose();
                OnWindowThread(() => OnInstallerExited(download, folder, code));
            };
            if (process.HasExited) OnInstallerExited(download, folder, process.ExitCode);
        }

        private bool _installerHandled;

        private void OnInstallerExited(DesignerDownload download, string folder, int exitCode)
        {
            if (_installerHandled || _current != download) return;
            _installerHandled = true;

            bool installed = _environment.FindInstalls().Any(i => i.Version != null && download.Version != null
                && i.Version.Major == download.Version.Major && i.Version.Minor == download.Version.Minor
                && Math.Max(0, i.Version.Build) == Math.Max(0, download.Version.Build));

            if (installed)
            {
                CleanUp(folder);
                _busy = false;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }

            Finish(exitCode == 0
                ? "QSC's installer finished, but " + download + " was not found afterwards. It may still be finishing; reopen the launcher in a minute."
                : "QSC's installer stopped with code " + exitCode + " and " + download + " was not installed. The installer is in " + folder + " if you want to run it yourself.");
        }

        // After a successful install the unpacked copy and the launcher's own download are no
        // longer needed. A zip in the user's own Downloads folder is theirs and is left alone.
        private void CleanUp(string folder)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                string own = InstallerPackage.LauncherDownloadsFolder().TrimEnd('\\') + "\\";
                if (_zipPath != null && Path.GetFullPath(_zipPath).StartsWith(own, StringComparison.OrdinalIgnoreCase)) File.Delete(_zipPath);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Leftovers are harmless
            }
        }

        // Ends the current attempt and goes back to the list, with a message
        private void Finish(string message)
        {
            _busy = false;
            _installing = false;
            _installerHandled = false;
            _current = null;
            _zipPath = null;
            StopTicker();
            ShowStatusScreen(false);
            ShowStatus(message);
            UpdateButtons();
        }

        private void CancelOrClose()
        {
            if (_busy && !_installing)
            {
                _downloader?.Cancel();
                Finish("Cancelled.");
                return;
            }
            Close();
        }

        private void UpdateButtons()
        {
            _download.Enabled = !_busy && _versions.SelectedItem != null;
            _inBrowser.Enabled = _download.Enabled;
            _versions.Enabled = !_busy;
            _close.Text = _busy && !_installing ? "Cancel" : "Close";
        }

        private void ShowStatusScreen(bool show)
        {
            _statusVersion.Text = _current?.ToString() ?? "";
            _statusCard.Visible = show;
            _versions.Visible = !show;
            _subtitle.Visible = !show;
            _title.Text = show ? "Installing Q-SYS Designer" : "Download Q-SYS Designer";
            if (!show) _versions.Focus();
        }

        // Marks the steps before this one as done and the ones after it as still to come
        private void SetStage(Stage stage)
        {
            Palette p = Palette.For(_theme);
            for (int i = 0; i < _stageLabels.Length; i++)
            {
                bool done = i < (int)stage, current = i == (int)stage;
                _stageLabels[i].Text = (done ? "\u2713  " : current ? "\u25CF  " : "\u25CB  ") + StageNames[i];
                _stageLabels[i].ForeColor = current ? p.Text : done ? p.TextSecondary : p.TextTertiary;
                _stageLabels[i].Font = current ? new Font("Segoe UI Semibold", 10.5F) : new Font("Segoe UI", 10.5F);
            }
            _stepTime.Restart();
        }

        private void ShowStatus(string message)
        {
            _status.Text = message;
            _status.Visible = true;
        }

        private void ShowProgress(double fraction)
        {
            StopTicker();
            int width = (int)Math.Round(_progressTrack.ClientSize.Width * Math.Max(0, Math.Min(1, fraction)));
            _progressBar.SetBounds(0, 0, width, _progressTrack.ClientSize.Height);
        }

        // A moving bar, for steps that cannot say how far along they are
        private void ShowIndeterminate()
        {
            _indeterminate = true;
            _marquee = 0;
            _ticker.Start();
        }

        private void StopTicker()
        {
            _indeterminate = false;
            _ticker.Stop();
        }

        private void OnTick()
        {
            if (!_indeterminate) return;

            int track = _progressTrack.ClientSize.Width, width = track / 4;
            _marquee = (_marquee + 0.012) % 1.0;
            _progressBar.SetBounds((int)(_marquee * (track + width)) - width, 0, width, _progressTrack.ClientSize.Height);

            // The silent installer reports nothing, so show that time is passing
            if (_installing)
            {
                TimeSpan t = _stepTime.Elapsed;
                ShowStatus(string.Format("Installing\u2026 this can take several minutes ({0}:{1:00})", (int)t.TotalMinutes, t.Seconds));
            }
        }

        // Runs something on the window's thread, unless the window has gone
        private void OnWindowThread(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch (InvalidOperationException)
            {
                // The window closed in the meantime
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _ticker.Stop();
            _downloader?.Cancel();
            _downloader?.Dispose();
            base.OnFormClosed(e);
        }
    }
}
