namespace VehicleViewer;

record SignalSet(string Name, string[] Signals, string? Pinned);
partial class Viewer
{
    readonly Button previewMatches = new() { Text = "一覧を比較", Width = 102, Height = 24 };
    readonly DataGridView signals = Grid();
    readonly List<int> selected = [];
    readonly List<SignalSet> sets = [];
    readonly ComboBox setBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = "Name", DropDownWidth = 270 };
    readonly ComboBox pageSize = Options(["4 本", "6 本", "8 本", "全て"], 0, 65);
    readonly CheckBox onlyChecked = new() { Text = "選択のみ", AutoSize = true, Margin = new(5, 6, 0, 0) };
    readonly Label signalHeader = new() { Dock = DockStyle.Top, Height = 25, BackColor = Color.FromArgb(208, 225, 244), TextAlign = ContentAlignment.MiddleLeft };
    readonly Label pageNumber = Caption("", 68);
    readonly Button prevPage = new() { Text = "◀", Width = 33, Height = 24 };
    readonly Button nextPage = new() { Text = "▶", Width = 33, Height = 24 };
    readonly Button pinChannel = new() { Text = "先頭固定", Height = 24, Width = 75 };
    readonly Button waveStyle = new() { Text = "階段へ", Height = 24, Width = 65 };
    int pinned = -1, page = 0, lastReading = -1;
    int CurrentSignal => signals.CurrentRow?.Tag is int i ? i : -1;
    int Capacity => (pageSize.SelectedIndex switch { 0 => 4, 1 => 6, 2 => 8, _ => int.MaxValue }) - (pinned >= 0 ? 1 : 0);
    IEnumerable<int> Candidates() => selected.Where(i => i != pinned);
    void BuildSignalPanel(Panel sidebar)
    {
        signals.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "", Width = 26 });
        signals.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "信号名", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 80 });
        signals.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "B 値", Width = 79, DefaultCellStyle = new() { Alignment = DataGridViewContentAlignment.MiddleRight } });
        signals.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 0) return;
            ToggleSignal((int)signals.Rows[e.RowIndex].Tag!);
        };
        signals.KeyDown += (_, e) => { if (e.KeyCode == Keys.Space && CurrentSignal >= 0) { ToggleSignal(CurrentSignal); e.SuppressKeyPress = true; } };
        signals.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 1) return;
            int i = (int)signals.Rows[e.RowIndex].Tag!;
            Reveal(i);
            tabs.SelectedIndex = 0;
        };
        signals.SelectionChanged += (_, _) => SignalActions();
        find.TextChanged += (_, _) => { if (!loading) FilterSignals(); };
        find.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { find.Clear(); e.SuppressKeyPress = true; }
            if (e.KeyData == (Keys.Control | Keys.Enter))
            {
                previewMatches.PerformClick();
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.Enter && signals.Rows.Count > 0)
            {
                signals.Focus(); signals.CurrentCell = signals[1, 0]; e.SuppressKeyPress = true;
            }
        };
        onlyChecked.CheckedChanged += (_, _) => { if (!loading) FilterSignals(); };
        void Flow(DockStyle dock, params Control[] buttons)
        {
            var panel = new FlowLayoutPanel { Dock = dock, Height = 30, WrapContents = false };
            panel.Controls.AddRange(buttons);
            sidebar.Controls.Add(panel);
        }
        sidebar.Controls.Add(signals);
        waveStyle.Click += (_, _) =>
        {
            int i = CurrentSignal;
            if (i < 0) return;
            if (!plot.Steps.Remove(i)) plot.Steps.Add(i);
            SignalActions(); plot.Invalidate();
        };
        pinChannel.Click += (_, _) => PinChannel(CurrentSignal);
        Flow(DockStyle.Bottom, pinChannel, ActionButton("↑", () => Reorder(-1), 35), ActionButton("↓", () => Reorder(1), 35), waveStyle);
        prevPage.Click += (_, _) => TurnPage(-1);
        nextPage.Click += (_, _) => TurnPage(1);
        pageSize.SelectedIndexChanged += (_, _) => { if (!loading) { page = 0; RefreshSignals(); } };
        pageNumber.TextAlign = ContentAlignment.MiddleCenter;
        Flow(DockStyle.Bottom, Caption("表示", 34), pageSize, prevPage, pageNumber, nextPage);
        previewMatches.Click += (_, _) => PreviewMatches();
        Flow(DockStyle.Top, previewMatches, Caption("空白 AND   | OR   - 除外   *", 164));
        Flow(DockStyle.Top, ActionButton("一括追加", () => Bulk(true), 78), ActionButton("一括解除", () => Bulk(false), 78), onlyChecked);
        find.Dock = DockStyle.Fill;
        find.PlaceholderText = "信号名・単位で絞り込み  Ctrl+G";
        var search = new Panel { Dock = DockStyle.Top, Height = 26, Padding = new(2, 2, 2, 0) };
        search.Controls.Add(find);
        var clear = ActionButton("×", () => find.Clear(), 27);
        clear.Dock = DockStyle.Right;
        search.Controls.Add(clear);
        sidebar.Controls.Add(search);
        var setsRow = new Panel { Dock = DockStyle.Top, Height = 28, Padding = new(2, 2, 2, 0) };
        setBox.Dock = DockStyle.Fill;
        setBox.SelectionChangeCommitted += (_, _) => { if (setBox.SelectedItem is SignalSet group) UseSet(group); };
        setsRow.Controls.Add(setBox);
        var save = ActionButton("登録", RegisterSet, 53);
        var remove = ActionButton("削除", DeleteSet, 49);
        save.Dock = remove.Dock = DockStyle.Right;
        setsRow.Controls.Add(save); setsRow.Controls.Add(remove);
        sidebar.Controls.Add(setsRow);
        sidebar.Controls.Add(signalHeader);
        plot.Invalidated += (_, _) => { if (!loading) ReadValues(); };
        tabs.SelectedIndexChanged += (_, _) => { if (!loading) ReadValues(); };
    }
    void SignalActions()
    {
        int i = CurrentSignal;
        pinChannel.Enabled = waveStyle.Enabled = i >= 0;
        pinChannel.Text = i >= 0 && i == pinned ? "固定解除" : "先頭固定";
        waveStyle.Text = plot.Steps.Contains(i) ? "折れ線へ" : "階段へ";
    }
    void ReadValues()
    {
        if (plot.Data is not { } log || lastReading == plot.CursorRow) return;
        lastReading = plot.CursorRow;
        foreach (DataGridViewRow row in signals.Rows)
        {
            double x = log.Signals[(int)row.Tag!].At(lastReading);
            row.Cells[2].Value = double.IsFinite(x) ? x.ToString("G6") : "—";
        }
    }
    void FilterSignals(int focus = -1)
    {
        if (plot.Data is not { } log) return;
        if (focus < 0) focus = CurrentSignal;
        int top = signals.FirstDisplayedScrollingRowIndex;
        if (focus >= log.Signals.Count) focus = -1;
        signals.SuspendLayout();
        signals.Rows.Clear();
        var filter = new SignalFilter(find.Text);
        var ids = onlyChecked.Checked ? selected.AsEnumerable() : Enumerable.Range(0, log.Signals.Count);
        int current = -1;
        foreach (int i in ids)
        {
            string name = log.Signals[i].Name;
            if (!filter.Matches(log.Signals[i])) continue;
            int k = signals.Rows.Add(selected.Contains(i), i == pinned ? "◆ " + name : name, "");
            var row = signals.Rows[k];
            row.Tag = i;
            var s = log.Signals[i];
            row.Cells[1].ToolTipText = $"{s.Column}  ({s.Values.Length:N0} 点) {s.Description}";
            if (i == focus) current = k;
        }
        if (current >= 0) signals.CurrentCell = signals[1, current];
        if (top > 0 && top < signals.RowCount && current >= top && current < top + signals.DisplayedRowCount(false)) signals.FirstDisplayedScrollingRowIndex = top;
        previewMatches.Enabled = signals.RowCount > 0;
        previewMatches.Text = $"一覧を比較 ({signals.RowCount})";
        signals.ResumeLayout();
        lastReading = -1;
        ReadValues();
        SignalActions();
        HighlightChannels();
    }
    void HighlightChannels()
    {
        signalHeader.Text = $"  信号   {signals.RowCount} / {plot.Data?.Signals.Count}      選択 {selected.Count}     表示 {plot.Channels.Length}";
        foreach (DataGridViewRow row in signals.Rows)
        {
            int i = (int)row.Tag!;
            row.DefaultCellStyle.BackColor = plot.Channels.Contains(i) ? Color.FromArgb(220, 238, 255) : Color.White;
            row.Cells[0].Value = selected.Contains(i);
        }
    }
    void ToggleSignal(int id)
    {
        if (!selected.Remove(id)) { selected.Add(id); PageFor(id); }
        else if (pinned == id) pinned = -1;
        Changed(id);
    }
    void Bulk(bool add)
    {
        var ids = signals.Rows.Cast<DataGridViewRow>().Select(r => (int)r.Tag!).ToArray();
        if (ids.Length == 0) return;
        foreach (int i in ids)
        {
            if (add) { if (!selected.Contains(i)) selected.Add(i); }
            else selected.Remove(i);
        }
        if (!selected.Contains(pinned)) pinned = -1;
        page = 0;
        Changed();
    }
    void PinChannel(int id)
    {
        if (id < 0) return;
        if (!selected.Contains(id)) selected.Add(id);
        pinned = pinned == id ? -1 : id;
        page = 0; Changed(id);
    }
    void Reorder(int direction)
    {
        int i = CurrentSignal;
        var order = Candidates().ToList();
        int k = order.IndexOf(i);
        if (k < 0 || k + direction < 0 || k + direction >= order.Count) return;
        int a = selected.IndexOf(i), b = selected.IndexOf(order[k + direction]);
        (selected[a], selected[b]) = (selected[b], selected[a]);
        PageFor(i); Changed(i);
    }
    void Changed(int id = -1)
    {
        setBox.SelectedIndex = 0;
        FilterSignals(id); RefreshSignals();
    }
    void PageFor(int id)
    {
        if (id != pinned) page = Math.Max(0, Candidates().ToList().IndexOf(id)) / Capacity;
    }
    void Reveal(params int[] ids)
    {
        foreach (int id in ids) if (!selected.Contains(id)) selected.Add(id);
        if (ids.Length == 0) return;
        PageFor(ids[0]);
        Changed(ids[0]);
    }
    void TurnPage(int delta)
    {
        page += delta; RefreshSignals(); tabs.SelectedIndex = 0;
    }
    void PageChannels()
    {
        var ids = Candidates().ToArray();
        int pages = Math.Max(1, (int)Math.Ceiling(ids.Length / (double)Capacity));
        page = Math.Clamp(page, 0, pages - 1);
        var slice = ids.Skip(page * Capacity).Take(Capacity);
        plot.Channels = (pinned >= 0 ? slice.Prepend(pinned) : slice).ToArray();
        pageNumber.Text = $"{page + 1} / {pages}";
        prevPage.Enabled = page > 0;
        nextPage.Enabled = page + 1 < pages;
        if (plot.Parent is Panel panel) panel.AutoScrollPosition = Point.Empty;
        HighlightChannels();
    }
}
