using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.DimLienTuc;

internal static class DimLienTucService
{
    public static int Execute(Database db, Editor ed, DimLienTucOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var place = o.Points[^1];
        for (int i = 1; i < o.Points.Count - 1; i++)
        {
            var a = o.Points[i - 1];
            var b = o.Points[i];
            if (a.DistanceTo(b) <= Eps) continue;
            if (o.Axis == 0) { d.Aligned(a, b, place); continue; }
            SamePlane(a, b);
            SamePlane(a, place);
            if (Math.Abs(o.Axis == 1 ? b.X - a.X : b.Y - a.Y) <= Eps) continue;
            using var dim = new RotatedDimension(o.Axis == 1 ? 0 : Math.PI / 2, a, b, place, "", d.DimStyle);
            d.Dim(dim);
        }
    });
}
