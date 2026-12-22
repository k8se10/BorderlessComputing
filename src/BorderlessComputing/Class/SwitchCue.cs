// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

// Borderless Computing: a brief glow where the pointer arrives when control comes to this PC (v0.5.4). A soft brand
// glow on the screen edge it came in through, or a ring around the pointer when it didn't come from an edge (a
// hotkey switch). The window is layered, click-through and never activated, so it can't take focus or input, and
// it isn't shown over a fullscreen app or game, while an app holds the mouse, or on the secure desktop.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

using MouseWithoutBorders.Core;

namespace MouseWithoutBorders.Class
{
    internal static class SwitchCue
    {
        private static readonly Color Purple = Color.FromArgb(0xA6, 0x2B, 0xFF);
        private static readonly Color Orange = Color.FromArgb(0xFF, 0x8A, 0x00);
        private static long lastShown;
        private static GlowWindow current;

        /// <summary>Shows the glow shortly (once the pointer has landed). Any thread.</summary>
        internal static void ShowSoon()
        {
            long now = Environment.TickCount64;
            if (!Setting.Values.SwitchGlow || now - lastShown < 350 || Common.RunOnLogonDesktop || Common.RunOnScrSaverDesktop)
            {
                return;
            }

            lastShown = now;
            _ = Task.Delay(45).ContinueWith(_ => Common.DoSomethingInUIThread(Show), TaskScheduler.Default);
        }

        private static void Show()
        {
            try
            {
                if (!WinAPI.IsMyDesktopActive() || Common.IsForegroundFullscreen() || MouseCapture.BlocksEdgeSwitch())
                {
                    return;
                }

                Point p = Cursor.Position;
                Rectangle b = Screen.FromPoint(p).Bounds;
                float s = Math.Clamp(b.Height / 1080f, 1f, 2.5f);
                int left = p.X - b.Left, right = b.Right - 1 - p.X, top = p.Y - b.Top, bottom = b.Bottom - 1 - p.Y;
                int nearest = Math.Min(Math.Min(left, right), Math.Min(top, bottom));

                Bitmap bitmap;
                Point at;
                if (nearest <= 48 * s)
                {
                    int depth = (int)(120 * s), length = (int)(460 * s);
                    bool vertical = nearest == left || nearest == right;
                    var size = vertical ? new Size(depth, length) : new Size(length, depth);
                    bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(bitmap))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        // The glow is an ellipse centred on the edge, so half of it shows, fading inwards.
                        RectangleF ellipse;
                        RectangleF line;
                        float lineW = 3 * s;
                        if (nearest == left)
                        {
                            ellipse = new RectangleF(-depth, 0, depth * 2, length);
                            line = new RectangleF(0, length * 0.2f, lineW, length * 0.6f);
                            at = new Point(b.Left, p.Y - (length / 2));
                        }
                        else if (nearest == right)
                        {
                            ellipse = new RectangleF(0, 0, depth * 2, length);
                            line = new RectangleF(depth - lineW, length * 0.2f, lineW, length * 0.6f);
                            at = new Point(b.Right - depth, p.Y - (length / 2));
                        }
                        else if (nearest == top)
                        {
                            ellipse = new RectangleF(0, -depth, length, depth * 2);
                            line = new RectangleF(length * 0.2f, 0, length * 0.6f, lineW);
                            at = new Point(p.X - (length / 2), b.Top);
                        }
                        else
                        {
                            ellipse = new RectangleF(0, 0, length, depth * 2);
                            line = new RectangleF(length * 0.2f, depth - lineW, length * 0.6f, lineW);
                            at = new Point(p.X - (length / 2), b.Bottom - depth);
                        }

                        using var path = new GraphicsPath();
                        path.AddEllipse(ellipse);
                        using var glow = new PathGradientBrush(path)
                        {
                            CenterColor = Color.FromArgb(150, Purple),
                            SurroundColors = [Color.FromArgb(0, Purple)],
                        };
                        g.FillPath(glow, path);
                        using var lineBrush = new LinearGradientBrush(line, Color.FromArgb(0, Orange), Color.FromArgb(0, Orange), vertical ? 90f : 0f)
                        {
                            InterpolationColors = new ColorBlend
                            {
                                Colors = [Color.FromArgb(0, Orange), Color.FromArgb(235, Orange), Color.FromArgb(0, Orange)],
                                Positions = [0f, 0.5f, 1f],
                            },
                        };
                        g.FillRectangle(lineBrush, line);
                    }
                }
                else
                {
                    int d = (int)(150 * s);
                    bitmap = new Bitmap(d, d, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(bitmap))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using var path = new GraphicsPath();
                        path.AddEllipse(0, 0, d, d);
                        using var glow = new PathGradientBrush(path)
                        {
                            CenterColor = Color.FromArgb(0, Purple),
                            SurroundColors = [Color.FromArgb(0, Purple)],
                            InterpolationColors = new ColorBlend
                            {
                                Colors = [Color.FromArgb(0, Purple), Color.FromArgb(140, Purple), Color.FromArgb(0, Purple), Color.FromArgb(0, Purple)],
                                Positions = [0f, 0.25f, 0.5f, 1f],
                            },
                        };
                        g.FillPath(glow, path);
                        using var ring = new Pen(Color.FromArgb(220, Orange), 2.5f * s);
                        float inset = d * 0.3f;
                        g.DrawEllipse(ring, inset, inset, d - (2 * inset), d - (2 * inset));
                    }

