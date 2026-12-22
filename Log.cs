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
        if (IsExcel(path)) return ReadExcel(path);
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
        var first = new StringReader(content).ReadLine() ?? string.Empty;
        reader.SetDelimiters(new[] { ",", "\t", ";" }.MaxBy(s => first.Count(c => c == s[0]))!);
        var headers = reader.ReadFields() ?? throw new InvalidDataException("ファイルが空です。");
        var rows = new List<string[]>();
        while (!reader.EndOfData)
        {
            var r = reader.ReadFields();
            if (r == null) break;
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
        if (rows.Count == 0) throw new InvalidDataException("データ行がありません。");
        var (time, x, axis) = TimeAxis(headers, rows, column, unit);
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
