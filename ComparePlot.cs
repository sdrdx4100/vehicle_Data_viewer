using System.Drawing.Drawing2D;

namespace VehicleViewer;

record SourceSignal(Log Log, int Index, int Side, Color Ink, double Offset)
{
    public double[] Times => Signal.Clock?.Times ?? Log.X;
    public Signal Signal => Log.Signals[Index];
    public int Nearest(double time)
    {
        var x = Times;
        double t = time - Offset;
        if (t < x[0] - 1e-9 || t > x[^1] + 1e-9) return -1;
        int k = Array.BinarySearch(x, t);
        if (k >= 0) return k;
        k = Math.Clamp(~k, 0, x.Length - 1);
        return k > 0 && t - x[k - 1] < x[k] - t ? k - 1 : k;
    }
    public double Value(double t) => Nearest(t) is int i && i >= 0 ? Signal.Values[i] : double.NaN;
    public (int first, int end) Bounds(double start, double end)
    {
        var x = Times;
        int Lower(double val, bool after)
        {
            int a = 0, b = x.Length;
            while (a < b)
            {
                int m = a + (b - a) / 2;
                if (x[m] < val || (after && x[m] == val)) a = m + 1;
                else b = m;
            }
            return a;
        }
        return (Lower(start - Offset - 1e-9, false), Lower(end - Offset + 1e-9, true));
    }
}

class ComparePlot : Control
{
    public SourceSignal[] Lines = [];
    public double From, To, CursorX;
    public double? Marker;
    public string Unit = "";
    public Action<double>? Pick, Mark;
    public Action<double, double>? Zoom;
    public Action? Full;
    const int LeftPad = 78, TopPad = 17;
    int Span => Math.Max(1, Width - LeftPad - 28);
    int PlotHeight => Math.Max(1, Height - TopPad - 36);
    double min, max;
    int anchor = -1, drag = -1;
    public ComparePlot()
    {
        Dock = DockStyle.Fill; BackColor = Color.White; DoubleBuffered = true; ResizeRedraw = true; Cursor = Cursors.Cross;
    }
    public void Range(IEnumerable<SourceSignal> series)
    {
        min = double.PositiveInfinity; max = double.NegativeInfinity;
        foreach (var s in series)
        {
            var (first, end) = s.Bounds(From, To);
            for (int i = first; i < end; i++)
            {
                var y = s.Signal.Values[i];
                if (double.IsFinite(y)) { min = Math.Min(min, y); max = Math.Max(max, y); }
            }
        }
        if (!double.IsFinite(min)) { min = 0; max = 1; }
        if (min == max) { min -= .5; max += .5; }
        double pad = (max - min) * .05;
        min -= pad; max += pad;
        Invalidate();
    }
    double Time(int px) => From + Math.Clamp((px - LeftPad) / (double)Span, 0, 1) * (To - From);
    float X(double t) => LeftPad + (float)((t - From) / (To - From) * Span);
    float Y(double v) => TopPad + (float)((max - v) / (max - min) * PlotHeight);
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) { Full?.Invoke(); return; }
        if (ModifierKeys.HasFlag(Keys.Shift)) { Mark?.Invoke(Time(e.X)); return; }
        anchor = drag = e.X;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (anchor < 0) return;
        drag = e.X; Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (anchor < 0) return;
        int start = anchor; anchor = drag = -1;
        if (Math.Abs(start - e.X) > 6) Zoom?.Invoke(Time(Math.Min(start, e.X)), Time(Math.Max(start, e.X)));
        else Pick?.Invoke(Time(e.X));
        Invalidate();
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        var t = Time(e.X);
        var k = Math.Pow(1.35, -e.Delta / 120d);
        Zoom?.Invoke(t + (From - t) * k, t + (To - t) * k);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 180 || Height < 70 || To <= From) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var grid = new Pen(Color.LightSteelBlue) { DashStyle = DashStyle.Dot };
        int ticks = Width < 620 ? 4 : 8;
        for (int k = 0; k <= ticks; k++)
        {
            float px = LeftPad + k * Span / (float)ticks;
            g.DrawLine(grid, px, TopPad, px, TopPad + PlotHeight);
            var text = (From + (To - From) * k / ticks).ToString("G6");
            g.DrawString(text, Font, Brushes.DarkSlateGray, Math.Min(Width - g.MeasureString(text, Font).Width, px - g.MeasureString(text, Font).Width / 2), Height - 31);
        }
        int rows = Height < 200 ? 2 : 4;
        for (int k = 0; k <= rows; k++)
        {
            float y = TopPad + PlotHeight * k / (float)rows;
            g.DrawLine(grid, LeftPad, y, LeftPad + Span, y);
            g.DrawString((max - (max - min) * k / rows).ToString("G6"), Font, Brushes.DarkSlateGray, 5, y - 8);
        }
        g.DrawRectangle(Pens.LightSlateGray, LeftPad, TopPad, Span, PlotHeight);
        g.DrawString(Unit, Font, Brushes.DimGray, 28, Height - 31);
        bool any = false;
        foreach (var s in Lines)
        {
            var (first, end) = s.Bounds(From, To);
            using var pen = new Pen(s.Ink, 1.8f);
            if (s.Side == 1) pen.DashStyle = DashStyle.Dash;
            List<PointF> points = [];
            void Flush()
            {
                if (points.Count > 1) g.DrawLines(pen, points.ToArray());
                else if (points.Count == 1) g.DrawEllipse(pen, points[0].X - 2, points[0].Y - 2, 4, 4);
                points.Clear();
            }
            for (int i = first; i < end; i++)
            {
                double v = s.Signal.Values[i];
                if (!double.IsFinite(v)) { Flush(); continue; }
                any = true;
                points.Add(new(X(s.Times[i] + s.Offset), Y(v)));
            }
            Flush();
            int index = s.Nearest(CursorX);
            if (index >= first && index < end && double.IsFinite(s.Signal.Values[index]))
            {
                using var brush = new SolidBrush(s.Ink);
                g.FillEllipse(brush, X(s.Times[index] + s.Offset) - 3, Y(s.Signal.Values[index]) - 3, 6, 6);
            }
        }
        if (!any) g.DrawString(Lines.Length == 0 ? "左の一覧で信号を選択" : "表示範囲に有効なデータがありません", Font, Brushes.Gray, LeftPad + 12, TopPad + 10);
        if (CursorX >= From && CursorX <= To) g.DrawLine(Pens.DimGray, X(CursorX), TopPad, X(CursorX), TopPad + PlotHeight);
        if (Marker is double m && m >= From && m <= To) g.DrawLine(Pens.Red, X(m), TopPad, X(m), TopPad + PlotHeight);
        if (anchor >= 0)
        {
            using var shade = new SolidBrush(Color.FromArgb(35, 25, 110, 195));
            g.FillRectangle(shade, Math.Min(anchor, drag), TopPad, Math.Abs(anchor - drag), PlotHeight);
        }
    }
}
