using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.DimTheoDuongQuet;

internal static class DimTheoDuongQuetService
{
    public static int Execute(Database db, Editor ed, DimTheoDuongQuetOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var start = o.Points[0];
        var end = o.Points[1];
        SamePlane(start, end);
        if (start.DistanceTo(end) <= Eps) throw new ArgumentException("Đoạn quét quá ngắn.");
        var direction = (end - start).GetNormal();
        using var sweep = new Line(start, end);
        List<double> values = [];
        foreach (var id in o.Sources)
        {
            var c = d.Path(id);
            SamePlane(c.StartPoint, start);
            using var hits = new Point3dCollection();
            sweep.IntersectWith(c, Intersect.OnBothOperands, hits, IntPtr.Zero, IntPtr.Zero);
            foreach (Point3d hit in hits) values.Add((hit - start).DotProduct(direction));
        }
        if (o.Endpoints == 1 && values.Count > 0)
        {
            values.Add(0);
            values.Add(start.DistanceTo(end));
        }
        var sorted = Stations(values);
        if (sorted.Length < 2) throw new ArgumentException("Đoạn quét phải cắt các đường tại ít nhất hai vị trí khác nhau.");
        for (int i = 1; i < sorted.Length; ++i)
            d.Aligned(start + direction * sorted[i - 1], start + direction * sorted[i], o.Points[2]);
    });
}
