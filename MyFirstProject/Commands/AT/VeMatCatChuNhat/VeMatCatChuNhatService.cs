using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.VeMatCatChuNhat;

internal static class VeMatCatChuNhatService
{
    public static int Execute(Database db, Editor ed, VeMatCatChuNhatOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var a = o.Points[0];
        double w = o.Width / 1000, h = o.Height / 1000, gap = o.Gap * d.K;
        d.Rectangle(a, w, h);
        d.Aligned(a, a + Vector3d.XAxis * w, a - Vector3d.YAxis * gap);
        d.Aligned(a, a + Vector3d.YAxis * h, a - Vector3d.XAxis * gap);
    });
}
