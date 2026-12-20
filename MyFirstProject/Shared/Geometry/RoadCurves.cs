using System;
using System.Collections.Generic;
using System.Linq;

namespace MyFirstProject.Shared.Geometry;

public static class RoadCurves
{
    private const double Epsilon = 1e-7;

    /// <summary>Giao hai đường kéo dài theo thứ tự tiến, giữa hai đoạn thẳng đã cắt tiếp tuyến.</summary>
    public static RoadPoint IntersectTangents(RoadPoint a, RoadPoint b, RoadPoint c, RoadPoint d)
    {
        var u = b - a;
        var v = d - c;
        double det = u.Cross(v);
        double t = (c - b).Cross(v) / det;
        double back = (b - c).Cross(u) / det;
        if (!double.IsFinite(t) || !double.IsFinite(back) || t <= 0 || back <= 0 ||
            Math.Abs(det) < Epsilon * a.DistanceTo(b) * c.DistanceTo(d))
            throw new InvalidOperationException("Không xác định được PI giữa hai tiếp tuyến.");
        return b + u * t;
    }

    public static CurvePlan Evaluate(IReadOnlyList<RoadVertex> vertices, RoadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(limits);
        var v = vertices.ToArray();
        List<string> errors = [], warnings = [];
        List<RoadSegment> segments = [];
        Validate(v, limits, errors);
        if (errors.Count != 0) return new(v, limits, segments, errors, warnings);

        var directions = new RoadPoint[v.Length - 1];
        var curves = new RoadSegment?[v.Length];
        for (int i = 0; i < directions.Length; i++)
        {
            double length = v[i].Point.DistanceTo(v[i + 1].Point);
            directions[i] = (v[i + 1].Point - v[i].Point) * (1 / length);
            if (i > 0) curves[i] = AtVertex(i, v[i], directions[i - 1], directions[i], limits, errors, warnings);
        }

        double station = 0;
        for (int i = 0; i < directions.Length; i++)
        {
            var previous = curves[i];
            var next = curves[i + 1];
            double available = v[i].Point.DistanceTo(v[i + 1].Point);
            double required = (previous?.Tangent ?? 0) + (next?.Tangent ?? 0);
            double remaining = available - required;
            if (remaining <= Epsilon)
                errors.Add($"Cạnh {i + 1} (PI {i + 1}–{i + 2}): dài {available:G9} m, tiếp tuyến chiếm {required:G9} m; phải còn đoạn thẳng dương.");
            else
                CheckStraight(i, remaining, previous, next, limits, warnings);
            segments.Add(new RoadSegment(i, previous?.End ?? v[i].Point, next?.Start ?? v[i + 1].Point,
                station, remaining, directions[i], directions[i]));
            station += remaining;
            if (next == null) continue;
            segments.Add(next with { StartDistance = station });
            station += next.Length;
        }
        if (!double.IsFinite(station)) errors.Add("Chiều dài tim vượt phạm vi tính toán.");
        return new(v, limits, segments, errors, warnings);
    }

    private static void Validate(RoadVertex[] v, RoadLimits limits, List<string> errors)
    {
        static bool Bad(double value) => !double.IsFinite(value) || value < 0;
        if (Bad(limits.MinRadiusLimit) || Bad(limits.MinRadiusNormal) || Bad(limits.MinCurveLength) ||
            Bad(limits.MinTransitionCurveLength) || Bad(limits.MaxStraightLength) ||
            Bad(limits.MinStraightLengthSameDirection) || Bad(limits.MinStraightLengthReverseDirection))
            errors.Add("Ngưỡng sàng lọc không hợp lệ.");
        if (v.Length < 2) errors.Add("Cần ít nhất hai điểm.");
        var seen = new HashSet<RoadPoint>();
        for (int i = 0; i < v.Length; i++)
        {
            var p = v[i];
            if (!double.IsFinite(p.X) || !double.IsFinite(p.Y) || Bad(p.Radius) || Bad(p.Ls) ||
                Bad(p.Tolerance) || !Enum.IsDefined(p.Lock))
                errors.Add($"PI {i + 1}: kiểm tra tọa độ, R, Ls, khóa và dung sai.");
            if (p.Ls > 0 && p.Radius == 0) errors.Add($"PI {i + 1}: Ls > 0 cần R > 0.");
            if ((i == 0 || i == v.Length - 1) && (p.Radius != 0 || p.Ls != 0))
                errors.Add($"PI {i + 1}: không bố trí cong ở đầu hoặc cuối.");
            if (!seen.Add(p.Point) || i > 0 && p.Point.DistanceTo(v[i - 1].Point) <= Epsilon)
                errors.Add($"PI {i + 1}: đỉnh trùng hoặc cạnh quá ngắn.");
        }
    }

