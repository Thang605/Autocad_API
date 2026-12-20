using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using Autodesk.Civil.Settings;
using MyFirstProject.Shared.Geometry;
using MyFirstProject.Shared.UI;
using SpiralType = Autodesk.Civil.SpiralType;

namespace MyFirstProject.Shared.Civil;

/// <summary>Đọc theo thứ tự lý trình. Không đưa đối tượng Civil ra ngoài giao dịch.</summary>
public static class RoadAlignmentReader
{
    internal const double Tolerance = 1e-5;

    public static void RequireMeters(Database db)
    {
        var civil = CivilDocument.GetCivilDocument(db);
        if (db.Insunits != UnitsValue.Meters || civil.Settings.DrawingSettings.UnitZoneSettings.DrawingUnits != DrawingUnitType.Meters)
            throw new InvalidOperationException("Đơn vị AutoCAD và Civil phải cùng là mét. Không tự đổi đơn vị.");
    }

    public static RoadVertex[] ReadVertices(Database db, Transaction tr, ObjectId id, bool straightOnly = false)
    {
        RequireMeters(db);
        if (!PersistentState.IsAlive(id, db)) throw new InvalidOperationException("Nguồn không còn trong bản vẽ.");
        return tr.GetObject(id, OpenMode.ForRead) switch
        {
            Polyline pl => ReadPolyline(pl),
            Alignment alignment => ReadAlignment(alignment, straightOnly),
            _ => throw new InvalidOperationException("Chỉ nhận Alignment hoặc đa tuyến nhẹ mở, không có cung.")
        };
    }

    private static RoadVertex[] ReadPolyline(Polyline pl)
    {
        if (pl.Closed || pl.NumberOfVertices < 2 || Math.Abs(pl.Normal.Z) < 1 - 1e-12)
            throw new InvalidOperationException("Cần đa tuyến mở nằm ngang có ít nhất hai điểm.");
        var vertices = new RoadVertex[pl.NumberOfVertices];
        for (int i = 0; i < vertices.Length; i++)
        {
            if (pl.GetBulgeAt(i) != 0 || i + 1 < vertices.Length && pl.GetSegmentType(i) != SegmentType.Line)
                throw new InvalidOperationException($"Đa tuyến có bulge, cung hoặc cạnh suy biến tại đỉnh {i + 1}.");
            var p = pl.GetPoint3dAt(i);
            vertices[i] = new(p.X, p.Y);
        }
        return vertices;
    }

    private static RoadPoint XY(Point2d point) => new(point.X, point.Y);

    private static RoadVertex[] ReadAlignment(Alignment alignment, bool straightOnly)
    {
        if (alignment.IsReferenceObject && (!alignment.IsReferenceValid || alignment.IsReferenceStale ||
            !alignment.IsReferencedSourceExisting || alignment.IsPartialReferenceObject))
            throw new InvalidOperationException("Tham chiếu tim thiếu, lỗi hoặc chưa đồng bộ. Kiểm tra nguồn trước.");
        if (alignment.StationEquations.Count != 0)
            throw new InvalidOperationException("Chưa hỗ trợ tim có phương trình cọc.");
        var entities = alignment.Entities;
        if (entities.Count == 0 || entities.GetEntityByOrder(0) is not AlignmentLine prev)
            throw new InvalidOperationException("Tim phải bắt đầu bằng đoạn thẳng.");
        var vertices = new List<RoadVertex> { new(prev.StartPoint.X, prev.StartPoint.Y) };
        for (int i = 1; i < entities.Count; i++)
        {
            var entity = entities.GetEntityByOrder(i);
            if (entity is AlignmentLine line)
            {
                Match(XY(prev.EndPoint), XY(line.StartPoint), $"nối cạnh {i}");
                vertices.Add(new(line.StartPoint.X, line.StartPoint.Y));
                prev = line;
                continue;
            }
            if (straightOnly)
                throw new InvalidOperationException($"Phần tử {i + 1} không thẳng. Chọn đường đỉnh gốc, không làm phẳng cong.");
            if (++i >= entities.Count || entities.GetEntityByOrder(i) is not AlignmentLine next)
                throw new InvalidOperationException("Mỗi cung tròn hoặc SCS phải nằm giữa hai đoạn thẳng.");
            var pi = RoadCurves.IntersectTangents(XY(prev.StartPoint), XY(prev.EndPoint), XY(next.StartPoint), XY(next.EndPoint));
            var (radius, ls) = Parameters(entity);
            vertices.Add(new(pi.X, pi.Y, radius, ls));
            prev = next;
        }
        vertices.Add(new(prev.EndPoint.X, prev.EndPoint.Y));
        var plan = RoadCurves.Evaluate(vertices, new RoadLimits());
        Verify(alignment, plan);
        return vertices.ToArray();
    }

    private static (double Radius, double Ls) Parameters(AlignmentEntity entity)
    {
        if (entity is AlignmentArc arc && !arc.GreaterThan180) return (arc.Radius, 0);
        if (entity is AlignmentSCS scs && !scs.GreaterThan180 && scs.SpiralIn.SpiralDefinition == SpiralType.Clothoid &&
            scs.SpiralOut.SpiralDefinition == SpiralType.Clothoid && scs.SpiralIn.Length > 0)
        {
            Match(scs.SpiralIn.Length, scs.SpiralOut.Length, "chiều dài hai chuyển tiếp");
            return (scs.Arc.Radius, scs.SpiralIn.Length);
        }
        throw new InvalidOperationException("Chỉ hỗ trợ cong tròn dưới 180° hoặc SCS clothoid đối xứng.");
    }

