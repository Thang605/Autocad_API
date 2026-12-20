using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Geometry;

namespace MyFirstProject.Commands.CTA.ThietKeTimTuyen;

/// <summary>Ảnh chụp nguồn và phương án đã xem trước, không giữ DBObject.</summary>
public sealed record ThietKeTimTuyenOptions(ObjectId SourceId, RoadVertex[] Source, CurvePlan Plan,
    string Standard, int Speed, string Name, ObjectId Layer, ObjectId Style, ObjectId LabelSet);
