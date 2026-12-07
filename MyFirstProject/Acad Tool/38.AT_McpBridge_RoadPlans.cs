using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.Mcp;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using Intersection = Autodesk.Civil.DatabaseServices.Intersection;

namespace Civil3DCsharp;

public partial class AT_McpBridgeServer
{
    private static Alignment RoadAlignment(Database db, Transaction tr, JsonElement root, string key)
    {
        ObjectId id = ResolveHandleOrThrow(db, GetStr(root, key, ""));
        if (tr.GetObject(id, OpenMode.ForRead) is not Alignment road || road.AlignmentType != AlignmentType.Centerline)
            throw new ArgumentException("Cần Handle của tim tuyến Centerline trong bản vẽ.");
        return road;
    }

    private static object PreviewRoad(Document doc, JsonElement root)
    {
        Database db = doc.Database;
        using Transaction tr = db.TransactionManager.StartTransaction();
        CivilDocument civil = CivilDocument.GetCivilDocument(db);
        string units = civil.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits.ToString();
        string kind = GetStr(root, "kind", "");
        object preview;
        if (kind == "intersection")
        {
            var first = RoadAlignment(db, tr, root, "primary");
            var second = RoadAlignment(db, tr, root, "secondary");
            if (first.ObjectId == second.ObjectId) throw new ArgumentException("Cần hai tim tuyến khác nhau.");
            using var hits = new Point3dCollection();
            first.IntersectWith(second, Intersect.OnBothOperands, hits, IntPtr.Zero, IntPtr.Zero);
            var points = new List<Point3d>();
            foreach (Point3d hit in hits)
                if (!points.Any(p => p.DistanceTo(hit) < 1e-6)) points.Add(hit);
            if (points.Count == 0) throw new ArgumentException("Hai tim tuyến không có điểm giao.");
            Point3d target;
            if (root.TryGetProperty("location", out var loc) && loc.ValueKind != JsonValueKind.Null)
            {
                var xy = ParseRequiredPoint2D(root, "location");
                var matches = points.Where(p => double.Hypot(p.X - xy.X, p.Y - xy.Y) < 0.001).ToList();
                if (matches.Count != 1) throw new ArgumentException("Tọa độ phải xác định đúng một giao điểm WCS.");
                target = matches[0];
            }
            else if (points.Count == 1) target = points[0];
            else return new { status = "choose_location", candidates = points.Select(p => new[] { p.X, p.Y }).ToArray(),
                message = "Có nhiều điểm giao. Chọn tọa độ WCS trước khi lập kế hoạch." };
            if (FindRoadIntersection(civil, tr, first.ObjectId, second.ObjectId, target) != null)
                throw new ArgumentException("Nút giao của hai tuyến đã tồn tại tại vị trí này.");
            preview = new { status = "ok", kind, name = first.Name + " × " + second.Name, primary = first.Handle.ToString(),
                secondary = second.Handle.ToString(), points = new[] { new[] { target.X, target.Y } }, units,
                effect = $"Mở trình Create Intersection. Chọn đúng giao điểm trong bảng, đặt {first.Name} làm đường chính và hoàn tất trong CAD. Sau đó bấm Đối soát." };
        }
        else if (kind == "alignment")
        {
            string name = GetStr(root, "name", "").Trim();
            if (name.Length is 0 or > 255) throw new ArgumentException("Tên tuyến phải có từ 1 đến 255 ký tự.");
            foreach (ObjectId id in civil.GetAlignmentIds())
                if (tr.GetObject(id, OpenMode.ForRead) is Alignment al && string.Equals(name, al.Name, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Tên tuyến đã tồn tại.");
            List<McpPoint2D> points;
            string effect = "Tạo tim tuyến gồm các đoạn thẳng qua các điểm WCS theo thứ tự.";
            if (root.TryGetProperty("points", out var coords) && coords.ValueKind == JsonValueKind.Array)
            {
                if (coords.GetArrayLength() > 256 || coords.EnumerateArray().Any(p => p.ValueKind != JsonValueKind.Array || p.GetArrayLength() != 2))
                    throw new ArgumentException("Dùng từ 2 đến 256 điểm WCS [X,Y].");
                points = ParsePoint2DArrayOrThrow(coords, "points");
            }
            else
            {
                var primary = RoadAlignment(db, tr, root, "primary");
                points = CrossingRoadPoints(primary, root);
                effect = $"Tạo tim tuyến cắt {primary.Name} tại lý trình {root.GetProperty("station")}, góc {root.GetProperty("angle")}° ngược chiều kim đồng hồ. " +
                    $"Chiều dài trước và sau giao điểm: {root.GetProperty("before")} / {root.GetProperty("after")} {units}.";
            }
            var valid = McpCivilEngineeringCore.ValidateAlignmentPoints(points);
            if (!valid.Ok) throw new ArgumentException(valid.ErrorMessage);
            preview = new { status = "ok", kind, name, points = points.Select(p => new[] { p.X, p.Y }).ToArray(),
                length = valid.TotalLength, units, effect };
        }
        else throw new ArgumentException("Loại kế hoạch chưa được hỗ trợ.");
        tr.Commit();
        return preview;
    }

    private static List<McpPoint2D> CrossingRoadPoints(Alignment primary, JsonElement root)
    {
        double station = ParseRequiredFiniteDouble(root, "station"), angle = ParseRequiredFiniteDouble(root, "angle");
        double before = ParseRequiredFiniteDouble(root, "before"), after = ParseRequiredFiniteDouble(root, "after");
        if (station < primary.StartingStation || station > primary.EndingStation ||
            before < 0 || after < 0 || before + after <= 0 || Math.Abs(Math.Sin(angle * Math.PI / 180)) < 1e-6)
            throw new ArgumentException("Kiểm tra lý trình, góc giao và chiều dài hai nhánh.");
        double x = 0, y = 0, rx = 0, ry = 0;
        primary.PointLocation(station, 0, ref x, ref y);
        primary.PointLocation(station, 1, ref rx, ref ry);
        // Positive offset is right of increasing station. Rotate that normal to the tangent, then by the requested CCW angle.
        double heading = Math.Atan2(rx - x, y - ry) + angle * Math.PI / 180;
        double dx = Math.Cos(heading), dy = Math.Sin(heading);
        return [new(x - before * dx, y - before * dy), new(x + after * dx, y + after * dy)];
    }

    private static Intersection? FindRoadIntersection(CivilDocument civil, Transaction tr, ObjectId a, ObjectId b, Point3d target)
    {
        foreach (ObjectId id in civil.GetIntersectionIds())
        {
            if (tr.GetObject(id, OpenMode.ForRead) is not Intersection node ||
                double.Hypot(node.Location.X - target.X, node.Location.Y - target.Y) > 1e-5) continue;
            var roadIds = new HashSet<ObjectId>();
            foreach (IntersectionRoad road in node.IntersectionRoads) roadIds.Add(road.CenterlineAlignmentId);
            if (roadIds.Contains(a) && roadIds.Contains(b)) return node;
        }
        return null;
    }

    private static object ApplyRoad(Document doc, JsonElement root)
    {
        if (GetBool(root, "dry_run", false) || string.IsNullOrWhiteSpace(GetStr(root,"expected_document_id","")) ||
            GetNullableLong(root,"expected_revision") == null || string.IsNullOrWhiteSpace(GetStr(root,"operation_id","")))
            throw new McpHttpException(400,"missing_write_binding","Cần kế hoạch đã duyệt và mã thao tác.",new() { ["nothing_ran"] = true });
        JsonElement checkedPlan;
        try
        {
            checkedPlan = JsonSerializer.SerializeToElement(PreviewRoad(doc, root));
            if (GetStr(checkedPlan, "status", "") != "ok") throw new ArgumentException("Chưa xác định giao điểm.");
        }
        catch (ArgumentException ex)
        {
            throw new McpHttpException(400, "invalid_road_plan", ex.Message, new() { ["nothing_ran"] = true });
        }
        if (GetStr(checkedPlan,"kind","") == "alignment")
            return ExecuteCivilCreateAlignment(doc, JsonSerializer.SerializeToElement(new { name = checkedPlan.GetProperty("name"), points = checkedPlan.GetProperty("points") }));
        if (doc.UnmanagedObject != Application.DocumentManager.MdiActiveDocument?.UnmanagedObject)
            throw new McpHttpException(409, "inactive_drawing", "Kích hoạt đúng bản vẽ trước khi mở trình tạo nút.", new() { ["nothing_ran"] = true });
        doc.SendStringToExecute("_CreateIntersection ", false, false, true);
        return new { status = "success", wizard_queued = true };
    }

    private static object ReadRoadResult(Document doc, JsonElement root)
    {
        Database db = doc.Database;
        using Transaction tr = db.TransactionManager.StartTransaction();
        object result;
        if (GetStr(root,"kind","") == "intersection")
        {
            var a = RoadAlignment(db,tr,root,"primary"); var b = RoadAlignment(db,tr,root,"secondary");
            var (x,y) = ParseRequiredPoint2D(root,"location");
            var node = FindRoadIntersection(CivilDocument.GetCivilDocument(db),tr,a.ObjectId,b.ObjectId,new Point3d(x,y,0));
            result = new { status = "ok", found = node != null, handle = node?.Handle.ToString(), name = node?.Name };
        }
        else
        {
            var al = RoadAlignment(db,tr,root,"handle");
            if (al.Entities.Count > 255) throw new ArgumentException("Số đoạn tuyến vượt giới hạn của kế hoạch.");
            var segments = new List<double[]>();
            for (int i = 0; i < al.Entities.Count; i++)
            {
                if (al.Entities.GetEntityByOrder(i) is not AlignmentLine line) break;
                segments.Add([line.StartPoint.X,line.StartPoint.Y,line.EndPoint.X,line.EndPoint.Y]);
            }
            result = new { status = "ok", handle = al.Handle.ToString(), name = al.Name, segments, entity_count = al.Entities.Count };
        }
        tr.Commit();
        return result;
    }
}
