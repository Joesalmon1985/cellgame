using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;

namespace Cell.Run
{
    /// <summary>Minimal inline-SVG charts for the static report: light surface, thin 2px lines, recessive grid, one y axis,
    /// categorical hues in fixed order (reference palette, light mode), shaded normal band, dashed event markers.</summary>
    public static class Svg
    {
        public static readonly string[] Palette = { "#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17", "#6a4ce2", "#ec4647" };
        public const string Text = "#191919", Text2 = "#666666", Grid = "#e6e6e6", Axis = "#b3b3b3", Band = "#e3f1e6", Event = "#8a8a8a";

        public sealed class Series { public string Name; public string Color; public double[] X, Y; }
        public sealed class Marker { public double X; public string Label; }

        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        public static string E(string s) => WebUtility.HtmlEncode(s ?? "");

        static double Nice(double span)
        {
            if (span <= 0 || double.IsNaN(span) || double.IsInfinity(span)) return 1;
            double p = Math.Pow(10, Math.Floor(Math.Log10(span))), f = span / p;
            return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * p;
        }

        public static string FormatY(double v)
        {
            double a = Math.Abs(v);
            if (a >= 1e9) return N(v / 1e9) + "G"; if (a >= 1e6) return N(v / 1e6) + "M"; if (a >= 1e4) return N(v / 1e3) + "k";
            return N(v);
        }

