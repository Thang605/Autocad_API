using System;
using System.Collections.Generic;
using System.Linq;

namespace MyFirstProject.Shared.Geometry;

internal readonly record struct AxisSample(double Station, double? Deviation, bool? HasElevation);
internal sealed record AuditFinding(string Level, string Kind, double Station, string Detail, double End, int Count);

internal static class RoadAudit
{
    internal const double Epsilon = 1e-6;
    internal static bool Below(double value, double limit, double tolerance = Epsilon) => value < limit - tolerance;

    internal static bool StartsGap(bool previousStraight, int previousGroup, int nextGroup) =>
        !previousStraight && previousGroup != nextGroup;

    internal static double SegmentDistance(RoadPoint point, RoadPoint a, RoadPoint b)
    {
        var d = b - a;
        var square = d.Dot(d);
        if (square == 0) return point.DistanceTo(a);
        return point.DistanceTo(a + d * Math.Clamp((point - a).Dot(d) / square, 0, 1));
    }

    internal static double[] Stations(double start, double end, double step, IEnumerable<double> joints)
    {
        if (!double.IsFinite(step) || step <= 0 || !double.IsFinite(start) || !double.IsFinite(end) ||
            end <= start || Math.Ceiling((end - start) / step) > 100000)
            throw new ArgumentException("Kiểm tra lý trình và bước lấy mẫu. Tối đa 100.000 khoảng mỗi tuyến.");
        var values = new SortedSet<double> { start, end };
        for (var i = 1; i < Math.Ceiling((end - start) / step); i++)
        {
            double s = start + i * step;
            if (s < end - Epsilon) values.Add(s);
        }
        foreach (double s in joints)
            if (double.IsFinite(s) && s > start && s < end) values.Add(s);
        return values.ToArray();
    }

    internal static bool JoinError(double distance, double angle) => !double.IsFinite(distance) ||
        !double.IsFinite(angle) || distance > .001 || Math.Abs(Math.IEEERemainder(angle, Math.Tau)) > 1e-5;

    internal static AuditFinding? Gap(double station, bool before, double length, bool after, double same, double reverse)
    {
        var limit = before == after ? same : reverse;
        if (limit <= 0) return null;
        var direction = before == after ? "cùng chiều" : "ngược chiều";
        return new(Below(length, limit) ? "Cảnh báo" : "Đạt", "Đoạn chêm", station,
            $"Hai cong {direction}: {length:N3} m, ngưỡng rà soát {limit:N2} m.", station + length, 1);
    }

    internal static AuditFinding[] Evaluate(IReadOnlyList<AxisSample> samples, double tolerance)
    {
        if (samples.Count == 0 || !double.IsFinite(tolerance) || tolerance < 0)
            throw new ArgumentException("Thiếu mẫu hoặc dung sai không hợp lệ.");
        var findings = new List<AuditFinding>();
        int missingTin = 0, missingAxis = 0, firstOutside = -1, outside = 0;
        AxisSample? max = null;
        for (var i = 0; i < samples.Count; i++)
        {
            var p = samples[i];
            if (!double.IsFinite(p.Station) || (i > 0 && p.Station <= samples[i-1].Station))
                throw new ArgumentException("Lý trình mẫu phải hữu hạn và tăng dần.");
            if (p.Deviation is not double value || !double.IsFinite(value) || value < 0) missingAxis++;
            else if (max == null || value > max.Value.Deviation) max = p;
            if (p.HasElevation == null) missingTin++;
            if (p.HasElevation == false)
            {
                if (firstOutside < 0) firstOutside = i;
                outside++;
            }
            if (firstOutside < 0 || (p.HasElevation == false && i < samples.Count - 1)) continue;
            var from = samples[firstOutside].Station;
            var last = p.HasElevation == false ? i : i - 1;
            var to = samples[last].Station;
            var count = last - firstOutside + 1;
            findings.Add(new("Cảnh báo", "Ngoài TIN", from,
                $"Từ {from:N3} đến {to:N3} m: {count} mẫu ngoài biên; không phải chiều dài chính xác.", to, count));
            firstOutside = -1;
        }
        var start = samples[0].Station;
        var end = samples[^1].Station;
        if (max is { } peak)
            findings.Add(new("Thông tin", "Lệch tim", peak.Station,
                $"Khoảng cách lớn nhất tại các mẫu tới tim khảo sát: {peak.Deviation:N3} m.", peak.Station, samples.Count-missingAxis));
        if (missingAxis > 0) findings.Add(new("Thiếu dữ liệu", "Tim khảo sát", start,
            $"Không xác định độ lệch tại {missingAxis} mẫu.", end, missingAxis));
        if (missingTin > 0) findings.Add(new("Thiếu dữ liệu", "Địa hình", start,
            $"Không có dữ liệu kiểm tra TIN tại {missingTin} mẫu.", end, missingTin));
        else if (outside == 0) findings.Add(new("Đạt", "Phạm vi TIN", start,
            $"{samples.Count} mẫu tim trong TIN, chưa kiểm tra bề rộng nền và taluy.", end, samples.Count));
        return findings.ToArray();
    }
}
