using Microsoft.VisualBasic.FileIO;
using System.Globalization;
using System.Text;



partial record Log(string[] Headers, List<string[]> Rows, double[] X, string Axis, List<Signal> Signals)
{
    static double Number(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
        && double.IsFinite(n) ? n : double.NaN;

    public const string Demo = "sample://demo.csv";
    public const string Demo64 = "sample://demo64.csv";

    public static Log Read(string path)
    {
        if (IsMeasurement(path)) return MdfReader.Read(path);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string content;
        if (path is Demo or Demo64)
        {
            using var stream = typeof(Log).Assembly.GetManifestResourceStream(Path.GetFileName(path))
                ?? throw new InvalidDataException("サンプルが見つかりません。");
            using var sample = new StreamReader(stream, Encoding.UTF8);
            content = sample.ReadToEnd();
        }
        else
        {
            try { content = File.ReadAllText(path, new UTF8Encoding(false, true)); }
            catch (DecoderFallbackException) { content = File.ReadAllText(path, Encoding.GetEncoding(932)); }
        }

        using var reader = new TextFieldParser(new StringReader(content));
        var first = content.Split('\n', 2)[0];
        reader.SetDelimiters(new[] { ",", "\t", ";" }.MaxBy(s => first.Count(c => c == s[0]))!);
        var headers = reader.ReadFields() ?? throw new InvalidDataException("ファイルが空です。");
        var rows = new List<string[]>();
        while (!reader.EndOfData)
        {
            var r = reader.ReadFields()!;
            if (r.Length != headers.Length)
                throw new InvalidDataException($"データ {rows.Count + 1} 行目の列数が一致しません。");
            rows.Add(r);
        }
        if (rows.Count < 1) throw new InvalidDataException("見出しと1行以上のデータが必要です。");
        return Create(headers, rows);
    }

    public int TimeColumn { get; init; } = -1;
    public int Unit { get; init; }
    public string Suffix => TimeColumn < 0 ? "行" : "秒";
    public static Log Create(string[] headers, List<string[]> rows, int? column = null, int unit = 0)
    {
        int time = column ?? Array.FindIndex(headers, h => new[] { "time", "date", "elapsed", "経過時間", "秒", "時間", "時刻", "日時", "t [", "t(" }
            .Any(prefix => h.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) || h is "t" or "T");
        double[] x = Enumerable.Range(1, rows.Count).Select(i => (double)i).ToArray();
        string axis = "サンプル番号";
        if (time >= 0)
        {
            var values = rows.Select(r => Number(r[time])).ToArray();
            var name = headers[time].ToLowerInvariant();
            double factor = unit switch
            {
                1 => 1,
                2 => .001,
                3 => .000001,
                _ => name.Contains("ms") || name.Contains("ミリ秒") ? .001 :
                   name.Contains("us") || name.Contains("µs") || name.Contains("μs") ? .000001 : 1
            };
            if (values.Any(double.IsNaN))
            {
                var dates = rows.Select(r => DateTimeOffset.TryParse(r[time], out var dt) ? dt : (DateTimeOffset?)null).ToArray();
                values = dates.Select(d => (d - dates[0])?.TotalSeconds ?? double.NaN).ToArray();
            }
            else
            {
                double origin = values[0];
                for (int i = 0; i < values.Length; i++) values[i] = (values[i] - origin) * factor;
            }
            if (values.All(double.IsFinite) && (values.Length == 1 || values[^1] > 0) && values.Zip(values.Skip(1)).All(p => p.First <= p.Second))
            {
                x = values;
                axis = $"経過秒（{headers[time]} 起点）";
            }
            else if (column != null) throw new InvalidDataException("時刻には欠損のない昇順の数値または日時を指定してください。");
            else { time = -1; axis = "サンプル番号（時刻列を要確認）"; }
        }
        List<Signal> signals = [];
        for (int i = 0; i < headers.Length; i++)
        {
            if (i == time) continue;
            var data = rows.Select(r => Number(r[i])).ToArray();
            if (data.Any(double.IsFinite)) signals.Add(new(headers[i], data));
        }
        if (signals.Count == 0) throw new InvalidDataException("表示できる数値列がありません。");
        return new(headers, rows, x, axis, signals) { TimeColumn = time, Unit = unit };
    }
}
