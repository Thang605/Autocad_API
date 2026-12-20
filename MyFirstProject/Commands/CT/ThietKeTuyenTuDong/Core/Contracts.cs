using System.Text.Json;
using System.Text.Json.Serialization;
namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal sealed record RouteProject(int Version, string Project, RouteSpec[] Routes);
internal sealed record RouteSpec
{
    public string Code { get; init; } = "";
    public string Drawing { get; init; } = "";
    public string[] References { get; init; } = [];
    public string Template { get; init; } = "";
    public AxisSpec Axis { get; init; } = new();
    public WaterSpec Water { get; init; } = new();
    public VerticalSpec Vertical { get; init; } = new();
    public ProfileViewSpec View { get; init; } = new();
    public BankSpec Banking { get; init; } = new();
    public ModelSpec Model { get; init; } = new();
    public QuantitySpec Quantities { get; init; } = new();
    public PriceSpec Pricing { get; init; } = new();
    public Segment[] Exclusions { get; init; } = [];
    public Joint[] Shared { get; init; } = [];
}
internal record Segment(double Start, double End);
internal sealed record Joint(string Id, string Owner, double Start, double End) : Segment(Start, End);
internal sealed record Ground(double Station, double Z, double X, double Y);
internal sealed record Bend(double Start, double End, double Radius, bool Right, double InLength, double OutLength);
internal sealed record AxisData(Ground[] Ground, Bend[] Curves);
internal sealed record Control(double Station, double MinZ, double? MaxZ, string Name);
internal sealed record GradePoint(double Station, double Z, double Length);
internal sealed record BankPoint(double Station, double LeftWidth, double RightWidth, double LeftPercent, double RightPercent);
internal sealed record SectionArea(double Station, string Code, double Area);
internal sealed record ItemTotal(string Code, string Name, string Unit, double Amount);
internal static class RoadJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter() }
    };
    public static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? throw new InvalidDataException($"Thiếu dữ liệu: {path}");
    public static void Write<T>(string path, T value)
    {
        using var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(f, value, Options);
        f.Flush(true);
    }
}
