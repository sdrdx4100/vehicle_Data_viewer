using System.Globalization;
using Mdf4Net;

// Each group stores its native sample times and their positions in the shared timeline.
record SampleClock(double[] Times, int[] Rows)
{
    public int LowerBound(int row)
    {
        int i = Array.BinarySearch(Rows, row);
        return i < 0 ? ~i : i;
    }
}

partial record Signal
{
    public SampleClock? Clock { get; init; }
    public string Description { get; init; } = "";
    public int Row(int nativeIndex) => Clock?.Rows[nativeIndex] ?? nativeIndex;
    public int LowerBound(int row) => Clock?.LowerBound(row) ?? row;
    public double Exact(int row)
    {
        int i = LowerBound(row);
        return i < Values.Length && Row(i) == row ? Values[i] : double.NaN;
    }
    // Use the last observation only inside the channel's measured span.
    public double At(int row)
    {
        if (Clock == null) return Values[row];
        if (row < Clock.Rows[0] || row > Clock.Rows[^1]) return double.NaN;
        return Values[LowerBound(row + 1) - 1];
    }
    public double this[int row] => At(row);
}

partial record Log
{
    public const string DemoMdf = "sample://demo.mf4";
    public const string FileFilter = "計測ログ|*.csv;*.tsv;*.txt;*.mf4;*.mdf|ASAM MDF 4|*.mf4;*.mdf|テキストログ|*.csv;*.tsv;*.txt|すべてのファイル|*.*";
    public string? MdfVersion { get; init; }
    public bool IsMdf => MdfVersion != null;
    public int Excluded { get; init; }
    public string Cell(int row, int col)
    {
        if (!IsMdf) return Rows[row][col];
        if (col == 0) return X[row].ToString("R", CultureInfo.InvariantCulture);
        var signal = Signals[col - 1];
        double value = (signal.Original ?? signal).Exact(row);
        return double.IsFinite(value) ? value.ToString("R", CultureInfo.InvariantCulture) : "";
    }
    public static bool IsMeasurement(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mf4" or ".mdf";
}

static class MdfReader
{
    public static Log Read(string path, Func<string[], bool[]?>? select = null)
    {
        using Stream stream = path == Log.DemoMdf ? typeof(Log).Assembly.GetManifestResourceStream("demo.mf4")! : File.OpenRead(path);
        {
            Span<byte> signature = stackalloc byte[12];
            if (stream.Read(signature) != 12 || !(signature.StartsWith("MDF     "u8) || signature.StartsWith("UnFinMF "u8)))
                throw new InvalidDataException("ASAM MDF ファイルのヘッダーを確認できません。");
            if (signature[8] != '4') throw new InvalidDataException("MDF 4 系のみに対応しています。MDF 3 以前は CSV または MF4 に変換してください。");
        }
        stream.Position = 0;
        using var file = Mdf4File.Open(stream, true);
        var list = new List<(Mdf4Channel channel, string label)>();
        int excluded = 0;
        var names = new HashSet<string>(StringComparer.Ordinal) { "Time [s]" };
        foreach (var group in file.ChannelGroups)
        {
            foreach (var c in group.Channels)
            {
                if (c.ChannelType is Mdf4ChannelType.Master or Mdf4ChannelType.VirtualMaster) continue;
                if (group.IsBusEvent || group.IsVariableLengthSignalData || group.ResolvedMasterChannel?.SyncType != Mdf4SyncType.Time ||
                   !c.IsNumeric || c.IsArray || c.ChannelType != Mdf4ChannelType.FixedLength)
                {
                    excluded++; continue;
                }
                string raw = string.IsNullOrWhiteSpace(c.Name) ? "信号" : c.Name.Trim();
                string unit = string.IsNullOrWhiteSpace(c.Unit) ? "" : $" [{c.Unit.Trim()}]";
                string label = raw + unit;
                for (int n = 2; !names.Add(label); n++) label = $"{raw} #{n}{unit}";
                list.Add((c, label));
            }
        }
        if (list.Count == 0) throw new InvalidDataException("読み込める時刻付きの数値信号がありません。CAN 生フレームや文字列は対象外です。");
        bool[]? chosen = select?.Invoke(list.Select(c => c.label).ToArray());
        if (select != null && chosen == null) throw new OperationCanceledException();
        var data = new List<(string label, double[] values, double[] times, string description)>();
        var clocks = new Dictionary<Mdf4ChannelGroup, double[]>();
        foreach (var (channel, label) in list.Where((item, i) => chosen == null || chosen[i]))
        {
            var group = channel.ChannelGroup;
            if (!clocks.TryGetValue(group, out var times))
            {
                times = group.ReadTimestamps();
                string unit = group.ResolvedMasterChannel!.Unit?.Trim().ToLowerInvariant() ?? "";
                double factor = unit switch
                {
                    "" or "s" or "sec" or "second" or "seconds" => 1,
                    "ms" => 1e-3,
                    "us" or "µs" or "μs" => 1e-6,
                    "ns" => 1e-9,
                    _ => throw new InvalidDataException($"未対応の時刻単位です。{unit} ({label})")
                };
                for (int i = 0; i < times.Length; i++)
                {
                    times[i] *= factor;
                    if (!double.IsFinite(times[i]) || (i > 0 && times[i] <= times[i - 1]))
                        throw new InvalidDataException($"時刻に欠損、重複または逆転があります。{label}  サンプル {i + 1}");
                }
                clocks.Add(group, times);
            }
            if (times.Length == 0) { excluded++; continue; }
            var values = channel.ReadDoubles();
            if (values.Length != times.Length) throw new InvalidDataException($"時刻とデータの件数が一致しません。{label}");
            data.Add((label, values, times, channel.Comment ?? ""));
        }
        if (data.Count == 0) throw new InvalidDataException("選択した信号にサンプルがありません。");
        var x = clocks.Count == 1 ? (double[])clocks.Values.First().Clone()
            : clocks.Values.SelectMany(t => t).Distinct().Order().ToArray();
        var mappings = new Dictionary<double[], SampleClock>();
        double origin = x[0];
        foreach (var times in clocks.Values)
        {
            var indices = new int[times.Length];
            for (int i = 0; i < times.Length; i++)
            {
                indices[i] = times.Length == x.Length ? i : Array.BinarySearch(x, times[i]);
                times[i] -= origin;
            }
            mappings[times] = new(times, indices);
        }
        for (int i = 0; i < x.Length; i++) x[i] -= origin;
        var signals = data.Select(d => new Signal(d.label, d.values) { Clock = mappings[d.times], Description = d.description }).ToList();
        string[] headers = ["Time [s]", .. signals.Select(s => s.Name)];
        return new Log(headers, [], x, "経過時間 [s]", signals) { MdfVersion = file.VersionText, TimeColumn = 0, Excluded = excluded };
    }
}
