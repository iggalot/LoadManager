using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LoadManager.Wpf
{
    /// <summary>
    /// What a wall's top carries along it, read in one glance (owner 2026-11-14, UI audit D2): each run of equal loads a
    /// stacked bar (D at the bottom, then L, Lr and S), its height the total plf to scale; the points on it as arrows. Only
    /// the most is written; the pointer on a run gives its values. The kinds that are zero everywhere are left out of the key.
    /// </summary>
    public sealed class WallLoadDiagram : FrameworkElement
    {
        /// <summary>The kinds' colours (none of the status colours: red, amber and green mean pass or fail).</summary>
        public static readonly Color[] Colors =
        {
            Color.FromRgb(0x6B, 0x72, 0x80), // D, grey
            Color.FromRgb(0x00, 0x72, 0xB2), // L, blue
            Color.FromRgb(0x56, 0xB4, 0xE9), // Lr, sky blue
            Color.FromRgb(0xCC, 0x79, 0xA7), // S, reddish purple
        };
        public static readonly string[] Kinds = { "D", "L", "Lr", "S" };
        private static readonly Brush[] Fills = Colors.Select(c => Frozen(c)).ToArray();
        private static readonly Brush Ink = Frozen(Color.FromRgb(0x24, 0x29, 0x33));
        private static readonly Brush Muted = Frozen(Color.FromRgb(0x6B, 0x72, 0x80));
        private static readonly Pen Axis = FrozenPen(Color.FromRgb(0x24, 0x29, 0x33), 1);
        private static readonly Pen PointPen = FrozenPen(Color.FromRgb(0x24, 0x29, 0x33), 1.4);

        private const double Left = 4, Right = 4, Top = 16, AxisH = 16, KeyH = 16;

        /// <summary>One coloured block: a kind's part of a run, in the diagram's own units (x in ft, y in plf from 0).</summary>
        public struct Band
        {
            public int Kind; public double A, B, Bottom, TopPlf;
        }

        private IList<ProfileStep> steps = new List<ProfileStep>();
        private IList<(double at, string what)> points = new List<(double, string)>();
        private double length;

        public WallLoadDiagram()
        {
            Height = Top + 80 + AxisH + KeyH;
            MinWidth = 200;
            ToolTipService.SetInitialShowDelay(this, 150);
            MouseMove += (s, e) => ToolTip = TipAt(e.GetPosition(this).X);
        }

        /// <summary>The runs along the wall (from its start, ft) and the points on it (at ft, in words).</summary>
        public void Show(IEnumerable<ProfileStep> runs, double wallLength, IEnumerable<(double at, string what)> pointLoads = null)
        {
            steps = (runs ?? Enumerable.Empty<ProfileStep>()).Where(s => s?.Load != null && s.B > s.A).OrderBy(s => s.A).ToList();
            points = (pointLoads ?? Enumerable.Empty<(double, string)>()).ToList();
            length = Math.Max(wallLength, steps.Count == 0 ? 0 : steps.Max(s => s.B));
            InvalidateVisual();
        }

        public static double[] Of(LineLoad l) => new[] { l.Dead, l.Live, l.RoofLive, l.Snow };

        /// <summary>The largest total on any run (plf).</summary>
        public static double MostOf(IEnumerable<ProfileStep> runs) => runs.Select(s => Of(s.Load).Where(v => v > 0).Sum()).DefaultIfEmpty(0).Max();

        /// <summary>The kinds not zero everywhere (the key's).</summary>
        public static IList<int> KindsShown(IEnumerable<ProfileStep> runs) =>
            Enumerable.Range(0, 4).Where(k => runs.Any(s => Of(s.Load)[k] > 1e-9)).ToList();

        /// <summary>The blocks, each kind stacked on the ones under it (D at the bottom); zero parts left out.</summary>
        public static List<Band> Bands(IEnumerable<ProfileStep> runs)
        {
            var list = new List<Band>();
            foreach (var s in runs)
            {
                double y = 0;
                var v = Of(s.Load);
                for (int k = 0; k < 4; k++)
                {
                    if (!(v[k] > 1e-9)) continue;
                    list.Add(new Band { Kind = k, A = s.A, B = s.B, Bottom = y, TopPlf = y + v[k] });
                    y += v[k];
                }
            }
            return list;
        }

        /// <summary>The run under the pointer, in words (null: none).</summary>
        public string TipAt(double x)
        {
            if (length <= 0 || ActualWidth <= Left + Right) return null;
            double ft = (x - Left) / (ActualWidth - Left - Right) * length;
            var s = steps.FirstOrDefault(r => ft >= r.A - 1e-9 && ft <= r.B + 1e-9);
            var near = points.Where(p => Math.Abs(p.at - ft) < length / 40).Select(p => $"\n{p.what} at {p.at:0.##} ft").ToList();
            if (s == null && near.Count == 0) return null;
            string run = s == null ? "" : $"{s.A:0.##}–{s.B:0.##} ft: " + string.Join(", ", Enumerable.Range(0, 4).Select(k => $"{Kinds[k]} {Of(s.Load)[k]:N0}")) + " plf";
            return run + string.Concat(near);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // the whole of it takes the pointer
            if (steps.Count == 0 || length <= 0)
            {
                dc.DrawText(Text("Nothing on its top.", Muted, 11), new Point(Left, Top));
                return;
            }
            double most = MostOf(steps);
            double plotH = h - Top - AxisH - KeyH, baseY = Top + plotH;
            double X(double ft) => Left + ft / length * (w - Left - Right);
            double Y(double plf) => most > 0 ? baseY - plf / most * plotH : baseY;
            foreach (var b in Bands(steps))
                dc.DrawRectangle(Fills[b.Kind], null, new Rect(new Point(X(b.A), Y(b.TopPlf)), new Point(X(b.B), Y(b.Bottom))));
            dc.DrawLine(Axis, new Point(X(0), baseY), new Point(X(length), baseY));
            // the most, once, over its run
            var top = steps.First(s => Math.Abs(Of(s.Load).Where(v => v > 0).Sum() - most) < 1e-6);
            var label = Text($"{most:N0} plf", Ink, 11, true);
            double lx = Math.Max(Left, Math.Min(w - Right - label.Width, (X(top.A) + X(top.B) - label.Width) / 2));
            dc.DrawText(label, new Point(lx, Math.Max(0, Y(most) - label.Height - 1)));
            // the points: arrows onto the top
            foreach (var p in points)
            {
                double x = X(Math.Max(0, Math.Min(length, p.at)));
                dc.DrawLine(PointPen, new Point(x, Top - 2), new Point(x, baseY - 1));
                dc.DrawLine(PointPen, new Point(x - 3, baseY - 6), new Point(x, baseY - 1));
                dc.DrawLine(PointPen, new Point(x + 3, baseY - 6), new Point(x, baseY - 1));
            }
            // the axis: its ends in ft
            dc.DrawText(Text("0", Muted, 10), new Point(X(0), baseY + 2));
            var end = Text($"{length:0.#} ft", Muted, 10);
            dc.DrawText(end, new Point(X(length) - end.Width, baseY + 2));
            // the key: swatches, only the kinds there are
            double kx = Left;
            foreach (int k in KindsShown(steps))
            {
                dc.DrawRectangle(Fills[k], null, new Rect(kx, h - KeyH + 3, 10, 10));
                var t = Text(Kinds[k], Ink, 10.5);
                dc.DrawText(t, new Point(kx + 13, h - KeyH + 1));
                kx += 13 + t.Width + 12;
            }
            if (points.Count > 0)
            {
                dc.DrawLine(PointPen, new Point(kx + 4, h - KeyH + 2), new Point(kx + 4, h - 3));
                dc.DrawText(Text("point loads", Ink, 10.5), new Point(kx + 10, h - KeyH + 1));
            }
        }

        private FormattedText Text(string s, Brush b, double size, bool bold = false) =>
            new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                              new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                              size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);

        private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        private static Pen FrozenPen(Color c, double w) { var p = new Pen(Frozen(c), w); p.Freeze(); return p; }
    }
}
