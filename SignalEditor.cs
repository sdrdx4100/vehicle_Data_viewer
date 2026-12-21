using System.Globalization;

namespace VehicleViewer;

partial class Viewer
{
    void EditSignal(Action<Form>? test = null)
    {
        if (plot.Data is not { } log) return;
        using var d = Dialog("信号設定", 505, 365);
        var sourceBox = Options(log.Signals.Select(s => s.Column), Math.Max(0, CurrentSignal), 335);
        sourceBox.Location = new(140, 16);
        d.Controls.Add(sourceBox);
        void Title(string text, int y)
        {
            var caption = Caption(text, 122);
            caption.Location = new(16, y);
            d.Controls.Add(caption);
        }
        Title("元の列名", 16);
        TextBox Field(string title, string name, int y)
        {
            Title(title, y);
            var input = new TextBox { Name = name, Left = 140, Top = y, Width = 335 };
            d.Controls.Add(input);
            return input;
        }
        var label = Field("表示名", "label", 51);
        var unit = Field("単位（表示用）", "unit", 84);
        var scale = Field("倍率", "scale", 117);
        var offset = Field("オフセット", "offset", 150);
        var invalid = Field("無効値（変換前）", "invalid", 183);
        var preview = new Label { Left = 16, Top = 222, Width = 460, Height = 40, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
        d.Controls.Add(preview);
        d.Controls.Add(new Label
        {
            Left = 16,
            Top = 270,
            Width = 470,
            Height = 43,
            Text = "解析値 = 元の値 × 倍率 ＋ オフセット。無効値は空欄で指定なし。\nデータ表と区間 CSV には変換前の値を使用します。"
        });
        Signal Current() => log.Signals[sourceBox.SelectedIndex];
        SignalProfile Read()
        {
            double Parse(string text)
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) || !double.IsFinite(n))
                    throw new InvalidDataException("数値は半角で入力してください。小数点にはピリオドを使います。");
                return n;
            }
            var profile = new SignalProfile(Current().Column, label.Text.Trim(), unit.Text.Trim(), Parse(scale.Text), Parse(offset.Text),
                string.IsNullOrWhiteSpace(invalid.Text) ? null : Parse(invalid.Text));
            profile.Validate();
            return profile;
        }
        void Preview()
        {
            try
            {
                var p = Read();
                double raw = (Current().Original ?? Current()).Values[plot.CursorRow];
                string Format(double x) => double.IsFinite(x) ? x.ToString("G10") : "欠損";
                preview.Text = $"  カーソル B    {Format(raw)}    →    {Format(p.ConvertValue(raw))} {p.Unit}";
                preview.ForeColor = Color.MidnightBlue;
            }
            catch (InvalidDataException ex) { preview.Text = ex.Message; preview.ForeColor = Color.Firebrick; }
        }
        void Populate(bool reset)
        {
            string key = Current().Column;
            var p = (!reset ? log.Profiles.FirstOrDefault(p => p.Column == key) : null) ?? SignalProfile.Default(key);
            label.Text = p.Label;
            unit.Text = p.Unit;
            scale.Text = p.Scale.ToString(CultureInfo.InvariantCulture);
            offset.Text = p.Offset.ToString(CultureInfo.InvariantCulture);
            invalid.Text = p.Invalid?.ToString(CultureInfo.InvariantCulture) ?? "";
            Preview();
        }
        foreach (var box in new[] { label, unit, scale, offset, invalid }) box.TextChanged += (_, _) => Preview();
        sourceBox.SelectedIndexChanged += (_, _) => Populate(false);
        Populate(false);
        var reset = ActionButton("初期値に戻す", () => Populate(true));
        reset.Location = new(16, 319);
        var ok = ActionButton("適用", () =>
        {
            try
            {
                var p = Read();
                var options = log.Profiles.Where(x => x.Column != p.Column).ToList();
                if (p != SignalProfile.Default(p.Column)) options.Add(p);
                UpdateSignals(log, options.ToArray(), sourceBox.SelectedIndex);
                d.Close();
            }
            catch (InvalidDataException ex) { MessageBox.Show(d, ex.Message, "信号設定"); }
        }, 93);
        ok.Location = new(280, 319);
        var cancel = ActionButton("キャンセル", d.Close, 96);
        cancel.Location = new(380, 319);
        d.Controls.AddRange([reset, ok, cancel]);
        d.AcceptButton = ok; d.CancelButton = cancel;
        if (test != null) d.Shown += (_, _) => test(d);
        d.ShowDialog(this);
    }

    void UpdateSignals(Log old, SignalProfile[] options, int index)
    {
        var updated = old.WithProfiles(options);
        if (ReferenceEquals(old, updated)) return;
        var other = firstLog.Log == old && secondLog.Log != null ?
            (ReferenceEquals(secondLog.Log, old) ? updated : secondLog.Log.WithProfiles(options)) : null;
        int x = xSignal.SelectedIndex, y = ySignal.SelectedIndex, h = frequencySignal.SelectedIndex;
        plot.Data = updated;
        LoadAxes(updated);
        xSignal.SelectedIndex = x; ySignal.SelectedIndex = y; frequencySignal.SelectedIndex = h;
        FilterSignals(index);
        if (query != null) ShowHits();
        if (other != null)
        {
            settingUp = true;
            try
            {
                firstLog.LoadLog(updated, source, firstLog.Selected.ToArray());
                secondLog.LoadLog(other, secondLog.PathName, secondLog.Selected.ToArray());
            }
            finally { settingUp = false; }
            RefreshComparison();
        }
        if (tabs.SelectedTab == summary) Statistics();
        plot.Invalidate(); route.Invalidate(); scatter.Invalidate(); histogram.Invalidate();
        ReadValues();
    }
}
