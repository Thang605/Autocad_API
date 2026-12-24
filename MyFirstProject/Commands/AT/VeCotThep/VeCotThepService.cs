using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.VeCotThep;

internal static class VeCotThepService
{
    public static int Execute(Database db, Editor ed, VeCotThepOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var bars = Bars(o.Width, o.Height, o.Cover, o.Tie, o.Diameter, o.Count);
        var origin = o.Points[0];
        double inset = (o.Cover + o.Tie / 2) / 1000;
        // Đai biểu diễn theo tim, không dùng độ rộng Polyline và không hatch lõi.
        d.Rectangle(origin + new Vector3d(inset, inset, 0), o.Width / 1000 - inset * 2, o.Height / 1000 - inset * 2);
        foreach (var (x, y) in bars)
        {
            using var bar = new Circle(origin + new Vector3d(x / 1000, y / 1000, 0), Vector3d.ZAxis, o.Diameter / 2000);
            d.Add(bar);
        }
    });
}
