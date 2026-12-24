using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.VeTimGiuaHaiDuong;

internal static class VeTimGiuaHaiDuongService
{
    public static int Execute(Database db, Editor ed, VeTimGiuaHaiDuongOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var a = d.Path(o.Sources[0]);
        var b = d.Path(o.Sources[1]);
        SamePlane(a.StartPoint, b.StartPoint);
        if (a.Closed || b.Closed) throw new ArgumentException("Chỉ dùng đường mở.");
        bool reverse = o.Reverse == 2 || o.Reverse == 0 &&
            a.StartPoint.DistanceTo(b.EndPoint) + a.EndPoint.DistanceTo(b.StartPoint) <
            a.StartPoint.DistanceTo(b.StartPoint) + a.EndPoint.DistanceTo(b.EndPoint);
        int n = a is Line && b is Line ? 1 : o.Segments;
        var fractions = new SortedSet<double>(Enumerable.Range(0, n + 1).Select(i => (double)i / n));
        double la = Length(a), lb = Length(b);
        // Giữ cả điểm gãy của hai biên thay vì bỏ qua góc ở giữa hai mẫu.
        if (a is Polyline pa)
            for (int i = 1; i < pa.NumberOfVertices - 1; i++) fractions.Add(pa.GetDistanceAtParameter(i) / la);
        if (b is Polyline pb)
            for (int i = 1; i < pb.NumberOfVertices - 1; i++)
            {
                double f = pb.GetDistanceAtParameter(i) / lb;
                fractions.Add(reverse ? 1 - f : f);
            }
        List<Point3d> points = [];
        foreach (double f in fractions)
        {
            var p = a.GetPointAtDist(f * la);
            var q = b.GetPointAtDist((reverse ? 1 - f : f) * lb);
            points.Add(p + (q - p) * .5);
        }
        d.PathThrough(points);
    });
}
