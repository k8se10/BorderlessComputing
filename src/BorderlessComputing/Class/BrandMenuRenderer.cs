// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MouseWithoutBorders.Class
{
    /// <summary>Borderless Computing: paints the tray menu in the brand theme (dark or light, purple and orange).</summary>
    internal sealed class BrandMenuRenderer : ToolStripProfessionalRenderer
    {
        private static readonly Color Purple = Color.FromArgb(0xA6, 0x2B, 0xFF);
        private static readonly Color Orange = Color.FromArgb(0xFF, 0x8A, 0x00);

        private static bool dark = true;

        private static Color Surface => dark ? Color.FromArgb(0x1C, 0x17, 0x40) : Color.FromArgb(0xFA, 0xF8, 0xFF);

        private static Color SurfaceLit => dark ? Color.FromArgb(0x2B, 0x25, 0x56) : Color.White;

        private static Color Hover => dark ? Color.FromArgb(0x35, 0x2A, 0x70) : Color.FromArgb(0xE9, 0xE1, 0xFD);

        private static Color Stroke => dark ? Color.FromArgb(0x42, 0x39, 0x7C) : Color.FromArgb(0xD5, 0xCB, 0xEE);

        private static Color Text => dark ? Color.White : Color.FromArgb(0x1B, 0x15, 0x33);

        private static Color TextDisabled => dark ? Color.FromArgb(0x8A, 0x83, 0xB2) : Color.FromArgb(0x8A, 0x83, 0xA6);

        /// <summary>Match the window's theme. Call each time the menu opens.</summary>
        internal static void Refresh() => dark = Setting.Values.Theme switch
        {
            1 => true,
            2 => false,
            _ => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0,
        };

        public BrandMenuRenderer()
            : base(new BrandColors())
        {
            RoundedEdges = true;
        }

        // Light from above, like the window's glass.
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.AffectedBounds.Width <= 0 || e.ToolStrip.Height <= 0)
            {
                return;
            }

            using var fill = new LinearGradientBrush(new Rectangle(0, 0, 1, e.ToolStrip.Height + 1), SurfaceLit, Surface, LinearGradientMode.Vertical);
            e.Graphics.FillRectangle(fill, e.AffectedBounds);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Text : TextDisabled;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Text;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
            {
                return;
            }

            var bounds = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            using var path = RoundedRect(bounds, 6);
            using var fill = new SolidBrush(Hover);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillPath(fill, path);

            // A slim brand-gradient marker on the hovered item.
            var marker = new Rectangle(bounds.Left, bounds.Top + 5, 3, bounds.Height - 10);
            using var gradient = new LinearGradientBrush(marker, Purple, Orange, LinearGradientMode.Vertical);
            e.Graphics.FillRectangle(gradient, marker);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Pen(Stroke);
            e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
        }

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class BrandColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Surface;

            public override Color ImageMarginGradientBegin => Surface;

            public override Color ImageMarginGradientMiddle => Surface;

            public override Color ImageMarginGradientEnd => Surface;

            public override Color MenuBorder => Stroke;

            public override Color MenuItemBorder => Hover;

            public override Color MenuItemSelected => Hover;

            public override Color MenuItemSelectedGradientBegin => Hover;

            public override Color MenuItemSelectedGradientEnd => Hover;

            public override Color MenuItemPressedGradientBegin => Hover;

            public override Color MenuItemPressedGradientEnd => Hover;

            public override Color CheckBackground => Hover;

            public override Color CheckSelectedBackground => Hover;

            public override Color CheckPressedBackground => Hover;

            public override Color SeparatorDark => Stroke;

            public override Color SeparatorLight => Stroke;
        }
    }
}
