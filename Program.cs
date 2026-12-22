namespace VehicleViewer;

partial class Viewer : Form
{
    readonly TraceView plot = new() { Dock = DockStyle.Fill };
    readonly Label info = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly DataGridView table = Grid();
    static readonly Color Face = Color.FromArgb(235, 241, 248);
    readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    readonly TabPage chart = new("  波形モニター  ") { BackColor = Color.White };
    readonly string demo64 = Log.Demo64;
    readonly string demo = Log.Demo;
    bool loading;

    public Viewer()
    {
        Text = "Vehicle Data Viewer";
        try
        {
            using var stream = typeof(Viewer).Assembly.GetManifestResourceStream("VehicleViewer.ico");
            if (stream != null) Icon = new Icon(stream, 32, 32);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or System.ComponentModel.Win32Exception
            or System.Runtime.InteropServices.ExternalException or NotSupportedException)
        {
            // Keep the default window icon if Windows cannot decode this resource.
        }
        Font = new Font("Meiryo UI", 9);
        ForeColor = Color.FromArgb(32, 54, 80);
        BackColor = Face;
        Size = new(1300, 850);
        MinimumSize = new(1040, 680);
        StartPosition = FormStartPosition.CenterScreen;
        table.VirtualMode = true;
        table.MultiSelect = false;
        var bar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, Font = Font, Padding = new(5, 3, 4, 3), RenderMode = ToolStripRenderMode.System, BackColor = Color.FromArgb(216, 230, 245) };
        void Command(string title, Action execute, string tip)
        {
            var b = new ToolStripButton(title) { ToolTipText = tip, Padding = new(5, 3, 5, 3) };
            b.Click += (_, _) => execute();
            bar.Items.Add(b);
        }
        void Separator() => bar.Items.Add(new ToolStripSeparator());
        Command("開く...", Choose, "計測ログを開く  Ctrl+O");
        Command("設定読込", () => ConfigFile(false), "Ctrl+L");
        Command("設定保存", () => ConfigFile(true), "Ctrl+S");
        copyGraph.Click += (_, _) => OutputGraph(false);
        saveGraph.Click += (_, _) => OutputGraph(true);
        bar.Items.Add(copyGraph);
        bar.Items.Add(saveGraph);
        Command("列設定", Configure, "時刻・緯度・経度・標高");
        Separator();
        Command("波形比較", () => tabs.SelectedTab = comparison, "Ctrl+8");
        Command("一括解析...", StartBatch, "Ctrl+B");
        Separator();
        Command("◀ 前点", () => MoveCursor(-1), "F7");
        Command("次点 ▶", () => MoveCursor(1), "F8");
        Command("A 設定", Pin, "基準点を固定  F6");
        Command("A 解除", () => plot.SetReference(null), "Shift+F6");
        Command("A–B 拡大", ZoomMeasurement, "F9");

        var body = new Panel { Dock = DockStyle.Fill, Padding = new(3, 0, 3, 2) };
        Controls.Add(body);
        Controls.Add(bar);
        var sidebar = new Panel { Dock = DockStyle.Fill, Padding = new(1) };
        BuildSignalPanel(sidebar);
        var split = new SplitContainer { Dock = DockStyle.Fill, Size = new(1250, 640), SplitterDistance = 302, FixedPanel = FixedPanel.Panel1, Panel1MinSize = 286, Panel2MinSize = 480, SplitterWidth = 4 };
        sidebar.Dock = DockStyle.Fill;
        split.Panel1.Controls.Add(sidebar);
        split.Panel2.Controls.Add(tabs);
        body.Controls.Add(split);

