// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using BorderlessComputing.UI.Engine;

namespace BorderlessComputing.UI.Controls;

/// <summary>
/// Windows Display settings, for several PCs: every monitor of every PC drawn to scale, coloured by PC. Drag another
/// PC's monitors (as one group) anywhere around yours; on release they snap so they touch, like Windows does.
/// </summary>
public sealed class ScreenLayoutEditor : FrameworkElement
{
    public static readonly DependencyProperty ScreensProperty = DependencyProperty.Register(
        nameof(Screens), typeof(IReadOnlyList<PcScreens>), typeof(ScreenLayoutEditor),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((ScreenLayoutEditor)d).OnScreensChanged()));

    // Set from the theme, so a change of theme redraws the editor.
    private static readonly DependencyProperty BackProperty = ThemeBrush("Back");
    private static readonly DependencyProperty BackEdgeProperty = ThemeBrush("BackEdge");
    private static readonly DependencyProperty InkProperty = ThemeBrush("Ink");
    private static readonly DependencyProperty SoftInkProperty = ThemeBrush("SoftInk");
    private static readonly DependencyProperty OwnEdgeProperty = ThemeBrush("OwnEdge");

    private static readonly Color[] Palette =
    [
        Color.FromRgb(0x8B, 0x5C, 0xF6), // purple
        Color.FromRgb(0xF9, 0x73, 0x16), // orange
        Color.FromRgb(0x22, 0xC5, 0x8E), // green
        Color.FromRgb(0x38, 0xBD, 0xF8), // blue
    ];

    private readonly Dictionary<string, (int X, int Y)> offsets = new(StringComparer.OrdinalIgnoreCase);
    private string? dragging;
    private Point dragStart;
    private (int X, int Y) dragFrom;
    private double frozenScale;
    private Point frozenOrigin;

    // v0.5.4: after a drop the screens glide into their snapped place, then flash briefly as they land.
    private string? settling;
    private (int X, int Y) settleFrom;
    private (int X, int Y) settleTo;
    private DateTime settleStart;
    private string? landed;
    private DateTime landedAt;
    private bool rendering;

    public ScreenLayoutEditor()
    {
        SetResourceReference(BackProperty, "CanvasBrush");
        SetResourceReference(BackEdgeProperty, "CanvasStrokeBrush");
        SetResourceReference(InkProperty, "CanvasTextBrush");
        SetResourceReference(SoftInkProperty, "TextSecondaryBrush");
        SetResourceReference(OwnEdgeProperty, "CanvasOutlineBrush");
    }

    /// <summary>Raised when the user drops a PC: the new offsets of every PC.</summary>
    public event Action<IReadOnlyDictionary<string, (int X, int Y)>>? OffsetsCommitted;

    public IReadOnlyList<PcScreens>? Screens
    {
        get => (IReadOnlyList<PcScreens>?)GetValue(ScreensProperty);
        set => SetValue(ScreensProperty, value);
    }

    private static DependencyProperty ThemeBrush(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(ScreenLayoutEditor), new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    private Brush Themed(DependencyProperty property) => (Brush)GetValue(property);

    /// <summary>A screen as tinted glass: lit from above, in its PC's colour.</summary>
    private static LinearGradientBrush Glass(Color c, byte alpha) => new(Lighter(c, 0.35, (byte)Math.Min(255, alpha + 0x22)), Color.FromArgb(alpha, c.R, c.G, c.B), 90);

    private static Color Lighter(Color c, double by, byte alpha = 255) =>
        Color.FromArgb(alpha, (byte)(c.R + ((255 - c.R) * by)), (byte)(c.G + ((255 - c.G) * by)), (byte)(c.B + ((255 - c.B) * by)));

    /// <summary>
    /// Where a group of monitors should land when dropped at <paramref name="proposed"/>: touching the other monitors
    /// along a whole edge segment, never overlapping, with nearly aligned edges pulled into line. Same idea as Windows.
    /// </summary>
    public static (int X, int Y) Snap(IReadOnlyList<Int32Rect> moving, (int X, int Y) proposed, IReadOnlyList<Int32Rect> others)
    {
        if (moving.Count == 0 || others.Count == 0)
        {
            return proposed;
        }

        var candidates = new List<(int X, int Y)>();
        foreach (Int32Rect a in moving)
        {
            foreach (Int32Rect b in others)
            {
                int alignX = Math.Max(60, b.Width / 20), alignY = Math.Max(60, b.Height / 20);

                // Beside b (left or right): y must give some vertical overlap.
                foreach (int x in new[] { b.X + b.Width - a.X, b.X - (a.X + a.Width) })
                {
                    int y = Math.Clamp(proposed.Y, b.Y - (a.Y + a.Height) + 1, b.Y + b.Height - a.Y - 1);
                    if (Math.Abs(a.Y + y - b.Y) < alignY)
                    {
                        y = b.Y - a.Y;
                    }
                    else if (Math.Abs(a.Y + a.Height + y - (b.Y + b.Height)) < alignY)
                    {
                        y = b.Y + b.Height - (a.Y + a.Height);
                    }

                    candidates.Add((x, y));
                }

                // Above or below b: x must give some horizontal overlap.
                foreach (int y in new[] { b.Y + b.Height - a.Y, b.Y - (a.Y + a.Height) })
                {
                    int x = Math.Clamp(proposed.X, b.X - (a.X + a.Width) + 1, b.X + b.Width - a.X - 1);
                    if (Math.Abs(a.X + x - b.X) < alignX)
                    {
                        x = b.X - a.X;
                    }
                    else if (Math.Abs(a.X + a.Width + x - (b.X + b.Width)) < alignX)
                    {
                        x = b.X + b.Width - (a.X + a.Width);
                    }

                    candidates.Add((x, y));
                }
            }
        }

        (int X, int Y) best = proposed;
        double bestDistance = double.MaxValue;
        foreach ((int x, int y) in candidates)
        {
            if (Overlaps(moving, x, y, others))
            {
                continue;
            }

            double d = Math.Pow(x - proposed.X, 2) + Math.Pow(y - proposed.Y, 2);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = (x, y);
            }
        }

        return best;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.DrawRoundedRectangle(Themed(BackProperty), new Pen(Themed(BackEdgeProperty), 1), bounds, 14, 14);
        IReadOnlyList<PcScreens>? pcs = Screens;
        if (pcs == null || pcs.Count == 0)
        {
            DrawText(dc, "Monitors appear here once your PCs report them.", new Point(ActualWidth / 2, ActualHeight / 2), 13, Themed(SoftInkProperty), true);
            return;
        }

        (double scale, Point origin) = dragging != null || settling != null ? (frozenScale, frozenOrigin) : Fit(pcs);
        double landFlash = landed == null ? 0 : Math.Max(0, 1 - ((DateTime.UtcNow - landedAt).TotalMilliseconds / 420));
        for (int i = 0; i < pcs.Count; i++)
        {
            PcScreens pc = pcs[i];
            Color c = Palette[i % Palette.Length];
            (int ox, int oy) = OffsetOf(pc);
            for (int n = 0; n < pc.Screens.Count; n++)
            {
                ScreenInfo s = pc.Screens[n];
                var r = new Rect(origin.X + ((s.Left + ox) * scale), origin.Y + ((s.Top + oy) * scale), s.Width * scale, s.Height * scale);
                r.Inflate(-1.5, -1.5);
                bool held = string.Equals(pc.Name, dragging, StringComparison.OrdinalIgnoreCase) || string.Equals(pc.Name, settling, StringComparison.OrdinalIgnoreCase);
                double flash = string.Equals(pc.Name, landed, StringComparison.OrdinalIgnoreCase) ? landFlash : 0;
                if (held)
                {
                    // A soft halo while the screens are held or gliding into place.
                    var halo = r;
                    halo.Inflate(4, 4);
                    dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(0x55, c.R, c.G, c.B)), 5), halo, 9, 9);
                }

                var fill = Glass(c, held ? (byte)0x88 : (byte)(0x55 + (0x40 * flash)));
                var stroke = new Pen(pc.ThisPc ? Themed(OwnEdgeProperty) : new LinearGradientBrush(Lighter(c, Math.Max(0.45, flash)), Lighter(c, flash), 90), pc.ThisPc ? 2 : 1.5 + (1.5 * flash));
                dc.DrawRoundedRectangle(fill, stroke, r, 6, 6);
                bool labelled = (s.Primary || pc.Screens.Count == 1) && r.Width > 60 && r.Height > 38;
                DrawText(dc, (n + 1).ToString(CultureInfo.CurrentCulture), new Point(r.X + (r.Width / 2), r.Y + (r.Height / 2) + (labelled ? 6 : 0)), Math.Clamp(r.Height * 0.32, 12, 34), Themed(InkProperty), true);
                if (labelled)
                {
                    // The PC's name once, on its main monitor (the outline marks this PC).
                    DrawText(dc, pc.Name, new Point(r.X + 8, r.Y + 6), 11, Themed(InkProperty), false);
                }

                // Lock on this PC's screens (set in Windows, never changed here); move on other PCs' main screen.
                if ((pc.ThisPc || s.Primary || pc.Screens.Count == 1) && r.Width > 40 && r.Height > 30)
                {
                    DrawGlyph(dc, pc.ThisPc ? LockGlyph : MoveGlyph, new Point(r.Right - 16, r.Y + 13), 12, pc.ThisPc ? Themed(SoftInkProperty) : Themed(InkProperty));
                }
            }
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        IReadOnlyList<PcScreens>? pcs = Screens;
        if (pcs == null)
        {
            return;
        }

        (double scale, Point origin) = Fit(pcs);
        Point p = e.GetPosition(this);
        foreach (PcScreens pc in pcs.Reverse())
        {
            (int ox, int oy) = OffsetOf(pc);
            if (!pc.ThisPc && pc.Screens.Any(s => new Rect(origin.X + ((s.Left + ox) * scale), origin.Y + ((s.Top + oy) * scale), s.Width * scale, s.Height * scale).Contains(p)))
            {
                dragging = pc.Name;
                dragStart = p;
                dragFrom = (ox, oy);
                frozenScale = scale;
                frozenOrigin = origin;
                CaptureMouse();
                InvalidateVisual();
                e.Handled = true;
                return;
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        IReadOnlyList<PcScreens>? pcs = Screens;
        if (dragging == null || pcs == null || frozenScale <= 0)
        {
            Cursor = pcs != null && HitsOther(pcs, e.GetPosition(this)) ? Cursors.SizeAll : null;
            return;
        }

        Vector d = e.GetPosition(this) - dragStart;
        offsets[dragging] = (dragFrom.X + (int)(d.X / frozenScale), dragFrom.Y + (int)(d.Y / frozenScale));
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        IReadOnlyList<PcScreens>? pcs = Screens;
        if (dragging == null || pcs == null)
        {
            return;
        }

        PcScreens moving = pcs.First(p => string.Equals(p.Name, dragging, StringComparison.OrdinalIgnoreCase));
        var others = pcs.Where(p => p != moving).SelectMany(p => { (int ox, int oy) = OffsetOf(p); return p.Screens.Select(s => new Int32Rect(s.Left + ox, s.Top + oy, s.Width, s.Height)); }).ToList();
        settleTo = Snap(moving.Screens.Select(s => new Int32Rect(s.Left, s.Top, s.Width, s.Height)).ToList(), offsets[dragging], others);
        settleFrom = offsets[dragging];
        settling = dragging;
        settleStart = DateTime.UtcNow;
        dragging = null;
        ReleaseMouseCapture();
        if (!SystemParameters.ClientAreaAnimation)
        {
            FinishSettle();
            return;
        }

        StartRendering();
    }

    private void StartRendering()
    {
        if (!rendering)
        {
            rendering = true;
            CompositionTarget.Rendering += OnRenderingFrame;
        }
    }

    private void OnRenderingFrame(object? sender, EventArgs e)
    {
        if (settling != null)
        {
            double t = Math.Min(1, (DateTime.UtcNow - settleStart).TotalMilliseconds / 240);
            double k = 1 + (2.2 * Math.Pow(t - 1, 3)) + (1.2 * Math.Pow(t - 1, 2)); // ease out with a little overshoot
            offsets[settling] = ((int)(settleFrom.X + ((settleTo.X - settleFrom.X) * k)), (int)(settleFrom.Y + ((settleTo.Y - settleFrom.Y) * k)));
            if (t >= 1)
            {
                FinishSettle();
            }
        }
        else if (landed != null && (DateTime.UtcNow - landedAt).TotalMilliseconds > 420)
        {
            landed = null;
        }

        InvalidateVisual();
        if (settling == null && landed == null)
        {
            CompositionTarget.Rendering -= OnRenderingFrame;
            rendering = false;
        }
    }

    private void FinishSettle()
    {
        IReadOnlyList<PcScreens>? pcs = Screens;
        string name = settling!;
        offsets[name] = settleTo;
        settling = null;
        landed = name;
        landedAt = DateTime.UtcNow;
        InvalidateVisual();
        if (pcs != null)
        {
            OffsetsCommitted?.Invoke(pcs.ToDictionary(p => p.Name, OffsetOf, StringComparer.OrdinalIgnoreCase));
        }
    }

    private static bool Overlaps(IReadOnlyList<Int32Rect> moving, int x, int y, IReadOnlyList<Int32Rect> others) =>
        moving.Any(a => others.Any(b => a.X + x < b.X + b.Width && a.X + x + a.Width > b.X && a.Y + y < b.Y + b.Height && a.Y + y + a.Height > b.Y));

    private void OnScreensChanged()
    {
        if (dragging != null || settling != null)
        {
            return; // keep the user's drag; the next update after the drop will agree
        }

        offsets.Clear();
        foreach (PcScreens pc in Screens ?? [])
        {
            offsets[pc.Name] = (pc.OffsetX, pc.OffsetY);
        }
    }

    private (int X, int Y) OffsetOf(PcScreens pc) => offsets.TryGetValue(pc.Name, out var o) ? o : (pc.OffsetX, pc.OffsetY);

    private bool HitsOther(IReadOnlyList<PcScreens> pcs, Point p)
    {
        (double scale, Point origin) = Fit(pcs);
        return pcs.Any(pc => !pc.ThisPc && pc.Screens.Any(s =>
        {
            (int ox, int oy) = OffsetOf(pc);
            return new Rect(origin.X + ((s.Left + ox) * scale), origin.Y + ((s.Top + oy) * scale), s.Width * scale, s.Height * scale).Contains(p);
        }));
    }

    private (double Scale, Point Origin) Fit(IReadOnlyList<PcScreens> pcs)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (PcScreens pc in pcs)
        {
            (int ox, int oy) = OffsetOf(pc);
            foreach (ScreenInfo s in pc.Screens)
            {
                minX = Math.Min(minX, s.Left + ox);
                minY = Math.Min(minY, s.Top + oy);
                maxX = Math.Max(maxX, s.Left + ox + s.Width);
                maxY = Math.Max(maxY, s.Top + oy + s.Height);
            }
        }

        if (minX == double.MaxValue)
        {
            return (0, new Point());
        }

        const double margin = 24;
        double scale = Math.Min((ActualWidth - (2 * margin)) / Math.Max(1, maxX - minX), (ActualHeight - (2 * margin)) / Math.Max(1, maxY - minY));
        scale = Math.Max(0.001, scale);
        double ox2 = ((ActualWidth - ((maxX - minX) * scale)) / 2) - (minX * scale);
        double oy2 = ((ActualHeight - ((maxY - minY) * scale)) / 2) - (minY * scale);
        return (scale, new Point(ox2, oy2));
    }

    private static readonly string LockGlyph = ((char)0xE72E).ToString();
    private static readonly string MoveGlyph = ((char)0xE7C2).ToString();

    private void DrawGlyph(DrawingContext dc, string glyph, Point centre, double size, Brush brush)
    {
        var ft = new FormattedText(glyph, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(ft, new Point(centre.X - (ft.Width / 2), centre.Y - (ft.Height / 2)));
    }

    private void DrawText(DrawingContext dc, string text, Point at, double size, Brush brush, bool centred)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(ft, centred ? new Point(at.X - (ft.Width / 2), at.Y - (ft.Height / 2)) : at);
    }
}
