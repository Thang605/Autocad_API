using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;
using Civil3DCsharp;
using MyFirstProject.Shared.Geometry;

namespace MyFirstProject.Shared.Civil;

internal static class RoadAuditReader
{
    private readonly record struct Piece(double Start, double End, Point2d A, Point2d B,
        double HeadingIn, double HeadingOut, bool? Clockwise, bool Straight, int Group, double Radius = 0);

    internal static void Validate(Alignment axis)
    {
        if (axis.StationEquations.Count > 0)
            throw new NotSupportedException($"Tim {axis.Name} có phương trình cọc, chưa hỗ trợ đối chiếu lý trình.");
        if (axis.IsReferenceObject && (!axis.IsReferenceValid || axis.IsReferenceStale || !axis.IsReferencedSourceExisting))
            throw new InvalidOperationException("Cần kiểm tra và đồng bộ tham chiếu: " + axis.Name);
    }

    internal static AuditFinding[] Read(Alignment axis, Alignment? survey, TinSurface? tin,
        double step, bool gaps, DesignParameters limits)
    {
        Validate(axis);
        if (survey != null) Validate(survey);
        if (tin != null && (tin.IsOutOfDate || (tin.IsReferenceObject &&
            (!tin.IsReferenceValid || tin.IsReferenceStale || !tin.IsReferencedSourceExisting))))
            throw new InvalidOperationException("Cần cập nhật TIN trước khi đối chiếu: " + tin.Name);
        var findings = new List<AuditFinding>();
        var parts = Pieces(axis).ToArray();
        CheckJoins(parts, gaps, limits, findings);
        var stations = RoadAudit.Stations(axis.StartingStation, axis.EndingStation, step,
            parts.SelectMany(p => new[] { p.Start, p.End }));
        var chords = survey == null ? null : SurveyChords(survey, stations.Length);
        var samples = new List<AxisSample>(stations.Length);
        foreach (double station in stations)
        {
            double x = 0, y = 0;
            axis.PointLocation(station, 0, ref x, ref y);
            if (!double.IsFinite(x) || !double.IsFinite(y)) throw new InvalidOperationException($"Sai tọa độ tại {station}.");
            bool? covered = null;
            if (tin != null)
            {
                try
                {
                    if (!double.IsFinite(tin.FindElevationAtXY(x, y)))
                        throw new InvalidOperationException($"Cao độ TIN không hợp lệ tại {station}.");
                    covered = true;
                }
                catch (Autodesk.Civil.PointNotOnEntityException) { covered = false; }
            }
            double? distance = null;
            if (chords != null)
            {
                var point = new RoadPoint(x, y);
                double best = double.PositiveInfinity;
                foreach (var chord in chords)
                    best = Math.Min(best, RoadAudit.SegmentDistance(point, chord.A, chord.B));
                distance = best;
            }
            samples.Add(new AxisSample(station, distance, covered));
        }
        findings.Add(new("Thông tin", "Phạm vi", axis.StartingStation,
            $"{axis.Name} • bước {step} m + điểm nối • KS: {survey?.Name ?? "chưa chọn"} • TIN: {tin?.Name ?? "chưa chọn"}",
            axis.EndingStation, samples.Count));
        findings.AddRange(RoadAudit.Evaluate(samples, RoadAudit.Epsilon));
        return findings.ToArray();
    }

    // Alignment không triển khai Curve.GetClosestPointTo. Chiếu lên từng đoạn hữu hạn,
    // kể cả hai đầu và đỉnh gãy. Cung và SCS clothoid: sai số dây <= h²/(8R).
    private static List<(RoadPoint A, RoadPoint B)> SurveyChords(Alignment axis, int samples)
    {
        List<(RoadPoint A, RoadPoint B)> chords = [];
        const double error = .0001;
        foreach (var p in Pieces(axis))
        {
            if (!p.Straight && (!(p.Radius > 0) || !double.IsFinite(p.Radius)))
                throw new NotSupportedException("Không xác định được bán kính giới hạn của tim khảo sát.");
            double count = p.Straight ? 1 : Math.Max(1, Math.Ceiling((p.End - p.Start) / Math.Sqrt(8 * error * p.Radius)));
            if (!double.IsFinite(count) || count + chords.Count > 250000 || (count + chords.Count) * samples > 50000000)
                throw new InvalidOperationException("Quá nhiều phép chiếu. Tăng bước lấy mẫu hoặc chia đoạn kiểm tra.");
            var a = new RoadPoint(p.A.X, p.A.Y);
            for (int j = 1; j <= count; j++)
            {
                double x = p.B.X, y = p.B.Y;
                if (j < count) axis.PointLocation(p.Start + (p.End - p.Start) * j / count, 0, ref x, ref y);
                var b = new RoadPoint(x, y);
                if (!double.IsFinite(a.X + a.Y + x + y)) throw new InvalidDataException("Sai tọa độ tim khảo sát.");
                chords.Add((a, b));
                a = b;
            }
        }
        if (chords.Count == 0) throw new InvalidOperationException("Tim khảo sát trống.");
        return chords;
    }

