using System;
using System.Collections.Generic;
using System.Linq;

namespace MyFirstProject.Shared.Geometry;

public enum RoadLock { Free, FixedPI, PassThrough }

/// <summary>Tọa độ WCS theo mét. Ls áp dụng cho mỗi nhánh clothoid đối xứng.</summary>
public sealed record RoadVertex(double X, double Y, double Radius = 0, double Ls = 0,
    RoadLock Lock = RoadLock.Free, double Tolerance = 0)
{
    public RoadPoint Point => new(X, Y);
}

/// <summary>Ngưỡng sàng lọc (m); 0 là không xét tiêu chí tương ứng.</summary>
public sealed record RoadLimits(double MinRadiusLimit = 0, double MinRadiusNormal = 0,
    double MinCurveLength = 0, double MinTransitionCurveLength = 0, double MaxStraightLength = 0,
    double MinStraightLengthSameDirection = 0, double MinStraightLengthReverseDirection = 0);

public readonly record struct RoadPoint(double X, double Y)
{
    public static RoadPoint operator +(RoadPoint a, RoadPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static RoadPoint operator -(RoadPoint a, RoadPoint b) => new(a.X - b.X, a.Y - b.Y);
    public static RoadPoint operator *(RoadPoint a, double d) => new(a.X * d, a.Y * d);
    public double DistanceTo(RoadPoint b) => double.Hypot(X - b.X, Y - b.Y);
    internal RoadPoint Left() => new(-Y, X);
    internal double Cross(RoadPoint b) => X * b.Y - Y * b.X;
    internal double Dot(RoadPoint b) => X * b.X + Y * b.Y;
}

/// <summary>Một cạnh đã trừ tiếp tuyến, cung tròn hoặc cả cụm SCS. Delta tính bằng radian, trái dương.</summary>
public sealed record RoadSegment(int VertexIndex, RoadPoint Start, RoadPoint End, double StartDistance,
    double Length, RoadPoint StartDirection, RoadPoint EndDirection, double Radius = 0, double Ls = 0,
    double Tangent = 0, double Delta = 0, double ArcLength = 0)
{
    public bool IsCurve => Radius > 0;

    /// <summary>Khoảng cách cục bộ theo chiều dài đường cong, không phải chiều dài dây.</summary>
    public RoadPoint PointAt(double distance)
    {
        if (!double.IsFinite(distance) || distance < -1e-8 || distance > Length + 1e-8)
            throw new ArgumentOutOfRangeException(nameof(distance));
        if (distance <= 0) return Start;
        if (distance >= Length) return End;
        if (!IsCurve) return Start + StartDirection * distance;

        // Tính từ đầu gần nhất. Đảo hướng ở nửa sau đồng thời đảo bên cong.
        bool reverse = distance > Length / 2;
        double s = reverse ? Length - distance : distance;
        var p = RoadCurves.Spiral(Math.Min(s, Ls), Radius, Ls);
        if (s > Ls)
        {
            double half = (s - Ls) / (2 * Radius);
            double heading = Ls / (2 * Radius) + half;
            p += new RoadPoint(Math.Cos(heading), Math.Sin(heading)) * (2 * Radius * Math.Sin(half));
        }
        var direction = reverse ? EndDirection * -1 : StartDirection;
        return (reverse ? End : Start) + direction * p.X + direction.Left() * (p.Y * Math.Sign(Delta) * (reverse ? -1 : 1));
    }
}

public sealed class CurvePlan
{
    internal CurvePlan(RoadVertex[] vertices, RoadLimits limits, List<RoadSegment> segments,
        List<string> errors, List<string> warnings)
    {
        Vertices = Array.AsReadOnly(vertices);
        Limits = limits;
        Segments = segments.AsReadOnly();
        Errors = errors.AsReadOnly();
        Warnings = warnings.AsReadOnly();
        Length = segments.Sum(s => s.Length);
    }

    public IReadOnlyList<RoadVertex> Vertices { get; }
    public RoadLimits Limits { get; }
    public IReadOnlyList<RoadSegment> Segments { get; }
    public IReadOnlyList<string> Errors { get; }
    public IReadOnlyList<string> Warnings { get; }
    public double Length { get; }
    public bool IsValid => Errors.Count == 0;

    /// <summary>Khoảng cách dọc tim tính từ 0, không cộng StartingStation của Civil.</summary>
    public RoadPoint PointAt(double distance)
    {
        if (!IsValid) throw new InvalidOperationException("Không lấy mẫu tim còn lỗi.");
        if (!double.IsFinite(distance) || distance < 0 || distance > Length)
            throw new ArgumentOutOfRangeException(nameof(distance));
        int low = 0, high = Segments.Count - 1;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (distance >= Segments[mid].StartDistance) low = mid;
            else high = mid - 1;
        }
        var segment = Segments[low];
        return segment.PointAt(Math.Min(segment.Length, distance - segment.StartDistance));
    }
}
