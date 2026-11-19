using MyFirstProject.Shared.Cad;
using System.Globalization;

/// <summary>Pure numbering and source integration checks, without AutoCAD execution.</summary>
internal static class Program
{
    private static int _checks;
    /// <summary>Checks formatting and integer boundaries against explicit expected values.</summary>
    private static void Main()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            foreach (var test in new[] { (1, "", "", "1"), (0, "A", "Z", "A0Z"), (-4, "P-", "!", "P--4!"),
                (int.MinValue, "", "", "-2147483648"), (int.MaxValue, "X", "Y", "X2147483647Y") })
                Check(TextNumberingCore.Format(test.Item1, test.Item2, test.Item3) == test.Item4, "format");
            foreach (var test in new[] { (0, 1), (-1, 0), (int.MinValue, int.MinValue + 1), (int.MaxValue - 1, int.MaxValue) })
                Check(TextNumberingCore.TryGetNext(test.Item1, out var next) && next == test.Item2, "increment");
            Check(!TextNumberingCore.TryGetNext(int.MaxValue, out var last) && last == int.MaxValue, "overflow stop");
        }
        finally { CultureInfo.CurrentCulture = previous; }
        string legacy = File.ReadAllText("MyFirstProject/Acad Tool/01.CAD.cs");
        string modern = File.ReadAllText("MyFirstProject/Acad Tool/27.AT_Danh_SoThuTu_Text.cs");
        string menu = File.ReadAllText("MyFirstProject/Menu form/ToolPaletteDataReader.cs");
        Check(legacy.Contains("[CommandMethod(\"AT_Danh_So_Thu_Tu_Legacy\")]"), "legacy entry");
        Check(legacy.Contains("TextNumbering.TryAssign(text, soThuTu, \"\", \"\")"), "legacy writer");
        Check(legacy.Contains("ans = UserInput.GStopWithESC();"), "legacy continuation");
        Check(modern.Contains("[CommandMethod(\"AT_Danh_So_Thu_Tu_Text\")]"), "modern entry");
        Check(modern.Contains("TextNumbering.TryAssign(ent, soThuTu, prefix, suffix)"), "modern writer");
        Check(modern.Contains("TextNumberingCore.TryGetNext"), "modern overflow guard");
        Check(menu.Contains("\"AT_Danh_So_Thu_Tu_Text\"") && !menu.Contains("\"AT_Danh_So_Thu_Tu_Legacy\""), "menu");
        string copy = File.ReadAllText("MyFirstProject/Acad Tool/26.AT_CN_CopyNoiDungText.cs");
        string copyForm = File.ReadAllText("MyFirstProject/Acad Tool/CopyNoiDungForm.cs");
        Check(copy.Contains("[CommandMethod(\"AT_Copy_Noi_Dung_Text\")]"), "copy entry");
        Check(legacy.Contains("[CommandMethod(\"AT_Text_Link\")]"), "link legacy entry");
        Check(copy.Contains("using var form = new MyFirstProject.Acad_Tool.CopyNoiDungForm();"), "copy form disposal");
        Check(copyForm.Contains("FormClosing += (_, _) => SaveCurrentSettings();"), "copy settings");
        Check(copyForm.Contains("private static Size _lastFormSize;"), "copy window state");
        Check(menu.Contains("\"AT_Copy_Noi_Dung_Text\"") && !menu.Contains("\"AT_Text_Link\""), "copy link menu");
        Console.WriteLine($"PASS: {_checks} Text numbering and content pure/source checks; live CAD not tested.");
    }
    /// <summary>Rejects any mismatch without skipping assertions.</summary>
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        _checks++;
    }
}