    internal static void Verify(Alignment alignment, CurvePlan plan, bool created = false)
    {
        if (!plan.IsValid) throw new InvalidOperationException(string.Join("; ", plan.Errors));
        var entities = alignment.Entities;
        if (entities.Count != plan.Segments.Count) throw new InvalidOperationException("Sai số phần tử tim.");
        Match(alignment.Length, plan.Length, "tổng chiều dài");
        for (int i = 0; i < entities.Count; i++)
        {
            var segment = plan.Segments[i];
            var entity = entities.GetEntityByOrder(i);
            string tag = $"phần tử {i + 1}";
            if (created && entity.Constraint1 != (segment.IsCurve ? AlignmentEntityConstraintType.Free : AlignmentEntityConstraintType.Fixed))
                throw new InvalidOperationException($"Sai ràng buộc Civil tại {tag}.");
            if (!segment.IsCurve && entity is AlignmentLine line)
            {
                Match(XY(line.StartPoint), segment.Start, tag);
                Match(XY(line.EndPoint), segment.End, tag);
                Match(line.Length, segment.Length, tag);
            }
            else if (segment.IsCurve && i > 0 && i + 1 < entities.Count &&
                entities.GetEntityByOrder(i - 1) is AlignmentLine before && entities.GetEntityByOrder(i + 1) is AlignmentLine after)
            {
                var pi = RoadCurves.IntersectTangents(XY(before.StartPoint), XY(before.EndPoint), XY(after.StartPoint), XY(after.EndPoint));
                var vertex = plan.Vertices[segment.VertexIndex];
                Match(pi, vertex.Point, $"PI {segment.VertexIndex + 1}");
                VerifyCurve(entity, segment, before, after, tag);
                var mid = Locate(alignment, segment.StartDistance + segment.Length / 2);
                Match(mid, segment.PointAt(segment.Length / 2), tag);
                if (vertex.Lock == RoadLock.PassThrough && mid.DistanceTo(vertex.Point) > vertex.Tolerance + 1e-7)
                    throw new InvalidOperationException($"Tim Civil không đi qua PI {segment.VertexIndex + 1} theo dung sai.");
            }
            else throw new InvalidOperationException($"Sai loại {tag}.");
        }
    }

    private static void VerifyCurve(AlignmentEntity entity, RoadSegment s, AlignmentLine before, AlignmentLine after, string tag)
    {
        var (radius, ls) = Parameters(entity);
        Match(radius, s.Radius, $"R {tag}");
        Match(ls, s.Ls, $"Ls {tag}");
        if (s.Ls == 0 && entity is AlignmentArc arc)
        {
            Match(XY(arc.StartPoint), s.Start, tag);
            Match(XY(arc.EndPoint), s.End, tag);
            Match(arc.Length, s.ArcLength, tag);
            Direction(before.Direction, arc.StartDirection, tag);
            Direction(arc.EndDirection, after.Direction, tag);
        }
        else if (s.Ls > 0 && entity is AlignmentSCS scs)
        {
            var a = scs.SpiralIn;
            var b = scs.SpiralOut;
            var circle = scs.Arc;
            Match(circle.Length, s.ArcLength, tag);
            Match(XY(a.StartPoint), s.Start, tag);
            Match(XY(a.EndPoint), s.PointAt(s.Ls), tag);
            Match(XY(a.EndPoint), XY(circle.StartPoint), tag);
            Match(XY(b.StartPoint), XY(circle.EndPoint), tag);
            Match(XY(b.StartPoint), s.PointAt(s.Length - s.Ls), tag);
            Match(XY(b.EndPoint), s.End, tag);
            Direction(before.Direction, a.StartDirection, tag);
            Direction(a.EndDirection, circle.StartDirection, tag);
            Direction(circle.EndDirection, b.StartDirection, tag);
            Direction(b.EndDirection, after.Direction, tag);
        }
        else throw new InvalidOperationException($"Sai kiểu cong tại {tag}.");
    }

    private static RoadPoint Locate(Alignment alignment, double distance)
    {
        double x = 0, y = 0;
        alignment.PointLocation(alignment.StartingStation + distance, 0, ref x, ref y);
        return new(x, y);
    }

    private static void Direction(double a, double b, string tag)
    {
        if (!(Math.Abs(Math.IEEERemainder(a - b, 2 * Math.PI)) <= 1e-7))
            throw new InvalidOperationException($"Gián đoạn tiếp tuyến tại {tag}.");
    }

    private static void Match(RoadPoint a, RoadPoint b, string tag) => Match(a.DistanceTo(b), 0, tag);

    private static void Match(double a, double b, string tag)
    {
        if (!(Math.Abs(a - b) <= Tolerance))
            throw new InvalidOperationException($"Sai hình học {tag}: {a:G12} khác {b:G12} m.");
    }
}
