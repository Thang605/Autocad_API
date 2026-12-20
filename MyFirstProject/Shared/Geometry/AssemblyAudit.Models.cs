namespace MyFirstProject.Shared.Geometry;

// X,Y cùng hệ quy chiếu: trừ Location của Assembly, không phải gốc riêng của cấu kiện.
public sealed record AssemblyPoint(int Index, double X, double Y, string[] Codes);
public sealed record AssemblyLink(int Index, int[] Points, string[] Codes);
public sealed record AssemblyShape(int Index, int[] Links, string[] Codes);
public sealed record AssemblyPart(string Key, string Name, string Group, int Side, string? ParentKey, int? Hook,
    double X, double Y, AssemblyPoint[] Points, AssemblyLink[] Links, AssemblyShape[] Shapes,
    IReadOnlyDictionary<string, double> Parameters, bool IsComposer, string Status, bool? Embedded,
    string? ReadError = null, bool OnOffset = false);
public sealed record AssemblySnapshot(string Name, AssemblyPart[] Parts, int GroupCount,
    string[]? ReadErrors = null, string? Units = null);

/// <summary>Dốc dạng tỉ số; dốc mặt/lề có dấu từ tim ra ngoài, dốc taluy là trị số dương.</summary>
public sealed record AssemblySideSpec(double LaneWidth, double LaneSlope, double ShoulderWidth,
    double ShoulderSlope, double FillSlope, double CutSlope);
public sealed record AssemblyRequirements(AssemblySideSpec? Left = null, AssemblySideSpec? Right = null);
public enum AssemblyLevel { Info, Unchecked, Error }
public sealed record AssemblyFinding(string Key, AssemblyLevel Level, string Code, string Message);
