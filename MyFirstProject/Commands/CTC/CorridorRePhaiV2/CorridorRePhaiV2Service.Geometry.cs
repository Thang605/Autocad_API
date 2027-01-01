using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;
using SegmentType = Autodesk.AutoCAD.DatabaseServices.SegmentType;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

internal static partial class CorridorRePhaiV2Service
{
    private static XY Flat(Point3d p) => new(p.X, p.Y);
    private static XY Flat(Point2d p) => new(p.X, p.Y);

    private static IEnumerable<Candidate> Curbs(Input ctx, string? only = null)
        => ReadCurbs(ctx.Tr, ctx.Options.Curbs, only);

    private static IEnumerable<Candidate> ReadCurbs(Transaction tr, ObjectId[] ids, string? only)
    {
        foreach (var id in ids.Distinct())
        {
            string prefix = id.Handle + "-";
            if (only != null && !only.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var entity = tr.GetObject(id, OpenMode.ForRead);
            if (entity is Arc arc)
            {
                yield return ReadArc(prefix + "0", arc);
                continue;
            }
            bool found = false;
            if (entity is Polyline pl)
            {
                int count = pl.NumberOfVertices - (pl.Closed ? 0 : 1);
                for (int i = 0; i < count; i++)
                {
                    if (pl.GetSegmentType(i) != SegmentType.Arc) continue;
                    found = true;
                    string key = prefix + i;
                    Candidate item;
                    try
                    {
                        using var segment = pl.GetArcSegmentAt(i);
                        if (Math.Abs(pl.Normal.Z) < .99999999 || Math.Abs(pl.GetBulgeAt(i)) >= 1)
                            throw new InvalidOperationException("Cần cung ngang nhỏ hơn 180°.");
                        item = new(key, Bend.Right(Flat(segment.Center), Flat(segment.StartPoint), Flat(segment.EndPoint), segment.Radius), null);
                    }
                    catch (System.Exception ex) { item = new(key, null, ex.Message); }
                    yield return item;
                }
            }
            if (!found) yield return new(prefix + "0", null, "Không có đoạn cung tròn trên đối tượng.");
        }
    }

    private static Candidate ReadArc(string key, Arc arc)
    {
        try
        {
            if (Math.Abs(arc.Normal.Z) < .99999999 || arc.TotalAngle >= Math.PI)
                throw new InvalidOperationException("Cần cung ngang nhỏ hơn 180°.");
            return new(key, Bend.Right(Flat(arc.Center), Flat(arc.StartPoint), Flat(arc.EndPoint), arc.Radius), null);
        }
        catch (System.Exception ex) { return new(key, null, ex.Message); }
    }

    private static (double Station, double Offset) Project(Alignment a, XY point)
    {
        double s = 0, o = 0;
        a.StationOffset(point.X, point.Y, ref s, ref o);
        return (s, o);
    }

    private static XY Location(Alignment a, double station)
    {
        double x = 0, y = 0;
        a.PointLocation(station, 0, ref x, ref y);
        return new(x, y);
    }

    private static double Elevation(Profile p, double station)
    {
        if (station < p.StartingStation - 1e-6 || station > p.EndingStation + 1e-6)
            throw new InvalidOperationException($"Đường đỏ {p.Name} không phủ lý trình {station:F3}.");
        double z = p.ElevationAt(Math.Clamp(station, p.StartingStation, p.EndingStation));
        if (!double.IsFinite(z)) throw new InvalidOperationException($"Cao độ {p.Name} không hợp lệ tại {station:F3}.");
        return z;
    }

    private sealed record Foot(Axis Axis, double Station, double Offset, int Direction);

    private static Foot FindAxis(Input ctx, Bend arc, bool incoming)
    {
        var point = incoming ? arc.Start : arc.End;
        var tangent = incoming ? arc.Incoming : arc.Outgoing;
        var candidates = new List<Foot>();
        foreach (var axis in ctx.Axes)
        {
            var a = axis.Line;
            double s, o;
            try { (s, o) = Project(a, point); }
            catch (Autodesk.Civil.PointNotOnEntityException) { continue; }
            if (Math.Abs(o) > ctx.Options.MaxOffset || !arc.OnRoadSide(point, Location(a, s), ctx.Options.MaxOffset)) continue;
            var direction = Location(a, Math.Min(s + .01, a.EndingStation)) - Location(a, Math.Max(s - .01, a.StartingStation));
            double cosine = direction.Unit.Dot(tangent);
            if (Math.Abs(cosine) >= .99999) candidates.Add(new(axis, s, o, Math.Sign(cosine)));
        }
        var preferred = candidates.Where(c => c.Axis.Grades.Any(p => ctx.Options.Profiles.Contains(p.ObjectId))).ToArray();
        return TurnRules.Unique<Foot>(preferred.Length == 0 ? candidates : preferred, incoming ? "tim vào" : "tim ra");
    }

    private static XY Intersection(Foot first, Foot last, Bend arc, double limit)
    {
        if (first.Axis.Line.ObjectId == last.Axis.Line.ObjectId) throw new InvalidOperationException("Hai tiếp điểm cùng một tim.");
        using var plane = new Plane(Point3d.Origin, Vector3d.ZAxis);
        var points = new Point3dCollection();
        first.Axis.Line.IntersectWith(last.Axis.Line, Intersect.OnBothOperands, plane, points, IntPtr.Zero, IntPtr.Zero);
        var valid = new List<XY>();
        foreach (Point3d pt in points)
        {
            var q = Flat(pt);
            if ((q - arc.Center).Length > (arc.Radius + limit) / Math.Cos(arc.Sweep / 2) * 2) continue;
            if (!arc.FacesJunction(q)) continue;
            var a = Project(first.Axis.Line, q);
            var b = Project(last.Axis.Line, q);
            if (Math.Abs(a.Offset) > .001 || Math.Abs(b.Offset) > .001 || (a.Station - first.Station) * first.Direction <= 0 ||
                (last.Station - b.Station) * last.Direction <= 0 || valid.Any(v => (q - v).Length < .001)) continue;
            valid.Add(q);
        }
        return TurnRules.Unique(valid, "giao điểm thực của hai tim theo hướng rẽ");
    }

    private static Leg ResolveLeg(Input ctx, Foot foot, XY join)
    {
        var axis = foot.Axis;
        var chosen = axis.Grades.Where(p => ctx.Options.Profiles.Contains(p.ObjectId)).ToArray();
        var profile = TurnRules.Unique(chosen.Length == 0 ? axis.Grades : chosen, $"đường đỏ FG của {axis.Line.Name}");
        if ((axis.Line.IsReferenceObject && (!axis.Line.IsReferenceValid || axis.Line.IsReferenceStale)) ||
            (profile.IsReferenceObject && (!profile.IsReferenceValid || profile.IsReferenceStale)))
            throw new InvalidOperationException($"Tham chiếu của {axis.Line.Name} hoặc {profile.Name} bị lỗi hoặc chưa đồng bộ.");
        double s = Project(axis.Line, join).Station;
        double curbZ = TurnRules.CurbZ(Elevation(profile, foot.Station), foot.Offset, ctx.Options.CrossSlope);
        return new(axis.Line, profile, foot.Station, foot.Offset, s, curbZ);
    }

    private static Plan Analyze(Input ctx, Candidate candidate)
    {
        var arc = candidate.Arc ?? throw new InvalidOperationException(candidate.Error);
        var first = FindAxis(ctx, arc, true);
        var last = FindAxis(ctx, arc, false);
        var q = Intersection(first, last, arc, ctx.Options.MaxOffset);
        var start = ResolveLeg(ctx, first, q);
        var end = ResolveLeg(ctx, last, q);
        double z = TurnRules.JoinZ(Elevation(start.Grade, start.JoinStation), Elevation(end.Grade, end.JoinStation));
        ObjectId edge = ObjectId.Null;
        if (ctx.Options.EdgeTarget.Length > 0)
        {
            var matches = ctx.Edges.Where(pl => arc.SupportsEdge(p => Flat(pl.GetClosestPointTo(
                new Point3d(p.X, p.Y, 0), Vector3d.ZAxis, false)), ctx.Options.MaxSidewalk));
            edge = TurnRules.Unique(matches, "Polyline mép hè phía ngoài bó vỉa").ObjectId;
        }
        var previous = FindExisting(ctx, candidate.Key, arc, start, end);
        return new(candidate.Key, arc, start, end, q, z, edge, previous);
    }
}
