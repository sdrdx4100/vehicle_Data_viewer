using System.Drawing.Drawing2D;

partial class TraceView : Control
{
    readonly Dictionary<Signal, (double, double)> limits = [];
    Log? data;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Log? Data { get => data; set { data = value; envelopes.Clear(); limits.Clear(); ClearHistory(); } }
    public int[] Channels = [];
    public int CursorRow;
    public int? Reference;
    public Window? Measurement
    {
        get
        {
            if (Reference is not int a) return null;
            int lo = Math.Min(a, CursorRow), hi = Math.Max(a, CursorRow);
            return new(lo, hi, lo, hi);
        }
    }
    public void SetReference(int? row)
    {
        Reference = row;
        Invalidate();
    }
    public HashSet<int> Steps = [];
    int left, right, anchor = -1;
    readonly Color[] inks = [Color.FromArgb(19, 93, 180), Color.FromArgb(0, 126, 105), Color.FromArgb(183, 74, 12), Color.FromArgb(122, 63, 164), Color.DarkCyan, Color.Crimson];
    public TraceView()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Color.White;
        Cursor = Cursors.Cross;
    }
    public void ResetRange()
    {
        left = 0;
        right = (Data?.X.Length ?? 1) - 1;
        anchor = -1;
        Invalidate();
    }
    public void ZoomTo(int first, int last) { left = first; right = last; CursorRow = Math.Clamp(CursorRow, left, right); anchor = -1; Invalidate(); }
    public int LeftIndex => left;
    public int RightIndex => right;
    public Window? Highlight;
    public void FocusWindow(Window w)
    {
        ClearHistory();
        Highlight = w;
        left = w.First;
        right = w.Last;
        CursorRow = w.Start;
        Invalidate();
    }
    public float Fraction(int i)
    {
        var x = Data!.X;
        return x[right] > x[left] ? (float)((x[i] - x[left]) / (x[right] - x[left])) :
            right == left ? .5f : (i - left) / (float)(right - left);
    }
    const int margin = 84;
    int Span => Math.Max(1, Width - margin - 32);
    float Pixel(int i)
    {
        return margin + Fraction(i) * Span;
    }
    int Row(int px)
    {
        var x = Data!.X;
        if (x[left] == x[right]) return left + (int)Math.Round(Math.Clamp((px - margin) / (double)Span, 0, 1) * (right - left));
        var val = x[left] + Math.Clamp((px - margin) / (double)Span, 0, 1) * (x[right] - x[left]);
        int i = Array.BinarySearch(x, left, right - left + 1, val);
        if (i >= 0) return i;
        i = Math.Clamp(~i, left, right);
        return i > left && val - x[i - 1] < x[i] - val ? i - 1 : i;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Data == null) return;
        if (e.Button == MouseButtons.Right) { Remember(); ResetRange(); return; }
        if ((ModifierKeys & Keys.Shift) != 0) { SetReference(Row(e.X)); return; }
        anchor = Row(e.X);
        OnMouseMove(e);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Data == null || (anchor < 0 && (!Follow || e.Button != MouseButtons.None))) return;
        CursorRow = Row(e.X);
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (Data == null || anchor < 0) return;
        CursorRow = Row(e.X);
        if (Math.Abs(Pixel(anchor) - Pixel(CursorRow)) > 8)
        {
            Remember();
            (left, right) = (Math.Min(anchor, CursorRow), Math.Max(anchor, CursorRow));
        }
        anchor = -1;
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Data is not { } log || Width < 200 || Height < 120) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var grid = new Pen(Color.FromArgb(197, 210, 225)) { DashStyle = DashStyle.Dot };
        using var bold = new Font(Font, FontStyle.Bold);
        using var shade = new SolidBrush(Color.FromArgb(28, 0, 140, 150));
        using var muted = new SolidBrush(Color.FromArgb(64, 84, 106));
        void Label(string s, float x, float y) => g.DrawString(s, Font, muted, x, y);
        if (Channels.Length == 0) { Label("CH = 0", 30, 30); return; }
        float h = (Height - 45f) / Channels.Length;
        var x = log.X;
        for (int j = 0; j < Channels.Length; j++)
        {
            var signal = log.Signals[Channels[j]];
            var v = signal.Values;
            float y = 3 + j * h, top = y + 30, bottom = y + h - 10;
            using var header = new SolidBrush(Color.FromArgb(239, 245, 251));
            g.FillRectangle(header, 0, y - 3, Width, 23);
            g.DrawLine(Pens.LightSteelBlue, 0, y + 20, Width, y + 20);
            if (e.ClipRectangle.Bottom < y - 3 || e.ClipRectangle.Top > y + h) continue;
            g.DrawRectangle(Pens.LightSlateGray, margin, top, Span, bottom - top);
            using var ink = new SolidBrush(inks[Channels[j] % inks.Length]);
            using var pen = new Pen(ink, 1.55f);
            string value = double.IsFinite(signal.At(CursorRow)) ? signal.At(CursorRow).ToString("G6") : "—";
            string readout = $"{signal.Name}    B={value}";
            if (Reference is int a)
            {
                string Format(double z) => double.IsFinite(z) ? z.ToString("G6") : "—";
                readout = $"{signal.Name}    A={Format(signal.At(a))}    B={value}    Δ={Format(signal.At(CursorRow) - signal.At(a))}";
            }
            g.DrawString(readout, bold, ink, 16, y);
            if (bottom <= top) continue;
            var samples = Samples(signal);
            double lo = samples.Low, hi = samples.High, sum = samples.Sum;
            int n = samples.Count;
            if (n == 0) { Label("この範囲にデータがありません", margin, top); continue; }
            string stats = $"MIN={lo:G6}    AVG={sum / n:G6}    MAX={hi:G6}    N={n}";
            float sx = Width - g.MeasureString(stats, Font).Width - 24;
            if (sx > g.MeasureString(readout, bold).Width + 25) Label(stats, sx, y);
            if (FixedScale)
            {
                if (!limits.TryGetValue(signal, out var range))
                {
                    range = (v.Where(double.IsFinite).Min(), v.Where(double.IsFinite).Max());
                    limits[signal] = range;
                }
                (lo, hi) = range;
            }
            for (int k = 0; k <= 6; k++) g.DrawLine(grid, margin + k * Span / 6f, top, margin + k * Span / 6f, bottom);
            for (int k = 0; k <= 2; k++)
            {
                float yy = top + k * (bottom - top) / 2;
                g.DrawLine(grid, margin, yy, Width - 32, yy);
                if ((hi != lo || k == 1) && (k != 1 || bottom - top > 60 || hi == lo))
                    Label((hi - k * (hi - lo) / 2).ToString("G4"), 8, yy - 10);
            }
            if (Highlight is { } hit && hit.End >= left && hit.Start <= right)
            {
                using var band = new SolidBrush(Color.FromArgb(42, 255, 162, 20));
                float x1 = Pixel(Math.Max(left, hit.Start)), x2 = Pixel(Math.Min(right, hit.End));
                g.FillRectangle(band, x1 - 1, top, Math.Max(3, x2 - x1 + 2), bottom - top);
            }
            float Y(double valueAtPoint) => hi == lo ? (top + bottom) / 2 : bottom - (float)((valueAtPoint - lo) / (hi - lo)) * (bottom - top);
            bool step = Steps.Contains(Channels[j]);
            List<PointF> line = [];
            void Flush()
            {
                if (line.Count > 1) g.DrawLines(pen, line.ToArray());
                else if (line.Count == 1) g.FillEllipse(ink, line[0].X - 2, line[0].Y - 2, 4, 4);
                line.Clear();
            }
            foreach (int i in samples.Indices)
                if (i >= 0)
                {
                    if (line.Count > 0 && step) line.Add(new(Pixel(signal.Row(i)), line[^1].Y));
                    line.Add(new(Pixel(signal.Row(i)), Y(v[i])));
                }
                else Flush();
            Flush();
            if (anchor >= 0) g.FillRectangle(shade, Math.Min(Pixel(anchor), Pixel(CursorRow)), top, Math.Abs(Pixel(anchor) - Pixel(CursorRow)), bottom - top);
            if (Reference is int mark && mark >= left && mark <= right)
            {
                using var referencePen = new Pen(Color.Red) { DashStyle = DashStyle.Dash };
                g.DrawLine(referencePen, Pixel(mark), top, Pixel(mark), bottom);
                if (double.IsFinite(signal.At(mark))) g.DrawRectangle(Pens.Red, Pixel(mark) - 3, Y(signal.At(mark)) - 3, 6, 6);
            }
            if (CursorRow >= left && CursorRow <= right)
            {
                float px = Pixel(CursorRow);
                g.DrawLine(Pens.SlateGray, px, top, px, bottom);
                if (double.IsFinite(signal.At(CursorRow))) g.FillEllipse(ink, px - 3, Y(signal.At(CursorRow)) - 3, 6, 6);
            }
        }
        for (int k = 0; k <= 6; k++)
        {
            var s = (x[left] + (x[right] - x[left]) * k / 6).ToString("G6");
            Label(s, Math.Min(Width - g.MeasureString(s, Font).Width, margin + k * Span / 6f - g.MeasureString(s, Font).Width / 2), Height - 39);
        }
        Label(Reference is int r ? $"A={x[r]:G9}     B={x[CursorRow]:G9}     ΔX={x[CursorRow] - x[r]:G9} {log.Suffix}     N={Math.Abs(CursorRow - r) + 1}" : $"{log.Axis}    B = {x[CursorRow]:G9}", margin, Height - 20);
    }
}
