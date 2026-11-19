using MyFirstProject.Civil_Tool;
using System.Text.RegularExpressions;

/// <summary>Tests pure preset contracts and source wiring without an Autodesk host.</summary>
internal static class Program
{
    private static int _checks;
    /// <summary>Runs independent expectations and reports the limited verification scope.</summary>
    private static void Main(string[] args)
    {
        Check(CorridorSurfaceQuickPreset.TopCodes.SequenceEqual(new[] { "Top", "Top Links", "Crown", "EOP" }), "Top codes");
        Check(CorridorSurfaceQuickPreset.DatumCodes.SequenceEqual(new[] { "Datum", "Bottom Links", "Subgrade" }), "Datum codes");
        Check(CorridorSurfaceQuickPreset.StyleType == "Top", "shared style resolver");
        Check(CorridorSurfaceQuickPreset.TopSuffix == "-L_Top", "Top name");
        Check(CorridorSurfaceQuickPreset.DatumSuffix == "-L_Datum", "Datum name");
        foreach (int count in new[] { -1, 0, 1, 2 })
        {
            Check(CorridorSurfaceQuickPreset.AcceptsCount(CorridorSurfaceMode.QuickSingle, count) == (count == 1), "quick count");
            Check(CorridorSurfaceQuickPreset.AcceptsCount(CorridorSurfaceMode.Configured, count) == (count > 0), "configured count");
        }
        Check(!CorridorSurfaceQuickPreset.AcceptsCount((CorridorSurfaceMode)99, 1), "invalid mode");
        string root = Path.GetFullPath(args.Length == 1 ? args[0] : ".");
        string Read(string name) => File.ReadAllText(Path.Combine(root, "MyFirstProject", "Civil Tool", name));
        string single = Read("CTSV_TaoCorridorSurface.Single.cs");
        string multiple = Read("CTSV_TaoCorridorSurface.Multiple.cs");
        foreach (string token in new[] { "TopCodes", "DatumCodes", "StyleType", "TopSuffix", "DatumSuffix" })
            Check(single.Contains("CorridorSurfaceQuickPreset." + token), "used preset " + token);
        Check(single.Contains("corridor.Rebuild();") && single.Contains("AddSurfacesToSectionSources("), "quick effects retained");
        Check(Regex.Matches(single, @"true, tr\)").Count == 2, "quick breaklines");
        Check(single.Contains("RunSurfaceForm(CorridorSurfaceMode.QuickSingle)"), "single route");
        Check(multiple.Contains("RunSurfaceForm(CorridorSurfaceMode.Configured)"), "batch route");
        Check(multiple.Contains("Application.ShowModalDialog(form)"), "modal form");
        Check(Read("CorridorSurfaceForm.Selection.cs").Contains("StartUserInteraction(this)"), "canvas integration");
        string settings = Read("CorridorSurfaceForm.Settings.cs");
        Check(settings.Contains("[CorridorSurfaceMode.Configured] = new(), [CorridorSurfaceMode.QuickSingle] = new()"), "separate state");
        Check(settings.Contains("is not Autodesk.Civil.DatabaseServices.Corridor"), "type validation");
        string menu = File.ReadAllText(Path.Combine(root, "MyFirstProject", "Menu form", "ToolPaletteDataReader.cs"));
        Check(Regex.Matches(menu, "\"CTC_Tao_Corridor_Surface\"").Count == 1, "one main menu");
        Check(!menu.Contains("\"CTC_Tao_Corridor_Surface_Don\""), "legacy hidden from menu");
        Check(single.Contains("[CommandMethod(\"CTC_Tao_Corridor_Surface_Don\")]"), "legacy registration");
        Check(Read("24.CTSV_TaoCorridorSurface.cs").Contains("[CommandMethod(\"CTC_Tao_Corridor_Surface\")]"), "main registration");
        Console.WriteLine($"PASS: {_checks} Corridor Surface preset/source checks; live CAD not tested.");
    }
    /// <summary>Fails on any contract mismatch rather than skipping a case.</summary>
    private static void Check(bool value, string context)
    {
        if (!value) throw new Exception(context);
        _checks++;
    }
}