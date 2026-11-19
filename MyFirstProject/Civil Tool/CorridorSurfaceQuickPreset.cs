using System;
using System.Collections.Generic;

namespace MyFirstProject.Civil_Tool;

/// <summary>Separates configurable batch inputs from the original quick command defaults.</summary>
public enum CorridorSurfaceMode { Configured, QuickSingle }

/// <summary>Immutable quick-mode defaults shared by its description and execution.</summary>
public static class CorridorSurfaceQuickPreset
{
    public static IReadOnlyList<string> TopCodes { get; } = Array.AsReadOnly(new[] { "Top", "Top Links", "Crown", "EOP" });
    public static IReadOnlyList<string> DatumCodes { get; } = Array.AsReadOnly(new[] { "Datum", "Bottom Links", "Subgrade" });
    public const string StyleType = "Top";
    public const string TopSuffix = "-L_Top";
    public const string DatumSuffix = "-L_Datum";

    /// <summary>Requires precisely one corridor for the legacy quick operation.</summary>
    public static bool AcceptsCount(CorridorSurfaceMode mode, int count) =>
        mode == CorridorSurfaceMode.QuickSingle ? count == 1 : mode == CorridorSurfaceMode.Configured && count > 0;
}
