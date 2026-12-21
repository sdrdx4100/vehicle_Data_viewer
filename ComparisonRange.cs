namespace VehicleViewer;

partial class Viewer
{
    void CompareFull()
    {
        if (firstLog.Log is not { } a || secondLog.Log is not { } b) return;
        startX = Math.Min(a.X[0], b.X[0] + Offset);
        endX = Math.Max(a.X[^1], b.X[^1] + Offset);
        if (endX <= startX) endX = startX + 1;
        pointer = Math.Clamp(pointer, startX, endX);
        RefreshComparison();
    }
    void CompareZoom(double from, double to)
    {
        if (firstLog.Log is not { } a || secondLog.Log is not { } b) return;
        from = Math.Max(from, Math.Min(a.X[0], b.X[0] + Offset));
        to = Math.Min(to, Math.Max(a.X[^1], b.X[^1] + Offset));
        if (to - from < 1e-9) return;
        startX = from; endX = to;
        pointer = Math.Clamp(pointer, from, to);
        RefreshComparison();
    }
    void Align()
    {
        if (markOne is not double a || markTwo is not double b)
        {
            MessageBox.Show(this, "分割表示で、ログ①と②の同期したい位置をそれぞれ Shift + クリックしてください。"); return;
        }
        double d = a - b;
        if (d < (double)delay.Minimum || d > (double)delay.Maximum) { MessageBox.Show(this, "補正量が範囲外です。"); return; }
        delay.Value = Math.Round((decimal)d, delay.DecimalPlaces);
        if (a < startX || a > endX) CompareFull();
        Position(a);
    }
    void ResetAlignment()
    {
        markOne = markTwo = null;
        delay.Value = 0;
        CompareFull();
    }
    void RefreshComparison()
    {
        if (settingUp || firstLog.Log is not { } a || secondLog.Log is not { } b) return;
        UpdateCompareTitles?.Invoke();
        var series1 = firstLog.Selected.Select((id, n) => new SourceSignal(a, id, 0, colors[0][n % colors[0].Length], 0)).ToArray();
        var series2 = secondLog.Selected.Select((id, n) => new SourceSignal(b, id, 1, colors[1][n % colors[1].Length], Offset)).ToArray();
        traces = [.. series1, .. series2];
        upper.Lines = Overlay ? traces : series1;
        lower.Lines = series2;
        upper.Marker = markOne; lower.Marker = markTwo + Offset;
        foreach (var g in new[] { upper, lower })
        {
            g.Unit = a.Suffix; g.From = startX; g.To = endX;
            if (g != lower || !Overlay) g.Range(sameScale.Checked || Overlay ? traces : g.Lines);
        }
        string Mark(double? t) => t?.ToString("G8") ?? "—";
        alignHelp.Text = Overlay ? "  実線はログ①、破線はログ②    ｜    同期点を指定するには分割表示へ切替    ｜    ドラッグで拡大、右クリックで全範囲" : $"  Shift＋クリックで同期点を指定    ① {Mark(markOne)}    ② {Mark(markTwo)}    ｜    ② 補正 {Offset:+0.###;-0.###;0} {a.Suffix}    ｜    ドラッグで拡大、右クリックで全範囲";
        legend.Rows.Clear();
        foreach (var s in traces)
        {
            int r = legend.Rows.Add($"{s.Side + 1}   {Path.GetFileName(s.Side == 0 ? firstLog.PathName : secondLog.PathName)}", s.Signal.Name, "", "", "");
            legend.Rows[r].DefaultCellStyle.ForeColor = s.Ink;
            legend.Rows[r].DefaultCellStyle.SelectionForeColor = s.Ink;
            legend.Rows[r].Cells[0].ToolTipText = s.Side == 0 ? firstLog.PathName : secondLog.PathName;
        }
        Position(pointer);
    }
    void Position(double time)
    {
        pointer = time;
        upper.CursorX = lower.CursorX = time;
        upper.Invalidate(); lower.Invalidate();
        string Format(double x) => double.IsFinite(x) ? x.ToString("G8") : "—";
        for (int n = 0; n < traces.Length; n++)
        {
            var s = traces[n];
            int i = s.Nearest(time);
            var cells = legend.Rows[n].Cells;
            cells[2].Value = i < 0 ? "—" : Format(s.Log.X[i]);
            cells[3].Value = Format(s.Value(time));
            if (s.Side == 0) continue;
            var matching = traces.Where(t => t.Side == 0 && t.Signal.Name == s.Signal.Name).ToArray();
            SourceSignal? reference = matching.Length == 1 ? matching[0] : null;
            if (reference == null && firstLog.Selected.Count == 1 && traces[0].Side == 0)
            {
                string Unit(string name) => name.Contains('[') ? name[name.LastIndexOf('[')..] : "";
                if (Unit(s.Signal.Name) != "" && Unit(s.Signal.Name) == Unit(traces[0].Signal.Name)) reference = traces[0];
            }
            cells[4].Value = reference == null ? "—" : Format(s.Value(time) - reference.Value(time));
        }
        comparisonInfo.Text = $"  表示範囲  {startX:G8} ～ {endX:G8}    ｜    カーソル  {time:G8} {firstLog.Log!.Suffix}    ｜    各ログの最近傍サンプルを表示（補間なし）";
    }
}
