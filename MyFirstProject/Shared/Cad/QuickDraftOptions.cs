using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace MyFirstProject.Shared.Cad;

internal abstract class QuickDraftOptions
{
    public ObjectId SpaceId { get; set; }
    public string Layer { get; set; } = "";
    public string Style { get; set; } = "";
    public string DimensionLayer { get; set; } = "";
    public double Scale { get; set; }
    public List<ObjectId> Sources { get; set; } = [];
    public List<Point3d> Points { get; set; } = [];
}
