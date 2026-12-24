using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.VeDuongDoc;

internal static class VeDuongDocService
{
    public static int Execute(Database db, Editor ed, VeDuongDocOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var (x, y) = Slope(o.Run, o.Percent, o.Direction == 1);
        using var line = new Line(o.Points[0], o.Points[0] + new Vector3d(x, y, 0));
        d.Add(line);
    });
}
