using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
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
        public Func<string, string> UnpackFolder = InstallerPackage.UnpackFolder;
        public Func<string, string?> ValidSigner = InstallerPackage.ValidSigner;
        public Func<string, Process?> StartInstaller = InstallerPackage.Start;
        public Action<string> Open = InstallerPackage.Open;
        /// <summary>False runs the unpacking on the window's own thread, for tests.</summary>
        public bool Background = true;
    }

    /// <summary>
    /// Lists the Designer versions that are not installed, downloads one from QSC,
    /// unpacks it and starts QSC's installer.
    /// </summary>
    internal sealed class DownloadForm : Form, IDownloadCallbacks
    {
        private readonly IReadOnlyList<DesignerInstall> _installs;
        private readonly Version? _fileVersion;
        private readonly AppTheme _theme;
        private readonly DownloadEnvironment _environment;

        private readonly Label _title = new Label();
        private readonly Label _subtitle = new Label();
        private readonly VersionListBox _versions = new VersionListBox();
        private readonly Label _status = new Label();
        private readonly Panel _progressTrack = new Panel();
        private readonly Panel _progressBar = new Panel();
        private readonly Panel _separator = new Panel();
        private readonly FluentButton _download = new FluentButton { Kind = ButtonKind.Primary };
        private readonly FluentButton _close = new FluentButton { Kind = ButtonKind.Secondary };
        private readonly FluentButton _inBrowser = new FluentButton { Kind = ButtonKind.Secondary };
        private readonly ToolTip _toolTip = new ToolTip();

        private IDownloader? _downloader;
        private DesignerDownload? _current;
        private bool _busy;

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
        }

        /// <summary>True once an installer has been started, so the caller knows to look for new versions.</summary>
        internal bool InstallerStarted { get; private set; }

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
            _versions.Margin = new Padding(0, 0, 0, 8);
            _versions.Font = new Font("Segoe UI Semibold", 12F);
            _versions.TabIndex = 0;
            _versions.SelectedIndexChanged += (sender, e) => UpdateButtons();
            _versions.MouseDoubleClick += (sender, e) =>
            {
                if (e.Button == MouseButtons.Left && _versions.RowAt(e.Location) >= 0) StartDownload(false);
            };

            _status.Name = "status";
            _status.Font = new Font("Segoe UI", 9F);
            _status.AutoSize = true;
            _status.MaximumSize = new Size(408, 0);
            _status.Margin = new Padding(0, 0, 0, 6);
            _status.Visible = false;

            _progressTrack.Name = "progress";
            _progressTrack.Height = 4;
            _progressTrack.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _progressTrack.Margin = new Padding(0, 0, 0, 10);
            _progressTrack.Visible = false;
            _progressBar.Dock = DockStyle.Left;
            _progressBar.Width = 0;
            _progressTrack.Controls.Add(_progressBar);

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
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
            };
            buttons.Controls.AddRange(new Control[] { _download, _close });
            buttons.Dock = DockStyle.None;
            buttons.Anchor = AnchorStyles.Right;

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

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7, Padding = new Padding(16) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // title
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // subtitle
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // list
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // status
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // progress
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // separator
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // buttons
            root.Controls.Add(_title, 0, 0);
            root.Controls.Add(_subtitle, 0, 1);
            root.Controls.Add(_versions, 0, 2);
            root.Controls.Add(_status, 0, 3);
            root.Controls.Add(_progressTrack, 0, 4);
            root.Controls.Add(_separator, 0, 5);
            root.Controls.Add(footer, 0, 6);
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
            DesignerDownload? choose = null;
            foreach (DesignerDownload download in available)
            {
                if (download.VersionText == selected) choose = download;
            }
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
                if (latest == null || latest.Count == 0 || IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(() => { if (!_busy) ShowDownloads(latest); }));
                }
                catch (InvalidOperationException)
                {
                    // The window closed in the meantime
                }
            });
        }

        private void StartDownload(bool inDefaultBrowser)
        {
            var download = _versions.SelectedItem as DesignerDownload;
            if (_busy || download == null) return;

            _busy = true;
            _current = download;
            UpdateButtons();
            ShowProgress(0);

            if (_downloader == null) _downloader = _environment.CreateDownloader(this, _theme);
            _downloader.Start(download, this, inDefaultBrowser);
        }

        void IDownloadCallbacks.Status(string message) => ShowStatus(message);

        void IDownloadCallbacks.Progress(long received, long? total)
        {
            if (!_busy) return;
            const double MB = 1024 * 1024;
            if (total.HasValue && total.Value > 0)
            {
                ShowProgress((double)received / total.Value);
                ShowStatus(string.Format("Downloading {0}\u2026 {1:N0} of {2:N0} MB", _current, received / MB, total.Value / MB));
            }
            else
            {
                ShowStatus(string.Format("Downloading {0}\u2026 {1:N0} MB", _current, received / MB));
            }
        }

        void IDownloadCallbacks.Failed(string message)
        {
            Finish(message);
        }

        void IDownloadCallbacks.Completed(string zipPath)
        {
            DesignerDownload? download = _current;
            if (!_busy || download == null) return;

            ShowProgress(1);
            ShowStatus("Unpacking " + download + "\u2026");
            string folder = _environment.UnpackFolder(download.VersionText);

            Func<string?> unpack = () =>
            {
                InstallerPackage.Extract(zipPath, folder);
                return InstallerPackage.FindInstaller(folder);
            };

            if (!_environment.Background)
            {
                try { RunInstaller(folder, unpack()); }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException)
                {
                    Finish("The download could not be unpacked: " + ex.Message);
                }
                return;
            }

            Task.Run(unpack).ContinueWith(task =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (task.Status == TaskStatus.RanToCompletion) RunInstaller(folder, task.Result);
                        else Finish("The download could not be unpacked: " + task.Exception?.GetBaseException().Message);
                    }));
                }
                catch (InvalidOperationException)
                {
                    // The window closed in the meantime
                }
            });
        }

        private void RunInstaller(string folder, string? installer)
        {
            if (installer == null)
            {
                _environment.Open(folder);
                Finish("The download was unpacked, but it is not clear which file is the installer. The folder is open so you can run it yourself.");
                return;
            }

            // Only a program signed by QSC is started automatically
            string? signer = _environment.ValidSigner(installer);
            if (!InstallerPackage.IsQscSigner(signer))
            {
                _environment.Open(folder);
                Finish(signer == null
                    ? "The installer has no valid signature, so it was not started. The folder is open if you want to run it yourself."
                    : "The installer is signed by \"" + signer + "\", not QSC, so it was not started. The folder is open if you want to run it yourself.");
                return;
            }

            Process? process;
            try
            {
                process = _environment.StartInstaller(installer);
            }
            catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is InvalidOperationException)
            {
                Finish("The installer was not started: " + ex.Message);
                return;
            }

            InstallerStarted = true;
            _progressTrack.Visible = false;
            if (process == null)
            {
                Finish("The installer has started (signed by " + signer + "). Close this window when it has finished.");
                return;
            }

            ShowStatus("The installer is running (signed by " + signer + "). This window closes when it finishes.");
            process.EnableRaisingEvents = true;
            process.Exited += (sender, e) =>
            {
                process.Dispose();
                if (IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke(new Action(() => { _busy = false; DialogResult = DialogResult.OK; Close(); })); }
                catch (InvalidOperationException) { }
            };
            if (process.HasExited)
            {
                _busy = false;
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        // Ends the current download attempt, leaving the window open with a message
        private void Finish(string message)
        {
            _busy = false;
            _current = null;
            _progressTrack.Visible = false;
            ShowStatus(message);
            UpdateButtons();
        }

        private void CancelOrClose()
        {
            if (_busy && !InstallerStarted)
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
            _close.Text = _busy && !InstallerStarted ? "Cancel" : "Close";
        }

        private void ShowStatus(string message)
        {
            _status.Text = message;
            _status.Visible = true;
        }

        private void ShowProgress(double fraction)
        {
            _progressTrack.Visible = true;
            _progressBar.Width = (int)Math.Round(_progressTrack.ClientSize.Width * Math.Max(0, Math.Min(1, fraction)));
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _downloader?.Cancel();
            _downloader?.Dispose();
            base.OnFormClosed(e);
        }
    }
}
