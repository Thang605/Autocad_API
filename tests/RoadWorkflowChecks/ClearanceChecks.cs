using System;
using System.Linq;
using System.Threading;
using MyFirstProject.Shared.Geometry;

internal static class ClearanceChecks
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Near(double value, double expected) =>
        Check(Math.Abs(value - expected) < 1e-6, $"{value} khác {expected}");

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Phải bác dữ liệu không hợp lệ.");
    }

    private static CurvePlan Plan(params RoadVertex[] v) => RoadCurves.Evaluate(v, new());
    private static RoadPoint[] Box(double x, double y, double w, double h) =>
        [new(x,y), new(x+w,y), new(x+w,y+h), new(x,y+h)];
    private static readonly AvoidanceOptions Spec = new(0, 100, Box(49, -1, 2, 2), 0, 0, 1, 4, 0.01, 50);

    public static void Run()
    {
        Near(RoadClearance.Width(4.5, 0, 0, 2, 1.5, 0), 7.5);
        Near(RoadClearance.Width(4.5, .2, .3, -2, 1.5, .8), 8.8);
        Reject(() => RoadClearance.Width(4, -1, 2, 0, 0, 0));
        Borders();
        Distances();
        Search();
        KeepControls();
    }

    private static void Borders()
    {
        RoadPoint[] a = [new(0, -1), new(4, -1)], b = [new(4, 1), new(0, 1)];
        Reject(() => RoadClearance.JoinBanks(a, b, true, false));
        Reject(() => RoadClearance.JoinBanks(a, b, false, true));
        var ring = RoadClearance.JoinBanks(a, b, true, true);
        Check(ring.Length == 4 && ring[2] == b[0], "Đảo mép hai khi khép");
        Reject(() => RoadClearance.ValidatePolygon([new(0, 0), new(4, 4), new(0, 5), new(5, 0)]));
        Reject(() => RoadClearance.ValidatePolygon([new(0, 0), new(5, 0), new(3, 0), new(3, 3)]));
        var hit = RoadClearance.Check(Plan(new(-1,0), new(0,0)), Spec with { Polygon = ring });
        Check(!hit.Clear, "Tiếp xúc cạnh khép ở đầu tim");
        Near(hit.Distance, 1);
    }

    private static void Distances()
    {
        var line = Plan(new(0,0), new(100,0));
        var hit = RoadClearance.Check(line, Spec);
        Check(!hit.Clear && hit.Distance >= 49 && hit.Distance <= 51, "Giao giữa hai mẫu");
        Check(!RoadClearance.Check(Plan(new(49.5,0), new(50.5,0)), Spec).Clear, "Nằm bên trong");
        var left = Spec with { Polygon = Box(32, 2, 1, 1), Left = 2, Right = 1 };
        Check(!RoadClearance.Check(line, left).Clear, "Chạm hành lang trái");
        Near(RoadClearance.Check(Plan(new(100,0), new(0,0)), left).Gap, 1);
        var curve = Plan(new(0,0), new(100,0,50,10), new(100,100));
        var p = curve.PointAt(curve.Length * .514);
        Check(!RoadClearance.Check(curve, Spec with { Polygon = Box(p.X-.001,p.Y-.001,.002,.002) }).Clear,
            "Không bỏ sót vật cản giữa hai dây trên SCS");
        Reject(() => RoadClearance.Check(line, Spec with { Left = double.NaN }));
        Check(!RoadClearance.Check(line, Spec with { Polygon = Box(32,2,1,1) }, default, s => new(s,2.5)).Clear,
            "Đọc lại vị trí tim thực");
    }

    private static void KeepControls()
    {
        var source = Plan(new(0, 0), new(100, 0, 20), new(100, 100), new(100, 200));
        var controls = source.Vertices.ToArray();
        controls[1] = controls[1] with { Lock = RoadLock.FixedPI };
        var options = Spec with { From = 0, To = source.Length, Controls = controls, Polygon = Box(99.9,99.9,.2,.2) };
        var result = RoadClearance.Search(source, options, default);
        Check(result.Choices.Count > 0 && result.Choices.All(c => c.Plan.Vertices[1] == controls[1]), "Dịch PI khóa lân cận");
        controls[1] = controls[1] with { Lock = RoadLock.PassThrough, Tolerance = .01 };
        Check(RoadClearance.Search(source, options, default).Choices.Count == 0, "Tim đã bo không qua PI bắt buộc");
        controls[1] = controls[1] with { X = 101 };
        Reject(() => RoadClearance.Search(source, options, default));
        var road = Plan(new(0,0), new(150,0), new(300,0));
        var pi = road.Vertices.ToArray();
        pi[1] = pi[1] with { Radius = 250 };
        var demo = new AvoidanceOptions(120,180,Box(148,-1,4,2),9,9,1,18,.01,36,Controls:pi);
        var example = RoadClearance.Search(road, demo, default);
        Check(!example.Capped && example.Tried == 36 && example.Choices.Count > 0 && !example.Original.Clear,
            "Ví dụ khu kho phải có phương án, không báo nhầm chạm giới hạn");
    }

    private static void Search()
    {
        var original = Plan(new(0,0), new(50,0), new(100,0));
        var found = RoadClearance.Search(original, Spec with { Left = .5 }, default);
        Check(found.Choices.Count >= 2 && found.Choices[0].Offset == 2 && found.Choices[1].Offset == -2,
            "Ưu tiên lệch nhỏ, sau đó hở lớn");
        var v = found.Choices[0].Plan.Vertices;
        Near(v[1].Y, 2);
        Check(v[0] == original.Vertices[0] && v[2] == original.Vertices[2] && original.Vertices[1].Y == 0, "Đổi nguồn hoặc đầu cuối");
        var locked = Plan(new(0,0), new(50,0, Lock: RoadLock.FixedPI), new(100,0));
        Check(RoadClearance.Search(locked, Spec, default).Choices.Count == 0, "Không dịch PI khóa");
        Check(RoadClearance.Search(original, Spec with { From = 51 }, default).Tried == 0, "Không dịch ngoài khoảng");
        var none = RoadClearance.Search(original, Spec with { MaxShift = 1 }, default);
        Check(!none.Capped && none.Choices.Count == 0 && !none.Original.Clear, "Không có phương án");
        var limited = RoadClearance.Search(original, Spec with { MaxAttempts = 1 }, default);
        Check(limited.Tried == 1 && limited.Capped && limited.Choices.Count == 0, "Báo giới hạn");
        var right = RoadClearance.Search(original, Spec with { Side = AvoidSide.Right }, default);
        Check(right.Choices.Count > 0 && right.Choices.All(x => x.Offset < 0), "Sai phía");
        var controls = original.Vertices.ToArray();
        controls[1] = controls[1] with { Radius = 25 };
        var rounded = RoadClearance.Search(original, Spec with { Controls = controls }, default);
        Check(rounded.Choices.Any(x => x.Plan.Segments.Any(s => s.IsCurve)), "Dựng lại cong");
        Reject(() => RoadClearance.Search(original, Spec with { Step = 0 }, default));
        Reject(() => RoadClearance.Search(original, Spec with { To = 101 }, default));
        try { RoadClearance.Search(original, Spec, new CancellationToken(true)); }
        catch (OperationCanceledException) { return; }
        throw new InvalidOperationException("Không nhận yêu cầu hủy");
    }
}
