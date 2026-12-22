using System.Text.Json;

namespace VehicleViewer;

record Threshold(string Signal, string Op, double Value);
record LayoutSpec(int Version, string? Time, int Unit, string? Latitude, string? Longitude, string? Altitude,
    string[] Visible, string[] Steps, Threshold[] Conditions, bool All, double Before, double After, double Duration)
{
    public string[]? MdfChannels { get; init; }
    public string? ExcelSheet { get; init; }
    public Log ReadForBatch(string path)
    {
        if (Log.IsExcel(path)) return Log.ReadExcel(path, sheet: ExcelSheet);
        if (!Log.IsMeasurement(path) || MdfChannels == null) return Log.Read(path);
        var wanted = MdfChannels.ToHashSet(StringComparer.Ordinal);
        return MdfReader.Read(path, names => names.Select(wanted.Contains).ToArray());
    }
    public SignalProfile[] Profiles { get; init; } = [];
    public SignalSet[] Groups { get; init; } = [];
    public string? Pinned { get; init; }
    public int PageMode { get; init; }
    public string? XSignal { get; init; }
    public string? YSignal { get; init; }
    public string? HistogramSignal { get; init; }
    public int Bins { get; init; } = 20;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    public static LayoutSpec Read(string path) => JsonSerializer.Deserialize<LayoutSpec>(File.ReadAllText(path), Json)
        ?? throw new InvalidDataException("設定が空です。");

    public (Log Log, Query? Query) Bind(Log input)
    {
        if (Groups == null || Groups.Any(g => g == null || g.Signals == null || string.IsNullOrWhiteSpace(g.Name)) || PageMode is < 0 or > 3 || Bins is < 2 or > 100 || Version != 1 || Unit is < 0 or > 5 || new[] { Before, After, Duration }.Any(x => x < 0 || x > 100000000)
            || Conditions == null || Visible == null || Steps == null)
            throw new InvalidDataException("解析設定のバージョンまたは項目が不正です。");
        int time = -1;
        if (Time != null)
        {
            time = Array.IndexOf(input.Headers, Time);
            if (time < 0 || input.Headers.Count(h => h == Time) != 1) throw new InvalidDataException($"時刻列が未検出または重複しています。 {Time}");
        }
        if (input.IsMdf && (time != 0 || Unit != 0)) throw new InvalidDataException("MDF の時刻軸は固定です。MDF で保存した解析設定を使用してください。");
        var log = input.TimeColumn == time && input.Unit == Unit ? input : Log.Create(input.Headers, input.Rows, time, Unit) with { Sheet = input.Sheet };
        log = log.WithProfiles(Profiles);
        List<Rule> rules = [];
        foreach (var c in Conditions)
        {
            if (c.Op is not (">" or "<" or ">=" or "<=" or "=" or "!=")) throw new InvalidDataException("比較演算子が不正です。");
            int i = log.Signals.FindIndex(s => s.Column == c.Signal);
            if (i < 0 || log.Headers.Count(h => h == c.Signal) != 1) throw new InvalidDataException($"条件列が欠損・重複または数値なしです。 {c.Signal}");
            rules.Add(new(i, c.Op, c.Value));
        }
        return (log, rules.Count == 0 ? null : new Query(rules, All, Before, After, Duration));
    }
    public string Description => string.Join(All ? "  AND  " : "  OR  ", Conditions.Select(c => $"{Profiles.FirstOrDefault(p => p.Column == c.Signal)?.DisplayName ?? c.Signal} {c.Op} {c.Value}"));
}

partial class Viewer
{
    LayoutSpec Snapshot()
    {
        var log = plot.Data!;
        string? Name(int i) => i < 0 ? null : log.Signals[i].Column;
        return new(1, log.TimeColumn < 0 ? null : log.Headers[log.TimeColumn], log.Unit, Name(route.Lat), Name(route.Lon), Name(route.Alt),
            selected.Select(i => Name(i)!).ToArray(), plot.Steps.Select(i => Name(i)!).ToArray(),
            query?.Rules.Select(r => new Threshold(Name(r.Index)!, r.Op, r.Value)).ToArray() ?? [],
            query?.All ?? true, query?.Before ?? 0, query?.After ?? 0, query?.Duration ?? 0)
        {
            MdfChannels = log.IsMdf ? log.Signals.Select(s => s.Column).ToArray() : null,
            ExcelSheet = log.Sheet,
            Profiles = log.Profiles,
            Groups = sets.ToArray(),
            Pinned = Name(pinned),
            PageMode = pageSize.SelectedIndex,
            XSignal = Name(xSignal.SelectedIndex),
            YSignal = Name(ySignal.SelectedIndex),
            HistogramSignal = Name(frequencySignal.SelectedIndex),
            Bins = (int)bins.Value
        };
    }

    void ApplySpec(LayoutSpec spec, Log input, string path)
    {
        var (log, filter) = spec.Bind(input);
        Install(log, path);
        int Id(string? name) => name == null ? -1 : log.Signals.FindIndex(s => s.Column == name);
        loading = true;
        try
        {
            query = filter;
            (route.Lat, route.Lon, route.Alt) = (Id(spec.Latitude), Id(spec.Longitude), Id(spec.Altitude));
            plot.Steps = spec.Steps.Select(Id).Where(i => i >= 0).ToHashSet();
            selected.Clear();
            selected.AddRange(spec.Visible.Select(Id).Where(i => i >= 0).Distinct());
            if (selected.Count == 0 && spec.Visible.Length > 0) selected.Add(0);
            pinned = Id(spec.Pinned);
            if (!selected.Contains(pinned)) pinned = -1;
            pageSize.SelectedIndex = spec.PageMode;
            sets.Clear(); sets.AddRange(spec.Groups); SetMenu();
            FilterSignals(selected.FirstOrDefault());
            if (Id(spec.XSignal) >= 0) xSignal.SelectedIndex = Id(spec.XSignal);
            if (Id(spec.YSignal) >= 0) ySignal.SelectedIndex = Id(spec.YSignal);
            if (Id(spec.HistogramSignal) >= 0) frequencySignal.SelectedIndex = Id(spec.HistogramSignal);
            bins.Value = spec.Bins;
            RefreshSignals();
            ShowHits();
            ReadValues();
            var missing = spec.Visible.Concat([spec.Latitude, spec.Longitude, spec.Altitude, spec.XSignal, spec.YSignal, spec.HistogramSignal]).Where(n => n != null && Id(n) < 0).Distinct();
            if (missing.Any()) info.Text += "    ｜ 未検出  " + string.Join(", ", missing);
        }
        finally { loading = false; }
    }
    void ConfigFile(bool save)
    {
        if (plot.Data == null) return;
        using FileDialog dialog = save ? new SaveFileDialog { FileName = "解析設定.json" } : new OpenFileDialog();
        dialog.Filter = "解析設定 (*.json)|*.json";
        if (dialog.ShowDialog() != DialogResult.OK) return;
        try
        {
            if (save)
            {
                var spec = Snapshot();
                spec.Bind(plot.Data);
                spec.Save(dialog.FileName);
            }
            else
            {
                var spec = LayoutSpec.Read(dialog.FileName);
                if (!advanced.Checked && spec.Profiles is { Length: > 0 } &&
                    MessageBox.Show(this, "表示名・倍率などの信号設定が含まれます。適用しますか？", "解析設定",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                ApplySpec(spec, plot.Data, source);
            }
            Text = "Vehicle Data Viewer   —   " + Path.GetFileName(dialog.FileName);
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "解析設定"); }
    }
}
