namespace VehicleViewer;

partial class Viewer
{
    int laneHeight = 86;
    void BuildScope()
    {
        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        plot.Dock = DockStyle.Top;
        panel.Controls.Add(plot);
        panel.SizeChanged += (_, _) => plot.Height = Math.Max(panel.ClientSize.Height, plot.MinimumSize.Height);

        var nav = new Timeline(plot);
        var strip = new ToolStrip
        {
            Dock = DockStyle.Top,
            GripStyle = ToolStripGripStyle.Hidden,
            RenderMode = ToolStripRenderMode.System,
            BackColor = Color.FromArgb(247, 250, 254),
            Font = Font,
            Padding = new(3, 2, 0, 2)
        };
        ToolStripButton Add(string text, string hint, Action action)
        {
            var item = new ToolStripButton(text) { ToolTipText = hint, Padding = new(3, 2, 3, 2) };
            item.Click += (_, _) => action();
            strip.Items.Add(item);
            return item;
        }
        Add("戻る", "直前の表示範囲に戻す", plot.Previous);
        Add("全範囲", "F5", Full);
        Add("＋ 拡大", "表示幅を半分にする", () => plot.ScaleTime(.5));
        Add("－ 縮小", "表示幅を倍にする", () => plot.ScaleTime(2));
        Add("◀", "半画面前へ", () => plot.ShiftTime(-.5));
        Add("▶", "半画面後へ", () => plot.ShiftTime(.5));
        strip.Items.Add(new ToolStripSeparator());
        var fix = Add("縦軸固定", "全区間の最小値と最大値を使用", () => { plot.FixedScale = !plot.FixedScale; plot.Invalidate(); });
        fix.CheckOnClick = true;
        var follow = Add("カーソル追従", "マウスの位置で全信号の B 値を更新", () => plot.Follow = !plot.Follow);
        follow.CheckOnClick = true;
        var size = new ToolStripComboBox { AutoSize = false, Width = 82, DropDownStyle = ComboBoxStyle.DropDownList };
        size.Items.AddRange(["狭い", "標準", "広い"]);
        size.SelectedIndex = 1;
        size.SelectedIndexChanged += (_, _) => { laneHeight = new[] { 65, 86, 180 }[size.SelectedIndex]; RefreshSignals(); };
        strip.Items.Add(new ToolStripLabel("波形高さ"));
        strip.Items.Add(size);
        strip.Items.Add(new ToolStripSeparator());
        strip.Items.Add(new ToolStripLabel("時刻 / 行"));
        var time = new ToolStripTextBox { AutoSize = false, Width = 85, ToolTipText = "経過秒または行番号を入力" };
        void Seek()
        {
            if (plot.Data is not { } log) return;
            if (!double.TryParse(time.Text, out var t) || !double.IsFinite(t) || t < log.X[0] || t > log.X[^1])
            {
                MessageBox.Show(this, $"{log.X[0]} ～ {log.X[^1]} {log.Suffix} の値を入力してください。", "指定位置へ移動"); return;
            }
            plot.Seek(t);
            time.Text = log.X[plot.CursorRow].ToString("G10");
        }
        time.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { Seek(); e.SuppressKeyPress = true; } };
        strip.Items.Add(time);
        Add("移動", "指定時刻または行番号へ移動", Seek);
        strip.Items.Add(new ToolStripSeparator());
        Add("重ね合わせ", "表示ページの全信号を同じ縦軸に重ねる", OverlayPage);
        chart.Controls.Add(panel);
        chart.Controls.Add(nav);
        chart.Controls.Add(strip);
    }
}
