namespace VehicleViewer;

partial class Viewer
{
    static void SelfTest()
    {
        using var v = new Viewer();
        v.Show();
        Application.DoEvents();
        void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
        void Shot(Form f, string name)
        {
            Application.DoEvents();
            using var bmp = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
            bmp.Save(name + ".png");
        }
        using (var dense = new TraceView { Size = new(500, 220) })
        {
            var values = new double[50000];
            values[15001] = 27; values[15002] = -13; values[20101] = double.NaN;
            var signal = new Signal("peak", values);
            dense.Data = new Log(["peak"], [], Enumerable.Range(0, values.Length).Select(i => (double)i).ToArray(), "t", [signal]);
            dense.ZoomTo(0, values.Length - 1);
            var envelope = dense.Samples(signal);
            Check(envelope.Indices.Contains(15001) && envelope.Indices.Contains(15002) && envelope.Indices.Contains(-1)
                && envelope.Count == 49999 && envelope.Sum == 14 && envelope.Indices.Length < 2000, "dense peaks");
        }
        void Graph(string name, Control? graph = null, string? caption = null)
        {
            Application.DoEvents();
            using var bitmap = v.GraphImage(graph ?? v.ActiveGraph()!, caption);
            string path = name + ".png";
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            using var png = Image.FromFile(path);
            Check(png.Size == bitmap.Size && bitmap.Width >= 180, "PNG " + name);
        }
        Check(!v.advanced.Checked && !v.export.Visible && v.copyGraph.Enabled, "viewer defaults");
        v.advanced.Checked = true;
        Check(v.export.Visible, "optional CSV");
        v.advanced.Checked = false;
        v.tabs.SelectedIndex = 1;
        Check(!v.copyGraph.Enabled && !v.saveGraph.Enabled, "no table image");
        v.tabs.SelectedIndex = 0;
        Shot(v, "preview");
        var trace = v.plot;
        trace.ScaleTime(.5);
        Check(trace.LeftIndex == 450 && trace.RightIndex == 1350, "center zoom");
        trace.ShiftTime(.5);
        Check(trace.LeftIndex == 900 && trace.RightIndex == 1800, "pan");
        trace.Seek(10);
        Check(trace.CursorRow == 100 && trace.LeftIndex == 0 && trace.RightIndex == 900, "seek");
        trace.Previous();
        Check(trace.LeftIndex == 900 && trace.RightIndex == 1800, "previous");
        trace.ResetRange();
        trace.CursorRow = 0;
        v.laneHeight = 310;
        v.RefreshSignals();
        Application.DoEvents();
        Check(((Panel)trace.Parent!).VerticalScroll.Visible, "lane scroll");
        using (var all = v.GraphImage(trace)) Check(all.Height == trace.Height && all.Height > trace.Parent!.Height, "scrollable graph");
        v.laneHeight = 86;
        v.RefreshSignals();
        Application.DoEvents();
        Check(!((Panel)trace.Parent!).VerticalScroll.Visible, "fit lanes");
        v.tabs.SelectedIndex = 5;
        Shot(v, "scatter");
        Graph("graph-scatter");
        Check(v.scatter.Correlation is double corr && Math.Abs(corr - 0.8158196206003916) < .0000001, "correlation");
        v.ySignal.SelectedIndex = 0;
        v.scatter.Refresh();
        Check(v.scatter.Correlation == 1, "identity");
        v.ySignal.SelectedIndex = 1;
        v.tabs.SelectedIndex = 6;
        Shot(v, "histogram");
        Graph("graph-histogram");
        Check(v.histogram.Counts.Sum() == 1801, "distribution");
        v.tabs.SelectedIndex = 0;
        var log = v.plot.Data!;
        Check(log.Signals.Count == 10 && log.X[^1] == 180, "demo");
        Check(v.route.Lat == 6 && v.route.Lon == 7 && v.route.Alt == 8, "mapping");
        v.tabs.SelectedIndex = 2;
        Shot(v, "route");
        Graph("graph-route");
        v.tabs.SelectedIndex = 0;
        v.Search(d =>
        {
            var panel = d.Controls[0];
            ((Button)panel.Controls[1]).PerformClick();
            var rows = panel.Controls[2];
            ((ComboBox)rows.Controls[0].Controls[0]).SelectedIndex = 9;
            rows.Controls[0].Controls[2].Text = "1";
            rows.Controls[1].Controls[2].Text = "30";
            Shot(d, "search");
            panel.Controls.OfType<Button>().Single(b => b.Text == "検索する").PerformClick();
        });

        Check(v.hits.Count == 2 && v.query?.Rules.Count == 2, "dialog");
        v.query = new([new(9, "=", 1), new(0, ">=", 30)], true, 5, 3, 2);
        v.ShowHits();
        Check(v.hits.Count == 2 && v.hits[0] == new Window(160, 200, 110, 230), "windows");
        v.results.SelectedIndex = 1;
        Check(v.plot.CursorRow == 1000 && v.plot.LeftIndex == 950 && v.plot.RightIndex == 1090, "selection");
        v.Pin();
        v.plot.CursorRow = 1060;
        v.plot.Invalidate();
        Shot(v, "event");
        Graph("graph-event");
        Check(v.plot.Measurement == new Window(1000, 1060, 1000, 1060), "measurement");
        v.ZoomMeasurement();
        v.tabs.SelectedIndex = 6;
        v.histogram.Refresh();
        Check(v.histogram.Counts.Sum() == 61, "zoom distribution");
        v.frequencySignal.SelectedIndex = 9;
        v.histogram.Refresh();
        Check(v.histogram.Counts.SequenceEqual([61]), "constant signal");
        v.tabs.SelectedIndex = 5;
        v.ySignal.SelectedIndex = 9;
        v.scatter.Refresh();
        Check(v.scatter.Correlation == null, "undefined correlation");
        v.Jump();
        v.MoveCursor(1);
        Check(v.plot.CursorRow == 1001, "next sample");
        v.MoveCursor(-1);
        Check(v.plot.CursorRow == 1000, "previous sample");
        v.tabs.SelectedIndex = 1;
        Check(v.table.CurrentCell?.RowIndex == 1000, "link");
        v.table.CurrentCell = v.table[0, 1010];
        v.tabs.SelectedIndex = 2;
        Check(v.plot.CursorRow == 1010 && v.plot.LeftIndex == 950, "cursor");
        var file = Path.GetTempFileName();
        try
        {
            v.tabs.SelectedTab = v.summary;
            Check(v.stats.Rows.Count == 10 && (double)v.stats.Rows[0].Cells[6].Value! == 141, "statistics");
            Shot(v, "statistics");
            v.bins.Value = 33;
            var spec = v.Snapshot();
            spec.Save(file);
            var saved = LayoutSpec.Read(file);
            var reversed = Log.Create(Enumerable.Reverse(log.Headers).ToArray(), log.Rows.Select(r => Enumerable.Reverse(r).ToArray()).ToList());
            v.ApplySpec(saved, reversed, v.demo);
            Check(v.hits.Count == 2 && v.route.Alt == 1 && v.plot.Steps.Contains(0), "column mapping");
            Check(v.ySignal.SelectedIndex == 0 && v.frequencySignal.SelectedIndex == 0 && v.bins.Value == 33, "chart settings");
            v.ApplySpec(saved, log, v.demo);
            Query.Export(file, log, v.hits[0]);
            var csv = Log.Read(file);
            Check(csv.Rows.Count == 121 && csv.Rows[0].SequenceEqual(log.Rows[110]) && csv.Rows[^1].SequenceEqual(log.Rows[230]), "export");
            File.WriteAllText(file, "Time [ms]\tA\tB\n1000\t1\t0\n1100\t\t1\n1500\t0\t0\n1900\t1\t0");
            v.tabs.SelectedTab = v.batchPage;
            var task = v.RunBatch(saved, [v.demo, file]);
            while (!task.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); }
            task.GetAwaiter().GetResult();
            Check(v.report.Rows.Count == 3 && ((BatchLine)v.report.Rows[2].Tag!).Index == -1, "batch mismatch");
            v.report.CurrentCell = v.report[0, 1];
            v.OpenResult();
            Check(v.plot.CursorRow == 1000 && v.tabs.SelectedIndex == 0, "batch navigation");
            var irregular = Log.Read(file);
            var q = new Query([new(0, "!=", 0), new(1, ">", 0)], false, 1, 0.2, 0);
            Check(q.Search(irregular).SequenceEqual([new Window(0, 1, 0, 1), new Window(3, 3, 0, 3)]), "or");
            Check((q with { Duration = .1 }).Search(irregular).Count == 1, "duration");
            Check((q with { All = true }).Search(irregular).Count == 0, "missing");
            Check(Log.Create(irregular.Headers, irregular.Rows, -1).Suffix == "行", "fallback");
            v.Install(Log.Read(v.demo64), v.demo64);
            Check(v.signals.RowCount == 64, "64 signals");
            v.PinChannel(0);
            v.find.Text = "セル 電圧";
            Check(v.signals.RowCount == 12, "multiple search terms");
            v.Bulk(true);
            Check(v.selected.Count == 15, "bulk add");
            v.Bulk(false);
            Check(v.selected.SequenceEqual([0, 1, 2]), "filtered clear");
            v.find.Clear();
            v.Bulk(true);
            v.StoreSet("全信号・車速固定");
            v.plot.ZoomTo(950, 1090);
            v.plot.CursorRow = 1020;
            v.TurnPage(3);
            Check(v.plot.Channels.SequenceEqual([0, 10, 11, 12]) && v.plot.LeftIndex == 950 && v.plot.CursorRow == 1020, "page and pin");
            v.FilterSignals(11);
            Shot(v, "signals64");
            v.TurnPage(17);
            Check(v.plot.Channels.SequenceEqual([0, 61, 62, 63]) && !v.nextPage.Enabled, "last page");
            v.pageSize.SelectedIndex = 1;
            v.Snapshot().Save(file);
            v.ApplySpec(LayoutSpec.Read(file), v.plot.Data!, v.demo64);
            Check(v.pinned == 0 && v.selected.Count == 64 && v.pageSize.SelectedIndex == 1, "signal settings");
            v.Bulk(false);
            v.UseSet(v.sets.Single());
            Check(v.selected.Count == 64 && v.signals.RowCount == 64, "group restore");
            v.ToggleSignal(11);
            Check(v.selected.Count == 63 && v.signals.RowCount == 63, "checked filter");
            v.FilterSignals(3); v.Reorder(-1);
            Check(v.selected[2] == 3, "wave order");
            v.OpenLog(v.demo64);
            Check(v.signals.RowCount == 64 && v.plot.Channels.SequenceEqual([0, 10, 11, 12, 13]) && v.plot.CursorRow == 1020, "demo64 launch");
            Check(!((Panel)trace.Parent!).VerticalScroll.Visible, "fit five traces");
            Shot(v, "wheel-speed");
            v.find.Text = "車輪速　-fR | rpm";
            Check(v.signals.RowCount == 4, "OR, exclusion and full-width space");
            v.find.Text = "車*速 f";
            Check(v.signals.RowCount == 2, "wildcard");
            v.find.Text = "車輪速";
            var before = v.selected.ToArray();
            Shot(v, "signal-search");
            v.PreviewMatches(d =>
            {
                var graph = d.Controls.OfType<ComparePlot>().Single();
                var grid = d.Controls.OfType<DataGridView>().Single();
                Check(graph.Lines.Length == 4 && graph.From == 95 && graph.To == 109 && graph.CursorX == 102, "preview context");
                Check(grid[3, 0].Value?.ToString() == "基準" && grid[3, 1].Value?.ToString() != "—", "preview delta");
                Shot(d, "signal-preview");
                Graph("graph-preview", graph, d.Controls.OfType<Label>().Single().Text);
                d.Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().Single(b => b.Text == "最大差へ").PerformClick();
                double peak = Enumerable.Range(950,141).Max(k => graph.Lines.Skip(1).Max(l => Math.Abs(l.Signal.Values[k] - graph.Lines[0].Signal.Values[k])));
                Check(peak > 11 && graph.Lines.Skip(1).Max(l => Math.Abs(l.Value(graph.CursorX) - graph.Lines[0].Value(graph.CursorX))) == peak, "peak difference");
                grid.CurrentCell = grid[0, 1];
                Check(grid[3, 1].Value?.ToString() == "基準", "change reference");
                graph.Zoom!(100,104);
                graph.Pick!(103);
                d.DialogResult = DialogResult.OK;
            });
            Check(v.plot.LeftIndex == 1000 && v.plot.RightIndex == 1040 && v.plot.CursorRow == 1030 && v.selected.SequenceEqual(before), "preview apply");
            v.plot.Previous();
            v.find.Clear();
            v.OverlayPage();
            Check(v.Overlay && v.traces.Length == 5 && v.startX == 95 && v.endX == 109, "overlay page");
            v.tabs.SelectedTab = v.comparison;
            v.secondLog.Choose([11]);
            v.arrangement.SelectedIndex = 2;
            Check(v.traces.Length == 2 && Math.Abs(v.traces[1].Value(102) - 43.73) < 1e-6, "signal compare");
            Shot(v, "overlay");
            Graph("graph-overlay");
            v.arrangement.SelectedIndex = 0;
            v.OpenFiles([v.demo64, v.demo]);
            Check(v.firstLog.Log != v.secondLog.Log && v.traces.Length == 2, "two files");
            v.firstLog.Choose([11]); v.secondLog.Choose([0]);
            v.CompareZoom(95, 109); v.Position(102);
            Shot(v, "comparison");
            Graph("graph-comparison");
            v.upper.Mark!(100); v.lower.Mark!(102); v.Align();
            Check(v.Offset == -2 && v.traces[1].Nearest(100) == 1020 && v.traces[1].Nearest(179) == -1, "alignment");
            v.arrangement.SelectedIndex = 1;
            Graph("graph-side");
            Check(!v.panes.Panel2Collapsed && v.panes.Orientation == Orientation.Vertical, "vertical panes");
            v.tabs.SelectedIndex = 0;
            v.find.Text = "車輪速";
            v.PreviewMatches(d => d.DialogResult = DialogResult.Cancel);
            Check(v.firstLog.Log != v.secondLog.Log && v.Offset == -2 && v.firstLog.Selected.SequenceEqual([11]), "preview preserves two logs");
            v.tabs.SelectedTab = v.comparison;
            v.ResetAlignment();
            Check(v.Offset == 0 && v.endX == 180, "compare reset");
            v.CompareDemo();
            Check(v.legend.Rows[1].Cells[4].Value?.ToString() == "11.93", "compare demo difference");
            var slower = Log.Create(["Time", "Speed"], [["0", "1"], ["0.5", "2"], ["1.2", "3"]]);
            v.Install(slower, "sensor.csv");
            v.FilterSignals(0);
            v.plot.CursorRow = 1;
            v.EditSignal(d =>
            {
                d.Controls["label"]!.Text = "車速";
                d.Controls["unit"]!.Text = "km/h";
                d.Controls["scale"]!.Text = "3.6";
                d.Controls["invalid"]!.Text = "3";
                Shot(d, "signal-settings");
                ((Button)d.AcceptButton!).PerformClick();
            });
            var speed = v.plot.Data!.Signals[0];
            Check(speed.Name == "車速 [km/h]" && speed.Column == "Speed" && speed.Values[1] == 7.2 && double.IsNaN(speed.Values[2]), "conversion");
            Check(v.plot.Data.Rows[1][1] == "2" && slower.Signals[0].Values[2] == 3, "raw data intact");
            v.query = new([new(0, ">", 5)], true, 0, 0, 0);
            v.ShowHits();
            Check(v.hits.Count == 1 && v.hits[0].Start == 1 && v.hits[0].End == 1, "converted query");
            v.Snapshot().Save(file);
            var settings = LayoutSpec.Read(file);
            var reordered = Log.Create(["Speed", "Time"], [["1", "0"], ["2", "0.5"], ["3", "1.2"]]);
            var bound = settings.Bind(reordered);
            Check(bound.Query!.Search(bound.Log).SequenceEqual(v.hits), "profile reuse");
            var again = bound.Log.WithProfiles([settings.Profiles.Single() with { Scale = 2, Offset = 4 }]);
            Check(again.Signals[0].Values[1] == 8 && again.WithProfiles([]).Signals[0].Values[1] == 2, "reapply and reset");
            var empty = Log.Create(["Time", "Speed"], [["0", "3"], ["1", "3"]]);
            v.ApplySpec(settings, empty, "empty.csv");
            Check(v.hits.Count == 0, "invalid only");
            v.plot.Refresh();
            Application.DoEvents();
            var example = new SourceSignal(slower, 0, 1, Color.Red, .1);
            Check(example.Nearest(.51) == 1 && example.Nearest(0) == -1 && example.Bounds(.2, 1.3) == (1, 3), "uneven samples");
        }
        finally { File.Delete(file); }
        MdfTests(v,Check,Shot);
        ImportTests(v, Check);
    }
}
