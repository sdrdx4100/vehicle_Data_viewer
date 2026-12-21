namespace VehicleViewer;

partial class Viewer
{
    void ShowDemo64()
    {
        var log = plot.Data!;
        if (log.Signals.Count != 64) return;
        SignalSet Preset(string name, IEnumerable<int> indices) => new(name, indices.Select(i => log.Signals[i].Column).ToArray(), log.Signals[0].Column);
        SignalSet[] examples = [
            Preset("サンプル・車速と四輪", [0,10,11,12,13]),
            Preset("サンプル・制動系", [0,..Enumerable.Range(18,8)]),
            Preset("サンプル・電圧と温度",[0,..Enumerable.Range(26,24)]),
            Preset("サンプル・全信号",Enumerable.Range(0,64))];
        foreach (var group in examples) if (!sets.Any(s => s.Name == group.Name)) sets.Add(group);
        SetMenu();
        pageSize.SelectedIndex = 1;
        setBox.SelectedItem = examples[0];
        UseSet(examples[0]);
        onlyChecked.Checked = false;
        FilterSignals(11);
        plot.ZoomTo(950, 1090);
        plot.CursorRow = 1020;
        plot.Invalidate();
        ReadValues();
    }
    void SetMenu()
    {
        setBox.Items.Clear();
        setBox.Items.Add("信号セットを選択");
        setBox.Items.AddRange(sets.ToArray());
        setBox.SelectedIndex = 0;
    }
    void RegisterSet()
    {
        if (plot.Data == null || selected.Count == 0) { MessageBox.Show(this, "信号を選択してください。"); return; }
        using var d = Dialog("信号セット登録", 390, 136);
        var name = new TextBox { Left = 12, Top = 32, Width = 365, MaxLength = 80, Text = (setBox.SelectedItem as SignalSet)?.Name ?? "" };
        var ok = new Button { Text = "登録", Left = 282, Top = 98, Width = 95, Height = 27, DialogResult = DialogResult.OK };
        d.Controls.AddRange([new Label{Text="セット名",Left=12,Top=10,AutoSize=true},name,
            new Label{Text="別のログで再利用するには解析設定を保存してください。",Left=12,Top=66,AutoSize=true},ok]);
        d.AcceptButton = ok;
        if (d.ShowDialog() != DialogResult.OK || name.Text.Trim().Length == 0) return;
        string key = name.Text.Trim();
        if (sets.Any(s => s.Name == key) && MessageBox.Show(this, "同名のセットを更新しますか？", key, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        StoreSet(key);
    }
    void StoreSet(string name)
    {
        var log = plot.Data!;
        var group = new SignalSet(name, selected.Select(i => log.Signals[i].Column).ToArray(), pinned < 0 ? null : log.Signals[pinned].Column);
        sets.RemoveAll(s => s.Name == name);
        sets.Add(group);
        SetMenu();
        setBox.SelectedItem = group;
    }
    void DeleteSet()
    {
        if (setBox.SelectedItem is not SignalSet group) return;
        if (MessageBox.Show(this, $"「{group.Name}」を削除しますか？", "信号セット", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        sets.Remove(group);
        SetMenu();
    }
    void UseSet(SignalSet group)
    {
        if (plot.Data is not { } log) return;
        int Id(string? name) => log.Signals.FindIndex(s => s.Column == name);
        var ids = group.Signals.Select(Id).Where(i => i >= 0).Distinct().ToArray();
        if (ids.Length == 0) { MessageBox.Show(this, "一致する信号がありません。"); setBox.SelectedIndex = 0; return; }
        selected.Clear(); selected.AddRange(ids);
        pinned = Id(group.Pinned);
        if (!selected.Contains(pinned)) pinned = -1;
        page = 0;
        find.Clear(); onlyChecked.Checked = true;
        FilterSignals(selected[0]); RefreshSignals();
        tabs.SelectedIndex = 0;
        if (ids.Length < group.Signals.Length) MessageBox.Show(this, $"{group.Signals.Length - ids.Length} 信号が未検出または重複しています。", "信号セット");
    }
}
