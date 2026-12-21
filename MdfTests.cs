namespace VehicleViewer;

partial class Viewer
{
    static void MdfTests(Viewer v, Action<bool, string> check, Action<Form, string> shot)
    {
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
        var folder = Environment.GetEnvironmentVariable("VIEWER_MDF_FIXTURES");
        if (folder == null) return;
        foreach (var version in new[] { "400", "410", "420" })
        {
            var other = Log.Read(Path.Combine(folder, "external" + version + ".mf4"));
            check(other.X.SequenceEqual(log.X) && other.Signals[0].Values.SequenceEqual(speed.Values) && other.Signals[1].Values.SequenceEqual(flag.Values), "external " + version);
        }
        try { Log.Read(Path.Combine(folder, "external330.mdf")); throw new Exception("Expected rejection of MDF3"); }
        catch (InvalidDataException ex) when (ex.Message.Contains("MDF 3")) { }
    }
}
