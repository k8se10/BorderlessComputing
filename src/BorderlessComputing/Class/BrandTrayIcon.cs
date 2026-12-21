// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using MouseWithoutBorders.Core;

namespace MouseWithoutBorders.Class
{
    /// <summary>
    /// Borderless Computing: draws the tray icon from the BC mark at the system's tray icon size, with brand-coloured
    /// state overlays in place of upstream's red/blue/yellow drawings on notify_default.bmp.
    /// </summary>
    internal static class BrandTrayIcon
    {
        private static readonly Color Purple = Color.FromArgb(0xA6, 0x2B, 0xFF);
        private static readonly Color Orange = Color.FromArgb(0xFF, 0x8A, 0x00);
        private static readonly Color Danger = Color.FromArgb(0xF8, 0x71, 0x71);
        private static readonly Color Navy = Color.FromArgb(0x0D, 0x0A, 0x24);

        /// <param name="iconCode">The state to show (Common.ICON_*).</param>
        /// <param name="allMachines">True while controlling all PCs at once (upstream drew a red border).</param>
        internal static Bitmap Render(int iconCode, bool allMachines)
        {
            Size size = SystemInformation.SmallIconSize;
            using var stream = typeof(BrandTrayIcon).Assembly.GetManifestResourceStream("BorderlessComputing.TrayIcon.ico");
            using var icon = new Icon(stream, size);
            var bm = new Bitmap(size.Width, size.Height);
            using var g = Graphics.FromImage(bm);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawIcon(icon, new Rectangle(Point.Empty, size));

            float unit = size.Width / 16f;
            if (allMachines)
            {
                using var pen = new Pen(Orange, unit * 1.5f);
                float inset = unit * 0.75f;
                using var path = RoundedRect(new RectangleF(inset, inset, size.Width - (2 * inset) - 1, size.Height - (2 * inset) - 1), size.Width * 0.22f);
                g.DrawPath(pen, path);
            }

            Color? dot = iconCode switch
            {
                Common.ICON_SMALL_CLIPBOARD => Purple,
                Common.ICON_BIG_CLIPBOARD => Orange,
                Common.ICON_ERROR => Danger,
                _ => null,
            };
            if (dot is Color colour)
            {
                // A status dot in the corner, ringed in navy so it stands out on light and dark taskbars.
                float d = unit * 7f;
                var r = new RectangleF(size.Width - d - (unit * 0.5f), size.Height - d - (unit * 0.5f), d, d);
                using var ring = new SolidBrush(Navy);
                using var fill = new SolidBrush(colour);
                g.FillEllipse(ring, RectangleF.Inflate(r, unit, unit));
                g.FillEllipse(fill, r);
            }

            return bm;
        }

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
