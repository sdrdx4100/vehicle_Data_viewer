using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;

class RouteView : Control
{
    public TraceView Plot = null!;
    public int Lat, Lon, Alt;
    public RouteView() { DoubleBuffered = true; ResizeRedraw = true; BackColor = Color.White; }
    public void Detect()
    {
        int Find(string pattern) => Plot.Data!.Signals.FindIndex(s => Regex.IsMatch(s.Name, pattern, RegexOptions.IgnoreCase));
        Lat = Find(@"緯度|latitude|(?:^|gps|_)lat(?![a-z])");
        Lon = Find(@"経度|longitude|(?:^|gps|_)(?:lon|lng|long)(?![a-z])|^lng\b");
        Alt = Find(@"標高|高度|海抜|altitude|elevation|(?:^|gps|_)alt(?![a-z])");
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Plot.Data is not { } log || Width < 240 || Height < 200) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int a = Plot.LeftIndex, b = Plot.RightIndex, c = Plot.CursorRow;
        int split = Alt < 0 ? Height - 10 : Height * 3 / 5;
        using var pen = new Pen(Color.Teal, 2);
        using var hot = new Pen(Color.DarkOrange, 3);
        using var bold = new Font(Font, FontStyle.Bold);
        void TextAt(string s, int y) => g.DrawString(s, bold, Brushes.DarkSlateGray, 18, y);
        void Draw(Func<int, PointF?> project)
        {
            PointF? prev = null;
            for (int i = a; i <= b; i++)
            {
                var p = project(i);
                if (prev is { } from && p is { } to)
                    g.DrawLine(Plot.Highlight is { } w && i > w.Start && i <= w.End ? hot : pen, from, to);
                prev = p;
            }
            if (project(a) is { } start) g.FillEllipse(Brushes.SeaGreen, start.X - 5, start.Y - 5, 10, 10);
            if (project(b) is { } end) g.FillRectangle(Brushes.SlateGray, end.X - 4, end.Y - 4, 8, 8);
            if (c >= a && c <= b && project(c) is { } cursor)
            {
                g.FillEllipse(Brushes.White, cursor.X - 8, cursor.Y - 8, 16, 16);
                g.FillEllipse(Brushes.Crimson, cursor.X - 6, cursor.Y - 6, 12, 12);
            }
        }
        TextAt($"走行軌跡    北 ↑     {log.X[a]:0.###} ～ {log.X[b]:0.###} {log.Suffix}     ｜ 緑：開始   灰：終了   赤：選択位置   橙：条件成立", 12);
        if (Lat >= 0 && Lon >= 0)
        {
            var lat = log.Signals[Lat];
            var lon = log.Signals[Lon];
            bool Valid(int i) => Math.Abs(lat[i]) <= 90 && Math.Abs(lon[i]) <= 180;
            var points = Enumerable.Range(a, b - a + 1).Where(Valid).ToArray();
            if (points.Length > 0)
            {
                double north = points.Max(i => lat[i]), south = points.Min(i => lat[i]), east = points.Max(i => lon[i]), west = points.Min(i => lon[i]);
                double k = Math.Cos((north + south) * Math.PI / 360);
                double scale = Math.Min((Width - 85) / Math.Max(1e-9, (east - west) * k), Math.Max(1, split - 112) / Math.Max(1e-9, north - south));
                for (int i = 42; i < Width - 20; i += 55) g.DrawLine(Pens.WhiteSmoke, i, 45, i, split - 38);
                for (int i = 45; i < split - 38; i += 55) g.DrawLine(Pens.WhiteSmoke, 32, i, Width - 32, i);
                Draw(i => Valid(i) ? new PointF((float)(Width * .5 + (lon[i] - (east + west) / 2) * scale * k), (float)(split * .5 - (lat[i] - (north + south) / 2) * scale)) : null);
                TextAt(Valid(c) ? $"緯度  {lat[c]:F6}      経度  {lon[c]:F6}      ｜  背景地図なし・近距離の概略図" : "選択位置の座標が欠損しています", split - 32);
            }
            else TextAt("有効な緯度・経度がありません。", 65);
        }
        else TextAt("「列設定」で緯度と経度を指定してください。", 65);
        if (Alt < 0) return;
        var h = log.Signals[Alt];
        var valid = h.Values.Skip(h.LowerBound(a)).Take(h.LowerBound(b + 1) - h.LowerBound(a)).Where(double.IsFinite).ToArray();
        if (valid.Length == 0) { TextAt("高度データがありません。", split + 5); return; }
        double min = valid.Min(), max = valid.Max();
        TextAt($"{log.Signals[Alt].Name}     最低 {min:G6}    最高 {max:G6}    高低差 {max - min:G6}    選択位置 {h[c]:G6}", split + 5);
        g.DrawLine(Pens.LightGray, 32, Height - 36, Width - 32, Height - 36);
        Draw(i => double.IsFinite(h[i]) ? new PointF(32 + (Width - 64) * Plot.Fraction(i),
            (float)(Height - 36 - (max == min ? .5 : (h[i] - min) / (max - min)) * Math.Max(1, Height - split - 86))) : null);
        TextAt($"横軸    {log.Axis}", Height - 30);
    }
}
