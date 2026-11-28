using System;
using System.IO;
using System.Linq;

/// <summary>Pure filtering and source-contract checks for AT_Copy_Noi_Dung_Text; no live CAD runtime.</summary>
internal static class Program
{
    private static int _checks;

    private static void Main()
    {
        string copy = File.ReadAllText("MyFirstProject/Acad Tool/26.AT_CN_CopyNoiDungText.cs");
        Check(Civil3DCsharp.TextContentTargets.Filter(new[] { 1, 2 }, 1).SequenceEqual(new[] { 2 }), "exclude source");
        Check(Civil3DCsharp.TextContentTargets.Filter(new[] { 1 }, 1).Length == 0, "source only");
        Check(Civil3DCsharp.TextContentTargets.Filter(Array.Empty<int>(), 1).Length == 0, "empty selection");
        Check(Civil3DCsharp.TextContentTargets.Filter(new[] { 2, 3 }, 1).SequenceEqual(new[] { 2, 3 }), "distinct targets");
        Check(Civil3DCsharp.TextContentTargets.Filter(new[] { 1, 2, 1, 2 }, 1).SequenceEqual(new[] { 2 }), "deduplicate targets");
        Check(Civil3DCsharp.TextContentTargets.Filter(new[] { 3, 2, 3, 1 }, 1).SequenceEqual(new[] { 3, 2 }), "preserve order");
        Check(Civil3DCsharp.TextContentTargets.Filter(new[] { "A", "B" }, "B").SequenceEqual(new[] { "A" }), "generic identity");
        Check(copy.Split("tr.GetObject(sourceId, OpenMode.ForRead)").Length == 3, "both source reads readonly");
        Check(!copy.Contains("tr.GetObject(sourceId, OpenMode.ForWrite)"), "no source write open");
        Check(copy.Contains("targetEntity.ObjectId == sourceId"), "defensive self link guard");
        Check(copy.IndexOf("if (targetIds.Length == 0)", StringComparison.Ordinal) < copy.IndexOf("// === Bước 4:", StringComparison.Ordinal), "source-only before writes");
        Console.WriteLine($"PASS: {_checks} Text content target pure/source checks; live CAD not tested.");
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception("FAIL: " + label);
        _checks++;
    }
}
