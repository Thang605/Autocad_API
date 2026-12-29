using System;
using System.Collections.Generic;
using System.Linq;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

internal readonly record struct XY(double X, double Y)
{
    public static XY operator +(XY a, XY b) => new(a.X + b.X, a.Y + b.Y);
    public static XY operator -(XY a, XY b) => new(a.X - b.X, a.Y - b.Y);
    public static XY operator *(XY a, double k) => new(a.X * k, a.Y * k);
    public double Dot(XY b) => X * b.X + Y * b.Y;
    public double Cross(XY b) => X * b.Y - Y * b.X;
    public double Length => Math.Sqrt(Dot(this));
    public XY Unit => this * (1 / Length);
    public XY Clockwise => new(Y, -X);
}

// Cung đơn, chiều chạy luôn theo kim đồng hồ, không phụ thuộc thứ tự đỉnh CAD.
internal sealed record Bend(XY Center, XY Start, XY End, double Radius)
{
    public XY Incoming => (Start - Center).Unit.Clockwise;
    public XY Outgoing => (End - Center).Unit.Clockwise;
    public double Sweep => Math.Atan2(-(Start - Center).Cross(End - Center), (Start - Center).Dot(End - Center));

    public static Bend Right(XY center, XY a, XY b, double radius)
    {
        double cross = (a - center).Cross(b - center);
        if (!double.IsFinite(cross) || !double.IsFinite(radius) || radius <= .01 ||
            Math.Abs(cross) < 1e-6 * radius * radius || Math.Abs((a-center).Length-radius) > .002 ||
            Math.Abs((b-center).Length-radius) > .002)
            throw new InvalidOperationException("Cung không hợp lệ hoặc bằng 180°.");
        return cross < 0 ? new(center, a, b, radius) : new(center, b, a, radius);
    }

    public bool FacesJunction(XY q) => (q - Start).Dot(Incoming) > 0 && (End - q).Dot(Outgoing) > 0 &&
        (q - Center).Length > Radius;

    public bool SameGeometry(Bend other) => (Start-other.Start).Length < .01 &&
        (End-other.End).Length < .01 && (Center-other.Center).Length < .01 && Math.Abs(Radius-other.Radius) < .01;

    public bool OnRoadSide(XY point, XY foot, double limit)
    {
        var radial = (point - Center).Unit;
        var toAxis = foot - point;
        return toAxis.Dot(radial) > .01 && toAxis.Length <= limit && Math.Abs(toAxis.Cross(radial)) <= .03;
    }

    public bool SupportsEdge(Func<XY, XY> closest, double limit)
    {
        var initial = Start - Center;
        int steps = Math.Clamp((int)Math.Ceiling(Radius * Sweep), 4, 120);
        for (int i = 0; i <= steps; i++)
        {
            double theta = Sweep * i / steps;
            var p = i == 0 ? Start : i == steps ? End :
                Center + initial * Math.Cos(theta) + initial.Clockwise * Math.Sin(theta);
            var offset = closest(p) - p;
            var inward = (Center - p).Unit;
            if (!(offset.Length <= limit && offset.Dot(inward) > .01 && offset.Dot(inward) < Radius &&
                  Math.Abs(offset.Cross(inward)) <= .03 + offset.Length * .35)) return false;
        }
        return true;
    }
}

internal static class TurnRules
{
    public static bool SameRail(IReadOnlyList<XY> oldPoints, IReadOnlyList<XY> proposed) =>
        oldPoints.Count == proposed.Count && oldPoints.Zip(proposed, (a,b) => (a-b).Length <= .001).All(ok => ok);

    public static T Unique<T>(IEnumerable<T> source, string what)
    {
        using var e = source.GetEnumerator();
        if (!e.MoveNext()) throw new InvalidOperationException($"Không tìm thấy {what} phù hợp.");
        var item = e.Current;
        if (e.MoveNext()) throw new InvalidOperationException($"Có nhiều {what} phù hợp. Hãy thu hẹp lựa chọn.");
        return item;
    }

    public static double CurbZ(double elevation, double offset, double percent) =>
        elevation + Math.Abs(offset) * percent / 100;

    public static double JoinZ(double first, double second)
    {
        if (!double.IsFinite(first) || !double.IsFinite(second) || Math.Abs(first - second) > .001000001)
            throw new InvalidOperationException($"Đường đỏ không khớp tại giao tim: {first:F4} / {second:F4} m (ngưỡng 1 mm).");
        return (first + second) / 2;
    }

    public static IEnumerable<double> Samples(double start, double end, double maxStep)
    {
        double length = Math.Abs(end - start);
        if (!double.IsFinite(length) || !(maxStep > 0) || length < .001 || length / maxStep > 10000)
            throw new InvalidOperationException("Phạm vi lấy mẫu không hợp lệ hoặc quá dài.");
        int n = (int)Math.Ceiling(length / maxStep);
        for (int i = 0; i < n; i++) yield return start + (end - start) * i / n;
        yield return end;
    }
}
