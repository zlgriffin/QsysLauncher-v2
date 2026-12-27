using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace QSysLauncher
{
    /// <summary>The launcher window: a list of installed Designer versions with Launch and Cancel.</summary>
    internal sealed class MainForm : Form
    {
        // Segoe MDL2 Assets glyphs for the theme toggle
        private const string SunGlyph = "\uE706";
        private const string MoonGlyph = "\uE708";

        private readonly string? _designFile;
        private readonly Func<IReadOnlyList<DesignerInstall>> _findInstalls;
        private readonly Action<DesignerInstall, string?> _launchDesigner;
        private readonly Action<AppTheme> _saveTheme;

        private readonly Label _title = new Label();
        private readonly Label _subtitle = new Label();
        private readonly CardPanel _fileCard = new CardPanel();
        private readonly Label _fileName = new Label();
        private readonly Label _fileVersion = new Label();
        private readonly VersionListBox _versions = new VersionListBox();
        private readonly CardPanel _noVersionsCard = new CardPanel();
        private readonly Label _noVersions = new Label();
        private readonly Label _error = new Label();
        private readonly Panel _separator = new Panel();
        private readonly FluentButton _launch = new FluentButton { Kind = ButtonKind.Primary };
        private readonly FluentButton _cancel = new FluentButton { Kind = ButtonKind.Secondary };
        private readonly FluentButton _themeToggle = new FluentButton { Kind = ButtonKind.Subtle };
        private readonly FluentButton _getVersions = new FluentButton { Kind = ButtonKind.Secondary };
        private readonly ToolTip _toolTip = new ToolTip();

        private AppTheme _theme;

        // The Designer version the design file was saved with, once it has been read
        private Version? _designVersion;

        /// <summary>What the download window uses to reach QSC and run installers; tests replace it.</summary>
        internal DownloadEnvironment DownloadEnvironment { get; set; } = new DownloadEnvironment();

        // Set once a launch has started, so a double-click or a held Enter key
        // cannot start Designer twice
        private bool _launching;

        public MainForm(string? designFile)
            : this(designFile, DesignerLocator.FindAll, DesignerLauncher.Launch, ThemeSettings.Load(), ThemeSettings.Save)
        {
        }

        /// <summary>Lets tests supply the installed versions and theme, and observe launches and saved settings.</summary>
        internal MainForm(
            string? designFile,
            Func<IReadOnlyList<DesignerInstall>> findInstalls,
            Action<DesignerInstall, string?> launchDesigner,
            AppTheme theme,
            Action<AppTheme> saveTheme)
        {
            _designFile = designFile;
            _findInstalls = findInstalls;
            _launchDesigner = launchDesigner;
            _theme = theme;
            _saveTheme = saveTheme;
            BuildLayout();
            ApplyTheme();
        }

        /// <summary>The theme currently shown.</summary>
        internal AppTheme Theme => _theme;

        private void BuildLayout()
        {
            SuspendLayout();

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 10.5F);
            Text = "Q-SYS Launcher";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(440, 540);

            var semibold = new Font("Segoe UI Semibold", 10.5F);

            // Title row: logo, title, theme toggle
            var logo = new PictureBox
            {
                Image = LoadLogo(),
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(32, 32),
                Margin = new Padding(0, 0, 8, 0),
                Anchor = AnchorStyles.Left,
            };

            _title.Text = "Q-SYS Launcher";
            _title.Font = new Font("Segoe UI Semibold", 13.5F);
            _title.AutoSize = true;
            _title.Anchor = AnchorStyles.Left;
            _title.Margin = new Padding(0);

            _themeToggle.Name = "themeToggle";
            _themeToggle.Font = new Font("Segoe MDL2 Assets", 12F);
            _themeToggle.Size = new Size(32, 32);
            _themeToggle.Margin = new Padding(0);
            _themeToggle.Anchor = AnchorStyles.Right;
            _themeToggle.TabIndex = 3;
            _themeToggle.Click += (sender, e) => ToggleTheme();

            var titleRow = new TableLayoutPanel
            {
                ColumnCount = 3,
                RowCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8),
            };
            titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            titleRow.Controls.Add(logo, 0, 0);
            titleRow.Controls.Add(_title, 1, 0);
            titleRow.Controls.Add(_themeToggle, 2, 0);

            _subtitle.Name = "subtitle";
            _subtitle.AutoSize = true;
            _subtitle.Margin = new Padding(0, 0, 0, 8);

            // File card: design name and the Designer version it was saved with
            _fileName.Name = "fileName";
            _fileName.Font = semibold;
            _fileName.AutoSize = false;
            _fileName.AutoEllipsis = true;
            _fileName.Dock = DockStyle.Top;

            _fileVersion.Name = "fileVersion";
            _fileVersion.Font = new Font("Segoe UI", 9F);
            _fileVersion.AutoSize = false;
            _fileVersion.AutoEllipsis = true;
            _fileVersion.Dock = DockStyle.Top;

            _fileCard.Name = "fileCard";
            _fileCard.Padding = new Padding(12, 8, 12, 8);
            _fileCard.Margin = new Padding(0, 0, 0, 16);
            _fileCard.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _fileCard.Visible = false;
            // Docking runs from the last control added to the first, so the name ends up on top
            _fileCard.Controls.Add(_fileVersion);
            _fileCard.Controls.Add(_fileName);

            // Version list
            _versions.Name = "versions";
            _versions.AccessibleName = "Installed Q-SYS Designer versions";
            _versions.Dock = DockStyle.Fill;
            _versions.Font = new Font("Segoe UI Semibold", 12F);
            _versions.TabIndex = 0;
            _versions.SelectedIndexChanged += (sender, e) => UpdateLaunchButton();
            _versions.MouseClick += OnVersionClicked;

            _noVersions.Name = "noVersions";
            _noVersions.Text = "No Q-SYS Designer installations were found.";
            _noVersions.Dock = DockStyle.Fill;
            _noVersions.TextAlign = ContentAlignment.MiddleCenter;

            _noVersionsCard.Dock = DockStyle.Top;
            _noVersionsCard.Height = 72;
            _noVersionsCard.Padding = new Padding(12);
            _noVersionsCard.Visible = false;
            _noVersionsCard.Controls.Add(_noVersions);

            var listArea = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
            listArea.Controls.Add(_versions);
            listArea.Controls.Add(_noVersionsCard);

            _error.Name = "error";
            _error.Font = new Font("Segoe UI", 9F);
            _error.AutoSize = true;
            _error.MaximumSize = new Size(408, 0);
            _error.Margin = new Padding(0, 0, 0, 8);
            _error.Visible = false;

            // Footer: a separator line above right-aligned buttons
            _separator.Height = 1;
            _separator.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _separator.Margin = new Padding(0, 0, 0, 12);

            _launch.Name = "launch";
            _launch.Text = "Launch";
            _launch.Font = semibold;
            _launch.Size = new Size(80, 32);
            _launch.Margin = new Padding(8, 0, 0, 0);
            _launch.TabIndex = 1;
            _launch.Enabled = false;
            _launch.Click += (sender, e) => LaunchSelected();

            _cancel.Name = "cancel";
            _cancel.Text = "Cancel";
            _cancel.Font = semibold;
            _cancel.Size = new Size(80, 32);
            _cancel.Margin = new Padding(0);
            _cancel.TabIndex = 2;
            _cancel.Click += (sender, e) => Close();

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
            };
            buttons.Controls.AddRange(new Control[] { _launch, _cancel });

            _getVersions.Name = "getVersions";
            _getVersions.Text = "Download\u2026";
            _getVersions.Font = semibold;
            _getVersions.Size = new Size(104, 32);
            _getVersions.Margin = new Padding(0);
            _getVersions.Anchor = AnchorStyles.Left;
            _getVersions.TabIndex = 4;
            _getVersions.Click += (sender, e) => ShowDownloads();
            _toolTip.SetToolTip(_getVersions, "Download another Q-SYS Designer version from QSC");

            // A fixed height, one button tall: an auto-sized panel nested here grows too tall
            // on scaled displays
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
            // Both sides sit centred in the row, so their buttons line up
            buttons.Dock = DockStyle.None;
            buttons.Anchor = AnchorStyles.Right;
            footer.Controls.Add(_getVersions, 0, 0);
            footer.Controls.Add(buttons, 1, 0);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 7,
                Padding = new Padding(16),
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // title row
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // subtitle
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // file card
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));   // version list
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // error
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // separator
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));        // buttons
            root.Controls.Add(titleRow, 0, 0);
            root.Controls.Add(_subtitle, 0, 1);
            root.Controls.Add(_fileCard, 0, 2);
            root.Controls.Add(listArea, 0, 3);
            root.Controls.Add(_error, 0, 4);
            root.Controls.Add(_separator, 0, 5);
            root.Controls.Add(footer, 0, 6);
            Controls.Add(root);

            // Enter launches the selected version and Escape closes, wherever the focus is.
            // A focused button handles Enter itself, so Enter on Cancel cancels.
            AcceptButton = _launch;
            CancelButton = _cancel;

            ResumeLayout(false);
            PerformLayout();
        }

        private static Image? LoadLogo()
        {
            using (Stream? stream = typeof(MainForm).Assembly.GetManifestResourceStream("QSysLauncher.logo.png"))
            {
                // Copy the image so the stream can be closed
                return stream == null ? null : new Bitmap(Image.FromStream(stream));
            }
        }

        /// <summary>Colours every control for the current theme.</summary>
        private void ApplyTheme()
        {
            Palette p = Palette.For(_theme);
            bool dark = _theme == AppTheme.Dark;

            BackColor = p.Background;
            ForeColor = p.Text;

            _title.ForeColor = p.Text;
            _subtitle.ForeColor = p.TextSecondary;

            _fileCard.BackColor = p.BackgroundAlt;
            _fileCard.BorderColor = p.StrokeSubtle;
            _fileName.ForeColor = p.Text;
            _fileVersion.ForeColor = p.TextTertiary;

            _versions.Palette = p;
            _versions.ForeColor = p.Text;

            _noVersionsCard.BackColor = p.BackgroundAlt;
            _noVersionsCard.BorderColor = p.StrokeSubtle;
            _noVersions.ForeColor = p.TextSecondary;

            _error.ForeColor = p.Error;
            _separator.BackColor = p.StrokeSubtle;

            _launch.Palette = p;
            _cancel.Palette = p;
            _getVersions.Palette = p;
            _themeToggle.Palette = p;

            // The toggle shows the theme it switches to
            _themeToggle.Text = dark ? SunGlyph : MoonGlyph;
            string hint = dark ? "Switch to light theme" : "Switch to dark theme";
            _themeToggle.AccessibleName = hint;
            _toolTip.SetToolTip(_themeToggle, hint);

            if (IsHandleCreated) NativeMethods.SetTitleBarTheme(Handle, dark);
            Invalidate(true);
        }

        private void ToggleTheme()
        {
            _theme = _theme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
            ApplyTheme();
            _saveTheme(_theme);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.SetTitleBarTheme(Handle, _theme == AppTheme.Dark);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            // Text heights are already in screen pixels, so they are applied here, after the
            // layout has been scaled for the display, rather than being scaled a second time
            _fileName.Height = _fileName.PreferredHeight;
            _fileVersion.Height = _fileVersion.PreferredHeight;
            _fileCard.Height = _fileCard.Padding.Vertical + _fileName.Height + _fileVersion.Height;

            LoadInstalls();
        }

        // Fills the list with the installed versions and matches the design file against them
        private void LoadInstalls()
        {
            IReadOnlyList<DesignerInstall> installs = _findInstalls();
            _versions.MatchedItem = null;
            _versions.Items.Clear();
            foreach (DesignerInstall install in installs) _versions.Items.Add(install);

            _versions.Visible = installs.Count > 0;
            _noVersionsCard.Visible = installs.Count == 0;
            _error.Visible = false;

            if (_designFile == null)
            {
                _subtitle.Text = "Select a Q-SYS Designer version to launch:";
            }
            else
            {
                _subtitle.Text = "Select a Q-SYS Designer version to open this design:";
                ShowDesignFile(_designFile, installs);
            }

            UpdateLaunchButton();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Arrow keys work straight away
            if (_versions.Visible) _versions.Focus();
        }

        private void ShowDesignFile(string designFile, IReadOnlyList<DesignerInstall> installs)
        {
            _fileName.Text = Path.GetFileNameWithoutExtension(designFile);
            _fileCard.Visible = true;

            if (!File.Exists(designFile))
            {
                _fileVersion.Text = "File not found";
                ShowError("The design file was not found: " + designFile);
                return;
            }

            Version? fileVersion;
            try
            {
                fileVersion = DesignFile.ReadVersion(designFile);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _fileVersion.Text = "Version unknown (the file could not be read)";
                ShowError(ex.Message);
                return;
            }

            _designVersion = fileVersion;
            if (fileVersion == null)
            {
                _fileVersion.Text = "Version unknown";
                return;
            }

            DesignerInstall? match = VersionMatcher.FindMatch(fileVersion, installs);
            if (match != null)
            {
                _versions.MatchedItem = match;
                _versions.SelectedItem = match;
                _fileVersion.Text = "Version: " + fileVersion + " \u2013 matching version selected";
            }
            else
            {
                _fileVersion.Text = "Version: " + fileVersion + " \u2013 no matching version installed";
            }
        }

        // Clicking a version launches it straight away
        private void OnVersionClicked(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            int index = _versions.RowAt(e.Location);
            if (index < 0) return;

            _versions.SelectedIndex = index;
            LaunchSelected();
        }

        private void LaunchSelected()
        {
            if (_launching) return;

            var install = _versions.SelectedItem as DesignerInstall;
            if (install == null) return;

            _launching = true;
            try
            {
                _launchDesigner(install, _designFile);
            }
            catch (Exception ex) when (ex is IOException || ex is Win32Exception || ex is InvalidOperationException)
            {
                // Stay open so the user can pick another version or try again
                _launching = false;
                ShowError("Could not launch " + install.Name + ": " + ex.Message);
                return;
            }

            Close();
        }

        // Opens the download window, then looks again for installed versions
        private void ShowDownloads()
        {
            var installs = new List<DesignerInstall>();
            foreach (object item in _versions.Items) installs.Add((DesignerInstall)item);

            using (var downloads = new DownloadForm(installs, _designVersion, _theme, DownloadEnvironment))
            {
                downloads.ShowDialog(this);
            }

            LoadInstalls();
            if (_versions.Visible) _versions.Focus();
        }

        private void UpdateLaunchButton()
        {
            _launch.Enabled = _versions.SelectedItem != null;
        }

        private void ShowError(string message)
        {
            _error.Text = message;
            _error.Visible = true;
        }
    }
}
