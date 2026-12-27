using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QSysLauncher
{
    internal enum ButtonKind
    {
        /// <summary>Outlined, for secondary actions such as Cancel.</summary>
        Secondary,
        /// <summary>Filled with the brand colour, for the main action.</summary>
        Primary,
        /// <summary>No outline or fill until hovered, for icon buttons.</summary>
        Subtle,
    }

    /// <summary>A button drawn in the Fluent style, with rounded corners and theme colours.</summary>
    internal sealed class FluentButton : Button
    {
        private Palette _palette = Palette.Dark;
        private bool _hover;
        private bool _pressed;

        public FluentButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public ButtonKind Kind { get; set; }

        public Palette Palette
        {
            get => _palette;
            set { _palette = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float scale = g.DpiX / 96F;
            Palette p = _palette;

            // The corners outside the rounded shape show the surface behind the button
            g.Clear(Parent?.BackColor ?? p.Background);

            Color fill, text;
            Color? border = null;

            if (!Enabled)
            {
                fill = Kind == ButtonKind.Subtle ? (Parent?.BackColor ?? p.Background) : p.BackgroundDisabled;
                text = p.TextDisabled;
                if (Kind == ButtonKind.Secondary) border = p.StrokeSubtle;
            }
            else if (Kind == ButtonKind.Primary)
            {
                fill = _pressed ? p.BrandPressed : _hover ? p.BrandHover : p.Brand;
                text = p.TextOnBrand;
            }
            else
            {
                Color rest = Kind == ButtonKind.Subtle ? (Parent?.BackColor ?? p.Background) : p.Background;
                fill = _pressed ? p.BackgroundPressed : _hover ? p.BackgroundHover : rest;
                text = p.Text;
                if (Kind == ButtonKind.Secondary) border = _hover ? p.StrokeHover : p.Stroke;
            }

            Draw.RoundedBox(g, ClientRectangle, 4 * scale, fill, border, Math.Max(1F, (float)Math.Round(scale)));

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            // Keyboard focus ring
            if (Focused && ShowFocusCues)
            {
                float width = 2 * scale;
                var ring = Rectangle.Inflate(ClientRectangle, 0, 0);
                Draw.RoundedBox(g, ring, 4 * scale, Color.Transparent, p.Text, width);
            }
        }
    }

    /// <summary>A panel with a rounded, outlined background.</summary>
    internal sealed class CardPanel : Panel
    {
        private Color _border = Color.Gray;

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>Outline colour. The fill is <see cref="Control.BackColor"/>, so child labels blend in.</summary>
        public Color BorderColor
        {
            get => _border;
            set { _border = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float scale = e.Graphics.DpiX / 96F;
            e.Graphics.Clear(Parent?.BackColor ?? BackColor);
            Draw.RoundedBox(e.Graphics, ClientRectangle, 4 * scale, BackColor, _border, Math.Max(1F, (float)Math.Round(scale)));
        }
    }

    /// <summary>
    /// The list of Designer versions, drawn as separate rounded rows. The selected row has a
    /// brand-coloured accent on its left edge; the row matching the design file is tinted
    /// when it is not the selected one.
    /// </summary>
    internal sealed class VersionListBox : ListBox
    {
        private const int RowHeight = 50;
        private const int RowGap = 8;

        private Palette _palette = Palette.Dark;
        private object? _matchedItem;
        private int _hoverIndex = -1;

        public VersionListBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
        }

        public Palette Palette
        {
            get => _palette;
            set
            {
                _palette = value;
                BackColor = value.Background;
                if (IsHandleCreated) NativeMethods.SetScrollBarTheme(Handle, value == Palette.Dark);
                Invalidate();
            }
        }

        /// <summary>The version matching the design file, if any.</summary>
        public object? MatchedItem
        {
            get => _matchedItem;
            set { _matchedItem = value; Invalidate(); }
        }

        /// <summary>The rows painted so far, in order; lets tests check that repaints stay minimal.</summary>
        internal readonly System.Collections.Generic.List<int> DrawnRows = new System.Collections.Generic.List<int>();

        private const int WM_ERASEBKGND = 0x0014;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_ERASEBKGND)
            {
                // Rows paint their own background. Wiping them first would flash the
                // background colour, so only the empty area below the rows is erased.
                int top = Items.Count > 0 ? Math.Max(0, GetItemRectangle(Items.Count - 1).Bottom) : 0;
                if (top < ClientSize.Height)
                {
                    using (Graphics g = Graphics.FromHdc(m.WParam))
                    using (var brush = new SolidBrush(BackColor))
                    {
                        g.FillRectangle(brush, 0, top, ClientSize.Width, ClientSize.Height - top);
                    }
                }
                m.Result = (IntPtr)1;
                return;
            }
            base.WndProc(ref m);
        }

        // Display scaling (1.0 at 100%), measured once the control has a window
        private float _dpiScale = 1F;
        private float DpiScale => _dpiScale;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            using (Graphics g = CreateGraphics()) _dpiScale = g.DpiX / 96F;
            // Owner-drawn item heights are in pixels and are not scaled automatically
            ItemHeight = (int)Math.Round((RowHeight + RowGap) * DpiScale);
            NativeMethods.SetScrollBarTheme(Handle, _palette == Palette.Dark);
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            DrawnRows.Add(e.Index);

            // Each row is drawn off screen and copied across in one step. Windows redraws the
            // focused row twice whenever any row repaints, so drawing straight to the screen
            // (background first, then the row on top) shows up as flicker.
            if (e.Bounds.Width <= 0 || e.Bounds.Height <= 0) return;

            using (var image = new Bitmap(e.Bounds.Width, e.Bounds.Height, e.Graphics))
            {
                using (Graphics g = Graphics.FromImage(image))
                {
                    DrawRow(g, new Rectangle(Point.Empty, e.Bounds.Size), e.Index, (e.State & DrawItemState.Selected) != 0);
                }
                e.Graphics.DrawImageUnscaled(image, e.Bounds.Location);
            }
        }

        // Draws one row, with its top-left corner at the origin
        private void DrawRow(Graphics g, Rectangle bounds, int index, bool selected)
        {
            Palette p = _palette;
            float scale = DpiScale;

            g.Clear(p.Background);

            var row = new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, (int)Math.Round(RowHeight * scale));
            bool matched = _matchedItem != null && ReferenceEquals(Items[index], _matchedItem);
            bool hover = index == _hoverIndex;

            Color fill = selected ? p.BackgroundAlt
                : matched ? p.BrandTint
                : hover ? p.BackgroundHover
                : p.Background;
            Color border = matched && !selected ? p.BrandStroke
                : hover ? p.StrokeHover
                : p.Stroke;

            float radius = 4 * scale;
            Draw.RoundedBox(g, row, radius, fill, border, Math.Max(1F, (float)Math.Round(scale)));

            if (selected)
            {
                // Accent bar on the left edge, clipped to the row's rounded corners
                using (GraphicsPath shape = Draw.RoundedRectangle(row, radius))
                using (var accent = new SolidBrush(p.BrandStroke))
                {
                    GraphicsState state = g.Save();
                    g.SetClip(shape);
                    g.FillRectangle(accent, row.X, row.Y, 4 * scale, row.Height);
                    g.Restore(state);
                }
            }

            TextRenderer.DrawText(g, GetItemText(Items[index]), Font, row, p.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            // Keyboard focus ring
            if (selected && Focused && ShowFocusCues)
            {
                Draw.RoundedBox(g, row, radius, Color.Transparent, p.Text, 2 * scale);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetHover(RowAt(e.Location));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
        }

        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            base.OnSelectedIndexChanged(e);
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        /// <summary>The index of the row drawn at a point, or -1 for the gaps and the empty area.</summary>
        public int RowAt(Point location)
        {
            int index = IndexFromPoint(location);
            if (index < 0 || index >= Items.Count) return -1;

            Rectangle bounds = GetItemRectangle(index);
            bounds.Height = (int)Math.Round(RowHeight * DpiScale);
            return bounds.Contains(location) ? index : -1;
        }

        private void SetHover(int index)
        {
            if (index == _hoverIndex) return;

            int previous = _hoverIndex;
            _hoverIndex = index;
            Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;

            if (previous >= 0 && previous < Items.Count) Invalidate(GetItemRectangle(previous));
            if (index >= 0) Invalidate(GetItemRectangle(index));
        }
    }
}
