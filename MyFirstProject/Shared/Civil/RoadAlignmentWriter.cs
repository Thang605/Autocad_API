using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject.Shared.Civil;

public static class RoadAlignmentWriter
{
    /// <summary>Tạo tim độc lập và kiểm tra lại; bên gọi phải bỏ giao dịch nếu có lỗi.</summary>
    public static ObjectId Create(Database db, Transaction tr, CurvePlan plan, string name, ObjectId layer,
        ObjectId style, ObjectId labelSet)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.IsValid) throw new InvalidOperationException(string.Join("; ", plan.Errors));
        ValidateTarget(db, tr, name, layer, style, labelSet);
        var civil = CivilDocument.GetCivilDocument(db);
        var id = Alignment.Create(civil, name.Trim(), ObjectId.Null, layer, style, labelSet);
        if (tr.GetObject(id, OpenMode.ForWrite) is not Alignment alignment || alignment.IsReferenceObject ||
            alignment.LayerId != layer || alignment.StyleId != style || alignment.Name != name.Trim())
            throw new InvalidOperationException("Không tạo được tim độc lập đúng tên, lớp và kiểu hiển thị.");
        AddElements(alignment.Entities, plan.Vertices);
        RoadAlignmentReader.Verify(alignment, plan, created: true);
        return id;
    }

    public static void ValidateTarget(Database db, Transaction tr, string name, ObjectId layer, ObjectId style, ObjectId labelSet)
    {
        var doc = Application.DocumentManager.MdiActiveDocument;
        if (doc == null || doc.Database != db || doc.IsReadOnly)
            throw new InvalidOperationException("Bản vẽ đích đã thay đổi hoặc chỉ đọc.");
        RoadAlignmentReader.RequireMeters(db);
        if (string.IsNullOrWhiteSpace(name) || !SurfaceHelpers.FindAlignmentByName(db, tr, name).IsNull)
            throw new InvalidOperationException("Tên tim trống hoặc đã tồn tại trong bản vẽ.");
        if (!PersistentState.IsAlive(layer, db) || tr.GetObject(layer, OpenMode.ForRead) is not LayerTableRecord record ||
            record.IsDependent || record.IsLocked || record.IsFrozen || record.IsOff)
            throw new InvalidOperationException("Lớp đích không hợp lệ, khóa, đóng băng hoặc đang tắt.");
        if (!PersistentState.IsAlive(style, db) || !PersistentState.IsAlive(labelSet, db) ||
            tr.GetObject(style, OpenMode.ForRead) is not AlignmentStyle || tr.GetObject(labelSet, OpenMode.ForRead) is not AlignmentLabelSetStyle)
            throw new InvalidOperationException("Chọn lại kiểu tim và bộ nhãn của bản vẽ đích.");
    }

    private static void AddElements(AlignmentEntityCollection entities, IReadOnlyList<RoadVertex> vertices)
    {
        static Point3d Point(RoadVertex v) => new(v.X, v.Y, 0);
        int[] lines = new int[vertices.Count - 1];
        for (int i = 0; i < lines.Length; i++)
        {
            var a = Point(vertices[i]);
            var b = Point(vertices[i + 1]);
            lines[i] = (i == 0 ? entities.AddFixedLine(a, b) : entities.AddFixedLine(lines[i - 1], a, b)).EntityId;
        }
        for (int i = 1; i < lines.Length; i++)
        {
            var p = vertices[i];
            if (p.Ls > 0)
                entities.AddFreeSCS(lines[i - 1], lines[i], p.Ls, p.Ls, SpiralParamType.Length,
                    p.Radius, false, Autodesk.Civil.SpiralType.Clothoid);
            else if (p.Radius > 0)
                entities.AddFreeCurve(lines[i - 1], lines[i], p.Radius, CurveParamType.Radius, false, CurveType.Compound);
        }
    }
}
