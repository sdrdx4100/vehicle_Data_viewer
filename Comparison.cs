namespace VehicleViewer;

class ComparePicker : Panel
{
    public Log? Log;
    public string PathName = "";
    public readonly List<int> Selected = [];
    public Action? Changed;
    readonly CheckedListBox items = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, HorizontalScrollbar = true };
    readonly TextBox search = new() { Dock = DockStyle.Top, PlaceholderText = "信号名で絞り込み" };
    readonly Label title = new() { Dock = DockStyle.Top, Height = 27, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly List<int> visible = [];
    readonly int side;
    bool updating;
    public ComparePicker(int number)
    {
        side = number;
        Dock = DockStyle.Fill;
        title.BackColor = number == 0 ? Color.FromArgb(210, 229, 250) : Color.FromArgb(255, 231, 208);
        var clear = new Button { Text = "選択解除", Dock = DockStyle.Bottom, Height = 25 };
        clear.Click += (_, _) => Choose([]);
        Controls.Add(items); Controls.Add(clear); Controls.Add(search); Controls.Add(title);
        search.TextChanged += (_, _) => Filter();
        items.ItemCheck += (_, e) =>
        {
            if (updating) return;
            int id = visible[e.Index];
            if (e.NewValue == CheckState.Checked) Selected.Add(id);
            else Selected.Remove(id);
            Caption(); Changed?.Invoke();
        };
    }
    public void FocusSearch() { search.Focus(); search.SelectAll(); }
    void Caption() => title.Text = $"  {side + 1}   {System.IO.Path.GetFileName(PathName)}   [{Selected.Count} 信号]";
    void Filter()
    {
        updating = true;
        items.BeginUpdate();
        items.Items.Clear(); visible.Clear();
        var filter = new SignalFilter(search.Text);
        if (Log != null) for (int i = 0; i < Log.Signals.Count; i++)
            {
                string name = Log.Signals[i].Name;
                if (!filter.Matches(Log.Signals[i])) continue;
                visible.Add(i);
                items.Items.Add(name, Selected.Contains(i));
            }
        items.EndUpdate();
        updating = false;
        Caption();
    }
    public void Choose(IEnumerable<int> ids)
    {
        var next = ids.Distinct().ToArray();
        Selected.Clear(); Selected.AddRange(next);
        Filter(); Changed?.Invoke();
    }
    public void LoadLog(Log log, string path, IEnumerable<int> ids)
    {
        Log = log; PathName = path; search.Clear(); Choose(ids);
    }
}

