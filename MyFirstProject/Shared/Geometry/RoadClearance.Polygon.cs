using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MyFirstProject.Shared.Geometry;

public static partial class RoadClearance
{
    // reverseSecond đảo hướng mép 2 so với thứ tự nhập trước khi ghép đầu–đầu, cuối–cuối.
    public static RoadPoint[] JoinBanks(IReadOnlyList<RoadPoint> first, IReadOnlyList<RoadPoint> second,
        bool reverseSecond, bool confirmed)
    {
        if (!confirmed || first.Count < 2 || second.Count < 2)
            throw new ArgumentException("Cần hai mép mở, xác nhận hướng và cả hai cạnh khép.");
        var polygon = first.Concat(reverseSecond ? second : second.Reverse()).ToArray();
        ValidatePolygon(polygon);
        return polygon;
    }

    private static bool Valid(RoadPoint p) => Math.Abs(p.X) <= 1e10 && Math.Abs(p.Y) <= 1e10;

    public static void ValidatePolygon(IReadOnlyList<RoadPoint> p, CancellationToken token = default)
    {
        if (p == null || p.Count is < 3 or > 4096 || !p.All(Valid))
            throw new ArgumentException("Cần đa giác có 3–4096 đỉnh hợp lệ, không lặp đỉnh đầu.");
        double area = 0;
        for (int i = 0; i < p.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var a = p[i];
            var b = p[(i + 1) % p.Count];
            var c = p[(i + 2) % p.Count];
            if (a.DistanceTo(b) <= Eps || ((b-a).Dot(c-b) < 0 &&
                Math.Abs((b-a).Cross(c-b)) <= Eps * Math.Max(a.DistanceTo(b), b.DistanceTo(c))))
                throw new ArgumentException($"Cạnh {i + 1} suy biến hoặc gập ngược.");
            area += (a - p[0]).Cross(b - p[0]);
            for (int j = i + 2; j < p.Count; j++)
            {
                if (i == 0 && j == p.Count - 1) continue;
                var x = p[j];
                var y = p[(j + 1) % p.Count];
                if (Math.Max(a.X,b.X) + Eps < Math.Min(x.X,y.X) || Math.Max(x.X,y.X) + Eps < Math.Min(a.X,b.X) ||
                    Math.Max(a.Y,b.Y) + Eps < Math.Min(x.Y,y.Y) || Math.Max(x.Y,y.Y) + Eps < Math.Min(a.Y,b.Y)) continue;
                if (x.DistanceTo(y) <= Eps || Closest(a,b,x,y).Gap <= Eps)
                    throw new ArgumentException($"Biên tự cắt hoặc chạm: cạnh {i + 1} và {j + 1}.");
            }
        }
        if (Math.Abs(area) <= Eps * Eps) throw new ArgumentException("Đa giác không có diện tích.");
    }