        var searchBar = SearchBar();
        body.Controls.Add(searchBar);
        var status = new Panel { Dock = DockStyle.Bottom, Height = 23, Padding = new(0, 2, 0, 0) };
        var pos = new Label { Dock = DockStyle.Right, Width = 225, BorderStyle = BorderStyle.FixedSingle, TextAlign = ContentAlignment.MiddleLeft };
        var range = new Label { Dock = DockStyle.Right, Width = 240, BorderStyle = BorderStyle.FixedSingle, TextAlign = ContentAlignment.MiddleLeft };
        status.Controls.Add(info);
        status.Controls.Add(pos);
        status.Controls.Add(range);
        body.Controls.Add(status);
        void Sync()
        {
            if (plot.Data is not { } data) return;
            pos.Text = $" REC  {plot.CursorRow + 1:N0}    X = {data.X[plot.CursorRow]:G10} {data.Suffix}";
            range.Text = $" RANGE  {data.X[plot.LeftIndex]:G8} - {data.X[plot.RightIndex]:G8} {data.Suffix}";
        }
        plot.Invalidated += (_, _) => Sync();
        tabs.SelectedIndexChanged += (_, _) => Sync();
        tabs.TabPages.Add(chart);
        BuildScope();
        var raw = new TabPage("  データ表  ");
        raw.Controls.Add(table);
        tabs.TabPages.Add(raw);

