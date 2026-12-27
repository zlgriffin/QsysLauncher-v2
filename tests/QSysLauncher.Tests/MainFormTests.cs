using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Xunit;

namespace QSysLauncher.Tests
{
    /// <summary>
    /// Drives the real launcher window in-process, with stand-ins for the installed
    /// versions and for starting Designer, so every launch is recorded rather than run.
    /// </summary>
    public class MainFormTests
    {
        private static readonly DesignerInstall[] Installs =
        {
            new DesignerInstall("Q-SYS Designer 9.4", new Version(9, 4, 1), @"C:\QSC\9.4\Q-Sys Designer.exe"),
            new DesignerInstall("Q-SYS Designer 9.13", new Version(9, 13, 1), @"C:\QSC\9.13\Q-Sys Designer.exe"),
            new DesignerInstall("Q-SYS Designer 10.5", new Version(10, 5, 2), @"C:\QSC\10.5\Q-Sys Designer.exe"),
        };

        private sealed class Window
        {
            public MainForm Form = null!;
            public readonly List<string> Launches = new List<string>();
            public readonly List<AppTheme> SavedThemes = new List<AppTheme>();
            public Button ThemeToggle => Find<Button>("themeToggle");

            /// <summary>A click in the gap just below a row, between two rows.</summary>
            public void ClickGapBelow(int row)
            {
                Rectangle r = Versions.GetItemRectangle(row);
                RaiseMouseClick(new Point(r.Left + 10, r.Bottom - 2), MouseButtons.Left);
            }
            public Exception? LaunchError;
            public Action? DuringLaunch;

            public ListBox Versions => Find<ListBox>("versions");
            public Button Launch => Find<Button>("launch");
            public Button Cancel => Find<Button>("cancel");
            public Label Error => Find<Label>("error");
            public Label FileVersion => Find<Label>("fileVersion");
            public string? Selected => (Versions.SelectedItem as DesignerInstall)?.Name;
            public bool Closed => Form.IsDisposed || !Form.Visible;

            private T Find<T>(string name) where T : Control => (T)Form.Controls.Find(name, true).Single();

            /// <summary>Raises the same event Windows Forms raises for a real left click on a row.</summary>
            public void Click(int row, MouseButtons button = MouseButtons.Left)
            {
                Rectangle r = Versions.GetItemRectangle(row);
                RaiseMouseClick(new Point(r.Left + 10, r.Top + r.Height / 2), button);
            }

            public void ClickBelowLastRow()
            {
                Rectangle last = Versions.GetItemRectangle(Versions.Items.Count - 1);
                RaiseMouseClick(new Point(last.Left + 10, last.Bottom + 20), MouseButtons.Left);
            }

            private void RaiseMouseClick(Point at, MouseButtons button)
            {
                MethodInfo onMouseClick = typeof(Control).GetMethod("OnMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
                onMouseClick.Invoke(Versions, new object[] { new MouseEventArgs(button, 1, at.X, at.Y, 0) });
                Application.DoEvents();
            }
        }