        /// <summary>Line chart. x in days. bandLo/bandHi in y units (NaN = none; +inf allowed for hi).</summary>
        public static string Line(string title, string yLabel, List<Series> series, List<Marker> markers, double bandLo = double.NaN, double bandHi = double.NaN,
            int width = 880, int height = 240, double? yMinForce = null, double? yMaxForce = null, string bandLabel = null, bool legend = true)
        {
            const int ml = 64, mr = 16, mt = 30, mb = 34;
            int pw = width - ml - mr, ph = height - mt - mb;
            double xmin = double.MaxValue, xmax = double.MinValue, ymin = double.MaxValue, ymax = double.MinValue;
            foreach (var s in series)
                for (int i = 0; i < s.X.Length; i++)
                {
                    if (double.IsNaN(s.Y[i])) continue;
                    xmin = Math.Min(xmin, s.X[i]); xmax = Math.Max(xmax, s.X[i]); ymin = Math.Min(ymin, s.Y[i]); ymax = Math.Max(ymax, s.Y[i]);
                }
            if (xmin == double.MaxValue) { xmin = 0; xmax = 1; ymin = 0; ymax = 1; }
            if (!double.IsNaN(bandLo)) { ymin = Math.Min(ymin, bandLo); }
            if (!double.IsNaN(bandHi) && !double.IsInfinity(bandHi)) ymax = Math.Max(ymax, bandHi);
            if (yMinForce.HasValue) ymin = Math.Min(ymin, yMinForce.Value);
            if (yMaxForce.HasValue) ymax = Math.Max(ymax, yMaxForce.Value);
            if (ymax - ymin < 1e-9) { ymax += 1; ymin -= 1; }
            double step = Nice((ymax - ymin) / 5);
            ymin = Math.Floor(ymin / step) * step; ymax = Math.Ceiling(ymax / step) * step;
            if (xmax - xmin < 1e-9) xmax = xmin + 1;
            double X(double x) => ml + (x - xmin) / (xmax - xmin) * pw;
            double Y(double y) => mt + ph - (y - ymin) / (ymax - ymin) * ph;
            var sb = new StringBuilder();
            sb.Append($"<svg class=\"chart\" viewBox=\"0 0 {width} {height}\" width=\"{width}\" height=\"{height}\" role=\"img\" aria-label=\"{E(title)}\">");
            sb.Append($"<text x=\"{ml}\" y=\"18\" font-size=\"13\" font-weight=\"600\" fill=\"{Text}\">{E(title)}</text>");
            if (!double.IsNaN(bandLo))
            {
                double hi = double.IsNaN(bandHi) || double.IsInfinity(bandHi) ? ymax : Math.Min(bandHi, ymax), lo = Math.Max(bandLo, ymin);
                sb.Append($"<rect x=\"{N(ml)}\" y=\"{N(Y(hi))}\" width=\"{pw}\" height=\"{N(Math.Max(0, Y(lo) - Y(hi)))}\" fill=\"{Band}\"><title>{E(bandLabel ?? "designed normal band")}</title></rect>");
                sb.Append($"<text x=\"{width - mr - 4}\" y=\"{N(Y(hi) + 12)}\" font-size=\"10\" text-anchor=\"end\" fill=\"{Text2}\">{E(bandLabel ?? "normal band")}</text>");
            }
            for (double y = ymin; y <= ymax + step / 2; y += step)
            {
                sb.Append($"<line x1=\"{ml}\" x2=\"{ml + pw}\" y1=\"{N(Y(y))}\" y2=\"{N(Y(y))}\" stroke=\"{Grid}\" stroke-width=\"1\"/>");
                sb.Append($"<text x=\"{ml - 6}\" y=\"{N(Y(y) + 4)}\" font-size=\"10\" text-anchor=\"end\" fill=\"{Text2}\">{FormatY(y)}</text>");
            }
            double xs = Nice((xmax - xmin) / Math.Max(3, pw / 80));
            for (double x = Math.Ceiling(xmin / xs) * xs; x <= xmax + 1e-9; x += xs)
            {
                sb.Append($"<line x1=\"{N(X(x))}\" x2=\"{N(X(x))}\" y1=\"{mt + ph}\" y2=\"{mt + ph + 4}\" stroke=\"{Axis}\"/>");
                sb.Append($"<text x=\"{N(X(x))}\" y=\"{mt + ph + 16}\" font-size=\"10\" text-anchor=\"middle\" fill=\"{Text2}\">{N(x)}</text>");
            }
            sb.Append($"<line x1=\"{ml}\" x2=\"{ml + pw}\" y1=\"{mt + ph}\" y2=\"{mt + ph}\" stroke=\"{Axis}\"/>");
            sb.Append($"<text x=\"{ml + pw / 2}\" y=\"{height - 4}\" font-size=\"10\" text-anchor=\"middle\" fill=\"{Text2}\">day</text>");
            sb.Append($"<text x=\"12\" y=\"{mt + ph / 2}\" font-size=\"10\" text-anchor=\"middle\" fill=\"{Text2}\" transform=\"rotate(-90 12 {mt + ph / 2})\">{E(yLabel)}</text>");
            if (markers != null)
            {
                int k = 0;
                foreach (var m in markers)
                {
                    if (m.X < xmin || m.X > xmax) continue;
                    sb.Append($"<line x1=\"{N(X(m.X))}\" x2=\"{N(X(m.X))}\" y1=\"{mt}\" y2=\"{mt + ph}\" stroke=\"{Event}\" stroke-dasharray=\"4 3\" stroke-width=\"1\"><title>{E(m.Label)} (day {N(m.X)})</title></line>");
                    sb.Append($"<text x=\"{N(X(m.X) + 3)}\" y=\"{mt + 10 + 11 * (k++ % 3)}\" font-size=\"10\" fill=\"{Text2}\">{E(m.Label)}</text>");
                }
            }
            int ci = 0;
            foreach (var s in series)
            {
                string col = s.Color ?? Palette[ci % Palette.Length]; ci++;
                var path = new StringBuilder(); bool pen = false;
                for (int i = 0; i < s.X.Length; i++)
                {
                    if (double.IsNaN(s.Y[i])) { pen = false; continue; }
                    path.Append(pen ? "L" : "M").Append(N(X(s.X[i]))).Append(',').Append(N(Y(Math.Max(ymin, Math.Min(ymax, s.Y[i])))));
                    pen = true;
                }
                sb.Append($"<path d=\"{path}\" fill=\"none\" stroke=\"{col}\" stroke-width=\"2\" stroke-linejoin=\"round\"><title>{E(s.Name)}</title></path>");
            }
            if (legend && series.Count > 1)
            {
                double lx = ml + 8;
                for (int i = 0; i < series.Count; i++)
                {
                    string col = series[i].Color ?? Palette[i % Palette.Length];
                    sb.Append($"<rect x=\"{N(lx)}\" y=\"{mt + 2}\" width=\"10\" height=\"10\" rx=\"2\" fill=\"{col}\"/><text x=\"{N(lx + 14)}\" y=\"{mt + 11}\" font-size=\"10\" fill=\"{Text}\">{E(series[i].Name)}</text>");
                    lx += 24 + 6.2 * series[i].Name.Length;
                }
            }
            sb.Append("</svg>");
            return sb.ToString();
        }

