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
        /// <param name="activeSlot">Borderless Computing (v0.5.4): 1-4 shows the layout number of the PC being controlled.</param>
        /// <param name="spinFrame">Borderless Computing (v0.5.4): 0-7 draws a spinner frame while a PC is being reached; -1 none.</param>
        internal static Bitmap Render(int iconCode, bool allMachines, int activeSlot = 0, int spinFrame = -1)
        {
            Size size = SystemInformation.SmallIconSize;
            var bm = new Bitmap(size.Width, size.Height);
            using var g = Graphics.FromImage(bm);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawImage(BaseIcon(size), Point.Empty);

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

            if (spinFrame >= 0)
            {
                // A short gradient arc travelling round the icon.
                using var pen = new Pen(Purple, unit * 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                float inset = unit * 0.9f;
                var arc = new RectangleF(inset, inset, size.Width - (2 * inset) - 1, size.Height - (2 * inset) - 1);
                g.DrawArc(pen, arc, (spinFrame * 45) - 90, 70);
                using var head = new Pen(Orange, unit * 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawArc(head, arc, (spinFrame * 45) - 30, 14);
            }

            if (activeSlot is >= 1 and <= 4)
            {
                // The number of the PC you're controlling, in an orange badge at the top right.
                float d = unit * 8.5f;
                var r = new RectangleF(size.Width - d, 0, d, d);
                using var ring = new SolidBrush(Navy);
                using var fill = new SolidBrush(Orange);
                g.FillEllipse(ring, RectangleF.Inflate(r, unit * 0.6f, unit * 0.6f));
                g.FillEllipse(fill, r);
                using var font = new Font("Segoe UI", d * 0.62f, FontStyle.Bold, GraphicsUnit.Pixel);
                using var text = new SolidBrush(Color.White);
                using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(activeSlot.ToString(System.Globalization.CultureInfo.InvariantCulture), font, text, new RectangleF(r.X, r.Y + (unit * 0.3f), r.Width, r.Height), format);
            }

            return bm;
        }

        private static Bitmap baseIcon;

        /// <summary>The BC mark at the tray size, loaded once (the tray redraws often while animating).</summary>
        private static Bitmap BaseIcon(Size size)
        {
            if (baseIcon == null || baseIcon.Size != size)
            {
                using var stream = typeof(BrandTrayIcon).Assembly.GetManifestResourceStream("BorderlessComputing.TrayIcon.ico");
                using var icon = new Icon(stream, size);
                var bm = new Bitmap(size.Width, size.Height);
                using (var g = Graphics.FromImage(bm))
                {
                    g.DrawIcon(icon, new Rectangle(Point.Empty, size));
                }

                baseIcon?.Dispose();
                baseIcon = bm;
            }

            return baseIcon;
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
