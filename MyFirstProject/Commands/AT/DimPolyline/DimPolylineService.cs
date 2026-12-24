using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.DimPolyline;

internal static class DimPolylineService
{
    public static int Execute(Database db, Editor ed, DimPolylineOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        foreach (var id in o.Sources)
        {
            var pl = (Polyline)d.Path(id);
            int count = pl.NumberOfVertices - (pl.Closed ? 0 : 1);
            double side = (pl.Closed && SignedArea(pl) < 0 ? 1 : -1) * (o.Side == 0 ? 1 : -1);
            for (int i = 0; i < count; ++i)
            {
                var a = pl.GetPoint3dAt(i);
                var b = pl.GetPoint3dAt((i + 1) % pl.NumberOfVertices);
                if (a.DistanceTo(b) <= Eps) continue;
                var offset = Left(b - a) * (o.Gap * d.K * side);
                if (pl.GetSegmentType(i) == SegmentType.Line)
                    d.Aligned(a, b, a + offset);
                else if (pl.GetSegmentType(i) == SegmentType.Arc)
                {
                    using var arc = pl.GetArcSegmentAt(i);
                    var mid = pl.GetPointAtParameter(i + .5);
                    if ((mid - arc.Center).DotProduct(mid + offset - arc.Center) <= 0)
                        throw new ArgumentException("Khoảng đặt Dim vượt bán kính cung. Giảm khoảng cách hoặc đổi phía.");
                    bool reverse = pl.GetBulgeAt(i) < 0;
                    using var dim = new ArcDimension(arc.Center, reverse ? b : a, reverse ? a : b, mid + offset, "", d.DimStyle);
                    d.Dim(dim);
                }
            }
        }
    });

    private static double SignedArea(Polyline pl)
    {
        var origin = pl.GetPoint3dAt(0);
        double area = 0;
        for (int i = 0; i < pl.NumberOfVertices; ++i)
        {
            var a = pl.GetPoint3dAt(i) - origin;
            var b = pl.GetPoint3dAt((i + 1) % pl.NumberOfVertices) - origin;
            area += a.CrossProduct(b).Z / 2;
            if (pl.GetSegmentType(i) != SegmentType.Arc) continue;
            using var arc = pl.GetArcSegmentAt(i);
            double theta = 4 * Math.Atan(pl.GetBulgeAt(i));
            area += arc.Radius * arc.Radius * (theta - Math.Sin(theta)) / 2;
        }
        return area;
    }
}
