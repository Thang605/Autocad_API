using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.CTC.CorridorMangLuoi;

internal sealed record PickItem(ObjectId Id, string Name)
{
    public override string ToString() => Name;
}
internal sealed record AxisItem(PickItem Line, PickItem[] Profiles);
internal sealed record Catalog(AxisItem[] Axes, PickItem[] Assemblies, PickItem[] Surfaces);
internal sealed record RouteOption(ObjectId Line, ObjectId Grade, ObjectId Full, ObjectId Left, ObjectId Right,
    double WidthLeft, double WidthRight, double SlopePercent);
internal sealed record CorridorMangLuoiOptions(string Name, RouteOption[] Routes, ObjectId Turn, ObjectId Surface,
    double Radius, double Sidewalk, string WidthTarget, string ElevationTarget, string EdgeTarget,
    ObjectId[] Curbs, ObjectId[] Edges);
