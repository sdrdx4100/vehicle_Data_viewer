using System.Text;

record Rule(int Index, string Op, double Value)
{
    public bool Match(Log log, int row)
    {
        double x = log.Signals[Index].At(row);
        return double.IsFinite(x) && Op switch
        {
            ">=" => x >= Value,
            "<=" => x <= Value,
            ">" => x > Value,
            "<" => x < Value,
            "=" => x == Value,
            "!=" => x != Value,
            _ => false
        };
    }
}
record Window(int Start, int End, int First, int Last);
record Query(List<Rule> Rules, bool All, double Before, double After, double Duration)
{
    public List<Window> Search(Log data)
    {
        List<Window> hits = [];
        var x = data.X;
        int start = -1, first = 0, last = 0;
        for (int i = 0; i <= x.Length; i++)
        {
            bool match = i < x.Length && (All ? Rules.All(r => r.Match(data, i)) : Rules.Any(r => r.Match(data, i)));
            if (match && start < 0) start = i;
            if (match || start < 0) continue;
            int end = i - 1;
            if (x[end] - x[start] + 1e-9 >= Duration)
            {
                while (first < start && x[first] < x[start] - Before - 1e-9) first++;
                last = Math.Max(last, end);
                while (last + 1 < x.Length && x[last + 1] <= x[end] + After + 1e-9) last++;
                hits.Add(new(start, end, first, last));
            }
            start = -1;
        }
        return hits;
    }

    public static void Export(string path, Log log, Window hit)
    {
        static string Line(string[] fields) => string.Join(",", fields.Select(s => "\"" + s.Replace("\"", "\"\"") + "\""));
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        writer.WriteLine(Line(log.Headers));
        for (int i = hit.First; i <= hit.Last; i++) writer.WriteLine(Line(log.IsMdf ? Enumerable.Range(0, log.Headers.Length).Select(c => log.Cell(i, c)).ToArray() : log.Rows[i]));
    }
}