    private static RoadSegment? AtVertex(int i, RoadVertex v, RoadPoint u, RoadPoint w, RoadLimits limits,
        List<string> errors, List<string> warnings)
    {
        string pi = $"PI {i + 1}";
        double delta = Math.Atan2(u.Cross(w), u.Dot(w));
        double angle = Math.Abs(delta);
        if (!double.IsFinite(angle) || Math.PI - angle < Epsilon)
        {
            errors.Add($"{pi}: quay ngược hoặc không xác định hướng.");
            return null;
        }
        if (v.Radius == 0)
        {
            if (angle > Epsilon) warnings.Add($"{pi}: R=0, giữ góc gãy, không liên tục hướng.");
            return null;
        }
        if (angle < Epsilon)
        {
            errors.Add($"{pi}: góc gần 0, không thể bố trí cong.");
            return null;
        }
        double r = v.Radius, ls = v.Ls, arc = r * angle - ls;
        if (!double.IsFinite(arc) || arc <= Epsilon)
        {
            errors.Add($"{pi}: phần tròn R·|Δ| − Ls phải dương (hiện {arc:G9} m).");
            return null;
        }
        double theta = ls / (2 * r);
        var p = Spiral(ls, r, ls);
        double tangent = p.X - r * Math.Sin(theta) + (p.Y + r * Math.Cos(theta)) * Math.Tan(angle / 2);
        if (!double.IsFinite(tangent) || tangent <= Epsilon)
        {
            errors.Add($"{pi}: tiếp tuyến quá ngắn hoặc không hữu hạn.");
            return null;
        }
        var curve = new RoadSegment(i, v.Point - u * tangent, v.Point + w * tangent, 0, arc + 2 * ls,
            u, w, r, ls, tangent, delta, arc);
        // PI nằm trên trục đối xứng. Điểm gần PI nhất trên cụm cong lồi là trung điểm cung tròn.
        double miss = v.Point.DistanceTo(curve.PointAt(curve.Length / 2));
        if (!double.IsFinite(miss) || v.Lock == RoadLock.PassThrough && miss > v.Tolerance + Epsilon)
            errors.Add($"{pi}: phải đi qua, lệch {miss:G9} m vượt dung sai {v.Tolerance:G9} m.");
        if (r + Epsilon < limits.MinRadiusLimit) errors.Add($"{pi}: R dưới giới hạn {limits.MinRadiusLimit} m.");
        else if (r + Epsilon < limits.MinRadiusNormal) warnings.Add($"{pi}: R dưới mức thông thường {limits.MinRadiusNormal} m.");
        if (ls + Epsilon < limits.MinTransitionCurveLength) warnings.Add($"{pi}: Ls dưới ngưỡng {limits.MinTransitionCurveLength} m.");
        if (curve.Length + Epsilon < limits.MinCurveLength) warnings.Add($"{pi}: cong ngắn hơn {limits.MinCurveLength} m.");
        return curve;
    }

    private static void CheckStraight(int i, double length, RoadSegment? a, RoadSegment? b,
        RoadLimits limits, List<string> warnings)
    {
        if (limits.MaxStraightLength > 0 && length > limits.MaxStraightLength + Epsilon)
            warnings.Add($"Cạnh {i + 1}: đoạn thẳng vượt {limits.MaxStraightLength} m.");
        if (a == null || b == null) return;
        bool same = a.Delta * b.Delta > 0;
        double min = same ? limits.MinStraightLengthSameDirection : limits.MinStraightLengthReverseDirection;
        if (length + Epsilon < min)
            warnings.Add($"Cạnh {i + 1}: đoạn chêm {(same ? "cùng" : "ngược")} chiều {length:G9} m < {min} m.");
    }

    // Tích phân cos/sin(t²/(2 R Ls)) từ 0 đến s. Góc cực đại < π/2 vì còn cung tròn.
    // Khai triển theo tọa độ chuẩn hóa, cộng tới khi số hạng nhỏ hơn độ chính xác double.
    internal static RoadPoint Spiral(double s, double radius, double ls)
    {
        if (s == 0) return default;
        double phi = (s / ls) * (s / radius) / 2;
        double x = 1, y = phi / 3, term = 1;
        for (int n = 2; n <= 28; n += 2)
        {
            term *= -phi * phi / ((n - 1) * n);
            x += term / (2 * n + 1);
            y += term * phi / ((n + 1) * (2 * n + 3));
            if (Math.Abs(term) < 1e-17) break;
        }
        return new(s * x, s * y);
    }
}
