using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace MyFirstProject.Commands.AT.TongDaiLuong;

/// <summary>Validated selection and one existing calculation preset.</summary>
public sealed class TongDaiLuongOptions
{
    public TongDaiLuongPreset Preset { get; init; } = TongDaiLuongPreset.All[0];
    public ObjectId[] SourceIds { get; init; } = [];
    public ObjectId TargetId { get; init; } = ObjectId.Null;
    public Point3d Point { get; init; }
}