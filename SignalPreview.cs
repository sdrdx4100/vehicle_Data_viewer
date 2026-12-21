namespace VehicleViewer;

partial class Viewer
{
    void PreviewMatches(Action<Form>? test = null)
    {
        if (plot.Data is not { } log || signals.RowCount == 0) return;
        var ids = signals.Rows.Cast<DataGridViewRow>().Select(r => (int)r.Tag!).ToArray();
        if (ids.Length > 16 && MessageBox.Show(this,
            $"{ids.Length} 信号を共通の縦軸に重ねます。描画に時間がかかる場合があります。続けますか？",
            "一覧を比較", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        using var d = Dialog($"一覧を比較  —  {Path.GetFileName(source)}    {ids.Length} 信号    {find.Text}", 934, 585);
        d.FormBorderStyle = FormBorderStyle.Sizable;
        d.MinimumSize = new(850, 440);
        d.MaximizeBox = true;
        d.Icon = Icon;
        var graph = new ComparePlot { Unit = log.Suffix, CursorX = log.X[plot.CursorRow] };
        var palette = colors[0].Zip(colors[1], (a, b) => new[] { a, b }).SelectMany(x => x).ToArray();
        graph.Lines = ids.Select((id, i) => new SourceSignal(log, id, 0, palette[i % palette.Length], 0)).ToArray();
        var units = graph.Lines.Select(s => SignalProfile.Default(s.Signal.Name).Unit).ToArray();
        var grid = Grid();
        grid.Dock = DockStyle.Bottom;
        grid.Height = Math.Clamp(ids.Length, 3, 7) * 22 + 27;
        foreach (var title in new[] { "信号名（行を選択して基準変更）", "実測時刻", "カーソル値", "差（値 − 基準）", "最小値", "最大値" })
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = title, Width = 112, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        grid.Columns[0].MinimumWidth = 200;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(221, 235, 251);
        for (int i = 0; i < ids.Length; i++)
        {
            var line = graph.Lines[i];
            var row = grid.Rows[grid.Rows.Add(line.Signal.Name)];
            row.DefaultCellStyle.SelectionForeColor = row.DefaultCellStyle.ForeColor = line.Ink;
        }

        var status = new Label { Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 33, WrapContents = false };
        var close = new Button { Text = "閉じる", Width = 75, Height = 25, DialogResult = DialogResult.Cancel };
        var apply = new Button { Text = "範囲と位置を波形に反映", Width = 168, Height = 25, DialogResult = DialogResult.OK };
        d.CancelButton = close;
        string Format(double x) => double.IsFinite(x) ? x.ToString("G8") : "—";
        void Pick(double time)
        {
            int reference = grid.CurrentRow?.Index ?? 0;
            var basis = graph.Lines[reference];
            graph.CursorX = time;
            double baseline = basis.Value(time);
            for (int i = 0; i < ids.Length; i++)
            {
                var cells = grid.Rows[i].Cells;
                var line = graph.Lines[i];
                int k = line.Nearest(time);
                cells[1].Value = k < 0 ? "—" : Format(line.Times[k]);
                cells[2].Value = Format(line.Value(time));
                cells[3].Value = i == reference ? "基準" : units[i].Length > 0 && units[i] == units[reference]
                    ? Format(line.Value(time) - baseline) : "—";
            }
            status.Text = $"  カーソル {time:G8} {log.Suffix}    ｜    基準  {basis.Signal.Name}    ｜    共通縦軸・最近傍の実測値・同じ単位のみ差を表示";
            graph.Invalidate();
        }
        void LargestDifference()
        {
            int reference = grid.CurrentRow?.Index ?? 0;
            var basis = graph.Lines[reference];
            double largest = -1, at = 0;
            int match = -1;
            var (start, stop) = basis.Bounds(graph.From, graph.To);
            for (int i = 0; i < ids.Length; i++)
            {
                if (i == reference || units[i].Length == 0 || units[i] != units[reference]) continue;
                var other = graph.Lines[i];
                var (j, end) = other.Bounds(graph.From, graph.To);
                // Match native samples by shared timeline row, without hold or interpolation.
                for (int k = start; k < stop && j < end; k++)
                {
                    int row = basis.Signal.Row(k);
                    while (j < end && other.Signal.Row(j) < row) j++;
                    if (j == end || other.Signal.Row(j) != row) continue;
                    double difference = Math.Abs(other.Signal.Values[j] - basis.Signal.Values[k]);
                    if (!double.IsFinite(difference) || difference <= largest) continue;
                    largest = difference;
                    at = basis.Times[k];
                    match = i;
                }
            }
            if (match < 0)
            {
                status.Text = "  同じ単位で同時刻に記録された有効な実測値がありません。表示範囲や基準信号を確認してください。";
                return;
            }
            Pick(at);
            if (!grid.Rows[match].Displayed) grid.FirstDisplayedScrollingRowIndex = match;
            status.Text = $"  最大の絶対差  {Format(largest)} {units[reference]}    ｜    {Format(at)} {log.Suffix}    ｜    {basis.Signal.Name} と {graph.Lines[match].Signal.Name}    ｜    同時刻の実測値のみ";
        }
        void Zoom(double from, double to)
        {
            from = Math.Max(from, log.X[0]);
            to = Math.Min(to, log.X[^1]);
            if (to <= from && log.X[^1] > log.X[0]) return;
            graph.From = from;
            graph.To = to > from ? to : from + 1;
            graph.Range(graph.Lines);
            for (int i = 0; i < ids.Length; i++)
            {
                var line = graph.Lines[i];
                var (first, end) = line.Bounds(from, to);
                int min = -1, max = -1;
                var values = line.Signal.Values;
                for (int k = first; k < end; k++)
                {
                    if (!double.IsFinite(values[k])) continue;
                    if (min < 0 || values[k] < values[min]) min = k;
                    if (max < 0 || values[k] > values[max]) max = k;
                }
                void Extreme(int col, int index)
                {
                    var cell = grid.Rows[i].Cells[col];
                    cell.Value = index < 0 ? "—" : Format(values[index]);
                    cell.Tag = index < 0 ? null : line.Times[index];
                }
                Extreme(4, min);
                Extreme(5, max);
            }
            Pick(Math.Clamp(graph.CursorX, from, to));
        }
        graph.Pick = Pick;
        graph.Zoom = Zoom;
        graph.Full = () => Zoom(log.X[0], log.X[^1]);
        grid.CurrentCellChanged += (_, _) => Pick(graph.CursorX);
        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 4 && grid[e.ColumnIndex, e.RowIndex].Tag is double t) Pick(t);
        };
        void Output(bool save) => OutputGraph(save, graph, status.Text.Trim());
        d.KeyPreview = true;
        d.KeyDown += (_, e) =>
        {
            if (e.KeyData is not (CopyGraph or SaveGraph)) return;
            e.SuppressKeyPress = true;
            Output(e.KeyData == SaveGraph);
        };
        actions.Controls.AddRange([ActionButton("全範囲", graph.Full, 70), ActionButton("最大差へ", LargestDifference, 82),
            ActionButton("画像コピー", () => Output(false), 88), ActionButton("PNG 保存", () => Output(true), 82),
            Caption("最小・最大をダブルクリックで移動", 192), apply, close]);
        d.Controls.AddRange([graph, grid, actions, status]);
        if (log.X[plot.LeftIndex] < log.X[plot.RightIndex]) Zoom(log.X[plot.LeftIndex], log.X[plot.RightIndex]);
        else graph.Full();
        if (test != null) d.Shown += (_, _) => test(d);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        tabs.SelectedIndex = 0;
        plot.Remember();
        plot.Navigate(graph.From, graph.To, false);
        plot.CursorRow = Math.Clamp(plot.Nearest(graph.CursorX), plot.LeftIndex, plot.RightIndex);
        plot.Invalidate();
    }
}
