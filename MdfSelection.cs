namespace VehicleViewer;

partial class Viewer
{
    Log ReadInteractive(string path) => Log.IsMeasurement(path)
        ? MdfReader.Read(path, names => PickMdfChannels(path, names))
        : Log.Read(path);

    bool[]? PickMdfChannels(string path, string[] names, Action<Form>? test = null)
    {
        using var d = Dialog("MF4 信号選択  —  " + Path.GetFileName(path), 600, 500);
        bool[] chosen = Enumerable.Repeat(true, names.Length).ToArray();
        var search = new TextBox { Left = 14, Top = 16, Width = 330, PlaceholderText = "信号名・単位で絞り込み" };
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
            string term = search.Text.Trim();
            for (int i = 0; i < names.Length; i++)
            {
                if (!names[i].Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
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
        var add = ActionButton("一覧を選択", () => Set(true), 111);
        var clear = ActionButton("一覧を解除", () => Set(false), 111);
        add.Location = new(356, 14); clear.Location = new(473, 14);
        rows.ItemCheck += (_, e) =>
        {
            if (updating) return;
            chosen[visible[e.Index]] = e.NewValue == CheckState.Checked;
            Status();
        };
        search.TextChanged += (_, _) => Filter();
        d.Controls.AddRange([search, rows, count, add, clear, ok, cancel]);
        d.AcceptButton = ok; d.CancelButton = cancel; Filter();
        if (test != null) d.Shown += (_, _) => test(d);
        return d.ShowDialog(this) == DialogResult.OK ? chosen : null;
    }
}
