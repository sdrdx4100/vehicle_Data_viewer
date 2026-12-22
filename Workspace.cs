namespace VehicleViewer;

partial class Viewer
{
    readonly DataGridView stats = Grid();
    readonly TabPage summary = new("  区間統計  ") { BackColor = Face };
    readonly Label spanLabel = new() { Dock = DockStyle.Top, Height = 23, TextAlign = ContentAlignment.MiddleLeft };
    readonly ListBox eventsList = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
    readonly Label eventLabel = new() { Dock = DockStyle.Top, Height = 27, ForeColor = Color.FromArgb(23, 61, 107), BackColor = Color.FromArgb(208, 225, 244), TextAlign = ContentAlignment.MiddleLeft };
    readonly TextBox find = new() { Dock = DockStyle.Top, PlaceholderText = "信号名を検索" };
    void ToolsPanel(Panel sidebar)
    {
        var pane = new Panel { Dock = DockStyle.Bottom, Height = 110, Padding = new(0, 3, 0, 0) };
        pane.Controls.Add(eventsList);
        pane.Controls.Add(eventLabel);
        eventsList.Click += (_, _) =>
        {
            if (eventsList.SelectedIndex < 0) return;
            if (results.SelectedIndex == eventsList.SelectedIndex) Jump();
            else results.SelectedIndex = eventsList.SelectedIndex;
        };
        sidebar.Controls.Add(pane);
        pane.SendToBack();
        foreach (var name in new[] { "信号", "カーソル", "最小", "最大", "平均", "標準偏差", "有効数", "欠損数" })
            stats.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = name, Width = name == "信号" ? 205 : name == "標準偏差" ? 140 : 99, ValueType = name == "信号" ? typeof(string) : typeof(double), DefaultCellStyle = new() { Format = name == "信号" ? "" : "G7" } });
        stats.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            int i = (int)stats.Rows[e.RowIndex].Tag!;
            Reveal(i);
            tabs.SelectedIndex = 0;
        };
        summary.Controls.Add(stats);
        summary.Controls.Add(spanLabel);
        tabs.TabPages.Add(summary);
        SetupReport();
    }
    void Statistics()
    {
        if (plot.Data is not { } log) return;
        stats.Rows.Clear();
        int a = plot.LeftIndex, b = plot.RightIndex;
        spanLabel.Text = $"   {log.X[a]:0.######} ～ {log.X[b]:0.######} {log.Suffix}    ｜    {b - a + 1:N0} 行    ｜    母標準偏差";
        for (int i = 0; i < log.Signals.Count; i++)
        {
            var s = log.Signals[i];
            double min = double.PositiveInfinity, max = double.NegativeInfinity, mean = 0, m2 = 0;
            int n = 0;
            int first = s.LowerBound(a), end = s.LowerBound(b + 1);
            for (int j = first; j < end; j++)
            {
                double x = s.Values[j];
                if (!double.IsFinite(x)) continue;
                min = Math.Min(min, x); max = Math.Max(max, x);
                double delta = x - mean;
                mean += delta / ++n;
                m2 += delta * (x - mean);
            }
            var cursor = s.At(plot.CursorRow);
            int r = stats.Rows.Add(s.Name, double.IsFinite(cursor) ? cursor : DBNull.Value, n == 0 ? DBNull.Value : min, n == 0 ? DBNull.Value : max, n == 0 ? DBNull.Value : mean, n == 0 ? DBNull.Value : Math.Sqrt(m2 / n), (double)n, (double)(end - first - n));
            stats.Rows[r].Tag = i;
        }
    }

    MenuStrip Commands()
    {
        var menu = new MenuStrip { BackColor = Face, Font = Font, RenderMode = ToolStripRenderMode.System, Padding = new(2, 0, 0, 0) };
        ToolStripMenuItem Group(string title)
        {
            var group = new ToolStripMenuItem(title);
            menu.Items.Add(group); return group;
        }
        ToolStripMenuItem Item(ToolStripMenuItem group, string text, Keys key, Action action)
        {
            var item = new ToolStripMenuItem(text) { ShortcutKeys = key };
            item.Click += (_, _) => action();
            group.DropDownItems.Add(item);
            return item;
        }
        var file = Group("ファイル(&F)");
        Item(file, "2ログ比較サンプル", Keys.None, CompareDemo);
        Item(file, "比較ログを開く", Keys.Control | Keys.Shift | Keys.O, ChooseSecond);
        Item(file, "計測ログを開く", Keys.Control | Keys.O, Choose);
        Item(file, "MDF 3 サンプル", Keys.None, () => OpenLog(Log.Demo3));
        Item(file, "MF4 サンプル", Keys.None, () => OpenLog(Log.DemoMdf));
        Item(file, "64信号サンプル", Keys.None, () => OpenLog(demo64));
        Item(file, "サンプル走行", Keys.None, () => OpenLog(demo));
        var copy = Item(file, "グラフを画像としてコピー", CopyGraph, () => OutputGraph(false));
        var save = Item(file, "グラフを PNG 保存", SaveGraph, () => OutputGraph(true));
        void UpdateGraphCommands() => copy.Enabled = save.Enabled = copyGraph.Enabled = saveGraph.Enabled = ActiveGraph() != null;
        tabs.SelectedIndexChanged += (_, _) => UpdateGraphCommands();
        Shown += (_, _) => UpdateGraphCommands();
        UpdateGraphCommands();
        var eventCsv = Item(file, "選択イベントを保存", Keys.Control | Keys.E, SaveWindow);
        Item(file, "終了", Keys.Alt | Keys.F4, Close);
        var settings = Group("解析設定(&C)");
        var profile = Item(settings, "信号設定", Keys.Control | Keys.I, () => EditSignal());
        Item(settings, "時刻・GPS 列", Keys.None, Configure);
        Item(settings, "設定を読み込む", Keys.Control | Keys.L, () => ConfigFile(false));
        Item(settings, "設定を保存", Keys.Control | Keys.S, () => ConfigFile(true));
        var analysis = Group("解析(&A)");
        Item(analysis, "条件検索", Keys.Control | Keys.F, () => Search());
        Item(analysis, "複数ログを解析", Keys.Control | Keys.B, StartBatch);
        Item(analysis, "信号を検索", Keys.Control | Keys.G, () =>
        {
            if (tabs.SelectedTab == comparison) (secondLog.ContainsFocus ? secondLog : firstLog).FocusSearch();
            else { find.Focus(); find.SelectAll(); }
        });
        Item(analysis, "基準点 A を設定", Keys.F6, Pin);
        Item(analysis, "基準点 A を解除", Keys.Shift | Keys.F6, () => plot.SetReference(null));
        var abCsv = Item(analysis, "A-B 区間を CSV 保存", Keys.Control | Keys.Shift | Keys.E, SaveMeasurement);
        Item(analysis, "A-B 区間を拡大", Keys.F9, ZoomMeasurement);
        Item(analysis, "前の信号ページ", Keys.Control | Keys.PageUp, () => TurnPage(-1));
        Item(analysis, "次の信号ページ", Keys.Control | Keys.PageDown, () => TurnPage(1));
        var view = Group("表示(&V)");
        for (int i = 0; i < tabs.TabCount; i++)
        {
            int index = i;
            Item(view, tabs.TabPages[i].Text.Trim(), Keys.Control | (Keys)((int)Keys.D1 + i), () => tabs.SelectedIndex = index);
        }
        Item(view, "全範囲", Keys.F5, Full);
        view.DropDownItems.Add(advanced);
        void UpdateAdvanced()
        {
            foreach (var command in new[] { eventCsv, profile, abCsv })
                command.Visible = command.Enabled = advanced.Checked;
            export.Visible = reportCsv.Visible = advanced.Checked;
        }
        advanced.CheckedChanged += (_, _) => UpdateAdvanced();
        UpdateAdvanced();
        var help = Group("ヘルプ(&H)");
        foreach (string library in new[] { "Mdf4Net", "ExcelDataReader" })
            Item(help, library + " ライセンス", Keys.None, () =>
            {
                using var reader = new StreamReader(typeof(Log).Assembly.GetManifestResourceStream(library + "-LICENSE.txt")!);
                MessageBox.Show(this, reader.ReadToEnd(), library);
            });
        return menu;
    }
    void Full()
    {
        if (tabs.SelectedTab == comparison) { CompareFull(); return; }
        plot.Remember();
        plot.ResetRange();
        route.Invalidate();
        if (tabs.SelectedTab == summary) Statistics();
        scatter.Invalidate(); histogram.Invalidate();
    }
}
