using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Geometry;

namespace MyFirstProject.Commands.CTA.NanTuyenTranhChuongNgai;

internal sealed record RoadSource(ObjectId Id, string Name, double Start, RoadVertex[] Vertices)
{
    internal bool SameAs(RoadSource other) => Id == other.Id && Name == other.Name &&
        Start == other.Start && Vertices.SequenceEqual(other.Vertices);
}

internal sealed record Boundary(ObjectId Id, bool Closed, double Elevation, RoadPoint[] Points)
{
    internal bool SameAs(Boundary other) => Id == other.Id && Closed == other.Closed &&
        Elevation == other.Elevation && Points.SequenceEqual(other.Points);
}

internal sealed record Obstacle(Boundary First, Boundary? Second, bool ReverseSecond, RoadPoint[] Polygon);

internal sealed record NanTuyenTranhChuongNgaiOptions(RoadSource Source, Obstacle Barrier,
    string Standard, int Speed, AvoidanceOptions Search, AvoidanceChoice Choice,
    string Name, ObjectId Layer, ObjectId Style, ObjectId LabelSet);
