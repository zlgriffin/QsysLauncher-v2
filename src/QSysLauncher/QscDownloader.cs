using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace QSysLauncher
{
    /// <summary>What a download reports back to the window that started it.</summary>
    internal interface IDownloadCallbacks
    {
        /// <summary>A status line, for example while waiting for the sign-in.</summary>
        void Status(string message);
        void Progress(long received, long? total);
        void Completed(string zipPath);
        void Failed(string message);
    }

    /// <summary>Fetches an installer zip from QSC.</summary>
    internal interface IDownloader : IDisposable
    {
        /// <param name="inDefaultBrowser">
        /// True to sign in and download with the user's own browser (and its password manager)
        /// instead of the launcher's sign-in window.
        /// </param>
        void Start(DesignerDownload download, IDownloadCallbacks callbacks, bool inDefaultBrowser);
        void Cancel();
    }

    /// <summary>
    /// Downloads through a sign-in window inside the launcher when the WebView2 browser
    /// component is available. Otherwise it opens QSC's link in the default browser and
    /// waits for the zip to appear in the Downloads folder.
    /// </summary>
    internal sealed class QscDownloader : IDownloader
    {
        private readonly Form _owner;
        private readonly AppTheme _theme;
        private readonly Timer _watch = new Timer { Interval = 1500 };
        private IDisposable? _browser;
        private DesignerDownload? _watched;
        private IDownloadCallbacks? _callbacks;

        public QscDownloader(Form owner, AppTheme theme)
        {
            _owner = owner;
            _theme = theme;
            _watch.Tick += (sender, e) => CheckDownloadsFolder();
        }

        public void Start(DesignerDownload download, IDownloadCallbacks callbacks, bool inDefaultBrowser)
        {
            _callbacks = callbacks;
            try
            {
                if (!inDefaultBrowser && StartInWindow(download, callbacks)) return;
            }
            catch (Exception ex) when (ex is FileNotFoundException || ex is FileLoadException || ex is DllNotFoundException || ex is TypeLoadException)
            {
                // The browser component's files are not next to the program
            }

            // Fallback: the default browser does the download
            _watched = download;
            InstallerPackage.Open(download.Url);
            callbacks.Status("Your browser is downloading it from QSC. Sign in there if asked. Waiting for the file to arrive in your Downloads folder\u2026");
            _watch.Start();
        }

        // Kept separate so the browser component is only loaded when this runs
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool StartInWindow(DesignerDownload download, IDownloadCallbacks callbacks)
        {
            if (!QscBrowser.IsAvailable()) return false;

            var browser = _browser as QscBrowser;
            if (browser == null)
            {
                browser = new QscBrowser(_theme);
                _browser = browser;
            }
            browser.Start(download, _owner, callbacks);
            return true;
        }

        private void CheckDownloadsFolder()
        {
            if (_watched == null || _callbacks == null) return;

            string? zip = InstallerPackage.FindZip(InstallerPackage.DownloadsFolder(), _watched.VersionText);
            if (zip == null) return;

            _watch.Stop();
            _watched = null;
            _callbacks.Completed(zip);
        }

        public void Cancel()
        {
            _watch.Stop();
            _watched = null;
            CancelWindow();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void CancelWindow()
        {
            try { (_browser as QscBrowser)?.Cancel(); }
            catch (Exception ex) when (ex is FileNotFoundException || ex is FileLoadException || ex is TypeLoadException) { }
        }

        public void Dispose()
        {
            _watch.Dispose();
            _browser?.Dispose();
        }
    }

    /// <summary>
    /// A window showing QSC's own website: its sign-in page when needed, then its download
    /// page. The launcher never sees the password; it only receives the file QSC's page
    /// downloads. The sign-in is remembered in the launcher's own browser profile.
    /// </summary>
    internal sealed class QscBrowser : Form
    {
        private readonly WebView2 _view = new WebView2 { Dock = DockStyle.Fill };
        private Task? _ready;
        private IDownloadCallbacks? _callbacks;
        private CoreWebView2DownloadOperation? _operation;
        private bool _finished = true;

        public QscBrowser(AppTheme theme)
        {
            Text = "Sign in to QSC";
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new System.Drawing.Size(820, 900);
            MinimumSize = new System.Drawing.Size(480, 480);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            BackColor = Palette.For(theme).Background;
            Controls.Add(_view);
            HandleCreated += (sender, e) => NativeMethods.SetTitleBarTheme(Handle, theme == AppTheme.Dark);
        }

        // Never larger than the screen it opens on
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            System.Drawing.Rectangle area = Screen.FromControl(this).WorkingArea;
            Size = new System.Drawing.Size(Math.Min(Width, area.Width - 40), Math.Min(Height, area.Height - 40));
            if (Owner != null)
            {
                Location = new System.Drawing.Point(
                    Math.Max(area.Left + 20, Math.Min(Owner.Left + (Owner.Width - Width) / 2, area.Right - Width - 20)),
                    Math.Max(area.Top + 20, Math.Min(Owner.Top + (Owner.Height - Height) / 2, area.Bottom - Height - 20)));
            }
        }

        /// <summary>Where the sign-in session is kept between runs.</summary>
        public static string ProfileFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QSysLauncher", "WebView2");

        /// <summary>True if the WebView2 browser component is installed (it is part of Windows 11).</summary>
        public static bool IsAvailable()
        {
            try
            {
                return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
            }
            catch (WebView2RuntimeNotFoundException)
            {
                return false;
            }
        }

        public async void Start(DesignerDownload download, Form owner, IDownloadCallbacks callbacks)
        {
            _callbacks = callbacks;
            _operation = null;
            _finished = false;
            callbacks.Status("Opening QSC\u2026 Sign in if asked; the download starts by itself afterwards.");

            try
            {
                if (!Visible) Show(owner);
                if (_ready == null) _ready = Prepare();
                await _ready;
                _view.CoreWebView2.Navigate(download.Url);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                _ready = null;
                Fail("The sign-in window could not be opened: " + ex.Message);
            }
        }

        private async Task Prepare()
        {
            CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, ProfileFolder);
            await _view.EnsureCoreWebView2Async(environment);

            CoreWebView2 core = _view.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            // Offer to save and fill in the sign-in, like Edge does; it is kept in the launcher's profile
            core.Settings.IsPasswordAutosaveEnabled = true;
            core.Settings.IsGeneralAutofillEnabled = true;
            core.DownloadStarting += OnDownloadStarting;
            // QSC's page closes itself when it is done
            core.WindowCloseRequested += (sender, e) => Hide();
            // Keep everything in this one window
            core.NewWindowRequested += (sender, e) =>
            {
                e.Handled = true;
                core.Navigate(e.Uri);
            };
        }

        private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
        {
            IDownloadCallbacks? callbacks = _callbacks;
            if (callbacks == null || _finished || _operation != null)
            {
                e.Cancel = true;
                return;
            }

            string name = Path.GetFileName(e.ResultFilePath);
            if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                e.Cancel = true;
                Fail("QSC sent an unexpected file (" + name + "), so it was not downloaded.");
                return;
            }

            string folder = Path.Combine(Path.GetDirectoryName(ProfileFolder)!, "Downloads");
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, name);
            try { if (File.Exists(target)) File.Delete(target); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }

            e.ResultFilePath = target;
            e.Handled = true;       // no browser download pop-up; the launcher shows progress
            Hide();

            CoreWebView2DownloadOperation operation = e.DownloadOperation;
            _operation = operation;
            operation.BytesReceivedChanged += (s, args) =>
            {
                object? total = operation.TotalBytesToReceive;
                callbacks.Progress(operation.BytesReceived, total == null ? (long?)null : Convert.ToInt64(total));
            };
            operation.StateChanged += (s, args) =>
            {
                if (_finished) return;
                if (operation.State == CoreWebView2DownloadState.Completed)
                {
                    _finished = true;
                    callbacks.Completed(target);
                }
                else if (operation.State == CoreWebView2DownloadState.Interrupted)
                {
                    Fail("The download stopped (" + operation.InterruptReason + ").");
                }
            };
        }

        /// <summary>Stops a download or sign-in that is under way.</summary>
        public void Cancel()
        {
            _finished = true;
            try { _operation?.Cancel(); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.Runtime.InteropServices.COMException) { }
            if (Visible) Hide();
        }

        private void Fail(string message)
        {
            if (_finished) return;
            _finished = true;
            if (Visible) Hide();
            _callbacks?.Failed(message);
        }

        // Closing the window cancels the sign-in but keeps the browser for next time
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                if (_operation == null) Fail("The QSC sign-in window was closed.");
                else Hide();
            }
            base.OnFormClosing(e);
        }
    }
}
