using System.Drawing.Drawing2D;

namespace VehicleViewer;

partial class Viewer
{
    readonly NumericUpDown bins = new() { Minimum = 2, Maximum = 100, Width = 65, Value = 20 };
    readonly DistributionView scatter = new(false), histogram = new(true);
    readonly ComboBox xSignal = AxisBox(), ySignal = AxisBox(), frequencySignal = AxisBox();
    static ComboBox AxisBox() => new() { Width = 218, DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 350 };
    void Pin()
    {
        if (plot.Data == null) return;
        tabs.SelectedIndex = 0;
        plot.SetReference(plot.CursorRow);
    }
    void SaveMeasurement()
    {
        if (tabs.SelectedIndex == 1) tabs.SelectedIndex = 0;
        if (plot.Measurement is { } window) SaveRows(window, $"AB_{window.First + 1}_{window.Last + 1}");
        else MessageBox.Show(this, "F6 または Shift + クリックで基準点 A を設定してください。");
    }
    void ZoomMeasurement()
    {
        tabs.SelectedIndex = 0;
        if (plot.Measurement is not { } w) return;
        plot.Remember();
        plot.ZoomTo(w.First, w.Last);
    }
    void LoadAxes(Log log)
    {
        foreach (var c in new[] { xSignal, ySignal, frequencySignal })
        {
            c.BeginUpdate();
            c.Items.Clear();
            c.Items.AddRange(log.Signals.Select(s => s.Name).ToArray());
            c.SelectedIndex = c == ySignal && c.Items.Count > 1 ? 1 : 0;
            c.EndUpdate();
        }
    }
    void SetupCharts()
    {
        void Page(string name, DistributionView graph, params Control[] tools)
        {
            var page = new TabPage(name) { BackColor = Face };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30 };
            bar.Controls.AddRange(tools);
            graph.Plot = plot;
            page.Controls.Add(graph);
            page.Controls.Add(bar);
            tabs.TabPages.Add(page);
            tabs.SelectedIndexChanged += (_, _) => { if (tabs.SelectedTab == page) graph.Invalidate(); };
        }

        bins.ValueChanged += (_, _) => { histogram.Classes = (int)bins.Value; histogram.Invalidate(); };
        xSignal.SelectedIndexChanged += (_, _) => { scatter.XIndex = xSignal.SelectedIndex; scatter.Invalidate(); };
        ySignal.SelectedIndexChanged += (_, _) => { scatter.YIndex = ySignal.SelectedIndex; scatter.Invalidate(); };
        frequencySignal.SelectedIndexChanged += (_, _) => { histogram.XIndex = frequencySignal.SelectedIndex; histogram.Invalidate(); };
        scatter.Jump = row =>
        {
            plot.CursorRow = row;
            Reveal(scatter.XIndex, scatter.YIndex);
            tabs.SelectedIndex = 0;
            plot.Invalidate();
        };
        Page("  XY 散布図  ", scatter, Caption("X", 18), xSignal, Caption("Y", 18), ySignal,
            ActionButton("X/Y 交換", () => { (xSignal.SelectedIndex, ySignal.SelectedIndex) = (ySignal.SelectedIndex, xSignal.SelectedIndex); }, 79));
        Page("  ヒストグラム  ", histogram, Caption("信号", 36), frequencySignal, Caption("階級数", 50), bins);
    }
}

