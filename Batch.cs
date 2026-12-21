using System.Text;

namespace VehicleViewer;

record BatchLine(string Path, int Index, string Start, string End, string Length, string Unit, string Status)
{
    public string[] Fields => [System.IO.Path.GetFileName(Path), Index > 0 ? Index.ToString() : "", Start, End, Length, Unit, Status];
    public static List<BatchLine> Analyze(LayoutSpec spec, string path)
    {
        try
        {
            var (log, q) = spec.Bind(spec.ReadForBatch(path));
            var found = q!.Search(log);
            if (found.Count == 0) return [new(path, 0, "", "", "", log.Suffix, "該当なし")];
            return found.Select((w, i) => new BatchLine(path, i + 1, log.X[w.Start].ToString("0.######"),
                log.X[w.End].ToString("0.######"), (log.X[w.End] - log.X[w.Start]).ToString("0.######"), log.Suffix, "検出")).ToList();
        }
        catch (Exception ex) { return [new(path, -1, "", "", "", "", "エラー   " + ex.Message)]; }
    }
}

partial class Viewer
{
    readonly TabPage batchPage = new("  一括解析  ") { BackColor = Face };
    readonly DataGridView report = Grid();
    readonly Label progress = new() { Dock = DockStyle.Top, Height = 24, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly Button cancel = new() { Text = "中断", Enabled = false, Width = 78, Height = 24 };
    LayoutSpec? batchSpec;
    CancellationTokenSource? running;
    static DataGridView Grid() => new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        RowHeadersVisible = false,
        MultiSelect = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        BorderStyle = BorderStyle.FixedSingle,
        BackgroundColor = Color.White,
        EnableHeadersVisualStyles = false,
        ColumnHeadersDefaultCellStyle = new() { BackColor = Face, ForeColor = Color.Black },
        AlternatingRowsDefaultCellStyle = new() { BackColor = Color.White },
        GridColor = Color.Silver,
        ColumnHeadersHeight = 21,
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Raised,
        RowTemplate = { Height = 22 }
    };
    readonly Button reportCsv = new() { Text = "一覧を保存", Width = 120, Height = 24 };
    void SetupReport()
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 31 };
        reportCsv.Click += (_, _) => SaveReport();
        panel.Controls.AddRange([ActionButton("ログを複数選択", StartBatch, 145), cancel, ActionButton("波形を開く", OpenResult), reportCsv]);
        cancel.Click += (_, _) => running?.Cancel();
        FormClosing += (_, _) => running?.Cancel();
        foreach (var name in new[] { "ファイル", "No.", "開始", "終了", "継続", "単位", "判定・詳細" })
            report.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = name, Width = name == "ファイル" ? 210 : name == "判定・詳細" ? 340 : name == "No." ? 55 : 90 });
        report.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenResult(); };
        progress.Text = "  未実行";
        batchPage.Controls.Add(report);
        batchPage.Controls.Add(progress);
        batchPage.Controls.Add(panel);
        tabs.TabPages.Add(batchPage);
    }

    async void StartBatch()
    {
        tabs.SelectedTab = batchPage;
        if (running != null) return;
        if (query == null) { MessageBox.Show(this, "先に「条件検索」で検索条件を設定してください。"); return; }
        using var d = new OpenFileDialog { Multiselect = true, Filter = Log.FileFilter };
        if (d.ShowDialog() != DialogResult.OK) return;
        await RunBatch(Snapshot(), d.FileNames);
    }

    async Task RunBatch(LayoutSpec spec, string[] files)
    {
        using var stop = new CancellationTokenSource();
        running = stop;
        cancel.Enabled = true;
        batchSpec = spec;
        report.Rows.Clear();
        int n = 0, events = 0, errors = 0;
        try
        {
            foreach (var path in files)
            {
                if (stop.IsCancellationRequested) break;
                progress.Text = $"  解析中   {n + 1} / {files.Length}     {Path.GetFileName(path)}";
                var lines = await Task.Run(() => BatchLine.Analyze(spec, path));
                if (IsDisposed) return;
                foreach (var line in lines)
                {
                    var row = report.Rows[report.Rows.Add(line.Fields)];
                    row.Tag = line;
                    row.Cells[0].ToolTipText = path;
                    if (line.Index < 0) { errors++; row.DefaultCellStyle.ForeColor = Color.Firebrick; }
                    if (line.Index > 0) events++;
                }
                n++;
            }
            progress.Text = $"  {(stop.IsCancellationRequested ? "中断" : "完了")}    {n} / {files.Length} ファイル    検出 {events} 件    エラー {errors} 件     ｜    {spec.Description}";
        }
        finally { running = null; if (!IsDisposed) cancel.Enabled = false; }
    }
    void OpenResult()
    {
        if (batchSpec == null || report.CurrentRow?.Tag is not BatchLine line || line.Index < 0) return;
        try
        {
            var input = batchSpec.ReadForBatch(line.Path);
            var (log, q) = batchSpec.Bind(input);
            if (line.Index > 0)
            {
                var w = q!.Search(log).ElementAtOrDefault(line.Index - 1);
                if (w == null || log.X[w.Start].ToString("0.######") != line.Start || log.X[w.End].ToString("0.######") != line.End)
                    throw new InvalidDataException("ログが変更されました。再度解析してください。");
            }
            ApplySpec(batchSpec, log, line.Path);
            if (line.Index > 0) results.SelectedIndex = line.Index - 1;
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "解析結果"); }
    }
    void SaveReport()
    {
        if (batchSpec == null || running != null || report.Rows.Count == 0) return;
        using var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "一括解析結果.csv" };
        if (d.ShowDialog() != DialogResult.OK) return;
        var lines = report.Rows.Cast<DataGridViewRow>().Select(r => (BatchLine)r.Tag!).ToArray();
        if (lines.Any(l => string.Equals(l.Path, d.FileName, StringComparison.OrdinalIgnoreCase)) || string.Equals(source, d.FileName, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show("入力ログと異なる名前で保存してください。"); return;
        }
        try
        {
            using var writer = new StreamWriter(d.FileName, false, new UTF8Encoding(true));
            writer.WriteLine("ファイル,No.,開始,終了,継続,単位,判定・詳細,条件,開始前,終了後,最短継続,パス");
            foreach (var l in lines)
            {
                string[] fields = [.. l.Fields, batchSpec.Description, batchSpec.Before.ToString(), batchSpec.After.ToString(), batchSpec.Duration.ToString(), l.Path];
                writer.WriteLine(string.Join(",", fields.Select(s => "\"" + s.Replace("\"", "\"\"") + "\"")));
            }
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }
}
