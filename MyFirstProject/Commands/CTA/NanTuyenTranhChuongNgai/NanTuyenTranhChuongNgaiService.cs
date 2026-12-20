using Autodesk.AutoCAD.DatabaseServices;
using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using Alignment = Autodesk.Civil.DatabaseServices.Alignment;
using Design = MyFirstProject.Commands.CTA.ThietKeTimTuyen.ThietKeTimTuyenService;

namespace MyFirstProject.Commands.CTA.NanTuyenTranhChuongNgai;

internal static class NanTuyenTranhChuongNgaiService
{
    internal static RoadSource ReadSource(Database db, ObjectId id)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        var source = Source(db, tr, id);
        tr.Commit();
        return source;
    }

    private static RoadSource Source(Database db, Transaction tr, ObjectId id)
    {
        var vertices = RoadAlignmentReader.ReadVertices(db, tr, id);
        var alignment = tr.GetObject(id, OpenMode.ForRead) as Alignment;
        return new(id, alignment?.Name ?? "Đường đỉnh", alignment?.StartingStation ?? 0, vertices);
    }

    internal static Boundary ReadBoundary(Database db, ObjectId id, bool closed)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        var edge = ReadEdge(db, tr, id, closed);
        tr.Commit();
        return edge;
    }

    private static Boundary ReadEdge(Database db, Transaction tr, ObjectId id, bool closed)
    {
        if (!PersistentState.IsAlive(id, db) || tr.GetObject(id, OpenMode.ForRead) is not Polyline p ||
            p.Closed != closed || Math.Abs(p.Normal.Z) < 1 - 1e-12 || p.NumberOfVertices < (closed ? 3 : 2) ||
            p.NumberOfVertices > 4096)
            throw new InvalidOperationException($"Chọn đa tuyến nhẹ nằm ngang, {(closed ? "kín" : "mở")}, tối đa 4096 đỉnh.");
        var points = new RoadPoint[p.NumberOfVertices];
        for (int i = 0; i < points.Length; i++)
        {
            if (p.GetBulgeAt(i) != 0 || ((closed || i + 1 < points.Length) &&
                (p.GetSegmentType(i) != SegmentType.Line || p.GetStartWidthAt(i) != 0 || p.GetEndWidthAt(i) != 0)))
                throw new InvalidOperationException($"Cạnh {i + 1}: chỉ nhận đoạn thẳng không bề rộng. Hãy chọn ranh ngoài thực.");
            var xy = p.GetPoint3dAt(i);
            points[i] = new(xy.X, xy.Y);
        }
        if (closed) RoadClearance.ValidatePolygon(points);
        return new(id, closed, p.Elevation, points);
    }

    internal static void ValidateTarget(Database db, NanTuyenTranhChuongNgaiOptions options)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        Validate(db, tr, options);
        tr.Commit();
    }

    private static void Validate(Database db, Transaction tr, NanTuyenTranhChuongNgaiOptions o)
    {
        RoadAlignmentWriter.ValidateTarget(db, tr, o.Name, o.Layer, o.Style, o.LabelSet);
        if (!o.Source.SameAs(Source(db, tr, o.Source.Id)) || o.Choice.Plan.Limits != Design.Limits(o.Standard, o.Speed))
            throw new InvalidOperationException("Tim nguồn hoặc ngưỡng đã thay đổi. Hãy chọn và tính lại.");
        var a = o.Barrier.First;
        var b = o.Barrier.Second;
        if (!a.SameAs(ReadEdge(db, tr, a.Id, b == null)) ||
            b != null && !b.SameAs(ReadEdge(db, tr, b.Id, false)) || !o.Barrier.Polygon.SequenceEqual(o.Search.Polygon))
            throw new InvalidOperationException("Vật cản đã thay đổi. Hãy chọn và xác nhận lại.");
    }

    internal static string Execute(Database db, NanTuyenTranhChuongNgaiOptions o)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        Validate(db, tr, o);
        var plan = o.Choice.Plan;
        var id = RoadAlignmentWriter.Create(db, tr, plan, o.Name, o.Layer, o.Style, o.LabelSet);
        var alignment = (Alignment)tr.GetObject(id, OpenMode.ForRead);
        if (alignment.StationEquations.Count != 0 || !double.IsFinite(alignment.StartingStation))
            throw new InvalidOperationException("Không đối chiếu được lý trình tim mới.");
        RoadPoint Locate(double distance)
        {
            double x = 0, y = 0;
            alignment.PointLocation(alignment.StartingStation + Math.Min(distance, alignment.Length), 0, ref x, ref y);
            return new(x, y);
        }
        // Writer đã kiểm PI, tiếp tuyến, ràng buộc, cong và điểm bắt buộc. Kiểm lại từng dây trên Civil.
        var actual = RoadClearance.Check(plan, o.Search, default, Locate);
        double station = alignment.StartingStation + actual.Distance;
        if (!actual.Clear || Math.Abs(actual.Gap - o.Choice.Reading.Gap) > RoadAlignmentReader.Tolerance)
            throw new InvalidOperationException($"Hở thực khác dự kiến hoặc vướng tại LT {station:F3} m. Không ghi tim.");
        string report = $"Đã tạo {alignment.Name} [{id.Handle}], LT đầu {alignment.StartingStation:F3} m. " +
            $"Hở dự phòng {actual.Gap:G6} m tại LT ≈ {station:F3} m theo kịch bản, chưa kiểm địa hình.";
        tr.Commit();
        return report;
    }
}
