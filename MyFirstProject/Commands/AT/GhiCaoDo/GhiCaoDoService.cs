using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.GhiCaoDo;

internal static class GhiCaoDoService
{
    public static int Execute(Database db, Editor ed, GhiCaoDoOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var datum = o.Points[0];
        double k = d.K;
        foreach (var point in o.Points.Skip(1))
        {
            var shoulder = point + new Vector3d(2 * k, 2 * k, 0);
            var value = Level(o.Datum, point.Y, datum.Y, o.Factor, o.Precision);
            using var text = new DBText();
            text.SetDatabaseDefaults(db);
            text.TextStyleId = d.TextStyle;
            text.Height = 2 * k;
            text.WidthFactor = .9;
            text.Position = shoulder + Vector3d.YAxis * (.5 * k);
            text.TextString = value;
            d.Add(text);
            double width = text.GeometricExtents.MaxPoint.X - text.GeometricExtents.MinPoint.X;
            d.PathThrough([point + new Vector3d(-2 * k, 2 * k, 0), point, shoulder,
                shoulder + Vector3d.XAxis * (width + k)]);
        }
    });
}
