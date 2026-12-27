using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

namespace QSysLauncher
{
    internal enum AppTheme
    {
        Dark,
        Light,
    }

    /// <summary>The colours of one theme. Values are the Fluent UI web dark and light themes.</summary>
    internal sealed class Palette
    {
        public Color Background { get; private set; }
        public Color BackgroundAlt { get; private set; }        // cards, selected row
        public Color BackgroundHover { get; private set; }
        public Color BackgroundPressed { get; private set; }
        public Color BackgroundDisabled { get; private set; }
        public Color Text { get; private set; }
        public Color TextSecondary { get; private set; }
        public Color TextTertiary { get; private set; }
        public Color TextDisabled { get; private set; }
        public Color Stroke { get; private set; }               // row and button outlines
        public Color StrokeHover { get; private set; }
        public Color StrokeSubtle { get; private set; }         // card outline, separator
        public Color Brand { get; private set; }                // primary button
        public Color BrandHover { get; private set; }
        public Color BrandPressed { get; private set; }
        public Color BrandTint { get; private set; }            // matched but unselected row
        public Color BrandStroke { get; private set; }          // selection accent
        public Color TextOnBrand { get; private set; }
        public Color Error { get; private set; }

        public static readonly Palette Dark = new Palette
        {
            Background = Hex(0x292929),
            BackgroundAlt = Hex(0x1F1F1F),
            BackgroundHover = Hex(0x3D3D3D),
            BackgroundPressed = Hex(0x1F1F1F),
            BackgroundDisabled = Hex(0x141414),
            Text = Hex(0xFFFFFF),
            TextSecondary = Hex(0xD6D6D6),
            TextTertiary = Hex(0xADADAD),
            TextDisabled = Hex(0x5C5C5C),
            Stroke = Hex(0x666666),
            StrokeHover = Hex(0x757575),
            StrokeSubtle = Hex(0x525252),
            Brand = Hex(0x115EA3),
            BrandHover = Hex(0x0F6CBD),
            BrandPressed = Hex(0x0C3B5E),
            BrandTint = Hex(0x082338),
            BrandStroke = Hex(0x479EF5),
            TextOnBrand = Hex(0xFFFFFF),
            Error = Hex(0xE37D80),
        };

        public static readonly Palette Light = new Palette
        {
            Background = Hex(0xFFFFFF),
            BackgroundAlt = Hex(0xFAFAFA),
            BackgroundHover = Hex(0xF5F5F5),
            BackgroundPressed = Hex(0xE0E0E0),
            BackgroundDisabled = Hex(0xF0F0F0),
            Text = Hex(0x242424),
            TextSecondary = Hex(0x424242),
            TextTertiary = Hex(0x616161),
            TextDisabled = Hex(0xBDBDBD),
            Stroke = Hex(0xD1D1D1),
            StrokeHover = Hex(0xC7C7C7),
            StrokeSubtle = Hex(0xE0E0E0),
            Brand = Hex(0x0F6CBD),
            BrandHover = Hex(0x115EA3),
            BrandPressed = Hex(0x0C3B5E),
            BrandTint = Hex(0xEBF3FC),
            BrandStroke = Hex(0x0F6CBD),
            TextOnBrand = Hex(0xFFFFFF),
            Error = Hex(0xC50F1F),
        };

        public static Palette For(AppTheme theme) => theme == AppTheme.Light ? Light : Dark;

        private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
    }

    /// <summary>Remembers the user's theme choice. Dark is the default.</summary>
    internal static class ThemeSettings
    {
        private const string KeyPath = @"Software\QSysLauncher";
        private const string ValueName = "Theme";

        public static AppTheme Load()
        {
            try
            {
                using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    return Parse(key?.GetValue(ValueName) as string);
                }
            }
            catch (Exception ex) when (ex is SecurityException || ex is UnauthorizedAccessException || ex is IOException)
            {
                return AppTheme.Dark;
            }
        }

        public static void Save(AppTheme theme)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
                {
                    key.SetValue(ValueName, theme.ToString());
                }
            }
            catch (Exception ex) when (ex is SecurityException || ex is UnauthorizedAccessException || ex is IOException)
            {
                // The choice still applies to this window; it just is not remembered
            }
        }

        /// <summary>Anything other than "Light" means the default, dark.</summary>
        public static AppTheme Parse(string? value)
        {
            return string.Equals(value, "Light", StringComparison.OrdinalIgnoreCase) ? AppTheme.Light : AppTheme.Dark;
        }
    }

    /// <summary>Shared drawing helpers for the themed controls.</summary>
    internal static class Draw
    {
        public static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
        {
            float d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>Fills a rounded rectangle and, if a border colour is given, outlines it.</summary>
        public static void RoundedBox(Graphics g, Rectangle bounds, float radius, Color fill, Color? border, float borderWidth = 1F)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // Inset by half the pen width so the outline is not clipped
            var box = new RectangleF(bounds.X + borderWidth / 2, bounds.Y + borderWidth / 2,
                bounds.Width - borderWidth, bounds.Height - borderWidth);

            using (GraphicsPath path = RoundedRectangle(box, radius))
            {
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (border.HasValue)
                {
                    using (var pen = new Pen(border.Value, borderWidth)) g.DrawPath(pen, path);
                }
            }
        }
    }

    internal static class NativeMethods
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        /// <summary>Makes the window's title bar dark or light. Does nothing on Windows versions without support.</summary>
        public static void SetTitleBarTheme(IntPtr window, bool dark)
        {
            try
            {
                int value = dark ? 1 : 0;
                DwmSetWindowAttribute(window, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
                // Ask Windows to redraw the frame with the new setting
                SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0,
                    SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
            }
        }

        /// <summary>Makes a control's scroll bars dark or light.</summary>
        public static void SetScrollBarTheme(IntPtr control, bool dark)
        {
            try
            {
                SetWindowTheme(control, dark ? "DarkMode_Explorer" : "Explorer", null);
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
            }
        }
    }
}
