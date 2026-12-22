namespace VehicleViewer;

partial class Viewer
{
    Log ReadInteractive(string path) => Log.IsMeasurement(path)
        ? MdfReader.Read(path, names => PickMdfChannels(path, names))
        : Log.IsExcel(path) ? Log.ReadExcel(path, PickSheet) : Log.Read(path);

    string PickSheet(string[] names)
    {
        using var dialog = Dialog("読み込むシートを選択", 420, 115);
        var list = Options(names, 0, 390);
        list.Location = new(12, 12);
        var ok = new Button { Text = "開く", Location = new(190, 60), Size = new(100, 32), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "キャンセル", Location = new(302, 60), Size = new(100, 32), DialogResult = DialogResult.Cancel };
        dialog.Controls.AddRange([list, ok, cancel]);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) throw new OperationCanceledException();
        return names[list.SelectedIndex];
    }

    bool[]? PickMdfChannels(string path, string[] names, Action<Form>? test = null)
    {
        using var d = Dialog("MDF 信号選択  —  " + Path.GetFileName(path), 600, 500);
        bool[] chosen = Enumerable.Repeat(true, names.Length).ToArray();
        var search = new TextBox { Left = 14, Top = 16, Width = 247, PlaceholderText = "信号名・単位  空白 / | / - / *" };
        var rows = new CheckedListBox { Left = 14, Top = 52, Width = 570, Height = 350, CheckOnClick = true, HorizontalScrollbar = true, IntegralHeight = false };
        var count = new Label { Left = 14, Top = 412, Width = 568, Height = 28 };
        var visible = new List<int>();
        bool updating = false;
        var ok = new Button { Text = "読み込み", Left = 360, Top = 453, Height = 30, Width = 109, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "キャンセル", Left = 475, Top = 453, Height = 30, Width = 109, DialogResult = DialogResult.Cancel };
        void Status()
        {
            int n = chosen.Count(v => v);
            count.Text = $"選択 {n} / {names.Length} 信号    ｜    一覧 {visible.Count} 件    ｜    選択した数値信号をメモリに読み込みます";
            ok.Enabled = n > 0;
        }
        void Filter()
        {
            updating = true;
            rows.BeginUpdate();
            visible.Clear(); rows.Items.Clear();
            var filter = new SignalFilter(search.Text);
            for (int i = 0; i < names.Length; i++)
            {
                if (!filter.Matches(names[i])) continue;
                visible.Add(i); rows.Items.Add(names[i], chosen[i]);
            }
            rows.EndUpdate();
            updating = false; Status();
        }
        void Set(bool value)
        {
            foreach (int i in visible) chosen[i] = value;
            Filter();
        }
        var only = ActionButton("一致のみ", () =>
        {
            if (visible.Count == 0) return;
            Array.Clear(chosen);
            Set(true);
        }, 84);
        only.Location = new(267, 14);
        var add = ActionButton("一覧を選択", () => Set(true), 111);
        var clear = ActionButton("一覧を解除", () => Set(false), 111);
        add.Location = new(356, 14); clear.Location = new(473, 14);
        rows.ItemCheck += (_, e) =>
        {
            if (updating) return;
            chosen[visible[e.Index]] = e.NewValue == CheckState.Checked;
            Status();
        };
        search.TextChanged += (_, _) => { Filter(); only.Enabled = visible.Count > 0; };
        d.Controls.AddRange([search, rows, count, only, add, clear, ok, cancel]);
        d.AcceptButton = ok; d.CancelButton = cancel; Filter();
        if (test != null) d.Shown += (_, _) => test(d);
        return d.ShowDialog(this) == DialogResult.OK ? chosen : null;
    }
}
