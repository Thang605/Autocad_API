using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.VeNgatDoan;

internal static class VeNgatDoanService
{
    public static int Execute(Database db, Editor ed, VeNgatDoanOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var a = o.Points[0];
        var b = o.Points[1];
        var v = b - a;
        var n = Left(v);
        var mid = a + v * .5;
        double size = Math.Min(v.Length / 6, o.Size * d.K);
        var dx = v.GetNormal() * size;
        var dy = n * size;
        d.PathThrough([a, mid - dx, mid - dx * .4 + dy, mid + dx * .4 - dy, mid + dx, b]);
    });
}
