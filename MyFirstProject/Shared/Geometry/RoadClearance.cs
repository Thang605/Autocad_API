using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MyFirstProject.Shared.Geometry;

public enum AvoidSide { Both, Left, Right }

/// <summary>From, To: khoảng cách từ đầu tim gốc; Left, Right gồm cả hành lang (m).</summary>
public sealed record AvoidanceOptions(double From, double To, IReadOnlyList<RoadPoint> Polygon,
    double Left, double Right, double Step, double MaxShift, double ChordError, int MaxAttempts,
    AvoidSide Side = AvoidSide.Both, IReadOnlyList<RoadVertex>? Controls = null);

public readonly record struct ClearanceReading(double Gap, double Distance)
{
    public bool Clear => double.IsFinite(Gap) && Gap > 1e-7;
}

public sealed record AvoidanceChoice(double Offset, CurvePlan Plan, ClearanceReading Reading);
public sealed record AvoidanceResult(ClearanceReading Original, IReadOnlyList<AvoidanceChoice> Choices,
    int Tried, bool Capped, string Diagnostic);

public static partial class RoadClearance
{
    private const double Eps = 1e-7;

    public static double Width(double platform, double widening, double ditch, double height,
        double horizontalPerVertical, double buffer)
    {
        double width = platform + widening + ditch + Math.Abs(height) * horizontalPerVertical + buffer;
        if (!double.IsFinite(width) || platform <= 0 || widening < 0 || ditch < 0 || buffer < 0 ||
            horizontalPerVertical < 0 || (height != 0 && horizontalPerVertical == 0))
            throw new ArgumentException("Kiểm tra nửa nền, mở rộng, rãnh, chênh cao, hệ số ngang/đứng và bảo vệ.");
        return width;
    }

    /// <summary>PI trên cong được gán lý trình giữa cụm cong; PI thẳng dùng điểm nối.</summary>
    public static double[] Stations(CurvePlan plan)
    {
        if (!plan.IsValid) throw new ArgumentException(string.Join("; ", plan.Errors));
        var result = new double[plan.Vertices.Count];
        foreach (var s in plan.Segments)
            if (!s.IsCurve) result[s.VertexIndex] = s.StartDistance;
        foreach (var s in plan.Segments)
            if (s.IsCurve) result[s.VertexIndex] = s.StartDistance + s.Length / 2;
        result[^1] = plan.Length;
        return result;
    }

    public static AvoidanceResult Search(CurvePlan original, AvoidanceOptions options, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ValidateCheck(original, options, token);
        if (!double.IsFinite(options.From) || options.From < 0 || options.From >= options.To ||
            !(options.To <= original.Length + Eps) || !(options.MaxShift >= options.Step) ||
            !(options.Step > 0) || !double.IsFinite(options.MaxShift) || !Enum.IsDefined(options.Side) ||
            options.MaxAttempts is < 1 or > 10000)
            throw new ArgumentException("Kiểm tra lý trình, phía, 0 < bước ≤ giới hạn và số lượt thử (1–10000).");
        var controls = (options.Controls ?? original.Vertices).ToArray();
        var moves = Directions(original, controls, options);
        var baseline = Measure(original, options, token, null);
        if (moves.Count == 0)
            return new(baseline, [], 0, false, "Không có PI tự do trong khoảng đã chọn. Giữ nguyên đầu cuối.");

        int tried = 0, invalid = 0;
        bool capped = false;
        List<AvoidanceChoice> choices = [];
        string? error = null;
        ClearanceReading? bestFailure = null;
        foreach (double shift in Offsets(options))
        {
            token.ThrowIfCancellationRequested();
            if (tried >= options.MaxAttempts) { capped = true; break; }
            tried++;
            var vertices = (RoadVertex[])controls.Clone();
            foreach (var (i, normal) in moves)
            {
                var p = controls[i].Point + normal * shift;
                vertices[i] = controls[i] with { X = p.X, Y = p.Y };
            }
            var plan = RoadCurves.Evaluate(vertices, original.Limits);
            if (!plan.IsValid) { invalid++; error ??= plan.Errors.First(); continue; }
            var reading = Measure(plan, options, token, null);
            if (reading.Clear) choices.Add(new(shift, plan, reading));
            else if (bestFailure == null || reading.Gap > bestFailure.Value.Gap) bestFailure = reading;
        }
        string reason = invalid == 0 ? "" : $"Loại {invalid} do hình học. Ví dụ: {error} ";
        if (bestFailure is { } hit)
            reason += $"Mẫu bị loại gần đạt nhất vướng cách đầu tim thử {hit.Distance:F3} m (hở {hit.Gap:G6} m).";
        var ranked = choices.OrderBy(c => Math.Abs(c.Offset)).ThenByDescending(c => c.Reading.Gap).ToArray();
        return new(baseline, ranked, tried, capped, reason);
    }

    private static List<(int, RoadPoint)> Directions(CurvePlan original, RoadVertex[] controls, AvoidanceOptions o)
    {
        if (controls.Length != original.Vertices.Count) throw new ArgumentException("Sai số PI.");
        var stations = Stations(original);
        static RoadPoint Unit(RoadPoint v) => v * (1 / v.DistanceTo(default));
        List<(int, RoadPoint)> result = [];
        for (int i = 0; i < controls.Length; i++)
        {
            var v = controls[i];
            var source = original.Vertices[i];
            bool active = i > 0 && i < controls.Length - 1 && stations[i] >= o.From - Eps && stations[i] <= o.To + Eps;
            if (source.Point != v.Point || (source.Lock != RoadLock.Free &&
                (v.Lock != source.Lock || v.Tolerance != source.Tolerance)) ||
                (!active && (source.Radius != v.Radius || source.Ls != v.Ls)))
                throw new ArgumentException($"PI {i + 1}: đổi tọa độ gốc, khóa hoặc thông số cong ngoài phạm vi.");
            if (!active || v.Lock != RoadLock.Free) continue;
            var u = Unit(v.Point - controls[i - 1].Point);
            var w = Unit(controls[i + 1].Point - v.Point);
            result.Add((i, Unit(u + w).Left()));
        }
        return result;
    }

    private static IEnumerable<double> Offsets(AvoidanceOptions o)
    {
        for (int k = 1; ; k++)
        {
            double shift = Math.Min(k * o.Step, o.MaxShift);
            if (o.Side != AvoidSide.Right) yield return shift;
            if (o.Side != AvoidSide.Left) yield return -shift;
            if (shift >= o.MaxShift) yield break;
        }
    }
}
