using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.VeKyHieuTaluy;

internal static class VeKyHieuTaluyService
{
    public static int Execute(Database db, Editor ed, VeKyHieuTaluyOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var c = d.Path(o.Sources.Single());
        var pick = o.Points.Single();
        SamePlane(c.StartPoint, pick);
        var foot = c.GetClosestPointTo(pick, false);
        double side = Left(c.GetFirstDerivative(foot)).DotProduct(pick - foot);
        if (Math.Abs(side) <= Eps) throw new ArgumentException("Điểm chỉ phía không được nằm trên đường đỉnh.");
        double length = Length(c);
        int n = Ticks(length, o.Spacing, c.Closed);
        for (int i = 0; i < n; ++i)
        {
            var point = c.GetPointAtDist(Math.Min(i * o.Spacing, length));
            var dir = Left(c.GetFirstDerivative(point)) * Math.Sign(side);
            using var tick = new Line(point, point + dir * (o.Tick * (i % 2 == 0 ? 1 : o.Ratio / 100)));
            d.Add(tick);
        }
    });
}