                    at = new Point(p.X - (d / 2), p.Y - (d / 2));
                }

                current?.Close();
                current = new GlowWindow(bitmap, at);
                current.FormClosed += (sender, _) =>
                {
                    if (ReferenceEquals(current, sender))
                    {
                        current = null;
                    }
                };
                current.Show();
            }
            catch (Exception e)
            {
                Logger.Log($"Switch glow: {e.Message}");
            }
        }

        /// <summary>A layered, click-through, never-activated window that fades a bitmap in and out.</summary>
        private sealed class GlowWindow : System.Windows.Forms.Form
        {
            private readonly Bitmap bitmap;
            private readonly Timer timer = new() { Interval = 15 };
            private readonly long started = Environment.TickCount64;

            internal GlowWindow(Bitmap bitmap, Point at)
            {
                this.bitmap = bitmap;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                Bounds = new Rectangle(at, bitmap.Size);
                timer.Tick += (_, _) => Step();
            }

            protected override bool ShowWithoutActivation => true;

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x00080000 /* LAYERED */ | 0x00000020 /* TRANSPARENT */ | 0x00000080 /* TOOLWINDOW */
                        | 0x08000000 /* NOACTIVATE */ | 0x00000008 /* TOPMOST */;
                    return cp;
                }
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                Draw(0);
                timer.Start();
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    timer.Dispose();
                    bitmap.Dispose();
                }

                base.Dispose(disposing);
            }

            private void Step()
            {
                // 90 ms in, 140 ms hold, 420 ms out.
                double t = Environment.TickCount64 - started;
                double a = t < 90 ? t / 90 : t < 230 ? 1 : 1 - ((t - 230) / 420);
                if (a <= 0)
                {
                    timer.Stop();
                    Close();
                    return;
                }

                Draw((byte)(255 * EaseOut(Math.Clamp(a, 0, 1))));
            }

            private static double EaseOut(double x) => 1 - Math.Pow(1 - x, 3);

            private void Draw(byte alpha)
            {
                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
                IntPtr old = SelectObject(memDc, hBitmap);
                try
                {
                    var size = new SIZE { cx = bitmap.Width, cy = bitmap.Height };
                    var src = new POINT();
                    var dst = new POINT { x = Left, y = Top };
                    var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = alpha, AlphaFormat = 1 };
                    _ = UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
                }
                finally
                {
                    _ = SelectObject(memDc, old);
                    _ = DeleteObject(hBitmap);
                    _ = DeleteDC(memDc);
                    _ = ReleaseDC(IntPtr.Zero, screenDc);
                }
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct POINT
            {
                public int x;
                public int y;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct SIZE
            {
                public int cx;
                public int cy;
            }

            [StructLayout(LayoutKind.Sequential, Pack = 1)]
            private struct BLENDFUNCTION
            {
                public byte BlendOp;
                public byte BlendFlags;
                public byte SourceConstantAlpha;
                public byte AlphaFormat;
            }

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

            [DllImport("user32.dll")]
            private static extern IntPtr GetDC(IntPtr hWnd);

            [DllImport("user32.dll")]
            private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

            [DllImport("gdi32.dll")]
            private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

            [DllImport("gdi32.dll")]
            private static extern bool DeleteDC(IntPtr hdc);

            [DllImport("gdi32.dll")]
            private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

            [DllImport("gdi32.dll")]
            private static extern bool DeleteObject(IntPtr hObject);
        }
    }
}
