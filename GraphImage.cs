using System.Drawing.Imaging;

namespace VehicleViewer;

partial class Viewer
{
    const Keys CopyGraph = Keys.Control | Keys.Shift | Keys.C;
    const Keys SaveGraph = Keys.Control | Keys.Shift | Keys.S;
    readonly ToolStripMenuItem advanced = new("信号設定・CSV 出力を表示") { CheckOnClick = true };
    readonly ToolStripButton copyGraph = new("グラフコピー") { ToolTipText = "画像をコピー  Ctrl+Shift+C" };
    readonly ToolStripButton saveGraph = new("PNG 保存") { ToolTipText = "グラフ画像を保存  Ctrl+Shift+S" };

    Control? ActiveGraph()
    {
        if (tabs.SelectedTab == chart) return plot;
        if (tabs.SelectedTab == comparison) return upper;
        if (tabs.SelectedTab == route.Parent) return route;
        if (tabs.SelectedTab == scatter.Parent) return scatter;
        if (tabs.SelectedTab == histogram.Parent) return histogram;
        return null;
    }

    // Render the graph controls themselves, independent of other windows and screen position.
    Bitmap GraphImage(Control graph, string? caption = null)
    {
        if (graph == plot && plot.Channels.Length == 0)
            throw new InvalidOperationException("表示する信号を選択してください。");
        bool compare = graph == upper;
        bool split = compare && !Overlay;
        bool horizontal = split && panes.Orientation == Orientation.Horizontal;
        int dx = split && !horizontal ? graph.Width + 4 : 0;
        int dy = horizontal ? graph.Height + 4 : 0;
        int width = split ? Math.Max(graph.Width, dx + lower.Width) : graph.Width;
        int height = split ? Math.Max(graph.Height, dy + lower.Height) : graph.Height;
        SourceSignal[] lines = compare ? traces : graph is ComparePlot preview ? preview.Lines : [];
        if (graph is ComparePlot && lines.Length == 0)
            throw new InvalidOperationException("比較する信号を選択してください。");
        if (compare) caption = $"① 実線    ② 破線    ② 補正 {Offset:+0.###;-0.###;0} {upper.Unit}    ｜    カーソル {pointer:G8} {upper.Unit}";
        int rowHeight = Font.Height + 8;
        int columns = Math.Max(1, width / 350);
        int footer = rowHeight * ((lines.Length + columns - 1) / columns + (caption == null ? 0 : 1));
        if (width < 180 || height < 70 || height + footer > 32000 || (long)width * (height + footer) > 40000000)
            throw new InvalidOperationException("画像サイズを調整してください。ウィンドウの大きさや表示信号数を変更できます。");
        var image = new Bitmap(width, height + footer, PixelFormat.Format24bppRgb);
        try
        {
            using (var g = Graphics.FromImage(image)) g.Clear(Color.White);
            graph.DrawToBitmap(image, new Rectangle(Point.Empty, graph.Size));
            if (split) lower.DrawToBitmap(image, new Rectangle(new Point(dx, dy), lower.Size));
            using var canvas = Graphics.FromImage(image);
            using var format = new StringFormat(StringFormatFlags.NoWrap)
            {
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter
            };
            if (caption != null)
            {
                canvas.DrawString(caption, Font, Brushes.DarkSlateGray, new RectangleF(8, height, width - 16, rowHeight), format);
                height += rowHeight;
            }
            int cellWidth = width / columns;
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                int x = i % columns * cellWidth + 10, y = height + i / columns * rowHeight;
                using var pen = new Pen(line.Ink, 2);
                if (line.Side == 1) pen.DashStyle = System.Drawing.Drawing2D.DashStyle.Dash;
                canvas.DrawLine(pen, x, y + rowHeight / 2, x + 24, y + rowHeight / 2);
                var label = (compare ? line.Side == 0 ? "① " : "② " : "") + line.Signal.Name;
                using var brush = new SolidBrush(line.Ink);
                canvas.DrawString(label, Font, brush, new RectangleF(x + 28, y, cellWidth - 42, rowHeight), format);
            }
            return image;
        }
        catch { image.Dispose(); throw; }
    }

    void OutputGraph(bool save, Control? preview = null, string? caption = null)
    {
        var graph = preview ?? ActiveGraph();
        if (graph == null) return;
        var owner = graph.FindForm() ?? this;
        try
        {
            using var image = GraphImage(graph, caption);
            if (!save)
            {
                Clipboard.SetImage(image);
                var tip = new ToolTip();
                var timer = new System.Windows.Forms.Timer { Interval = 1600 };
                timer.Tick += (_, _) => { timer.Dispose(); tip.Dispose(); };
                timer.Start();
                tip.Show("グラフを画像としてコピーしました", owner, 18, 50, 1400);
                return;
            }
            string title = preview == null ? tabs.SelectedTab!.Text.Trim() : "一覧比較";
            using var dialog = new SaveFileDialog
            {
                Filter = "PNG 画像 (*.png)|*.png", DefaultExt = "png",
                FileName = $"{title}_{DateTime.Now:yyyyMMdd_HHmmss}.png"
            };
            if (dialog.ShowDialog(owner) != DialogResult.OK) return;
            if (!Path.GetExtension(dialog.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("拡張子は .png を指定してください。");
            image.Save(dialog.FileName, ImageFormat.Png);
        }
        catch (Exception ex) { MessageBox.Show(owner, ex.Message, "グラフ画像", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