        /// <summary>Stacked bars per day (categories in fixed palette order), with a legend; 2px gaps between bars.</summary>
        public static string StackedBars(string title, string yLabel, string[] cats, double[][] values /* [day][cat] */, int width = 880, int height = 240)
        {
            const int ml = 64, mr = 16, mt = 46, mb = 34;
            int pw = width - ml - mr, ph = height - mt - mb, n = values.Length;
            double ymax = 1; foreach (var d in values) { double s = 0; foreach (var v in d) s += v; ymax = Math.Max(ymax, s); }
            double step = Nice(ymax / 5); ymax = Math.Ceiling(ymax / step) * step;
            double bw = n == 0 ? 0 : (double)pw / n;
            double Y(double y) => mt + ph - y / ymax * ph;
            var sb = new StringBuilder();
            sb.Append($"<svg class=\"chart\" viewBox=\"0 0 {width} {height}\" width=\"{width}\" height=\"{height}\" role=\"img\" aria-label=\"{E(title)}\">");
            sb.Append($"<text x=\"{ml}\" y=\"18\" font-size=\"13\" font-weight=\"600\" fill=\"{Text}\">{E(title)}</text>");
            for (double y = 0; y <= ymax + step / 2; y += step)
            {
                sb.Append($"<line x1=\"{ml}\" x2=\"{ml + pw}\" y1=\"{N(Y(y))}\" y2=\"{N(Y(y))}\" stroke=\"{Grid}\"/>");
                sb.Append($"<text x=\"{ml - 6}\" y=\"{N(Y(y) + 4)}\" font-size=\"10\" text-anchor=\"end\" fill=\"{Text2}\">{FormatY(y)}</text>");
            }
            for (int d = 0; d < n; d++)
            {
                double acc = 0, x = ml + d * bw + 1, w = Math.Max(1, bw - 2);
                for (int c = 0; c < cats.Length; c++)
                {
                    double v = values[d][c]; if (v <= 0) continue;
                    sb.Append($"<rect x=\"{N(x)}\" y=\"{N(Y(acc + v))}\" width=\"{N(w)}\" height=\"{N(Math.Max(0.5, Y(acc) - Y(acc + v) - (acc > 0 ? 1 : 0)))}\" fill=\"{Palette[c % Palette.Length]}\"><title>day {d + 1}: {E(cats[c])} {N(v)}</title></rect>");
                    acc += v;
                }
                if (n <= 40 || d % 5 == 4) sb.Append($"<text x=\"{N(x + w / 2)}\" y=\"{mt + ph + 14}\" font-size=\"10\" text-anchor=\"middle\" fill=\"{Text2}\">{d + 1}</text>");
            }
            sb.Append($"<line x1=\"{ml}\" x2=\"{ml + pw}\" y1=\"{mt + ph}\" y2=\"{mt + ph}\" stroke=\"{Axis}\"/>");
            sb.Append($"<text x=\"{ml + pw / 2}\" y=\"{height - 4}\" font-size=\"10\" text-anchor=\"middle\" fill=\"{Text2}\">day</text>");
            sb.Append($"<text x=\"12\" y=\"{mt + ph / 2}\" font-size=\"10\" text-anchor=\"middle\" fill=\"{Text2}\" transform=\"rotate(-90 12 {mt + ph / 2})\">{E(yLabel)}</text>");
            double lx = ml;
            for (int c = 0; c < cats.Length; c++)
            {
                sb.Append($"<rect x=\"{N(lx)}\" y=\"28\" width=\"10\" height=\"10\" rx=\"2\" fill=\"{Palette[c % Palette.Length]}\"/><text x=\"{N(lx + 14)}\" y=\"37\" font-size=\"10\" fill=\"{Text}\">{E(cats[c])}</text>");
                lx += 24 + 6.2 * cats[c].Length;
            }
            sb.Append("</svg>");
            return sb.ToString();
        }
    }
}
