using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using MyFirstProject.Shared.Cad;
using static MyFirstProject.Shared.Cad.QuickDraft;
using static MyFirstProject.Shared.Cad.QuickDraftMath;

namespace MyFirstProject.Commands.AT.GhiChuVatLieu;

internal static class GhiChuVatLieuService
{
    public static int Execute(Database db, Editor ed, GhiChuVatLieuOptions o) => QuickDraft.Run(db, ed, o, d =>
    {
        var arrow = o.Points[0];
        var place = o.Points[1];
        SamePlane(arrow, place);
        if (arrow.DistanceTo(place) <= Eps) throw new ArgumentException("Vị trí chữ phải khác đầu mũi tên.");
        using var leader = new MLeader();
        leader.SetDatabaseDefaults(db);
        leader.MLeaderStyle = d.LeaderStyle;
        leader.ContentType = ContentType.MTextContent;
        leader.Scale = d.K;
        leader.ArrowSize = 1.8;
        leader.TextStyleId = d.TextStyle;
        leader.TextHeight = 2;
        using var note = new MText();
        note.SetDatabaseDefaults(db);
        note.TextStyleId = d.TextStyle;
        note.TextHeight = 2 * d.K;
        note.Contents = o.Note.Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}");
        note.Location = place;
        leader.MText = note;
        int line = leader.AddLeaderLine(leader.AddLeader());
        leader.AddFirstVertex(line, arrow);
        leader.AddLastVertex(line, place);
        leader.TextLocation = place;
        d.Add(leader);
    });
}
