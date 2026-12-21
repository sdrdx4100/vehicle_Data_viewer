namespace VehicleViewer;

partial class Viewer
{
    static void MdfTests(Viewer v, Action<bool, string> check, Action<Form, string> shot)
    {
        var picked = v.PickMdfChannels(Log.Demo3, ["Speed [km/h]", "Flag"], d =>
        {
            d.Controls.OfType<TextBox>().Single().Text = "sp*d km | xyz";
            d.Controls.OfType<Button>().Single(b => b.Text == "一致のみ").PerformClick();
            ((Button)d.AcceptButton!).PerformClick();
        });
        check(picked != null && picked.SequenceEqual([true, false]), "MDF filter only matches");
        var log = MdfReader.Read(Log.DemoMdf, names => v.PickMdfChannels(Log.DemoMdf, names, d =>
        {
            shot(d, "mf4-selection");
            ((Button)d.AcceptButton!).PerformClick();
        }));
        check(log.IsMdf && log.Signals.Count == 2 && log.X.Length == 106, "MF4 groups");
        var speed = log.Signals[0];
        var flag = log.Signals[1];
        check(speed.Name == "Speed [km/h]" && speed.Values.Length == 101 && speed.Values[10] == 7, "MF4 physical conversion");
        check(flag.Values.Length == 5 && Math.Abs(flag.Clock!.Times[0] - .05) < 1e-8, "MF4 native time");
        check(double.IsNaN(flag.At(0)) && double.IsNaN(flag.At(105)) && flag.At(31) == 1, "MF4 bounded hold");
        check(log.Cell(0, 2) == "" && log.Cell(1, 1) == "" && log.Cell(1, 2) == "0", "MF4 sparse table");
        v.Install(log, Log.DemoMdf);
        v.find.Text = "Wheel speed";
        check(v.signals.RowCount == 1, "MDF description filter");
        v.find.Clear();
        v.plot.Seek(3);
        shot(v, "mf4");
        check(v.plot.Samples(flag).Count == 5 && v.plot.Samples(speed).Count == 101, "MF4 envelopes");
        v.tabs.SelectedTab = v.summary;
        check((double)v.stats.Rows[1].Cells[6].Value! == 5 && (double)v.stats.Rows[1].Cells[7].Value! == 0, "MF4 stats");
        v.tabs.SelectedIndex = 6;
        v.frequencySignal.SelectedIndex = 1;
        v.histogram.Refresh();
        check(v.histogram.Counts.Sum() == 5, "MF4 histogram");
        v.tabs.SelectedIndex = 5;
        v.scatter.Refresh();
        v.tabs.SelectedTab = v.comparison;
        v.Position(3);
        check(v.traces[1].Nearest(3) == 1 && v.traces[0].Nearest(3) == 30, "MF4 compare");
        v.tabs.SelectedIndex = 0;
        v.query = new([new(0, ">=", 17), new(1, "=", 1)], true, .25, .25, 1);
        v.ShowHits();
        var w = v.hits.Single();
        check(log.X[w.Start] == 3 && log.X[w.End] == 6, "MF4 query");
        var output = Path.GetTempFileName();
        try
        {
            Query.Export(output, log, w);
            var saved = Log.Read(output);
            check(saved.Rows.Count == w.Last - w.First + 1 && saved.Rows.Count(r => r[2] != "") == 2, "MF4 CSV");
        }
        finally { File.Delete(output); }
        check(BatchLine.Analyze(v.Snapshot(), Log.DemoMdf).Single().Index == 1, "MF4 batch");
        var subset = MdfReader.Read(Log.DemoMdf, _ => [false, true]);
        check(subset.Signals.Count == 1 && subset.X.Length == 5, "MF4 selective read");
        var limited = v.Snapshot() with { MdfChannels = ["Flag"] };
        check(limited.ReadForBatch(Log.DemoMdf).X.Length == 5, "batch respects selected channels");
        var mapped = log.WithProfiles([new("Flag", "Switch", "", 2, 1, 0)]);
        check(double.IsNaN(mapped.Signals[1].At(1)) && mapped.Signals[1].At(31) == 3, "profile keeps native time");
        using (var license = typeof(Log).Assembly.GetManifestResourceStream("Mdf4Net-LICENSE.txt")) check(license != null, "license included");
        void CompareMdf3(string path)
        {
            var m = Log.Read(path);
            check(m.MdfVersion!.StartsWith("3.") && m.X.SequenceEqual(log.X) && m.Headers.SequenceEqual(log.Headers)
                && m.Signals[0].Values.SequenceEqual(speed.Values) && m.Signals[1].Values.SequenceEqual(flag.Values), "MDF 3 parity " + path);
        }
        CompareMdf3(Log.Demo3);
        check(limited.ReadForBatch(Log.Demo3).X.Length == 5, "MDF 3 selection");
        check(BatchLine.Analyze(v.Snapshot(), Log.Demo3).Single().Index == 1, "MDF 3 batch");
        // Repack the two demo groups as interleaved records with leading/trailing IDs.
        using var source = typeof(Log).Assembly.GetManifestResourceStream("demo.mdf")!;
        byte[] bytes = new byte[source.Length];
        source.ReadExactly(bytes);
        int Address(int offset) => BitConverter.ToInt32(bytes, offset);
        void Put(int offset, int value) => BitConverter.GetBytes(value).CopyTo(bytes, offset);
        int dg = Address(68), dg2 = Address(dg + 4);
        int cg = Address(dg + 8), cg2 = Address(dg2 + 8);
        int first = Address(dg + 16), second = Address(dg2 + 16);
        Put(dg + 4, 0);
        Put(dg + 16, bytes.Length);
        Put(cg + 4, cg2);
        bytes[80] = 1;
        bytes[dg + 20] = bytes[dg + 22] = 2;
        bytes[cg + 16] = 1;
        bytes[cg2 + 16] = 2;
        using var mixed = new MemoryStream();
        mixed.Write(bytes);
        for (int i = 0; i <= 100; i++)
        {
            mixed.WriteByte(1);
            mixed.Write(bytes, first + i * 10, 10);
            mixed.WriteByte(1);
            if (i % 20 != 0 || i == 100) continue;
            mixed.WriteByte(2);
            mixed.Write(bytes, second + i / 20 * 9, 9);
            mixed.WriteByte(2);
        }
        string dat = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".dat");
        try
        {
            File.WriteAllBytes(dat, mixed.ToArray());
            CompareMdf3(dat);
            check(limited.ReadForBatch(dat).X.Length == 5, "MDF 3 interleaved selection");
            mixed.SetLength(mixed.Length - 1);
            File.WriteAllBytes(dat, mixed.ToArray());
            try { Log.Read(dat); throw new Exception("Expected truncated MDF rejection"); }
            catch (InvalidDataException) { }
        }
        finally { File.Delete(dat); }
        var folder = Environment.GetEnvironmentVariable("VIEWER_MDF_FIXTURES");
        if (folder == null) return;
        foreach (var version in new[] { "400", "410", "420" })
        {
            var other = Log.Read(Path.Combine(folder, "external" + version + ".mf4"));
            check(other.X.SequenceEqual(log.X) && other.Signals[0].Values.SequenceEqual(speed.Values) && other.Signals[1].Values.SequenceEqual(flag.Values), "external " + version);
        }
        foreach (var path in Directory.GetFiles(folder, "external3*.mdf")) CompareMdf3(path);
        string numeric = Path.Combine(folder, "numeric.mdf");
        if (File.Exists(numeric))
        {
            var numbers = Log.Read(numeric);
            check(numbers.Signals.Count == 4 && numbers.Signals.All(s => s.Name.EndsWith("1234567890")
                && s.Values.SequenceEqual(new double[] { -1200, -1, 0, 10 })), "MDF 3 signed/float byte order and long names");
        }
    }
}
