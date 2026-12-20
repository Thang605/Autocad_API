using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices.Styles;
using Civil3DCsharp;
using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using Alignment = Autodesk.Civil.DatabaseServices.Alignment;

namespace MyFirstProject.Commands.CTA.ThietKeTimTuyen;

internal static class ThietKeTimTuyenService
{
    internal static (List<NamedObjectItem> Layers, List<NamedObjectItem> Styles, List<NamedObjectItem> Labels)
        Choices(Database db)
    {
        var names = DrawingComboBoxes.GetLayerNames(db);
        using Transaction tr = db.TransactionManager.StartTransaction();
        RoadAlignmentReader.RequireMeters(db);
        var table = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        var layers = names.Select(n => new NamedObjectItem(n, table[n])).ToList();
        var civil = CivilDocument.GetCivilDocument(db);
        List<NamedObjectItem> styles = [], labels = [];
        foreach (ObjectId id in civil.Styles.AlignmentStyles)
            if (tr.GetObject(id, OpenMode.ForRead) is AlignmentStyle style) styles.Add(new(style.Name, id));
        foreach (ObjectId id in civil.Styles.LabelSetStyles.AlignmentLabelSetStyles)
            if (tr.GetObject(id, OpenMode.ForRead) is AlignmentLabelSetStyle label) labels.Add(new(label.Name, id));
        tr.Commit();
        return (layers, styles, labels);
    }

    internal static (RoadVertex[] Vertices, string Name) ReadSource(Database db, ObjectId id)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        var vertices = RoadAlignmentReader.ReadVertices(db, tr, id, straightOnly: true);
        string name = tr.GetObject(id, OpenMode.ForRead) is Alignment a ? a.Name : "Đa tuyến";
        tr.Commit();
        return (vertices, $"{name} [{id.Handle}] · {vertices.Length} điểm · giữ đầu và cuối");
    }

    internal static RoadLimits Limits(string standard, int speed)
    {
        var selected = StandardFactory.GetAllStandards().SingleOrDefault(s => s.StandardName == standard);
        if (selected == null || !selected.SupportedSpeeds.Contains(speed))
            throw new InvalidOperationException("Chọn tiêu chuẩn và vận tốc thiết kế.");
        var p = selected.GetParameters(speed);
        if (p == null || p.DesignSpeed != speed || !(p.MinRadiusLimit > 0))
            throw new InvalidOperationException("Thiếu số liệu bán kính giới hạn cho vận tốc đã chọn.");
        return new(p.MinRadiusLimit, p.MinRadiusNormal, p.MinCurveLength, p.MinTransitionCurveLength,
            p.MaxStraightLength, p.MinStraightLengthSameDirection, p.MinStraightLengthReverseDirection);
    }

    internal static void CheckBeforeCreate(Database db, ThietKeTimTuyenOptions options)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        Validate(db, tr, options);
        tr.Commit();
    }

    internal static ObjectId Execute(Database db, ThietKeTimTuyenOptions options)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        Validate(db, tr, options);
        var id = RoadAlignmentWriter.Create(db, tr, options.Plan, options.Name, options.Layer, options.Style, options.LabelSet);
        tr.Commit();
        return id;
    }

    private static void Validate(Database db, Transaction tr, ThietKeTimTuyenOptions options)
    {
        var plan = options.Plan;
        if (!plan.IsValid || plan.Limits != Limits(options.Standard, options.Speed))
            throw new InvalidOperationException("Phương án hoặc ngưỡng đã đổi, cần xem trước lại.");
        var source = RoadAlignmentReader.ReadVertices(db, tr, options.SourceId, straightOnly: true);
        if (!source.SequenceEqual(options.Source) || source.Length != plan.Vertices.Count)
            throw new InvalidOperationException("Đường đỉnh nguồn đã đổi. Hãy chọn lại và kiểm tra thông số.");
        for (int i = 0; i < source.Length; i++)
        {
            var v = plan.Vertices[i];
            if ((i == 0 || i == source.Length - 1 || v.Lock != RoadLock.Free) && v.Point != source[i].Point)
                throw new InvalidOperationException($"PI {i + 1}: tọa độ điểm giữ khác nguồn.");
        }
        RoadAlignmentWriter.ValidateTarget(db, tr, options.Name, options.Layer, options.Style, options.LabelSet);
    }
}
