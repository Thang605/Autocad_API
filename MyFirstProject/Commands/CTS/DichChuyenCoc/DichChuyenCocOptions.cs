using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace MyFirstProject.Commands.CTS.DichChuyenCoc;

/// <summary>Thông số bất biến của một lần xem trước, không chứa UI.</summary>
public sealed record DichChuyenCocOptions
{
    public ObjectId DatabaseIdentity { get; init; } = ObjectId.Null;
    public MoveMode Mode { get; init; }
    public ObjectId[] SourceIds { get; init; } = System.Array.Empty<ObjectId>();
    public ObjectId Reference1 { get; init; } = ObjectId.Null;
    public ObjectId Reference2 { get; init; } = ObjectId.Null;
    public Point3d Point1 { get; init; }
    public Point3d Point2 { get; init; }
    public bool HasPoints { get; init; }
    public double Value { get; init; }
}
