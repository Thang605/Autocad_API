using Autodesk.AutoCAD.DatabaseServices;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

internal sealed record Choice(ObjectId Id, string Name)
{
    public override string ToString() => Name;
}

internal sealed record Catalog(Choice[] Corridors, Choice[] Assemblies, Choice[] Surfaces, Choice[] Profiles);
internal sealed record PreviewRow(string Key, string Text, bool Valid);

internal sealed record CorridorRePhaiV2Options(
    ObjectId CorridorId, ObjectId AssemblyId, ObjectId SurfaceId,
    ObjectId[] Curbs, ObjectId[] Edges, ObjectId[] Profiles,
    double MaxOffset, double MaxSidewalk, double CrossSlope, bool AllowUpdate,
    string WidthTarget, string ElevationTarget, string EdgeTarget);