    private static IEnumerable<Piece> Pieces(Alignment axis)
    {
        var entities = axis.Entities;
        for (int i = 0; i < entities.Count; i++)
        {
            switch (entities.GetEntityByOrder(i))
            {
                case AlignmentLine ln:
                    yield return new(ln.StartStation, ln.EndStation, ln.StartPoint, ln.EndPoint, ln.Direction, ln.Direction, null, true, i);
                    break;
                case AlignmentArc a:
                    yield return new(a.StartStation, a.EndStation, a.StartPoint, a.EndPoint, a.StartDirection, a.EndDirection, a.Clockwise, false, i, a.Radius);
                    break;
                case AlignmentSpiral s:
                    yield return new(s.StartStation, s.EndStation, s.StartPoint, s.EndPoint, s.StartDirection, s.EndDirection, null, false, i);
                    break;
                case AlignmentSCS sc:
                    var entry = sc.SpiralIn;
                    var arc = sc.Arc;
                    var exit = sc.SpiralOut;
                    yield return new(entry.StartStation, entry.EndStation, entry.StartPoint, entry.EndPoint,
                        entry.StartDirection, entry.EndDirection, arc.Clockwise, false, i, arc.Radius);
                    yield return new(arc.StartStation, arc.EndStation, arc.StartPoint, arc.EndPoint,
                        arc.StartDirection, arc.EndDirection, arc.Clockwise, false, i, arc.Radius);
                    yield return new(exit.StartStation, exit.EndStation, exit.StartPoint, exit.EndPoint,
                        exit.StartDirection, exit.EndDirection, arc.Clockwise, false, i, arc.Radius);
                    break;
                default:
                    throw new NotSupportedException($"Chưa hỗ trợ thành phần thứ {i+1}. Không kết luận toàn tuyến.");
            }
        }
    }

    private static void CheckJoins(Piece[] parts, bool gaps, DesignParameters limits, List<AuditFinding> result)
    {
        if (parts.Length == 0) throw new InvalidOperationException("Tim trống.");
        for (int i = 1; i < parts.Length; i++)
        {
            var a = parts[i-1]; var b = parts[i];
            double gap = a.B.GetDistanceTo(b.A), angle = Math.IEEERemainder(a.HeadingOut - b.HeadingIn, Math.Tau);
            if (RoadAudit.JoinError(gap, angle) || Math.Abs(a.End - b.Start) > .001)
                result.Add(new("Lỗi", "Nối tuyến", b.Start,
                    $"Hở {gap:N5} m; lệch hướng {angle:G5} rad; lệch lý trình {b.Start-a.End:N5} m.", b.Start, 1));
            if (!gaps || !RoadAudit.StartsGap(a.Straight, a.Group, b.Group)) continue;
            var j = i;
            while (j < parts.Length && parts[j].Straight) j++;
            if (j == parts.Length) continue;
            if (a.Clockwise is not bool previous || parts[j].Clockwise is not bool following)
            {
                result.Add(new("Thiếu dữ liệu", "Đoạn chêm", b.Start, "Cần kiểm tra hướng cong chuyển tiếp rời.", parts[j].Start, 1));
                continue;
            }
            var issue = RoadAudit.Gap(b.Start, previous, parts[j].Start - b.Start, following,
                limits.MinStraightLengthSameDirection, limits.MinStraightLengthReverseDirection);
            if (issue != null) result.Add(issue);
        }
    }
}
