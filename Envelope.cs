partial class TraceView
{
    // For dense recordings keep the first, min, max and last sample per pixel
    // in chronological order. Statistics always use all source samples.
    internal record Envelope(int Start, int End, int Width, double Low, double High, double Sum, int Count, int[] Indices);
    readonly Dictionary<Signal, Envelope> envelopes = [];
    internal Envelope Samples(Signal signal)
    {
        if (envelopes.TryGetValue(signal, out var old) && (old.Start, old.End, old.Width) == (left, right, Span)) return old;
        double[] v = signal.Values;
        double lo = double.PositiveInfinity, hi = double.NegativeInfinity, total = 0;
        int count = 0, first = -1, min = -1, max = -1, column = -1;
        List<int> indices = [];
        void Finish(int last)
        {
            if (first < 0) return;
            indices.Add(first);
            int earlier = Math.Min(min, max), later = Math.Max(min, max);
            if (earlier > first && earlier < last) indices.Add(earlier);
            if (later > earlier && later < last) indices.Add(later);
            if (last > first) indices.Add(last);
            first = -1;
        }
        int end = signal.LowerBound(right + 1);
        for (int i = signal.LowerBound(left); i < end; i++)
        {
            if (!double.IsFinite(v[i]))
            {
                Finish(i - 1);
                if (indices.Count > 0 && indices[^1] != -1) indices.Add(-1);
                continue;
            }
            lo = Math.Min(lo, v[i]); hi = Math.Max(hi, v[i]); total += v[i]; count++;
            int px = (int)Pixel(signal.Row(i));
            if (px != column) Finish(i - 1);
            if (first < 0) { first = min = max = i; column = px; }
            if (v[i] < v[min]) min = i;
            if (v[i] > v[max]) max = i;
        }
        Finish(end - 1);
        return envelopes[signal] = new(left, right, Span, lo, hi, total, count, indices.ToArray());
    }
}
