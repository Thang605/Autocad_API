using Civil3DCsharp;

internal static class Program
{
    private static int _checks;

    private static void Main()
    {
        RecordedDrawingKeepsAllStations();
        FractionalProfileStartIsRetained();
        FloatingPointBoundaryNoiseIsClamped();
        RealOutOfRangeStationsAreExcluded();
        SortingDoesNotMergeDistinctStations();
        MissingSamplesDoNotInventEndpoints();
        Console.WriteLine($"PASS: {_checks} profile sampling regression checks; Autodesk host not exercised.");
    }

    private static void RecordedDrawingKeepsAllStations()
    {
        // Raw stations captured from the 51-sample-line drawing that produced only 50 vertices.
        double[] stations =
        [
            0, 20, 40, 60, 80, 100, 120, 140, 160, 180,
            198.62441596252262, 220, 240, 260, 280, 298.6244159625226,
            320, 340, 360, 380, 400, 420, 440, 460, 481.2268972284179,
            500, 520, 540, 560, 580, 600, 620, 640, 663.8293784943132,
            680, 700, 720, 740, 763.8293784943132, 780, 800, 820, 840,
            860, 880, 900, 920, 940, 960, 980, 1002.9883579166424
        ];
        const double profileEnd = 1002.9883579166426;
        double[] oldStations = stations.Select(s => Math.Round(s, 2))
            .Where(s => s >= 0 && s <= profileEnd).ToArray();
        Check(oldStations.Length == 50 && oldStations[^1] == 980,
            "recorded fixture reproduces loss of the final sample through display rounding");

        var actual = ProfileSampleStations.WithinProfile(stations, 0, profileEnd);
        Check(actual.Count == 51, "all 51 recorded samples retained");
        Check(actual.SequenceEqual(stations), "every recorded station retains full precision");
        Check(actual[^1] == stations[^1], "actual last sample retained without inventing a new endpoint");
    }

    private static void FractionalProfileStartIsRetained()
    {
        const double start = 12.34441596252262;
        Check(Math.Round(start, 2) < start, "fixture also reproduces rounding below profile start");
        Check(ProfileSampleStations.WithinProfile([start, 20, 30], start, 30)
            .SequenceEqual(new[] { start, 20d, 30d }), "fractional first sample retained exactly");
    }

    private static void FloatingPointBoundaryNoiseIsClamped()
    {
        const double start = 12.34441596252262;
        const double end = 1002.9883579166424;
        var actual = ProfileSampleStations.WithinProfile(
            [Math.BitDecrement(start), start, 500, end, Math.BitIncrement(end)], start, end);
        Check(actual.SequenceEqual(new[] { start, 500d, end }),
            "one-ULP boundary differences are clamped and duplicate endpoints removed");
    }

    private static void RealOutOfRangeStationsAreExcluded()
    {
        double[] stations = [-0.001, 0, 40.00123456789, 100, 100.001, double.NaN,
            double.NegativeInfinity, double.PositiveInfinity];
        Check(ProfileSampleStations.WithinProfile(stations, 0, 100)
            .SequenceEqual(new[] { 0d, 40.00123456789, 100d }),
            "out-of-range and non-finite samples cannot become extra endpoints");
        Check(ProfileSampleStations.WithinProfile([0, 20, 40, 60, 80, 100], 30, 70)
            .SequenceEqual(new[] { 40d, 60d }), "partial profiles use only their own sample stations");
    }

    private static void SortingDoesNotMergeDistinctStations()
    {
        Check(ProfileSampleStations.WithinProfile([20, 10.0002, 10.0001, 20, 0], 0, 30)
            .SequenceEqual(new[] { 0d, 10.0001, 10.0002, 20d }),
            "unordered duplicates removed without rounding away nearby distinct samples");
    }

    private static void MissingSamplesDoNotInventEndpoints()
    {
        Check(ProfileSampleStations.WithinProfile([], 0, 100).Count == 0, "empty group remains empty");
        Check(ProfileSampleStations.WithinProfile([20, 40], 0, 100)
            .SequenceEqual(new[] { 20d, 40d }), "no automatic start or end sample");
        Check(ProfileSampleStations.WithinProfile([40], 0, 100)
            .SequenceEqual(new[] { 40d }), "one sample remains one for the command's minimum-point check");
    }

    private static void Check(bool condition, string context)
    {
        if (!condition) throw new InvalidOperationException(context);
        _checks++;
    }
}
