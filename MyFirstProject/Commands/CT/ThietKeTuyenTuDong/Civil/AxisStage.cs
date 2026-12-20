using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.DatabaseServices.Styles;
using DesignParameters = Civil3DCsharp.DesignParameters;
using StandardFactory = Civil3DCsharp.StandardFactory;
using Path = System.IO.Path;
using Polyline = Autodesk.AutoCAD.DatabaseServices.Polyline;
using MyFirstProject.Shared.Civil;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using CivilEntity = Autodesk.Civil.DatabaseServices.Entity;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class AxisStage
{
    // Lead đã mở, kích hoạt và khóa đúng bản sao. Không giữ DBObject qua lần mở lại.
    public static AxisData Build(Database db, RouteSpec r) => Run(db, r, true);

    public static void Verify(Database db, RouteSpec r, AxisData axis)
    {
        if (axis is null) throw new InvalidOperationException("Thiếu kết quả bình đồ để đối chiếu.");
        AxisRules.Compare(r.Axis, axis, Run(db, r, false));
    }

    private static AxisData Run(Database db, RouteSpec r, bool build)
    {
        var s = r.Axis;
        try
        {
            AxisRules.Validate(s);
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null || doc.Database != db || (build && doc.IsReadOnly))
                throw new InvalidOperationException("Không đúng bản sao đang hoạt động hoặc không thể ghi.");
            AxisRules.RequireCopy(r, db.Filename, build);
            var parameters = Parameters(s);
            using Transaction tr = db.TransactionManager.StartTransaction();
            RoadAlignmentReader.RequireMeters(db);
            var civil = CivilDocument.GetCivilDocument(db);
            var zone = civil.Settings.DrawingSettings.UnitZoneSettings.CoordinateSystemCode?.Trim();
            if (!s.Zone.Equals(zone, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Mã vùng tọa độ DWG '{zone}' không khớp '{s.Zone}'.");

            var tin = ReadTin(db, tr, r);
            var axis = Resolve(db, tr, civil, r, build, parameters);
            var result = ReadAxis(axis, tin, r, parameters);
            tr.Commit();
            return result;
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException($"Bình đồ {s.Alignment}, TIN {s.Surface}: {ex.Message}", ex);
        }
    }

    private static DesignParameters Parameters(AxisSpec s)
    {
        var standard = StandardFactory.GetAllStandards().SingleOrDefault(x => x.StandardName == s.Standard);
        if (standard == null || !standard.SupportedSpeeds.Contains(s.Speed))
            throw new InvalidOperationException($"Không có bộ tiêu chuẩn '{s.Standard}' với tốc độ {s.Speed} km/h.");
        var p = standard.GetParameters(s.Speed);
        if (p == null || p.DesignSpeed != s.Speed || !(p.MinRadiusLimit > 0 && p.MinCurveLength > 0 && p.MaxStraightLength > 0) ||
            new[] { p.MinRadiusLimit, p.MinRadiusNormal, p.MinCurveLength, p.MinTransitionCurveLength, p.MaxStraightLength,
                p.MinStraightLengthSameDirection, p.MinStraightLengthReverseDirection }.Any(v => !double.IsFinite(v) || v < 0))
            throw new InvalidOperationException($"Thiếu thông số bình đồ của {s.Standard}, {s.Speed} km/h.");
        return p;
    }

    private static TinSurface ReadTin(Database db, Transaction tr, RouteSpec r)
    {
        var s = r.Axis;
        var id = SurfaceHelpers.FindSurfaceByName(db, tr, s.Surface);
        if (!PersistentState.IsAlive(id, db) || tr.GetObject(id, OpenMode.ForRead) is not TinSurface tin || tin.Name != s.Surface)
            throw new InvalidOperationException($"Không tìm thấy đúng mặt TIN '{s.Surface}'.");
        CheckSource(tin, r);
        if (tin.IsOutOfDate) throw new InvalidOperationException($"Cần cập nhật TIN '{s.Surface}' ở nguồn trước.");
        var style = SurfaceHelpers.FindSurfaceStyleId(db, tr, s.SurfaceStyle, fallbackToFirst: false);
        if (!PersistentState.IsAlive(style, db) || tin.StyleId != style)
            throw new InvalidOperationException($"Thiếu hoặc chưa gán kiểu '{s.SurfaceStyle}' cho TIN '{s.Surface}'.");
        return tin;
    }

    private static void CheckSource(CivilEntity entity, RouteSpec r)
    {
        if (!entity.IsReferenceObject) return;
        if (entity.IsPartialReferenceObject || !entity.IsReferenceValid || entity.IsReferenceStale || !entity.IsReferencedSourceExisting)
            throw new InvalidOperationException($"Tham chiếu {entity.Name} thiếu, chỉ có một phần hoặc chưa đồng bộ.");
        var info = entity.GetReferenceInfo();
        if (!info.IsSourceDrawingExistent || !Path.IsPathFullyQualified(info.SourceDrawing) || !File.Exists(info.SourceDrawing) ||
            (info.HandleHigh == 0 && info.HandleLow == 0) || !r.References.Any(path =>
                string.Equals(Path.GetFullPath(path), Path.GetFullPath(info.SourceDrawing), StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"Chưa xác minh nguồn {entity.Name}: kiểm tra liên kết và khai báo References: {info.SourceDrawing}.");
    }

    private static Alignment Resolve(Database db, Transaction tr, CivilDocument civil, RouteSpec r, bool build, DesignParameters p)
    {
        var s = r.Axis;
        var layers = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (!layers.Has(s.Layer)) throw new InvalidOperationException($"Không có lớp tim '{s.Layer}'.");
        ObjectId layer = layers[s.Layer], style = ObjectId.Null;
        foreach (ObjectId candidate in civil.Styles.AlignmentStyles)
            if (tr.GetObject(candidate, OpenMode.ForRead) is AlignmentStyle item && item.Name == s.AlignmentStyle) style = candidate;
        if (style.IsNull) throw new InvalidOperationException($"Không có kiểu tim '{s.AlignmentStyle}'.");
        var id = SurfaceHelpers.FindAlignmentByName(db, tr, s.Alignment);
        CurvePlan? plan = null;
        if (s.Vertices.Length > 0)
        {
            ObjectId labels = ObjectId.Null;
            foreach (ObjectId candidate in civil.Styles.LabelSetStyles.AlignmentLabelSetStyles)
                if (tr.GetObject(candidate, OpenMode.ForRead) is AlignmentLabelSetStyle set && set.Name == s.LabelSet) labels = candidate;
            if (labels.IsNull) throw new InvalidOperationException($"Không có bộ nhãn tim '{s.LabelSet}'.");
            plan = Plan(db, tr, r, p);
            if (build)
            {
                if (!id.IsNull) throw new InvalidOperationException($"Đã có tim '{s.Alignment}', không ghi đè.");
                id = RoadAlignmentWriter.Create(db, tr, plan, s.Alignment, layer, style, labels);
                var created = (Alignment)tr.GetObject(id, OpenMode.ForWrite);
                created.ReferencePointStation += s.StartStation!.Value - created.StartingStation;
            }
        }
        if (!PersistentState.IsAlive(id, db) || tr.GetObject(id, OpenMode.ForRead) is not Alignment axis || axis.Name != s.Alignment)
            throw new InvalidOperationException($"Không tìm thấy đúng tim '{s.Alignment}'.");
        CheckSource(axis, r);
        RoadAuditReader.Validate(axis);
        if (axis.LayerId != layer || axis.StyleId != style)
            throw new InvalidOperationException($"Tim '{s.Alignment}' không đúng lớp '{s.Layer}' hoặc kiểu '{s.AlignmentStyle}'.");
        if (plan != null)
        {
            if (axis.IsReferenceObject) throw new InvalidOperationException("Tim vừa dựng phải độc lập, không được là tham chiếu.");
            RoadAlignmentReader.Verify(axis, plan, created: true);
        }
        return axis;
    }

    private static CurvePlan Plan(Database db, Transaction tr, RouteSpec r, DesignParameters p)
    {
        var s = r.Axis;
        var handle = new Handle(Convert.ToInt64(s.VertexHandle, 16));
        if (!db.TryGetObjectId(handle, out var id) || !PersistentState.IsAlive(id, db))
            throw new InvalidOperationException($"Không tìm thấy đường đỉnh {s.VertexHandle}.");
        var source = tr.GetObject(id, OpenMode.ForRead);
        if (source is Alignment survey) CheckSource(survey, r);
        else if (source is Polyline && source.OwnerId != SymbolUtilityServices.GetBlockModelSpaceId(db))
            throw new InvalidOperationException("Đường đỉnh phải nằm trong không gian mô hình của DWG.");
        var vertices = RoadAlignmentReader.ReadVertices(db, tr, id, straightOnly: true);
        if (vertices.Length != s.Vertices.Length) throw new InvalidOperationException("Số PI khai báo khác đường đỉnh.");
        for (int i = 0; i < vertices.Length; i++)
        {
            var v = vertices[i];
            var x = s.Vertices[i];
            if (!(double.Hypot(v.X - x.X, v.Y - x.Y) <= s.XYTolerance))
                throw new InvalidOperationException($"PI {i + 1} sai tọa độ hoặc thứ tự đường đỉnh.");
            vertices[i] = new(v.X, v.Y, x.Radius, x.Ls, x.PassThrough ? RoadLock.PassThrough : RoadLock.FixedPI, s.XYTolerance);
        }
        var limits = new RoadLimits(p.MinRadiusLimit, p.MinRadiusNormal, p.MinCurveLength, p.MinTransitionCurveLength,
            p.MaxStraightLength, p.MinStraightLengthSameDirection, p.MinStraightLengthReverseDirection);
        var plan = RoadCurves.Evaluate(vertices, limits);
        if (!plan.IsValid) throw new InvalidOperationException(string.Join("; ", plan.Errors));
        return plan;
    }

    private static AxisData ReadAxis(Alignment axis, TinSurface tin, RouteSpec r, DesignParameters p)
    {
        double start = axis.StartingStation, end = axis.EndingStation;
        var s = r.Axis;
        var required = AxisRules.RequiredStations(r, start, end);
        var joints = new List<double>(required);
        var bends = new List<Bend>();
        var entities = axis.Entities;
        for (int i = 0; i < entities.Count; i++)
        {
            switch (entities.GetEntityByOrder(i))
            {
                case AlignmentLine line:
                    joints.AddRange([line.StartStation, line.EndStation]);
                    break;
                case AlignmentArc a:
                    joints.AddRange([a.StartStation, a.EndStation]);
                    bends.Add(new(a.StartStation, a.EndStation, a.Radius, a.Clockwise, 0, 0));
                    break;
                case AlignmentSCS scs:
                    var entry = scs.SpiralIn;
                    var arc = scs.Arc;
                    var exit = scs.SpiralOut;
                    joints.AddRange([entry.StartStation, entry.EndStation, arc.StartStation, arc.EndStation,
                        exit.StartStation, exit.EndStation]);
                    bends.Add(new(entry.StartStation, exit.EndStation, arc.Radius, arc.Clockwise, entry.Length, exit.Length));
                    break;
                default:
                    throw new InvalidOperationException($"Phần tử {i + 1} không phải đoạn thẳng, cung tròn hoặc cụm SCS.");
            }
        }
        if (joints.Any(x => !double.IsFinite(x) || x < start - RoadAudit.Epsilon || x > end + RoadAudit.Epsilon) ||
            !(Math.Abs(end - start - axis.Length) <= RoadAlignmentReader.Tolerance))
            throw new InvalidOperationException("Lý trình phần tử hoặc chiều dài tim không khớp.");
        var curves = bends.ToArray();
        AxisRules.CheckGeometry(curves, start, end,
            new(p.MinRadiusLimit, p.MinCurveLength, p.MinTransitionCurveLength, p.MaxStraightLength));
        // Không yêu cầu tim khảo sát thứ hai; chỉ bỏ đúng thông báo thiếu đối tượng tùy chọn đó.
        var failures = RoadAuditReader.Read(axis, null, tin, s.Step, true, p)
            .Where(f => f.Level is not ("Thông tin" or "Đạt") && !(f.Level == "Thiếu dữ liệu" && f.Kind == "Tim khảo sát"))
            .Select(f => $"{f.Kind} tại {f.Station} m: {f.Detail}").ToArray();
        if (failures.Length > 0) throw new InvalidOperationException(string.Join("; ", failures));
        var stations = RoadAudit.Stations(start, end, s.Step, joints);
        var ground = stations.Select(station => Sample(axis, tin, station)).ToArray();
        AxisRules.CheckMarks(s, ground);
        return new(ground, curves);
    }

    private static Ground Sample(Alignment axis, TinSurface tin, double station)
    {
        try
        {
            double x = double.NaN, y = double.NaN;
            axis.PointLocation(station, 0, ref x, ref y);
            if (!double.IsFinite(x) || !double.IsFinite(y)) throw new InvalidOperationException("Tọa độ không hữu hạn.");
            double z = tin.FindElevationAtXY(x, y);
            if (!double.IsFinite(z)) throw new InvalidOperationException("Cao độ không hữu hạn.");
            return new(station, z, x, y);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Không lấy được mẫu tim trên TIN '{tin.Name}' tại {station} m: {ex.Message}", ex);
        }
    }
}
