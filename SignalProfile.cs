record SignalProfile(string Column, string Label, string Unit, double Scale, double Offset, double? Invalid)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Unit) ? Label : $"{Label} [{Unit}]";
    public static SignalProfile Default(string column)
    {
        int split = column.LastIndexOf('[');
        bool splitUnit = split > 0 && column.EndsWith(']');
        return new(column, splitUnit ? column[..split].TrimEnd() : column, splitUnit ? column[(split + 1)..^1] : "", 1, 0, null);
    }
    public double ConvertValue(double raw)
    {
        if (!double.IsFinite(raw) || raw == Invalid) return double.NaN;
        double result = raw * Scale + Offset;
        return double.IsFinite(result) ? result : double.NaN;
    }
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Column) || string.IsNullOrWhiteSpace(Label) || Unit == null ||
           !double.IsFinite(Scale) || !double.IsFinite(Offset) || Invalid is double v && !double.IsFinite(v))
            throw new InvalidDataException("表示名と変換値を確認してください。");
    }
}

partial record Signal(string Name, double[] Values)
{
    public Signal? Original { get; init; }
    public string Column => Original?.Name ?? Name;
    public Signal Apply(SignalProfile? profile)
    {
        var raw = Original ?? this;
        if (profile == null) return raw;
        var values = profile.Scale == 1 && profile.Offset == 0 && profile.Invalid == null ?
            raw.Values : Array.ConvertAll(raw.Values, profile.ConvertValue);
        return new(profile.DisplayName, values) { Original = raw, Clock = raw.Clock, Description = raw.Description };
    }
}

partial record Log
{
    public SignalProfile[] Profiles { get; init; } = [];
    public Log WithProfiles(SignalProfile[] profiles)
    {
        if (profiles == null || profiles.Any(p => p == null) || profiles.GroupBy(p => p.Column).Any(g => g.Count() > 1))
            throw new InvalidDataException("信号設定が重複または破損しています。");
        foreach (var p in profiles)
        {
            p.Validate();
            if (Headers.Count(h => h == p.Column) > 1) throw new InvalidDataException($"同名の列には個別の設定を適用できません。 {p.Column}");
        }
        if (Profiles.SequenceEqual(profiles)) return this;
        var options = profiles.ToDictionary(p => p.Column);
        var mapped = Signals.Select(s => s.Apply(options.GetValueOrDefault(s.Column))).ToList();
        if (mapped.GroupBy(s => s.Name).Any(g => g.Count() > 1 && g.Any(s => s.Original != null)))
            throw new InvalidDataException("同じ表示名と単位の信号があります。表示名を変更してください。");
        return this with { Signals = mapped, Profiles = profiles };
    }
}
