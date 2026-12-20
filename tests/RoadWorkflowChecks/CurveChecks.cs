using System;
using System.Linq;
using MyFirstProject.Shared.Geometry;

internal static class CurveChecks
{
    public static void Run()
    {
        CircleAndLocks();
        SymmetricClothoid();
        SharedLegAndLimits();
        InvalidInputs();
    }

    private static readonly RoadVertex A = new(0, 0), B = new(300, 0, 100), C = new(300, 300);
    private static CurvePlan Plan(params RoadVertex[] vertices) => RoadCurves.Evaluate(vertices, new RoadLimits());

    private static void CircleAndLocks()
    {
        var pi = B with { Lock = RoadLock.FixedPI };
        var input = new[] { A, pi, C };
        var plan = Plan(input);
        Check(plan.IsValid, string.Join("; ", plan.Errors));
        var curve = plan.Segments.Single(s => s.IsCurve);
        Near(curve.Tangent, 100);
        Near(curve.ArcLength, 50 * Math.PI);
        Near(curve.Delta, Math.PI / 2);
        Near(plan.Length, 400 + 50 * Math.PI);
        Near(plan.PointAt(200).X, 200);
        Near(plan.PointAt(plan.Length).Y, 300);
        Near(plan.PointAt(plan.Length / 2).X, 200 + 50 * Math.Sqrt(2));
        input[1] = A;
        Check(plan.Vertices[1] == pi, "Không giữ tham chiếu tới mảng nhập");
        var pass = B with { Lock = RoadLock.PassThrough, Tolerance = 41.42 };
        Reject(Plan(A, pass, C), "đi qua");
        Check(Plan(A, pass with { Tolerance = 41.422 }, C).IsValid, "Dung sai lớn hơn phân cự");
        Check(Plan(A, pass with { Radius = 0 }, C).IsValid, "R=0 được chọn rõ: giữ góc gãy, qua PI");
    }

    private static void SymmetricClothoid()
    {
        var pi = B with { Ls = 40 };
        var left = Plan(A, pi, C).Segments.Single(s => s.IsCurve);
        var right = Plan(A, pi, C with { Y = -300 }).Segments.Single(s => s.IsCurve);
        var recovered = RoadCurves.IntersectTangents(A.Point, left.Start, left.End, C.Point);
        Near(recovered.X, pi.X);
        Near(recovered.Y, pi.Y);
        Near(left.ArcLength, 50 * Math.PI - 40);
        Near(left.Length, 50 * Math.PI + 40);
        Near(right.Delta, -Math.PI / 2);
        // Đối chiếu tích phân độc lập theo tiếp tuyến θ(s), không nội suy dây.
        double x = 0, y = 0;
        const int n = 20000;
        for (int i = 0; i < n; i++)
        {
            double s = (i + .5) * 40 / n;
            x += Math.Cos(s * s / 8000) * 40 / n;
            y += Math.Sin(s * s / 8000) * 40 / n;
        }
        Near(left.Tangent, x - 100 * Math.Sin(.2) + y + 100 * Math.Cos(.2));
        Near(left.PointAt(40).X, left.Start.X + x);
        Near(left.PointAt(40).Y, y);
        Near(left.PointAt(left.Length - 40).X, 300 - y);
        Near(left.PointAt(left.Length - 40).Y, left.Tangent - x);
        Near(left.PointAt(left.Length / 2).Y, y + 100 * (Math.Cos(.2) - Math.Sqrt(.5)));
        foreach (double s in new[] { 0, 13.5, 40, 70, left.Length - 6, left.Length })
        {
            Near(left.PointAt(s).Y, -right.PointAt(s).Y);
            Near(left.PointAt(s).X, right.PointAt(s).X);
            Check(left.PointAt(s) == left.PointAt(s), "Tọa độ phải tất định");
        }
        Reject(Plan(A, pi with { Lock = RoadLock.PassThrough, Tolerance = 42 }, C), "đi qua");
    }

    private static void SharedLegAndLimits()
    {
        var d = new RoadVertex(300, 190, 100);
        var e = new RoadVertex(600, 190);
        Reject(Plan(A, B, d, e), "Cạnh 2");
        d = d with { Y = 210 };
        e = e with { Y = 210 };
        Reject(Plan(A, B with { Ls = 40 }, d, e), "Cạnh 2");
        var plan = RoadCurves.Evaluate([A, B, d, e], new RoadLimits(100, 120, 50, 20, 500, 5, 15));
        Check(plan.IsValid && plan.Warnings.Any(w => w.Contains("chêm")), "Đoạn chêm ngắn ngược chiều");
        Near(plan.Segments[2].Length, 10);
        Reject(RoadCurves.Evaluate([A, B, C], new RoadLimits(100.001)), "R");
        var straight = Plan(A, new RoadVertex(3, 4));
        Near(straight.Length, 5);
        Near(straight.PointAt(2.5).Y, 2);
    }

    private static void InvalidInputs()
    {
        Reject(Plan(A, B, new RoadVertex(600, 1e-7)), "góc");
        Reject(Plan(A, B, new RoadVertex(5, 0)), "ngược");
        Reject(Plan(A, B, B, C), "trùng");
        Reject(Plan(A, B, C, A), "trùng");
        Reject(Plan(A, B with { Ls = 50 * Math.PI }, C), "tròn");
        Reject(Plan(A, B with { Ls = 2, Radius = 0 }, C), "Ls");
        Reject(Plan(A, B with { Radius = double.NaN }, C), "PI");
        Reject(Plan(A, B with { Ls = -1 }, C), "PI");
        Reject(Plan(A, B with { X = double.PositiveInfinity }, C), "PI");
        Reject(Plan(A, B with { Tolerance = -1 }, C), "PI");
        Reject(Plan(A, B with { Radius = 300 }, C), "Cạnh");
    }

    private static void Reject(CurvePlan plan, string reason) => Check(!plan.IsValid &&
        plan.Errors.Any(e => e.Contains(reason, StringComparison.OrdinalIgnoreCase)),
        $"Phải báo {reason}: {string.Join("; ", plan.Errors)}");

    private static void Near(double value, double expected) =>
        Check(Math.Abs(value - expected) < 1e-7, $"Nhận {value:R}, cần {expected:R}");

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
