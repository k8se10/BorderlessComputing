// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MouseWithoutBorders.Class
{
    /// <summary>Borderless Computing: paints the tray menu in the brand theme (navy, purple and orange).</summary>
    internal sealed class BrandMenuRenderer : ToolStripProfessionalRenderer
    {
        private static readonly Color Navy = Color.FromArgb(0x0D, 0x0A, 0x24);
        private static readonly Color Surface = Color.FromArgb(0x15, 0x10, 0x33);
        private static readonly Color Hover = Color.FromArgb(0x2A, 0x1F, 0x5E);
        private static readonly Color Stroke = Color.FromArgb(0x2C, 0x24, 0x62);
        private static readonly Color Purple = Color.FromArgb(0xA6, 0x2B, 0xFF);
        private static readonly Color Orange = Color.FromArgb(0xFF, 0x8A, 0x00);
        private static readonly Color Text = Color.White;
        private static readonly Color TextDisabled = Color.FromArgb(0x6E, 0x68, 0x96);

        public BrandMenuRenderer()
            : base(new BrandColors())
        {
            RoundedEdges = true;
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

            public override Color MenuItemPressedGradientBegin => Navy;

            public override Color MenuItemPressedGradientEnd => Navy;

            public override Color CheckBackground => Hover;

            public override Color CheckSelectedBackground => Hover;

            public override Color CheckPressedBackground => Hover;

            public override Color SeparatorDark => Stroke;

            public override Color SeparatorLight => Stroke;
        }
    }
}
