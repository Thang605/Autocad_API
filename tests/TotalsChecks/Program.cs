using MyFirstProject.Commands.AT.TongDaiLuong;

/// <summary>Independent baseline expression checks; no AutoCAD runtime is required.</summary>
internal static class Program
{
    private static int _checks;

    /// <summary>Checks all presets against the original field construction rules.</summary>
    private static void Main()
    {
        string[] properties = ["Measurement", "Length", "Length", "Length", "Area", "Area", "Area", "Area"];
        bool[] create = [false, true, false, false, true, false, false, false];
        bool[] add = [false, false, false, true, false, false, false, true];
        string[] units = ["", "m", "", "", "m2", "m2", "", ""];
        Equal(8, TongDaiLuongPreset.All.Count, "preset count");
        for (int mode = 0; mode < 8; mode++)
        {
            foreach (string[] ids in new[] { new[] { "123" }, new[] { "123", "456" } })
            foreach (string old in new[] { "", "12.5", "%<\\AcExpr (3+4) \\f \" %lu2\">%" })
            {
                var fields = new List<string>();
                foreach (var id in ids)
                    fields.Add("%<\\AcObjProp Object(%<\\_ObjId " + id + ">%)." + properties[mode] + " \\f \"%lu2\">%");
                string expression = add[mode] ? old : "0";
                foreach (var field in fields) expression += "+" + field;
                string expected = "%<\\AcExpr (" + expression + ") \\f \" %lu2\">%" + units[mode];
                if (create[mode]) expected = string.Join("+", fields) + "=" + expected;
                Equal(expected, TongDaiLuongCore.Build(TongDaiLuongPreset.All[mode], ids, old), $"mode {mode}");
            }
            var preset = TongDaiLuongPreset.All[mode];
            Equal(properties[mode], preset.Property, "property");
            Equal(mode == 0 ? "DIMENSION" : null, preset.SourceFilter, "source filter");
            Equal(mode == 1, preset.CopyToClipboard, "clipboard");
            Equal(preset, TongDaiLuongPreset.Find(preset.Command), "legacy lookup");
        }
        Throws<ArgumentException>(() => TongDaiLuongCore.Build(TongDaiLuongPreset.All[0], []));
        Throws<ArgumentException>(() => TongDaiLuongCore.Build(TongDaiLuongPreset.All[0], [" "]));
        Throws<ArgumentNullException>(() => TongDaiLuongCore.Build(null!, ["1"]));
        Throws<ArgumentNullException>(() => TongDaiLuongCore.Build(TongDaiLuongPreset.All[0], null!));
        Throws<ArgumentNullException>(() => TongDaiLuongCore.Build(TongDaiLuongPreset.All[0], ["1"], null!));
        Console.WriteLine($"PASS: {_checks} totals regression checks; no skipped cases.");
    }

    /// <summary>Fails immediately if an independently specified value differs.</summary>
    private static void Equal<T>(T expected, T actual, string context)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception(context + ": mismatch");
        _checks++;
    }

    /// <summary>Verifies explicit argument contracts without relaxing unexpected exceptions.</summary>
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { _checks++; return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
}