using ExcelDataReader;
using System.Globalization;
using System.Text;

partial record Log
{
    public string? Sheet { get; init; }
    public static bool IsExcel(string path) => Path.GetExtension(path).ToLowerInvariant() is ".xlsx" or ".xlsm" or ".xls" or ".xlsb";

    static string ExcelCell(object? value) => value switch
    {
        null => "",
        bool flag => flag ? "1" : "0",
        DateTime d when d.Date == new DateTime(1899, 12, 31) || d.Date == new DateTime(1899, 12, 30)
            => d.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture),
        TimeSpan span => $"{(long)span.TotalHours}:{span:mm\\:ss\\.fffffff}",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? ""
    };

    public static Log ReadExcel(string path, Func<string[], string>? select = null, string? sheet = null)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var book = ExcelReaderFactory.CreateReader(input);
        if (book.ResultsCount == 0) throw new InvalidDataException("シートがありません。");
        if (select != null && book.ResultsCount > 1)
        {
            List<string> names = [];
            do { names.Add(book.Name); } while (book.NextResult());
            sheet = select(names.ToArray());
            book.Reset();
        }
        while (sheet != null && book.Name != sheet)
            if (!book.NextResult()) throw new InvalidDataException($"シート「{sheet}」がありません。");

        string[]? headers = null;
        List<string[]> rows = [];
        while (book.Read())
        {
            int width = book.FieldCount;
            while (width > 0 && book.IsDBNull(width - 1)) width--;
            if (width == 0) continue;
            if (headers != null && width > headers.Length)
                throw new InvalidDataException($"シート「{book.Name}」の {book.Depth + 1} 行目に見出しのない列があります。");
            string[] row = new string[headers?.Length ?? width];
            for (int i = 0; i < row.Length; i++) row[i] = i < width ? ExcelCell(book.GetValue(i)) : "";
            if (row.All(string.IsNullOrEmpty)) continue;
            if (headers == null)
            {
                headers = row;
                var used = new HashSet<string>();
                for (int i = 0; i < row.Length; i++)
                {
                    string name = row[i].Length == 0 ? $"列{i+1}" : row[i];
                    row[i] = name;
                    for (int n = 2; !used.Add(row[i]); n++) row[i] = $"{name} #{n}";
                }
            }
            else rows.Add(row);
        }
        if (headers == null || rows.Count == 0) throw new InvalidDataException($"シート「{book.Name}」に見出しとデータが必要です。");
        return Create(headers, rows) with { Sheet = book.Name };
    }
}