class DistributionView : Control
{
    public TraceView Plot = null!;
    public int XIndex, YIndex, Classes = 20;
    public int[] Counts = [];
    public double? Correlation;
    public Action<int>? Jump;
    readonly bool frequency;
    readonly List<(int row, float x, float y)> dots = [];
    public DistributionView(bool histogram)
    {
        frequency = histogram;
        DoubleBuffered = true;
        ResizeRedraw = true;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        if (!frequency) Cursor = Cursors.Cross;
    }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (frequency || dots.Count == 0) return;
        var best = dots.MinBy(p => Math.Pow(p.x - e.X, 2) + Math.Pow(p.y - e.Y, 2));
        if (Math.Abs(best.x - e.X) <= 8 && Math.Abs(best.y - e.Y) <= 8) Jump?.Invoke(best.row);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        dots.Clear();
        Correlation = null;
        Counts = [];
        if (Plot?.Data is not { } log || XIndex < 0 || YIndex < 0 || Width < 260 || Height < 180) return;
        var g = e.Graphics;
        var xs = log.Signals[XIndex];
        var ys = log.Signals[YIndex];
        int a = Plot.LeftIndex, b = Plot.RightIndex;
        double xmin = double.PositiveInfinity, xmax = double.NegativeInfinity, ymin = xmin, ymax = xmax;
        int n = 0;
        double mx = 0, my = 0, vx = 0, vy = 0, cov = 0;
        bool Valid(int i) => double.IsFinite(xs.Exact(i)) && (frequency || double.IsFinite(ys.At(i)));
        for (int i = a; i <= b; i++)
        {
            if (!Valid(i)) continue;
            double x = xs.Exact(i), y = frequency ? 0 : ys.At(i);
            xmin = Math.Min(xmin, x); xmax = Math.Max(xmax, x);
            ymin = Math.Min(ymin, y); ymax = Math.Max(ymax, y);
            double dx = x - mx, dy = y - my;
            n++; mx += dx / n; my += dy / n;
            vx += dx * (x - mx); vy += dy * (y - my); cov += dx * (y - my);
        }
        void Label(string text, float x, float y) => g.DrawString(text, Font, Brushes.Black, x, y);
        if (n == 0) { Label("有効データなし", 10, 8); return; }
        if (vx > 0 && vy > 0) Correlation = Math.Clamp(cov / Math.Sqrt(vx * vy), -1, 1);
        bool constant = xmin == xmax;
        int count = constant ? 1 : Classes;
        if (frequency)
        {
            Counts = new int[count];
            for (int i = a; i <= b; i++) if (Valid(i))
                {
                    int k = constant ? 0 : Math.Clamp((int)((xs.Exact(i) - xmin) / (xmax - xmin) * count), 0, count - 1);
                    Counts[k]++;
                }
            ymin = 0; ymax = Counts.Max();
        }
        string extra = frequency ? $"階級数={count}    平均={mx:G6}    σ={Math.Sqrt(vx / n):G6}" :
            $"Pearson r={Correlation?.ToString("F5") ?? "—"}     青=計測点   橙=選択イベント   赤=B";
        Label($"{log.X[a]:G8} ～ {log.X[b]:G8} {log.Suffix}     N={n}    除外={xs.LowerBound(b + 1) - xs.LowerBound(a) - n}     {extra}", 10, 8);
        Label(frequency ? "度数 [件]" : ys.Name, 10, 30);
        const int left = 84, top = 52;
        int width = Width - left - 45, height = Height - top - 66;
        using var grid = new Pen(Color.DarkGray) { DashStyle = DashStyle.Dot };
        for (int k = 0; k <= 10; k++)
        {
            float px = left + width * k / 10f, py = top + height * (10 - k) / 10f;
            g.DrawLine(grid, px, top, px, top + height);
            g.DrawLine(grid, left, py, left + width, py);
            if ((constant ? k == 5 : k % 2 == 0))
            {
                string text = (xmin + (xmax - xmin) * k / 10).ToString("G6");
                Label(text, px - g.MeasureString(text, Font).Width / 2, top + height + 6);
            }
            if ((ymax == ymin ? k == 5 : k % 2 == 0))
            {
                double tick = ymin + (ymax - ymin) * k / 10;
                if (!frequency || tick == Math.Truncate(tick)) Label(tick.ToString("G6"), 7, py - 7);
            }
        }
        g.DrawRectangle(Pens.Black, left, top, width, height);
        Label(xs.Name, left + width / 2 - g.MeasureString(xs.Name, Font).Width / 2, Height - 28);
        if (frequency)
        {
            float w = width / (float)count;
            for (int k = 0; k < count; k++)
            {
                float h = (float)(height * (Counts[k] / ymax)), px = left + k * w, py = top + height - h;
                g.FillRectangle(Brushes.SteelBlue, px + 1, py, Math.Max(1, w - 2), h);
                if (w > 34) Label(Counts[k].ToString(), px + 3, py - 15);
            }
        }
        else
        {
            foreach (bool selected in new[] { false, true })
                for (int i = a; i <= b; i++)
                {
                    bool hot = Plot.Highlight is { } hit && i >= hit.Start && i <= hit.End;
                    if (hot != selected || !Valid(i)) continue;
                    float px = left + width * (constant ? .5f : (float)((xs.Exact(i) - xmin) / (xmax - xmin)));
                    float py = top + height * (ymin == ymax ? .5f : (float)((ymax - ys.At(i)) / (ymax - ymin)));
                    dots.Add((i, px, py));
                    g.FillEllipse(hot ? Brushes.DarkOrange : Brushes.MediumBlue, px - 2, py - 2, 4, 4);
                }
            foreach (var p in dots) if (p.row == Plot.CursorRow)
                {
                    using var pen = new Pen(Color.Red, 2);
                    g.DrawEllipse(pen, p.x - 6, p.y - 6, 12, 12);
                }
        }
    }
}
