using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using MyFirstProject.Shared.UI;
using CD = Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal static partial class TongHopDataShortcutsService
{
    private static ShortcutItem[] ReadItems(Database db, CivilDocument civil, bool target)
    {
        using var tr = db.TransactionManager.StartTransaction();
        T Read<T>(ObjectId id) where T : DBObject
        {
            Need(PersistentState.IsAlive(id, db), "Đối tượng không còn trong bản vẽ.");
            return (T)tr.GetObject(id, OpenMode.ForRead);
        }
        List<ShortcutItem> items = [];
        HashSet<ObjectId> allowed = [];
        foreach (ObjectId id in civil.GetAlignmentIds())
        {
            var axis = Read<CD.Alignment>(id);
            if (!target && axis.IsReferenceObject)
            {
                bool localChild = axis.GetProfileIds().Cast<ObjectId>().Any(i => !Read<CD.Profile>(i).IsReferenceObject) ||
                    axis.GetSampleLineGroupIds().Cast<ObjectId>().Any(i => !Read<CD.SampleLineGroup>(i).IsReferenceObject);
                Need(!localChild, $"{axis.Name}: chưa hỗ trợ trắc dọc hoặc nhóm cọc cục bộ dưới tim tham chiếu. Chọn nguồn có cả tim mẹ và đối tượng con cục bộ.");
                continue;
            }
            var key = ReadKey(axis, ShortcutKind.Alignment, db, target);
            items.Add(new(key, null, MeasureAxis(axis)));
            allowed.Add(id);
            foreach (ObjectId profileId in axis.GetProfileIds())
            {
                var profile = Read<CD.Profile>(profileId);
                if (!target && profile.IsReferenceObject) continue;
                items.Add(new(ReadKey(profile, ShortcutKind.Profile, db, target), key, MeasureProfile(profile)));
                allowed.Add(profileId);
            }
            foreach (ObjectId groupId in axis.GetSampleLineGroupIds())
            {
                var group = Read<CD.SampleLineGroup>(groupId);
                if (!target && group.IsReferenceObject) continue;
                var geometry = new ShortcutGeometry();
                var lines = group.GetSampleLineIds();
                Need(lines.Count > 0, "Nhóm cọc rỗng: " + group.Name);
                foreach (ObjectId lineId in lines)
                {
                    var line = Read<CD.SampleLine>(lineId);
                    List<ShortcutVertex> vertices = [];
                    foreach (CD.SampleLineVertex vertex in line.Vertices) vertices.Add(ToVertex(vertex.Location));
                    geometry.AddSampleLine(line.Station, vertices);
                    allowed.Add(lineId);
                    if (target) foreach (ObjectId sectionId in line.GetSectionIds()) allowed.Add(sectionId);
                }
                if (target) foreach (ObjectId label in CD.SampleLineLabelGroup.GetAvailableLabelGroupIds(groupId)) allowed.Add(label);
                items.Add(new(ReadKey(group, ShortcutKind.SampleLineGroup, db, target), key, geometry.Signature()));
                allowed.Add(groupId);
            }
        }
        foreach (ObjectId id in civil.GetSurfaceIds())
        {
            var surface = Read<CD.Surface>(id);
            if (!target && surface.IsReferenceObject) continue;
            items.Add(new(ReadKey(surface, ShortcutKind.Surface, db, target), null, MeasureSurface(surface)));
            allowed.Add(id);
        }
        if (target) CheckContents(db, civil, tr, allowed);
        tr.Commit();
        return items.ToArray();
    }

    private static ShortcutKey ReadKey(CD.Entity entity, ShortcutKind kind, Database db, bool target)
    {
        if (!target) return new(db.Filename, kind, entity.Name, unchecked((ulong)entity.Handle.Value));
        Need(entity.IsReferenceObject, "Không chấp nhận đối tượng cục bộ: " + entity.Name);
        Need(entity.IsReferenceValid && !entity.IsReferenceStale && entity.IsReferencedSourceExisting &&
             !entity.IsPartialReferenceObject, "Liên kết lỗi, một phần hoặc chưa đồng bộ: " + entity.Name);
        var info = entity.GetReferenceInfo();
        Need(info.IsSourceDrawingExistent && Path.IsPathFullyQualified(info.SourceDrawing) && File.Exists(info.SourceDrawing),
            "Không tìm thấy nguồn của " + entity.Name);
        ulong handle = ((ulong)info.HandleHigh << 32) | info.HandleLow;
        Need(handle != 0 && info.Type.ToString() == kind.ToString() &&
            Eq(info.Name, info.SourceDrawing + ":" + entity.Name), "Sai thông tin khóa DREF: " + entity.Name);
        return new(Path.GetFullPath(info.SourceDrawing), kind, entity.Name, handle);
    }

    private static void CheckContents(Database db, CivilDocument civil, Transaction tr, HashSet<ObjectId> allowed)
    {
        Need(civil.CorridorCollection.Count == 0, "Nền chứa corridor.");
        var blocks = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        foreach (ObjectId blockId in blocks)
        {
            var record = (BlockTableRecord)tr.GetObject(blockId, OpenMode.ForRead);
            Need(!record.IsFromExternalReference, "Nền có Xref: " + record.Name);
            if (!record.IsLayout) continue;
            foreach (ObjectId id in record)
            {
                if (allowed.Contains(id)) continue;
                var entity = tr.GetObject(id, OpenMode.ForRead);
                if (entity is CD.Site or Viewport) continue;
                throw new InvalidDataException($"Nền phải sạch hoặc chỉ chứa DREF. Có {id.ObjectClass.DxfName} #{id.Handle} trong {record.Name}.");
            }
        }
    }

    private static double[] MeasureAxis(CD.Alignment axis)
    {
        Need(axis.Length > 0, "Tim không có chiều dài: " + axis.Name);
        List<double> values = [axis.Length, axis.StartingStation, axis.EndingStation, axis.Entities.Count];
        for (int i = 0; i <= 8; i++)
        {
            double x = 0, y = 0;
            var station = i == 8 ? axis.EndingStation : axis.StartingStation + (axis.EndingStation - axis.StartingStation) * i / 8;
            axis.PointLocation(station, 0, ref x, ref y);
            values.AddRange([x, y]);
        }
        return values.ToArray();
    }

    private static double[] MeasureProfile(CD.Profile profile)
    {
        var start = profile.StartingStation;
        var end = profile.EndingStation;
        Need(end > start, "Profile không có phạm vi: " + profile.Name);
        List<double> values = [start, end, profile.PVIs.Count];
        for (int i = 0; i <= 8; i++) values.Add(profile.ElevationAt(i == 8 ? end : start + (end - start) * i / 8));
        return values.ToArray();
    }

    private static ShortcutVertex ToVertex(Autodesk.AutoCAD.Geometry.Point3d p) => new(p.X, p.Y, p.Z);

    private static double[] MeasureSurface(CD.Surface surface)
    {
        var props = surface.GetGeneralProperties();
        Need(props.NumberOfPoints > 0, "Bề mặt chưa có điểm: " + surface.Name);
        double[] stats = [props.NumberOfPoints, props.MinimumElevation, props.MaximumElevation, props.MeanElevation,
            props.MinimumCoordinateX, props.MinimumCoordinateY, props.MaximumCoordinateX, props.MaximumCoordinateY];
        if (surface is not CD.TinSurface tin) return stats;

        var geometry = new ShortcutGeometry();
        using var triangles = tin.GetTriangles(false); // Không tính tam giác bị ẩn.
        Need(triangles.Count > 0, "TIN không có tam giác hiển thị: " + surface.Name);
        foreach (CD.TinSurfaceTriangle triangle in triangles)
        {
            using (triangle)
            {
                using var a = triangle.Vertex1;
                using var b = triangle.Vertex2;
                using var c = triangle.Vertex3;
                geometry.AddTriangle(ToVertex(a.Location), ToVertex(b.Location), ToVertex(c.Location));
            }
        }
        return [.. stats, .. geometry.Signature()];
    }
}
