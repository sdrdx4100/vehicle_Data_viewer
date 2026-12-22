using System.Globalization;
using System.Text.RegularExpressions;

partial record Log
{
    static readonly string[] TimeNames = ["time", "date", "elapsed", "経過時間", "秒", "時間", "時刻", "日時",
        "測定時刻", "計測時刻", "記録時刻", "タイムスタンプ", "経過秒", "日付", "t [", "t[", "t(", "t ("];
    static int Priority(string header)
    {
        string h = header.Trim().ToLowerInvariant();
        if (h is "date" or "日付") return 2;
        if (h == "t" || TimeNames.Any(n => h.StartsWith(n, StringComparison.Ordinal))) return 0;
        return h.Contains("時刻") || h.Contains("日時") || Regex.IsMatch(h, @"\btime\b|_time\b") ? 1 : 3;
    }

    static (int Column, double[] Values, string Label) TimeAxis(string[] headers, List<string[]> rows, int? column, int unit)
    {
        if (column is < -1 || column >= headers.Length) throw new InvalidDataException("時刻列が範囲外です。");
        IEnumerable<int> candidates = column switch
        {
            -1 => [],
            int index => [index],
            null => Enumerable.Range(0, headers.Length).Select(i => (i, rank: Priority(headers[i])))
                .Where(item => item.rank < 3).OrderBy(item => item.rank).Select(item => item.i)
        };
        double[] x = new double[rows.Count];
        string? warning = null;
        foreach (int c in candidates)
        {
            string name = headers[c];
            string? error = FillTime(rows, c, Scale(name, unit), x);
            if (error == null) return (c, x, $"経過秒（{name} 起点）");
            warning ??= $"{name}：{error}";
            if (column.HasValue) throw new InvalidDataException(warning);
        }
        for (int i = 0; i < x.Length; i++) x[i] = i + 1;
        return (-1, x, warning == null ? "サンプル番号" : $"行番号（{warning}）");
    }

    static double Scale(string header, int unit)
    {
        string h = header.ToLowerInvariant();
        return unit switch
        {
            1 => 1, 2 => 1e-3, 3 => 1e-6, 4 => 1e-9, 5 => 86400,
            _ when h.Contains("ミリ秒") || h.Contains("ms") => 1e-3,
            _ when h.Contains("マイクロ秒") || h.Contains("us") || h.Contains("µs") || h.Contains("μs") => 1e-6,
            _ when h.Contains("ナノ秒") || Regex.IsMatch(h, @"(?:^|[^a-z])ns(?:$|[^a-z])") => 1e-9,
            _ => 1
        };
    }

    static string? FillTime(List<string[]> rows, int c, double scale, double[] x)
    {
        string first = rows[0][c].Trim();
        bool numeric = double.IsFinite(Number(first));
        bool clock = !numeric && Clock(first, out _);
        double origin = Number(first);
        long a = 0;
        bool precise = numeric && Math.Abs(origin) >= 1e12 && long.TryParse(first, out a);
        long start = 0, previous = 0, days = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            string value = rows[i][c].Trim();
            if (value.Length == 0) return $"データ{i+1}行目が空欄";
            if (numeric)
            {
                // Subtract large integer timestamps before rounding to binary64.
                if (precise && long.TryParse(value, out long b))
                    x[i] = (double)((decimal)b - a) * scale;
                else x[i] = (Number(value) - origin) * scale;
            }
            else
            {
                long ticks;
                if (clock && Clock(value, out ticks))
                {
                    if (previous < TimeSpan.TicksPerDay && previous - ticks > TimeSpan.TicksPerDay / 2)
                        days += TimeSpan.TicksPerDay;
                    previous = ticks;
                    ticks += days;
                }
                else if (!clock && !double.IsFinite(Number(value)) && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out var date))
                    ticks = date.UtcTicks;
                else return $"データ{i+1}行目の時刻形式が不正";
                if (i == 0) start = ticks;
                x[i] = (ticks - start) / (double)TimeSpan.TicksPerSecond;
            }
            if (!double.IsFinite(x[i])) return $"データ{i+1}行目の数値が不正";
            if (i > 0 && x[i] < x[i-1]) return $"データ{i+1}行目で時刻が逆転";
        }
        return x.Length > 1 && x[^1] == 0 ? "すべて同じ時刻" : null;
    }

    // Clock-only data can cross midnight. Durations may also exceed 24 hours.
    static bool Clock(ReadOnlySpan<char> s, out long ticks)
    {
        ticks = 0;
        int sep = s.IndexOf(':');
        if (sep < 1 || !uint.TryParse(s[..sep], out uint h) || h > 10000000) return false;
        s = s[(sep+1)..];
        int end = s.IndexOf(':');
        if (!uint.TryParse(end < 0 ? s : s[..end], out uint m) || m >= 60) return false;
        ticks = (h * 60L + m) * TimeSpan.TicksPerMinute;
        if (end < 0) return true;
        s = s[(end+1)..];
        int point = s.IndexOfAny('.', ',');
        if (!uint.TryParse(point < 0 ? s : s[..point], out uint sec) || sec >= 60) return false;
        ticks += sec * TimeSpan.TicksPerSecond;
        if (point < 0) return true;
        s = s[(point+1)..];
        if (s.Length is < 1 or > 9) return false;
        long weight = TimeSpan.TicksPerSecond;
        foreach (char digit in s)
        {
            if (!char.IsAsciiDigit(digit)) return false;
            weight /= 10;
            ticks += (digit - '0') * weight;
        }
        return true;
    }
}