        // Windows Forms needs a single-threaded apartment; xUnit runs tests on worker threads
        private static void WithWindow(string? designFile, Action<Window> test,
            IReadOnlyList<DesignerInstall>? installs = null, AppTheme theme = AppTheme.Dark)
        {
            ExceptionDispatchInfo? failure = null;
            var thread = new Thread(() =>
            {
                var window = new Window();
                try
                {
                    window.Form = new MainForm(
                        designFile,
                        () => installs ?? Installs,
                        (install, file) =>
                        {
                            window.Launches.Add(install.Name + (file == null ? "" : " + " + Path.GetFileName(file)));
                            Action? during = window.DuringLaunch;
                            window.DuringLaunch = null;
                            during?.Invoke();
                            if (window.LaunchError != null) throw window.LaunchError;
                        },
                        theme,
                        saved => window.SavedThemes.Add(saved));
                    window.Form.Show();
                    Application.DoEvents();
                    test(window);
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex);
                }
                finally
                {
                    if (window.Form != null && !window.Form.IsDisposed) window.Form.Dispose();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            failure?.Throw();
        }

        private static string DesignFileWithVersion(string version)
        {
            string path = Path.Combine(Path.GetTempPath(), "launcher-test-" + Guid.NewGuid().ToString("N") + ".QSYS");
            File.WriteAllBytes(path, Encoding.ASCII.GetBytes("\0\u0001\0\0Q-Sys Designer, Version=" + version + ", Culture=neutral"));
            return path;
        }

        private static void WithDesignFile(string version, Action<string> test)
        {
            string path = DesignFileWithVersion(version);
            try { test(path); }
            finally { File.Delete(path); }
        }

        [Fact]
        public void WithoutAFileNothingIsSelectedAndLaunchIsDisabled()
        {
            WithWindow(null, w =>
            {
                Assert.Equal(new[] { "Q-SYS Designer 9.4", "Q-SYS Designer 9.13", "Q-SYS Designer 10.5" },
                    w.Versions.Items.Cast<DesignerInstall>().Select(i => i.Name));
                Assert.Null(w.Selected);
                Assert.False(w.Launch.Enabled);
            });
        }

        [Fact]
        public void TheMatchingVersionIsSelectedForADesignFile()
        {
            WithDesignFile("9.13.0.0", file => WithWindow(file, w =>
            {
                Assert.Equal("Q-SYS Designer 9.13", w.Selected);
                Assert.True(w.Launch.Enabled);
                Assert.Contains("matching version selected", w.FileVersion.Text);
            }));
        }

        [Fact]
        public void A91FileDoesNotSelect913()
        {
            WithDesignFile("9.1.2.0", file => WithWindow(file, w =>
            {
                Assert.Null(w.Selected);
                Assert.False(w.Launch.Enabled);
                Assert.Contains("no matching version installed", w.FileVersion.Text);
            }));
        }

        [Fact]
        public void ClickingAVersionLaunchesItWithTheFileAndCloses()
        {
            WithDesignFile("9.13.0.0", file => WithWindow(file, w =>
            {
                w.Click(2);

                Assert.Equal(new[] { "Q-SYS Designer 10.5 + " + Path.GetFileName(file) }, w.Launches);
                Assert.True(w.Closed);
            }));
        }

        [Fact]
        public void ClickingAVersionWithoutAFileLaunchesItAlone()
        {
            WithWindow(null, w =>
            {
                w.Click(0);
                Assert.Equal(new[] { "Q-SYS Designer 9.4" }, w.Launches);
            });
        }

        [Fact]
        public void ASecondClickWhileLaunchingDoesNotLaunchAgain()
        {
            WithWindow(null, w =>
            {
                // The second click of a double-click arrives while the first launch is still in progress
                w.DuringLaunch = () => w.Click(1);
                w.Click(1);

                Assert.Single(w.Launches);
                Assert.True(w.Closed);
            });
        }

        [Fact]
        public void RightClicksAndClicksOnEmptySpaceDoNotLaunch()
        {
            WithWindow(null, w =>
            {
                w.Click(1, MouseButtons.Right);
                w.ClickBelowLastRow();

                Assert.Empty(w.Launches);
                Assert.False(w.Closed);
            });
        }

        [Fact]
        public void AClickInTheGapBetweenRowsDoesNotLaunch()
        {
            WithWindow(null, w =>
            {
                w.ClickGapBelow(0);

                Assert.Empty(w.Launches);
                Assert.False(w.Closed);
            });
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        // Moves the mouse (as far as the list is concerned) to the middle of a row
        private static void MoveMouseOver(Window w, int row, int offsetX = 0)
        {
            Rectangle r = w.Versions.GetItemRectangle(row);
            int x = r.Left + 40 + offsetX, y = r.Top + 20;
            SendMessage(w.Versions.Handle, 0x0200 /* WM_MOUSEMOVE */, IntPtr.Zero, (IntPtr)((y << 16) | x));
            w.Versions.Update();
            Application.DoEvents();
        }

        [Fact]
        public void HoveringARowLeavesRowsThatDidNotChangeAlone()
        {
            // Three versions; the middle one (9.13) matches the file, so it is selected and focused
            WithDesignFile("9.13.0.0", file => WithWindow(file, w =>
            {
                var list = (VersionListBox)w.Versions;
                w.Versions.Update();
                Application.DoEvents();

                // Windows always redraws the focused row (1) along with whatever else is painted

                list.DrawnRows.Clear();
                MoveMouseOver(w, 0);
                Assert.Contains(0, list.DrawnRows);
                Assert.DoesNotContain(2, list.DrawnRows);

                list.DrawnRows.Clear();
                MoveMouseOver(w, 0, offsetX: 25);
                // (the test's pretend mouse can "leave" between moves, so rows 0 and 1 may repaint)
                Assert.DoesNotContain(2, list.DrawnRows);   // moving within a row never touches other rows

                list.DrawnRows.Clear();
                MoveMouseOver(w, 2);
                Assert.Contains(2, list.DrawnRows);
            }));
        }

        [Fact]
        public void ErasingTheListDoesNotWipeTheRows()
        {
            // Wiping rows to the background colour before redrawing them is what shows as flicker
            WithWindow(null, w =>
            {
                Color marker = Color.FromArgb(255, 0, 255);
                Rectangle firstRow = w.Versions.GetItemRectangle(0);
                Rectangle lastRow = w.Versions.GetItemRectangle(w.Versions.Items.Count - 1);

                using (var bitmap = new Bitmap(w.Versions.ClientSize.Width, w.Versions.ClientSize.Height))
                {
                    using (Graphics g = Graphics.FromImage(bitmap))
                    {
                        g.Clear(marker);
                        IntPtr hdc = g.GetHdc();
                        try { SendMessage(w.Versions.Handle, 0x0014 /* WM_ERASEBKGND */, hdc, IntPtr.Zero); }
                        finally { g.ReleaseHdc(hdc); }
                    }

                    Assert.Equal(marker.ToArgb(), bitmap.GetPixel(firstRow.Left + 10, firstRow.Top + 10).ToArgb());
                    Assert.Equal(marker.ToArgb(), bitmap.GetPixel(lastRow.Left + 10, lastRow.Bottom - 3).ToArgb());
                    Assert.Equal(Palette.Dark.Background.ToArgb(),
                        bitmap.GetPixel(10, lastRow.Bottom + 5).ToArgb() | unchecked((int)0xFF000000));
                }
            });
        }

        [Fact]
        public void TheWindowUsesTheDarkThemeWhenAskedTo()
        {
            WithWindow(null, w =>
            {
                Assert.Equal(AppTheme.Dark, w.Form.Theme);
                Assert.Equal(Palette.Dark.Background, w.Form.BackColor);
                Assert.Equal(Palette.Dark.Background, w.Versions.BackColor);
            });
        }

        [Fact]
        public void TheWindowUsesTheLightThemeWhenAskedTo()
        {
            WithWindow(null, w =>
            {
                Assert.Equal(Palette.Light.Background, w.Form.BackColor);
                Assert.Equal(Palette.Light.Text, w.Form.ForeColor);
            }, theme: AppTheme.Light);
        }

        [Fact]
        public void TheToggleSwitchesThemeAndRemembersTheChoice()
        {
            WithWindow(null, w =>
            {
                w.ThemeToggle.PerformClick();
                Application.DoEvents();

                Assert.Equal(AppTheme.Light, w.Form.Theme);
                Assert.Equal(Palette.Light.Background, w.Form.BackColor);

                w.ThemeToggle.PerformClick();
                Application.DoEvents();

                Assert.Equal(AppTheme.Dark, w.Form.Theme);
                Assert.Equal(Palette.Dark.Background, w.Form.BackColor);
                Assert.Equal(new[] { AppTheme.Light, AppTheme.Dark }, w.SavedThemes);
                Assert.False(w.Closed);
            });
        }

        [Fact]
        public void TheLaunchButtonLaunchesTheSelectedVersion()
        {
            WithDesignFile("9.13.0.0", file => WithWindow(file, w =>
            {
                w.Launch.PerformClick();
                Application.DoEvents();

                Assert.Equal(new[] { "Q-SYS Designer 9.13 + " + Path.GetFileName(file) }, w.Launches);
                Assert.True(w.Closed);
            }));
        }

        [Fact]
        public void TheCancelButtonClosesWithoutLaunching()
        {
            WithDesignFile("9.13.0.0", file => WithWindow(file, w =>
            {
                w.Cancel.PerformClick();
                Application.DoEvents();

                Assert.Empty(w.Launches);
                Assert.True(w.Closed);
            }));
        }

        [Fact]
        public void AFailedLaunchShowsTheErrorKeepsTheWindowOpenAndAllowsARetry()
        {
            WithWindow(null, w =>
            {
                w.LaunchError = new IOException("disk fell off");
                w.Click(1);

                Assert.False(w.Closed);
                Assert.True(w.Error.Visible);
                Assert.Contains("Q-SYS Designer 9.13", w.Error.Text);
                Assert.Contains("disk fell off", w.Error.Text);

                w.LaunchError = null;
                w.Click(1);

                Assert.Equal(2, w.Launches.Count);
                Assert.True(w.Closed);
            });
        }

        [Fact]
        public void AMissingDesignFileIsReported()
        {
            string missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".qsys");
            WithWindow(missing, w =>
            {
                Assert.True(w.Error.Visible);
                Assert.Contains("was not found", w.Error.Text);
                Assert.Null(w.Selected);
            });
        }

        [Fact]
        public void WithNoDesignerInstalledAMessageIsShownAndLaunchIsDisabled()
        {
            WithWindow(null, w =>
            {
                Assert.False(w.Versions.Visible);
                Assert.True(w.Form.Controls.Find("noVersions", true).Single().Visible);
                Assert.False(w.Launch.Enabled);
            }, installs: new DesignerInstall[0]);
        }
    }

    public class DesignerInstallTests
    {
        [Theory]
        [InlineData("Q-SYS Designer 9.13", "9.13.1", "Q-SYS Designer 9.13.1")]
        [InlineData("Q-SYS Designer 10.5", "10.5.2", "Q-SYS Designer 10.5.2")]
        [InlineData("Q-SYS Designer 9.1", "9.13.1", "Q-SYS Designer 9.1")]      // not the same version: left alone
        [InlineData("Q-SYS Designer 9.13", "9.13", "Q-SYS Designer 9.13")]
        [InlineData("Q-SYS Designer 9.13.1", "9.13.1", "Q-SYS Designer 9.13.1")]
        [InlineData("Q-SYS Designer Beta", "9.13.1", "Q-SYS Designer Beta")]
        [InlineData("Q-SYS Designer 9.13", null, "Q-SYS Designer 9.13")]
        public void TheListShowsTheFullInstalledVersion(string name, string? version, string expected)
        {
            var install = new DesignerInstall(name, version == null ? null : Version.Parse(version), @"C:\x\Q-Sys Designer.exe");

            Assert.Equal(expected, install.DisplayName);
            Assert.Equal(expected, install.ToString());
        }
    }

    public class ThemeSettingsTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("Dark")]
        [InlineData("something else")]
        public void DarkIsTheDefault(string? stored)
        {
            Assert.Equal(AppTheme.Dark, ThemeSettings.Parse(stored));
        }

        [Theory]
        [InlineData("Light")]
        [InlineData("light")]
        public void LightIsUsedOnlyWhenChosen(string stored)
        {
            Assert.Equal(AppTheme.Light, ThemeSettings.Parse(stored));
        }
    }
}
