// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System;
using System.Drawing;
using System.Windows.Forms;

using MouseWithoutBorders.Core;

// Borderless Computing: new file. The layout editor's Identify: a large PC name and monitor number on every monitor
// of this PC for a few seconds, matching the numbers in the editor. Click-through, never takes focus.
namespace MouseWithoutBorders.Class
{
    internal sealed class IdentifyOverlay : System.Windows.Forms.Form
    {
        private const int WsExNoActivate = 0x08000000;
        private const int WsExTransparent = 0x20;
        private const int WsExToolWindow = 0x80;
        private const int WsExTopmost = 0x8;

        private readonly string number;
        private readonly string machine;

        private IdentifyOverlay(Rectangle monitor, string number, string machine)
        {
            this.number = number;
            this.machine = machine;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(14, 16, 30);
            Size = new Size(360, 220);
            Location = new Point(monitor.Left + 40, monitor.Top + 40);
            Opacity = 0.92;
            TopMost = true;
            DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WsExNoActivate | WsExTransparent | WsExToolWindow | WsExTopmost;
                return cp;
            }
        }

        /// <summary>Shows the overlay on every monitor of this PC (UI thread).</summary>
        internal static void ShowAll()
        {
            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                var overlay = new IdentifyOverlay(screens[i].Bounds, (i + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), Common.MachineName);
                var timer = new Timer { Interval = 3000 };
                timer.Tick += (_, _) =>
                {
                    timer.Dispose();
                    overlay.Close();
                };
                ((System.Windows.Forms.Control)overlay).Show();
                timer.Start();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var accent = new SolidBrush(Color.FromArgb(249, 115, 22));
            using var white = new SolidBrush(Color.White);
            using var big = new Font("Segoe UI Semibold", 96, FontStyle.Bold, GraphicsUnit.Pixel);
            using var small = new Font("Segoe UI", 22, FontStyle.Regular, GraphicsUnit.Pixel);
            e.Graphics.FillRectangle(accent, 0, 0, Width, 6);
            e.Graphics.DrawString(number, big, white, 24, 24);
            e.Graphics.DrawString(machine, small, white, 28, 160);
        }
    }
}
