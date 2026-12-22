namespace VehicleViewer;

partial class Viewer
{
    static void ImportTests(Viewer viewer, Action<bool, string> check)
    {
        var clock = Log.Create(["時刻", "V"], [["23:59:59.900", "1"], ["0:00:00.100", "2"], ["0:00:00.100", "3"]]);
        check(clock.X.SequenceEqual([0, .2, .2]), "midnight and duplicates");
        var dates = Log.Create(["日時", "V"], [["2026/2/3 23:59:59.999", "2"], ["2026/2/4 00:00:00.001", "3"]]);
        check(dates.X[1] == .002, "date milliseconds");
        var alternate = Log.Create(["Time", "計測時刻 [ms]", "V"], [["", "123", "1"], ["?", "223", "2"]]);
        check(alternate.TimeColumn == 1 && alternate.X[1] == .1, "second timestamp candidate");
        var nano = Log.Create(["Timestamp [ns]", "V"], [["1750000000000000000", "1"], ["1750000000000000001", "2"]]);
        check(nano.X[1] == 1e-9, "integer ns precision");
        var serial = Log.Create(["Time", "V"], [["45000", "0"], ["45000.5", "1"]], 0, 5);
        check(serial.X[1] == 43200, "Excel serial days");
        foreach (string invalid in new[] { "", "bad", "-1", "Infinity", "0" })
        {
            var log = Log.Create(["Time", "V"], [["0", "1"], [invalid, "2"]]);
            check(log.TimeColumn < 0 && log.X.SequenceEqual([1, 2]) && log.Rows[1][0] == invalid, "preserve bad timestamps");
            try { Log.Create(log.Headers, log.Rows, 0); throw new Exception("invalid time accepted"); }
            catch (InvalidDataException ex) { check(ex.Message.Contains("Time"), "column error"); }
        }

        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xlsx");
        try
        {
            using (var sample = typeof(Log).Assembly.GetManifestResourceStream("demo.xlsx")!)
            using (var target = File.Create(path)) sample.CopyTo(target);
            var sheet = Log.ReadExcel(path, names => names[1]);
            check(sheet.Sheet == "走行データ" && sheet.X.SequenceEqual([0, .2, .35]), "xlsx clock");
            check(sheet.Signals[0].Values[1] == 11 && sheet.Signals[1].Values[1] == 1, "xlsx types");
            viewer.Install(Log.Read(Log.Demo64), Log.Demo64);
            viewer.plot.CursorRow = viewer.plot.RightIndex;
            viewer.Install(sheet, path);
            viewer.plot.Refresh();
            Application.DoEvents();
            check(viewer.Snapshot().ReadForBatch(path).X.SequenceEqual(sheet.X), "batch sheet");
            viewer.Install(clock, "clock.csv");
            viewer.plot.ZoomTo(1, 2);
            viewer.plot.Refresh();
            Application.DoEvents();
        }
        finally { File.Delete(path); }
    }
}
