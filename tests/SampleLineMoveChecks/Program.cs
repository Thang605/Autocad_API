using MyFirstProject.Commands.CTS.DichChuyenCoc;

/// <summary>Pure arithmetic and source-contract checks; no live CAD execution.</summary>
internal static class Program
{
    private static int _checks;

    /// <summary>Runs all checks without relaxed assertions or skipped cases.</summary>
    private static void Main()
    {
        Equal(MoveMode.RelativeValue, 100, 12, 0, 0, 112);
        Equal(MoveMode.RelativeValue, 100, -12, 0, 0, 88);
        Equal(MoveMode.RelativeValue, 100, 0, 0, 0, 100);
        Equal(MoveMode.RelativeTwoPoints, 100, 0, 20, 30, 110);
        Equal(MoveMode.RelativeTwoPoints, 100, 0, 30, 20, 90);
        Equal(MoveMode.RelativeTwoPoints, 100, 0, 20, 20, 100);
        Equal(MoveMode.RelativeReferenceDistance, 100, 30, 20, 40, 110);
        Equal(MoveMode.RelativeReferenceDistance, 100, 10, 20, 40, 90);
        Equal(MoveMode.RelativeReferenceDistance, 100, 30, 40, 20, 90);
        Equal(MoveMode.RelativeReferenceDistance, 100, 10, 40, 20, 110);
        Equal(MoveMode.RelativeReferenceDistance, 100, 10, 20, 20, 110);
        Equal(MoveMode.RelativeReferenceDistance, 100, 0, 20, 20, 100);
        Equal(MoveMode.RelativeReferenceDistance, 100, 0, 20, 40, 80);
        Equal(MoveMode.Anchor20, 100, 0, 50, 0, 70);
        Equal(MoveMode.Anchor40, 100, 0, 50, 0, 90);
        Equal(MoveMode.RelativeValue, -20, -10, 0, 0, -30);
        Reject(() => Calculate(MoveMode.RelativeReferenceDistance, 100, -1, 20, 40));
        Reject(() => DichChuyenCocCore.Calculate(MoveMode.Anchor20, new[] { 10d, 20d }, 0, 0, 0, 0, 100));
        Reject(() => DichChuyenCocCore.Calculate(MoveMode.Anchor40, new[] { 10d, 20d }, 0, 0, 0, 0, 100));
        Reject(() => DichChuyenCocCore.Calculate(MoveMode.RelativeValue, Array.Empty<double>(), 0, 0, 0, 0, 100));
        Reject(() => Calculate((MoveMode)99, 100, 0, 0, 0));
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Reject(() => Calculate(MoveMode.RelativeValue, 100, invalid, 0, 0));
            Reject(() => Calculate(MoveMode.RelativeValue, invalid, 0, 0, 0));
            Reject(() => Calculate(MoveMode.RelativeTwoPoints, 100, 0, invalid, 0));
            Reject(() => Calculate(MoveMode.RelativeTwoPoints, 100, 0, 0, invalid));
            Reject(() => Calculate(MoveMode.RelativeReferenceDistance, 100, 10, invalid, 0));
            Reject(() => Calculate(MoveMode.RelativeReferenceDistance, 100, invalid, 0, 0));
            Reject(() => Calculate(MoveMode.Anchor20, 100, 0, invalid, 0));
            Reject(() => DichChuyenCocCore.Calculate(MoveMode.RelativeValue, new[] { 10d }, 0, 0, 0, invalid, 100));
        }
        Reject(() => Calculate(MoveMode.RelativeTwoPoints, 0, 0, -double.MaxValue, double.MaxValue));
        Reject(() => Calculate(MoveMode.RelativeReferenceDistance, 0, 0, -double.MaxValue, double.MaxValue));
        Reject(() => DichChuyenCocCore.Calculate(MoveMode.RelativeValue, new[] { double.MaxValue }, double.MaxValue, 0, 0, 0, double.MaxValue));
        Reject(() => DichChuyenCocCore.Calculate(MoveMode.RelativeValue, new[] { 10d }, 0, 0, 0, 100, 0));
        Reject(() => DichChuyenCocCore.Calculate(MoveMode.RelativeValue, new[] { 10d }, -11, 0, 0, 0, 100));
        Reject(() => DichChuyenCocCore.Calculate(MoveMode.Anchor40, new[] { 10d }, 0, 70, 0, 0, 100));
        var bounds = DichChuyenCocCore.Calculate(MoveMode.RelativeValue, new[] { 0d, 100d }, 0, 0, 0, 0, 100);
        Check(bounds.SequenceEqual(new[] { 0d, 100d }), "inclusive bounds");
        Check(DichChuyenCocCore.Same(100, 100 + 1e-9), "fresh tolerance");
        Check(!DichChuyenCocCore.Same(100, 100 + 1e-7), "stale tolerance");
        Check(!DichChuyenCocCore.Same(double.NaN, double.NaN), "NaN stale");
        Check(!DichChuyenCocCore.Same(double.PositiveInfinity, double.PositiveInfinity), "infinity stale");
        SourceChecks();
        Console.WriteLine($"PASS: {_checks} SampleLine move pure/source checks; live CAD not tested.");
    }

    /// <summary>Runs the shared calculation over a wide valid station domain.</summary>
    private static double Calculate(MoveMode mode, double station, double value, double first, double second) =>
        DichChuyenCocCore.Calculate(mode, new[] { station }, value, first, second, -1000, 1000)[0];

    /// <summary>Asserts the expected station for a mode.</summary>
    private static void Equal(MoveMode mode, double station, double value, double first, double second, double expected) =>
        Check(Calculate(mode, station, value, first, second) == expected, $"{mode}: {expected}");

    /// <summary>Requires rejection of invalid inputs.</summary>
    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { _checks++; return; }
        throw new Exception("Expected ArgumentException");
    }

    /// <summary>Fails immediately on an assertion mismatch.</summary>
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        _checks++;
    }

    /// <summary>Checks source contracts only, not Autodesk runtime behavior.</summary>
    private static void SourceChecks()
    {
        string root = "MyFirstProject/Commands/CTS/DichChuyenCoc/";
        string service = File.ReadAllText(root + "DichChuyenCocService.cs");
        string form = File.ReadAllText(root + "DichChuyenCocForm.cs");
        string settings = File.ReadAllText(root + "DichChuyenCocForm.Settings.cs");
        string layout = File.ReadAllText(root + "DichChuyenCocForm.Layout.cs");
        string command = File.ReadAllText(root + "CTS_Dich_Chuyen_Coc.Command.cs");
        Check(service.Split("EnsureActiveDrawing(db, options.DatabaseIdentity);").Length == 4, "active checks before reads and writes");
        Check(service.Contains("a.Inputs != b.Inputs") && service.Contains("ObjectId Reference1, ObjectId Reference2"), "immutable reference inputs");
        Check(form.Contains("EnsureActiveDrawing(_db, _databaseIdentity)"), "active drawing before UI actions");
        Check(!form.Contains("TransformBy("), "legacy point input semantics");
        Check(settings.Contains("_state.DatabaseIdentity != _databaseIdentity"), "cross drawing point-only state");
        Check(settings.Contains("Enum.IsDefined(_lastMode)"), "valid restored mode");
        Check(service.Contains("OpenMode.ForWrite") && service.Contains("line.Station = row.NewStation"), "write station");
        Check(service.Contains("if (!Matches(shown, current))"), "freshness before write");
        Check(service.Contains("ReferenceEquals(a.Database, b.Database)"), "database identity");
        Check(service.Contains("x.Id != y.Id") && service.Contains("a.First, b.First") && service.Contains("a.Second, b.Second"), "ordered ids and references");
        Check(service.Contains("Array.AsReadOnly(rows)"), "immutable rows");
        Check(!service.Contains("MessageBox") && !service.Contains("GetPoint"), "no transaction UI");
        Check(!service.Contains(".Width =") && !service.Contains(".Name =") && !service.Contains(".StyleId ="), "preserve properties");
        Check(form.Contains("StartUserInteraction(this)") && form.Contains("finally { InvalidatePreview(); }"), "interaction and stale reset");
        Check(settings.Contains("ids.Any") && !settings.Contains("FilterAlive"), "all ids or clear");
        Check(settings.Contains("Dictionary<MoveMode, DichChuyenCocOptions>") && settings.Contains("Dictionary<MoveMode, Size>"), "independent mode state");
        Check(layout.Contains("ReadOnly = true") && layout.Contains("DecimalPlaces = 3"), "preview and input controls");
        Check(command.Contains("Application.ShowModalDialog(form)") && !command.Contains("SendStringToExecute"), "single modal command");
    }
}