partial class Viewer
{
    readonly TabPage comparison = new("  波形比較  ") { BackColor = Face };
    readonly ComparePicker firstLog = new(0), secondLog = new(1);
    readonly ComparePlot upper = new(), lower = new();
    readonly SplitContainer panes = new() { Dock = DockStyle.Fill, Size = new(870, 500), Orientation = Orientation.Horizontal, SplitterDistance = 245, SplitterWidth = 5 };
    readonly ComboBox arrangement = Options(["上下分割", "左右分割", "重ね合わせ"], 0, 106);
    readonly CheckBox sameScale = new() { Text = "縦軸共通", AutoSize = true, Checked = true, Margin = new(6, 6, 4, 2) };
    readonly NumericUpDown delay = new() { Width = 102, Minimum = -100000000, Maximum = 100000000, DecimalPlaces = 3, Increment = .1m };
    readonly DataGridView legend = Grid();
    readonly Label comparisonInfo = new() { Dock = DockStyle.Bottom, Height = 25, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    readonly Label alignHelp = new() { Dock = DockStyle.Top, Height = 23, TextAlign = ContentAlignment.MiddleLeft };
    readonly Color[][] colors = [[Color.FromArgb(16,91,188),Color.SeaGreen,Color.DarkViolet,Color.DarkCyan,Color.DarkSlateBlue],
        [Color.FromArgb(202,67,12),Color.DeepPink,Color.DarkGoldenrod,Color.Firebrick,Color.Sienna]];
    bool settingUp;
    double startX, endX, pointer;
    double? markOne, markTwo;
    double Offset => (double)delay.Value;
    bool Overlay => arrangement.SelectedIndex == 2;
    SourceSignal[] traces = [];
    Action? UpdateCompareTitles;
    void SetupComparison(SplitContainer split, Control searchBar, Control status)
    {
        tabs.TabPages.Add(comparison);
        var side = new SplitContainer { Dock = DockStyle.Left, Width = 246, Size = new(246, 580), Orientation = Orientation.Horizontal, SplitterDistance = 287 };
        side.Panel1.Controls.Add(firstLog); side.Panel2.Controls.Add(secondLog);
        var body = new Panel { Dock = DockStyle.Fill };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, WrapContents = false };
        bar.Controls.AddRange([ActionButton("比較ログを開く...",ChooseSecond,132),ActionButton("同一ログ",()=>SetSecond(plot.Data!,source,true),83),
            ActionButton("同名を選択",MatchNames,95),arrangement,sameScale,Caption("② 補正",51),delay,
            ActionButton("2点で同期",Align,90),ActionButton("解除",ResetAlignment,54),ActionButton("全範囲",CompareFull,65)]);
        var title1 = Caption("", 0); var title2 = Caption("", 0);
        title1.Dock = title2.Dock = DockStyle.Top;
        title1.BackColor = Color.FromArgb(223, 237, 251); title2.BackColor = Color.FromArgb(255, 237, 222);
        title1.AutoEllipsis = title2.AutoEllipsis = true;
        panes.Panel1.Controls.Add(upper); panes.Panel1.Controls.Add(title1);
        panes.Panel2.Controls.Add(lower); panes.Panel2.Controls.Add(title2);
        legend.Dock = DockStyle.Bottom; legend.Height = 126;
        foreach (var (text, width) in new[] { ("ログ", 135), ("信号", 222), ("元の位置", 102), ("値", 107), ("差 ②−①", 113) })
            legend.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = text, Width = width });
        legend.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        legend.Columns[1].MinimumWidth = 170;
        legend.DefaultCellStyle.SelectionBackColor = Color.FromArgb(224, 234, 246);
        body.Controls.Add(panes); body.Controls.Add(legend); body.Controls.Add(comparisonInfo); body.Controls.Add(alignHelp);
        comparison.Controls.Add(body); comparison.Controls.Add(side); comparison.Controls.Add(bar);
        void LayoutPanels()
        {
            panes.Panel2Collapsed = Overlay;
            panes.Orientation = arrangement.SelectedIndex == 1 ? Orientation.Vertical : Orientation.Horizontal;
            if (!Overlay) panes.SplitterDistance = Math.Max(30, (panes.Orientation == Orientation.Vertical ? panes.Width : panes.Height) / 2 - 2);
            sameScale.Enabled = !Overlay;
            RefreshComparison();
        }
        void Titles()
        {
            string Name(ComparePicker p) => System.IO.Path.GetFileName(p.PathName) + "    " + string.Join("  /  ", p.Selected.Select(i => p.Log!.Signals[i].Name));
            title1.Text = Overlay ? "   ① 実線    " + System.IO.Path.GetFileName(firstLog.PathName) + "       ② 破線    " + System.IO.Path.GetFileName(secondLog.PathName) : "   ①  " + Name(firstLog);
            title2.Text = "   ②  " + Name(secondLog);
        }
        UpdateCompareTitles = Titles;
        firstLog.Changed = secondLog.Changed = RefreshComparison;
        sameScale.CheckedChanged += (_, _) => RefreshComparison();
        arrangement.SelectedIndexChanged += (_, _) => LayoutPanels();
        delay.ValueChanged += (_, _) => { if (!settingUp) RefreshComparison(); };
        foreach (var graph in new[] { upper, lower })
        {
            graph.Pick = Position;
            graph.Full = CompareFull;
            graph.Zoom = CompareZoom;
            graph.Mark = t =>
            {
                if (Overlay) { MessageBox.Show(this, "分割表示で各ログの基準点を指定してください。"); return; }
                if (graph == upper) markOne = t; else markTwo = t - Offset;
                RefreshComparison();
            };
        }
        tabs.SelectedIndexChanged += (_, _) =>
        {
            bool active = tabs.SelectedTab == comparison;
            split.Panel1Collapsed = active;
            searchBar.Visible = status.Visible = !active;
            if (!active || plot.Data == null) return;
            if (firstLog.Log != plot.Data) InitCompare();
            LayoutPanels();
        };
    }

    void OverlayPage()
    {
        if (plot.Data == null || plot.Channels.Length == 0) { MessageBox.Show(this, "表示信号を選択してください。"); return; }
        tabs.SelectedTab = comparison;
        InitCompare();
        firstLog.Choose(plot.Channels.Take(1));
        secondLog.Choose(plot.Channels.Skip(1));
        arrangement.SelectedIndex = 2;
    }
    void CompareDemo()
    {
        OpenFiles([demo64, demo]);
        if (firstLog.Log?.Signals.Count != 64 || secondLog.Log == null) return;
        arrangement.SelectedIndex = 0;
        firstLog.Choose([11]);
        secondLog.Choose([0]);
        CompareZoom(95, 109);
        Position(102);
    }
    void InitCompare()
    {
        if (plot.Data is not { } log) return;
        settingUp = true;
        var ids = plot.Channels.Length > 0 ? plot.Channels : [0];
        firstLog.LoadLog(log, source, [ids[0]]);
        secondLog.LoadLog(log, source, [ids.Length > 1 ? ids[1] : ids[0]]);
        delay.Value = 0;
        delay.DecimalPlaces = log.TimeColumn < 0 ? 0 : 3;
        delay.Increment = log.TimeColumn < 0 ? 1 : .1m;
        markOne = markTwo = null;
        pointer = log.X[plot.CursorRow];
        startX = log.X[plot.LeftIndex]; endX = log.X[plot.RightIndex];
        if (endX <= startX) endX = startX + 1;
        settingUp = false;
        RefreshComparison();
    }
    int[] Matching(Log log) => firstLog.Selected.Select(i => log.Signals.FindIndex(s => s.Name == firstLog.Log!.Signals[i].Name)).Where(i => i >= 0).ToArray();
    void MatchNames()
    {
        if (secondLog.Log is not { } log) return;
        var ids = Matching(log);
        if (ids.Length > 0) secondLog.Choose(ids);
        if (ids.Length != firstLog.Selected.Count) MessageBox.Show(this, $"同名の信号は {ids.Length} / {firstLog.Selected.Count} 件です。");
    }
    void SetSecond(Log log, string path, bool same = false)
    {
        if (firstLog.Log == null) InitCompare();
        if (log.Suffix != firstLog.Log!.Suffix) throw new InvalidDataException("秒と行番号は同じ横軸で比較できません。時刻列を確認してください。");
        if (!same) log = log.WithProfiles(firstLog.Log.Profiles);
        settingUp = true;
        var ids = Matching(log);
        if (same) ids = [plot.Channels.Skip(1).FirstOrDefault()];
        secondLog.LoadLog(log, path, ids);
        delay.Value = 0;
        markOne = markTwo = null;
        settingUp = false;
        if (same) CompareZoom(plot.Data!.X[plot.LeftIndex], plot.Data.X[plot.RightIndex]);
        else CompareFull();
    }
    void ChooseSecond()
    {
        if (plot.Data == null) return;
        tabs.SelectedTab = comparison;
        using var d = new OpenFileDialog { Filter = Log.FileFilter };
        if (d.ShowDialog() != DialogResult.OK) return;
        try { SetSecond(ReadInteractive(d.FileName), d.FileName); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "比較ログ"); }
    }
}