        table.CellValueNeeded += (_, e) => { if (plot.Data is { } log) e.Value = log.Cell(e.RowIndex, e.ColumnIndex); };
        var gps = new TabPage("  GPS・標高  ");
        route.Plot = plot;
        gps.Controls.Add(route);
        tabs.TabPages.Add(gps);
        ToolsPanel(sidebar);
        SetupCharts();
        SetupComparison(split, searchBar, status);
        MainMenuStrip = Commands();
        Controls.Add(MainMenuStrip);
        tabs.Deselecting += (_, e) =>
        {
            if (!loading && e.TabPage == raw && table.CurrentCell is { } c)
            {
                if (c.RowIndex < plot.LeftIndex || c.RowIndex > plot.RightIndex) plot.ResetRange();
                plot.CursorRow = c.RowIndex;
                plot.Invalidate();
            }
        };
        tabs.SelectedIndexChanged += (_, _) =>
        {
            if (tabs.SelectedTab == raw && plot.Data != null) table.CurrentCell = table[0, plot.CursorRow];
            route.Invalidate();
            if (tabs.SelectedTab == summary) Statistics();
        };
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F7 || e.KeyCode == Keys.F8)
            {
                MoveCursor(e.KeyCode == Keys.F7 ? -1 : 1);
                e.SuppressKeyPress = true;
            }
        };
        AllowDrop = true;
        DragEnter += (_, e) => { if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy; };
        DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) OpenFiles(files); };
        Shown += (_, _) =>
        {
            var args = Environment.GetCommandLineArgs().Skip(1).Where(s => s != "--self-test").ToArray();
            if (args is ["--compare-demo"]) CompareDemo();
            else if (args.Length == 0) OpenLog(demo);
            else OpenFiles(args);
        };
    }

    void MoveCursor(int delta)
    {
        if (plot.Data == null) return;
        if (tabs.SelectedTab == comparison && firstLog.Log is { } log)
        {
            int k = plot.Nearest(pointer);
            Position(log.X[Math.Clamp(k + delta, 0, log.X.Length - 1)]);
            return;
        }
        tabs.SelectedIndex = 0;
        plot.CursorRow = Math.Clamp(plot.CursorRow + delta, plot.LeftIndex, plot.RightIndex);
        plot.Invalidate();
    }

    void Choose()
    {
        using var dialog = new OpenFileDialog { Multiselect = true, Title = "計測ログを開く（2ファイル選択で比較）", Filter = Log.FileFilter };
        if (dialog.ShowDialog() == DialogResult.OK) OpenFiles(dialog.FileNames);
    }

    void OpenFiles(string[] paths)
    {
        if (paths.Length == 1) { OpenLog(paths[0]); return; }
        if (paths.Length != 2) { MessageBox.Show(this, "比較は2ファイルを指定してください。"); return; }
        try
        {
            var a = ReadInteractive(paths[0]); var b = ReadInteractive(paths[1]);
            if (a.Suffix != b.Suffix) throw new InvalidDataException("横軸が秒と行番号に分かれています。時刻列を確認してください。");
            Install(a, paths[0]);
            tabs.SelectedTab = comparison;
            SetSecond(b, paths[1]);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "波形比較"); }
    }

    void RefreshSignals()
    {
        PageChannels();
        plot.MinimumSize = new(0, plot.Channels.Length * laneHeight + 45);
        plot.Height = Math.Max(plot.MinimumSize.Height, plot.Parent!.ClientSize.Height);
        plot.Invalidate();
    }

    void OpenLog(string path)
    {
        loading = true;
        try
        {
            Install(ReadInteractive(path), path);
            if (string.Equals(path, demo64, StringComparison.OrdinalIgnoreCase)) ShowDemo64();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            string? pathToError = SaveError("ログの読み込み", ex);
            string note = pathToError == null ? "" : $"\n\nエラーログ\n{pathToError}";
            MessageBox.Show(this, ex.Message + note, "読み込みエラー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { loading = false; }
    }

    void Install(Log log, string path)
    {
        loading = true;
        try
        {
            Text = $"Vehicle Data Viewer - [{Path.GetFileName(path)}]";
            if (log.Sheet != null) Text += $"  /  {log.Sheet}";
            find.Clear(); find.BackColor = Color.White;
            source = path;
            query = null;
            tabs.SelectedIndex = 0;
            table.Columns.Clear();
            plot.Reference = null;
            // Drop indices belonging to the previous log before invalidation can redraw the plots.
            plot.Channels = [];
            plot.Highlight = null;
            plot.CursorRow = 0;
            plot.Data = log;
            plot.ResetRange();
            LoadAxes(log);
            foreach (var h in log.Headers)
                table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = h, Width = 178, SortMode = DataGridViewColumnSortMode.NotSortable });
            table.RowCount = log.X.Length;
            selected.Clear();
            selected.AddRange(Enumerable.Range(0, Math.Min(3, log.Signals.Count)));
            onlyChecked.Checked = false;
            pinned = -1; page = 0;
            SetMenu();
            plot.Steps.Clear();
            for (int i = 0; i < log.Signals.Count; i++)
                if (System.Text.RegularExpressions.Regex.IsMatch(log.Signals[i].Name, "ギア|フラグ|状態|gear|flag|status|switch", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    plot.Steps.Add(i);
            FilterSignals(0);
            RefreshSignals();
            info.Text = $"{(path == demo64 ? "64信号サンプル（架空データ）" : path == demo ? "サンプル走行（架空データ）" : Path.GetFileName(path))}     |     {log.X.Length:N0} 行     |     {log.Signals.Count} 項目     |     横軸    {log.Axis}";
            if (log.TimeColumn < 0 && log.Axis.StartsWith("行番号（", StringComparison.Ordinal))
                info.Text = $"横軸  {log.Axis}    ｜  列設定で変更できます    ｜  {log.X.Length:N0} 行";
            if (log.IsMdf) info.Text = $"MDF {log.MdfVersion}  |  {log.Signals.Count} 信号  |  {log.X.Length:N0} 時刻  |  秒・前値保持  |  対象外 {log.Excluded}";
            route.Detect();
            ShowHits();
        }
        finally { loading = false; }
    }

    [STAThread]
    static int Main(string[] args)
    {
        bool testing = args is ["--self-test"];
        string stage = "Windows Forms の初期化";
        void Report(string current)
        {
            stage = current;
            if (Environment.GetEnvironmentVariable("VEHICLEVIEWER_DIAGNOSTICS") == "1")
                Console.Error.WriteLine($"{DateTimeOffset.Now:O} {current}");
        }
        try
        {
            Report(stage);
            ApplicationConfiguration.Initialize();
            if (testing) { SelfTest(); return 0; }
            Report("メイン画面の作成");
            using var viewer = new Viewer();
            Report("メイン画面の表示");
            viewer.Shown += (_, _) => Report("アプリの実行");
            Application.Run(viewer);
            return 0;
        }
        catch (Exception ex) when (!testing)
        {
            var path = SaveError(stage, ex);
            var note = path == null ? "ログを保存できませんでした。" : $"エラーログ\n{path}";
            MessageBox.Show($"{stage}中にエラーが発生しました。\n{ex.GetBaseException().Message}\n\n{note}",
                "Vehicle Data Viewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    static string? SaveError(string stage, Exception error)
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local)) return null;
            var dir = Path.Combine(local, "VehicleViewer");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "error.log");
            File.WriteAllText(path, $"{DateTimeOffset.Now:O}  {stage}\nVehicleViewer {typeof(Viewer).Assembly.GetName().Version}\n" +
                $"{Environment.OSVersion}  {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}  .NET {Environment.Version}\n{error}");
            return path;
        }
        catch { return null; } // A read-only profile must not prevent the dialog.
    }
}
