namespace VehicleViewer;

partial class Viewer
{
    readonly RouteView route = new() { Dock = DockStyle.Fill };
    readonly ComboBox results = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 306 };
    readonly Label count = new() { AutoSize = true, Padding = new(6, 6, 0, 0) };
    readonly Button export = new() { Text = "区間出力...", Width = 94, Height = 24, Enabled = false };
    readonly Label criteria = new() { Width = 420, Height = 24, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.Black };
    Query? query;
    List<Window> hits = [];
    string source = "";
    static Button ActionButton(string text, Action action, int width = 120)
    {
        var b = new Button { Text = text, Width = width, Height = 24 };
        b.Click += (_, _) => action();
        return b;
    }
    static ComboBox Options(IEnumerable<string> names, int index, int width)
    {
        var c = new ComboBox { Width = width, DropDownStyle = ComboBoxStyle.DropDownList };
        c.Items.AddRange(names.ToArray());
        c.SelectedIndex = index;
        return c;
    }
    static Label Caption(string s, int w) => new() { Text = s, Width = w, Height = 23, TextAlign = ContentAlignment.MiddleLeft };
    static Form Dialog(string title, int w, int h) => new()
    {
        Text = title,
        ClientSize = new(w, h),
        BackColor = Face,
        Font = new Font("Meiryo UI", 9),
        StartPosition = FormStartPosition.CenterParent,
        FormBorderStyle = FormBorderStyle.FixedDialog,
        MaximizeBox = false,
        MinimizeBox = false
    };

    Control SearchBar()
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, BackColor = Face, Padding = new(0), WrapContents = false };
        export.Click += (_, _) => SaveWindow();
        results.SelectedIndexChanged += (_, _) => Jump();
        panel.Controls.AddRange([ActionButton("条件検索...", () => Search(), 88), count, results, ActionButton("表示", Jump, 65), export, criteria]);
        panel.Resize += (_, _) => criteria.Width = Math.Max(1, panel.Width - 670);
        return panel;
    }
    void Jump()
    {
        if (results.SelectedIndex < 0) return;
        eventsList.SelectedIndex = results.SelectedIndex;
        var w = hits[results.SelectedIndex];
        tabs.SelectedIndex = 0;
        plot.Reference = null;
        plot.FocusWindow(w);
        route.Invalidate();
        export.Enabled = true;
    }
    void SaveWindow()
    {
        if (results.SelectedIndex < 0 || plot.Data is not { } log) return;
        SaveRows(hits[results.SelectedIndex], $"event_{results.SelectedIndex + 1:D3}");
    }
    void SaveRows(Window window, string suffix)
    {
        if (plot.Data is not { } log) return;
        using var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = $"{Path.GetFileNameWithoutExtension(source)}_{suffix}.csv" };
        if (d.ShowDialog() != DialogResult.OK) return;
        if (source is not (Log.Demo or Log.Demo64 or Log.DemoMdf) && string.Equals(Path.GetFullPath(source), d.FileName, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show("元のログとは別の保存先を指定してください。"); return;
        }
        try { Query.Export(d.FileName, log, window); }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }
    void ShowHits()
    {
        eventsList.Items.Clear();
        results.Items.Clear();
        export.Enabled = false;
        plot.Reference = null;
        plot.Highlight = null;
        plot.ClearHistory();
        plot.ResetRange();
        var log = plot.Data!;
        hits = query?.Search(log) ?? [];
        count.Text = query == null ? "未検索" : $"{hits.Count} 件";
        criteria.Text = query == null ? "" : Snapshot().Description;
        eventLabel.Text = "   イベント一覧     " + count.Text;
        results.BeginUpdate();
        eventsList.BeginUpdate();
        for (int i = 0; i < hits.Count; i++)
        {
            var w = hits[i];
            eventsList.Items.Add($"#{i + 1}    {log.X[w.Start]:0.###} – {log.X[w.End]:0.###} {log.Suffix}");
            results.Items.Add($"#{i + 1}   {log.X[w.Start]:0.######} ～ {log.X[w.End]:0.######} {log.Suffix}    ｜ 前後含む {w.Last - w.First + 1} 行");
        }
        eventsList.EndUpdate();
        results.EndUpdate();
        if (tabs.SelectedTab == summary) Statistics();
        if (hits.Count > 0) results.SelectedIndex = 0;
    }
    void Search(Action<Form>? test = null)
    {
        if (plot.Data is not { } log) return;
        using var d = Dialog("イベント検索", 656, 324);
        var mode = Options(["すべて満たす（AND）", "いずれかを満たす（OR）"], query?.All == false ? 1 : 0, 245);
        var rules = new FlowLayoutPanel { AutoScroll = true, Width = 630, Height = 154, BorderStyle = BorderStyle.FixedSingle, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        string[] ops = [">=", "<=", ">", "<", "=", "!="];
        void Add(Rule? rule)
        {
            var row = new FlowLayoutPanel { Width = 610, Height = 29 };
            var name = Options(log.Signals.Select(s => s.Name), rule?.Index ?? 0, 290);
            var op = Options(ops, rule == null ? 0 : Array.IndexOf(ops, rule.Op), 75);
            var val = new TextBox { Width = 128, Text = rule?.Value.ToString() ?? "" };
            row.Controls.AddRange([name, op, val, ActionButton("削除", () => row.Dispose(), 78)]);
            rules.Controls.Add(row);
            rules.ScrollControlIntoView(row);
        }
        if (query != null) foreach (var r in query.Rules) Add(r);
        else Add(null);
        NumericUpDown Amount(double v) => new() { Width = 105, Minimum = 0, Maximum = 100000000, DecimalPlaces = log.TimeColumn < 0 ? 0 : 3, Value = (decimal)v };
        var before = Amount(query?.Before ?? 5);
        var after = Amount(query?.After ?? 5);
        var duration = Amount(query?.Duration ?? 0);
        var box = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new(7) };
        var run = ActionButton("検索する", () =>
        {
            List<Rule> items = [];
            foreach (Control row in rules.Controls)
            {
                if (!double.TryParse(row.Controls[2].Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out double value) || !double.IsFinite(value))
                {
                    MessageBox.Show("条件のしきい値を数値で入力してください。"); return;
                }
                items.Add(new(((ComboBox)row.Controls[0]).SelectedIndex, row.Controls[1].Text, value));
            }
            if (items.Count == 0) { MessageBox.Show("条件を追加してください。"); return; }
            query = new(items, mode.SelectedIndex == 0, (double)before.Value, (double)after.Value, (double)duration.Value);
            d.Close();
            Reveal(items.Select(r => r.Index).ToArray());
            ShowHits();
        });
        box.Controls.AddRange([mode,ActionButton("条件追加",()=>Add(null)),rules,
            Caption($"抽出範囲  [{log.Suffix}]",630),
            Caption("開始前",70),before,Caption("終了後",70),after,Caption("最短継続",90),duration,
            new Label{Width=50,Height=18},
            run,ActionButton("検索を解除",()=>{query=null; ShowHits(); d.Close();})]);
        d.Controls.Add(box);
        if (test != null) d.Shown += (_, _) => test(d);
        d.ShowDialog(this);
    }

    void Configure()
    {
        if (plot.Data is not { } log) return;
        using var d = Dialog("時刻と位置情報の設定", 500, 269);
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new(15) };
        ComboBox Field(string label, IEnumerable<string> names, int index)
        {
            var c = Options(names, index, 315);
            panel.Controls.AddRange([Caption(label, 120), c]);
            return c;
        }
        var time = Field("時刻列", log.Headers.Prepend("行番号を使う"), log.TimeColumn + 1);
        var unit = Field("数値時刻の単位", ["自動（指定なしは秒）", "秒", "ミリ秒", "マイクロ秒", "ナノ秒", "Excel シリアル値（日）"], log.Unit);
        if (log.IsMdf) { time.Enabled = false; unit.Enabled = false; }
        var names = log.Signals.Select(s => s.Name).Prepend("指定なし").ToArray();
        var lat = Field("緯度（度）", names, route.Lat + 1);
        var lon = Field("経度（度）", names, route.Lon + 1);
        var alt = Field("標高・高度", names, route.Alt + 1);
        panel.Controls.Add(Caption("時刻設定を変更すると検索条件と表示項目がリセットされます。", 460));
        panel.Controls.Add(ActionButton("適用", () =>
        {
            try
            {
                var updated = time.SelectedIndex - 1 == log.TimeColumn && unit.SelectedIndex == log.Unit ? log :
                    Log.Create(log.Headers, log.Rows, time.SelectedIndex - 1, unit.SelectedIndex).WithProfiles(log.Profiles) with { Sheet = log.Sheet };
                int Map(ComboBox c) => c.SelectedIndex == 0 ? -1 : updated.Signals.FindIndex(s => s.Name == c.Text);
                var ids = new[] { Map(lat), Map(lon), Map(alt) };
                var used = ids.Where(i => i >= 0).Distinct().Count();
                if (used != new[] { lat, lon, alt }.Count(c => c.SelectedIndex > 0)) throw new InvalidDataException("位置情報と時刻には異なる列を指定してください。");
                if (updated != log) Install(updated, source);
                (route.Lat, route.Lon, route.Alt) = (ids[0], ids[1], ids[2]);
                route.Invalidate();
                d.Close();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }));
        d.Controls.Add(panel);
        d.ShowDialog(this);
    }
}
