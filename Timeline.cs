using System.Drawing.Drawing2D;

partial class TraceView
{
    public bool Follow, FixedScale;
    readonly List<(int first, int last, int row)> history = [];
    public void ClearHistory() => history.Clear();
    public void Remember()
    {
        if (history.Count > 0 && history[^1] == (left, right, CursorRow)) return;
        if (history.Count == 64) history.RemoveAt(0);
        history.Add((left, right, CursorRow));
    }
    public void Previous()
    {
        if (history.Count == 0) return;
        (left, right, CursorRow) = history[^1];
        history.RemoveAt(history.Count - 1);
        Invalidate();
    }
    public int Nearest(double target)
    {
        var x = Data!.X;
        int i = Array.BinarySearch(x, target);
        if (i >= 0) return i;
        i = Math.Clamp(~i, 0, x.Length - 1);
        return i > 0 && target - x[i - 1] < x[i] - target ? i - 1 : i;
    }
    public void Navigate(double from, double to, bool save = true)
    {
        if (Data is not { } log) return;
        var x = log.X;
        double duration = Math.Clamp(to - from, 0, x[^1] - x[0]);
        from = Math.Clamp(from, x[0], Math.Max(x[0], x[^1] - duration));
        int a = Nearest(from), b = Nearest(from + duration);
        if (from <= x[0]) a = 0;
        if (from + duration >= x[^1]) b = x.Length - 1;
        if (a == b && duration > 0 && x.Length > 1)
        {
            if (b < x.Length - 1) b++; else a--;
        }
        if ((a, b) == (left, right)) return;
        if (save) Remember();
        ZoomTo(a, b);
    }
    public void ScaleTime(double factor, double fraction = .5)
    {
        if (Data is not { } log) return;
        var x = log.X;
        if (x[left] == x[right])
        {
            if (factor > 1)
            {
                Remember();
                ZoomTo(Math.Max(0, left - 1), Math.Min(x.Length - 1, right + 1));
            }
            return;
        }
        double span = x[right] - x[left], origin = x[left] + span * fraction;
        Navigate(origin - span * factor * fraction, origin + span * factor * (1 - fraction));
    }
    public void Seek(double t)
    {
        if (Data is not { } log) return;
        int i = Nearest(t);
        if (i < left || i > right)
        {
            double half = (log.X[right] - log.X[left]) / 2;
            Navigate(t - half, t + half);
        }
        CursorRow = i;
        Invalidate();
    }
    public void ShiftTime(double part)
    {
        if (Data is not { } log) return;
        var x = log.X;
        double delta = (x[right] - x[left]) * part;
        Navigate(x[left] + delta, x[right] + delta);
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (ModifierKeys.HasFlag(Keys.Shift)) ShiftTime(-Math.Sign(e.Delta) * .2);
        else if (ModifierKeys.HasFlag(Keys.Control) || Parent is not Panel { VerticalScroll.Visible: true })
            ScaleTime(Math.Pow(1.35, -e.Delta / 120d), Math.Clamp((e.X - margin) / (double)Span, 0, 1));
        else { base.OnMouseWheel(e); return; }
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }
}

