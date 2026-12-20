namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class ModelChecks
{
    internal static void Run()
    {
        var m = ModelSpec.Example() with { TrustedAssembly = true, MaxSpacing = 25 };
        ModelRules.Validate(m);
        Reject(() => ModelRules.Validate(m with { TrustedAssembly = false }));
        Reject(() => ModelRules.Validate(m with { SlopeTolerance = 0 }));
        Reject(() => ModelRules.Validate(m with { LeftOffset = m.RightOffset }));
        Reject(() => ModelRules.Validate(m with { SectionStyle = "" }));
        Reject(() => ModelRules.Validate(m with { ShapeCodes = [] }));

        BankPoint a = new(100, 4, 5, -2, 3), b = new(200, 6, 5, 2, -1);
        var runs = ModelRules.Runs(100, 200, [a, b], [new(125, 150)], m);
        if (runs.Length != 2 || !runs.SelectMany(x => x).Select(x => x.Station)
                .SequenceEqual(new double[] { 100, 125, 150, 175, 200 }) ||
            runs[1][0] != new BankPoint(150, 5, 5, 0, 1))
            throw new InvalidOperationException("Chia vùng hoặc nội suy sai tại ranh loại trừ.");
        var cut = ModelRules.Runs(100, 200, [a, a with { Station = 142 }, b], [new(160, 200), new(100, 120)], m);
        if (cut.Length != 1 || !cut[0].Select(x => x.Station).SequenceEqual(new double[] { 120, 142, 160 }))
            throw new InvalidOperationException("Thiếu mốc chuyển tiếp hoặc cọc biên.");
        Reject(() => ModelRules.Runs(90, 200, [a, b], [], m));
        Reject(() => ModelRules.Runs(100, 200, [a, a, b], [], m));
        Reject(() => ModelRules.Runs(100, 200, [a, b], [new(105, 125), new(120, 140)], m));
        Reject(() => ModelRules.Runs(100, 200, [a, b], [new(100, 200)], m));
        Reject(() => ModelRules.Runs(100, 200, [a, b], [new(180, 205)], m));

        ModelRules.CheckEdge(m, a, true, 10, -4, 9.92);
        ModelRules.CheckEdge(m, a, false, 10, 5, 10.15);
        Reject(() => ModelRules.CheckEdge(m, a, true, 10, 4, 9.92));
        Reject(() => ModelRules.CheckEdge(m, a, true, 10, -4.2, 9.92));
        Reject(() => ModelRules.CheckEdge(m, a, true, 10, -4, 10.08));
        Reject(() => ModelRules.CheckEdge(m, a, false, 10, 5, double.NaN));
        Reject(() => ModelRules.CheckEdge(m with { ElevationTolerance = 1 }, a, false, 10, 5, 10.16));
        ModelRules.CheckCodes(m, a.Station, [m.TopCode, m.DatumCode], m.ShapeCodes);
        Reject(() => ModelRules.CheckCodes(m, a.Station, [m.TopCode], m.ShapeCodes));
        Reject(() => ModelRules.CheckCodes(m, a.Station, [m.TopCode, m.DatumCode], []));
        ModelRules.CheckSpan(m, a, m.TopCode, [(-4, 9.92, 0, 10), (5, 10.15, 0, 10)]);
        Reject(() => ModelRules.CheckSpan(m, a, m.TopCode, [(-4, 9.92, 0, 10), (1, 10, 5, 10.15)]));
        Reject(() => ModelRules.CheckSpan(m, a, m.TopCode, [(-4, 9.92, 0, 10), (0, 11, 5, 10.15)]));
        ModelRules.CheckSpan(m, a, m.DatumCode, [(0, 11, 5, 10.15), (0, 11, 0, 10), (-4, 9.92, 0, 10)]);
    }

    private static void Reject(Action check)
    {
        try { check(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Không phát hiện dữ liệu mô hình sai.");
    }
}
