using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Geometry;

namespace MyFirstProject.Commands.CTC.KiemTraAssembly;

internal sealed record KiemTraAssemblyOptions(ObjectId AssemblyId, double Tolerance, AssemblyRequirements Requirements);
internal sealed record KiemTraAssemblyReport(string Header, string Summary, AssemblyFinding[] Findings,
    IReadOnlyDictionary<string, string> Names)
{
    public string Part(string key) => Names.TryGetValue(key, out string? name) ? $"{name} [{key}]" : "Toàn bộ";
    public static string Level(AssemblyLevel level) => level switch
    {
        AssemblyLevel.Error => "Lỗi", AssemblyLevel.Unchecked => "Chưa đối chiếu", _ => "Thông tin"
    };
}