sealed class Timeline : Control
{
    readonly TraceView trace;
    Bitmap? background;
    Signal? series;
    double offset, span;
    bool moving;
    int selection = -1;
    public Timeline(TraceView view)
    {
        trace = view;
        DoubleBuffered = true;
        Dock = DockStyle.Bottom;
        Height = 69;
        Cursor = Cursors.Hand;
        ResizeRedraw = true;
        trace.Invalidated += (_, _) => Invalidate();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) background?.Dispose();
        base.Dispose(disposing);
    }
    const int pad = 14;
    int Inner => Math.Max(1, Width - 2 * pad);
    double Time(int px)
    {
        var x = trace.Data!.X;
        return x[0] + Math.Clamp((px - pad) / (double)Inner, 0, 1) * (x[^1] - x[0]);
    }
    float Pixel(int row)
    {
        var x = trace.Data!.X;
        return pad + (float)(x[^1] == x[0] ? .5 : (x[row] - x[0]) / (x[^1] - x[0])) * Inner;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (trace.Data is not { } log) return;
        selection = -1;
        if (e.Button == MouseButtons.Right) { trace.Remember(); trace.ResetRange(); return; }
        var x = log.X;
        double t = Time(e.X);
        span = x[trace.RightIndex] - x[trace.LeftIndex];
        if (trace.LeftIndex == 0 && trace.RightIndex == x.Length - 1)
        {
            selection = e.X;
            trace.CursorRow = trace.Nearest(t);
            trace.Invalidate();
            return;
        }
        offset = t >= x[trace.LeftIndex] && t <= x[trace.RightIndex] ? t - x[trace.LeftIndex] : span / 2;
        moving = true;
        trace.Remember();
        OnMouseMove(e);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (selection >= 0) { Invalidate(); return; }
        if (!moving || e.Button != MouseButtons.Left) return;
        double start = Time(e.X) - offset;
        trace.Navigate(start, start + span, false);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        moving = false;
        if (selection >= 0 && Math.Abs(e.X - selection) > 6)
            trace.Navigate(Time(Math.Min(selection, e.X)), Time(Math.Max(selection, e.X)));
        selection = -1;
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (trace.Data is not { } log || Width < 140) return;
        var signal = log.Signals[trace.Channels.FirstOrDefault()];
        if (background == null || series != signal || background.Size != Size)
        {
            series = signal;
            background?.Dispose();
            background = new Bitmap(Width, Height);
            using var canvas = Graphics.FromImage(background);
            canvas.Clear(Color.FromArgb(245, 249, 253));
            var v = signal.Values;
            double min = v.Where(double.IsFinite).DefaultIfEmpty().Min(), max = v.Where(double.IsFinite).DefaultIfEmpty().Max();
            PointF? prev = null;
            using var line = new Pen(Color.FromArgb(75, 125, 172));
            for (int i = 0; i < v.Length; i++)
            {
                if (!double.IsFinite(v[i])) { prev = null; continue; }
                var p = new PointF(Pixel(signal.Row(i)), Height - 7 - (Height - 32) * (max == min ? .5f : (float)((v[i] - min) / (max - min))));
                if (prev is { } last) canvas.DrawLine(line, last, p);
                prev = p;
            }
        }
        var g = e.Graphics;
        g.DrawImageUnscaled(background, 0, 0);
        float l = Pixel(trace.LeftIndex), r = Pixel(trace.RightIndex);
        using var mask = new SolidBrush(Color.FromArgb(105, 177, 190, 206));
        using var fill = new SolidBrush(Color.FromArgb(22, 46, 143, 220));
        using var border = new Pen(Color.FromArgb(30, 115, 190), 2);
        g.FillRectangle(mask, pad, 21, l - pad, Height - 24);
        g.FillRectangle(mask, r, 21, Width - pad - r, Height - 24);
        g.FillRectangle(fill, l, 21, r - l, Height - 24);
        g.DrawRectangle(border, l, 21, Math.Max(2, r - l), Height - 24);
        if (selection >= 0)
        {
            int pointer = Math.Clamp(PointToClient(MousePosition).X, pad, Width - pad);
            g.FillRectangle(mask, Math.Min(pointer, selection), 21, Math.Abs(pointer - selection), Height - 24);
        }
        g.DrawLine(Pens.Firebrick, Pixel(trace.CursorRow), 21, Pixel(trace.CursorRow), Height - 3);
        g.DrawString($"全体   {signal.Name}     {log.X[0]:G8} ～ {log.X[^1]:G8} {log.Suffix}", Font, Brushes.MidnightBlue, 10, 1);
        var hint = "Ctrl＋ホイールで拡大・縮小    Shift＋ホイールで移動    青枠をドラッグ";
        float at = Width - g.MeasureString(hint, Font).Width - 10;
        if (at > 360) g.DrawString(hint, Font, Brushes.DimGray, at, 1);
    }
}