    private static bool Inside(RoadPoint point, IReadOnlyList<RoadPoint> polygon)
    {
        bool inside = false;
        for (int i = 0; i < polygon.Count; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Count];
            if ((a.Y > point.Y) != (b.Y > point.Y) &&
                point.X < a.X + (point.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y)) inside = !inside;
        }
        return inside;
    }

    // Distance lưu t ∈ [0,1] trên AB. Xét giao thật trước bốn hình chiếu, kể cả đoạn trùng nhau.
    private static ClearanceReading Closest(RoadPoint a, RoadPoint b, RoadPoint c, RoadPoint d)
    {
        var ab = b - a;
        var cd = d - c;
        double det = ab.Cross(cd);
        if (det != 0)
        {
            double t = (c - a).Cross(cd) / det, u = (c - a).Cross(ab) / det;
            if (t >= 0 && t <= 1 && u >= 0 && u <= 1) return new(0, t);
        }
        static double Project(RoadPoint delta, RoadPoint axis) => Math.Clamp(delta.Dot(axis) / axis.Dot(axis), 0, 1);
        double tc = Project(c - a, ab), td = Project(d - a, ab);
        ClearanceReading best = new(c.DistanceTo(a + ab * tc), tc);
        double next = d.DistanceTo(a + ab * td);
        if (next < best.Gap) best = new(next, td);
        if (cd.Dot(cd) == 0) return best;
        next = a.DistanceTo(c + cd * Project(a - c, cd));
        if (next < best.Gap) best = new(next, 0);
        next = b.DistanceTo(c + cd * Project(b - c, cd));
        return next < best.Gap ? new(next, 1) : best;
    }

    private static void ValidateCheck(CurvePlan plan, AvoidanceOptions o, CancellationToken token)
    {
        if (!plan.IsValid || !double.IsFinite(plan.Length) || plan.Length <= 0)
            throw new ArgumentException("Tim không hợp lệ. " + string.Join("; ", plan.Errors));
        if (!(o.ChordError > 0) || o.Left < 0 || o.Right < 0 || !double.IsFinite(o.ChordError + o.Left + o.Right))
            throw new ArgumentException("Sai số dây phải dương, các bề rộng phải hữu hạn và không âm.");
        ValidatePolygon(o.Polygon, token);
    }

    /// <summary>locate cho phép đọc trực tiếp tim Civil theo khoảng cách dọc tuyến đã đối chiếu.</summary>
    public static ClearanceReading Check(CurvePlan plan, AvoidanceOptions options, CancellationToken token = default,
        Func<double, RoadPoint>? locate = null)
    {
        ValidateCheck(plan, options, token);
        return Measure(plan, options, token, locate);
    }

    private static ClearanceReading Measure(CurvePlan plan, AvoidanceOptions o, CancellationToken token,
        Func<double, RoadPoint>? locate)
    {
        ClearanceReading best = new(double.PositiveInfinity, 0);
        RoadPoint a = locate?.Invoke(0) ?? plan.Segments[0].Start;
        if (!Valid(a)) throw new ArgumentException("Tọa độ đầu tim không hợp lệ.");
        // Một đường liên tục xuất phát bên ngoài chỉ có thể vào đa giác qua biên.
        if (Inside(a, o.Polygon)) return new(0, 0);
        int remaining = 250000;
        foreach (var s in plan.Segments)
        {
            // |P''| ≤ 1/R cả trên clothoid; sai số nội suy tuyến tính ≤ h²/(8R).
            double count = s.IsCurve ? Math.Ceiling(s.Length / Math.Sqrt(8 * s.Radius * o.ChordError)) : 1;
            if (!(count >= 1 && count <= remaining))
                throw new ArgumentException("Quá giới hạn 250000 dây hoặc sai số dây không phù hợp.");
            int n = (int)count;
            remaining -= n;
            double h = s.Length / n;
            double reserve = s.IsCurve ? h * h / (8 * s.Radius) : 0;
            // Gần đường kéo dài của dây, phía thật có thể đổi: xét cả hai bề rộng trong dải này.
            double band = reserve + Eps + (s.IsCurve ? Math.Max(o.Left, o.Right) * Math.Min(1, h / s.Radius) : 0);
            for (int i = 1; i <= n; i++)
            {
                token.ThrowIfCancellationRequested();
                double end = i == n ? s.Length : i * h;
                var b = locate?.Invoke(Math.Min(plan.Length, s.StartDistance + end)) ?? s.PointAt(end);
                if (!Valid(b) || a.DistanceTo(b) <= Eps) throw new ArgumentException("Dây tim suy biến.");
                var reading = Chord(a, b, o, band);
                if (reading.Gap - reserve < best.Gap)
                    best = new(reading.Gap - reserve, s.StartDistance + (i - 1 + reading.Distance) * h);
                a = b;
            }
        }
        return best;
    }

    private static ClearanceReading Chord(RoadPoint a, RoadPoint b, AvoidanceOptions o, double band)
    {
        var unit = (b - a) * (1 / a.DistanceTo(b));
        ClearanceReading best = new(double.PositiveInfinity, 0);
        for (int i = 0; i < o.Polygon.Count; i++)
        {
            var c = o.Polygon[i];
            var d = o.Polygon[(i + 1) % o.Polygon.Count];
            double yc = unit.Cross(c - a), yd = unit.Cross(d - a);
            // Chia cạnh vật cản tại ranh dải; không gán toàn cạnh theo đầu gần nhất.
            if (yc > yd) { (c, d) = (d, c); (yc, yd) = (yd, yc); }
            if (yd >= -band)
            {
                var start = yc >= -band ? c : c + (d - c) * ((-band - yc) / (yd - yc));
                var left = Closest(a, b, start, d);
                if (left.Gap - o.Left < best.Gap) best = new(left.Gap - o.Left, left.Distance);
            }
            if (yc <= band)
            {
                var end = yd <= band ? d : c + (d - c) * ((band - yc) / (yd - yc));
                var right = Closest(a, b, c, end);
                if (right.Gap - o.Right < best.Gap) best = new(right.Gap - o.Right, right.Distance);
            }
        }
        return best;
    }
}
