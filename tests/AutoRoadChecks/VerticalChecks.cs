namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class VerticalChecks
{
    private static Ground Eg(double s, double z = 0) => new(s, z, s, 0);

    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception($"Đường đỏ: {reason}");
    }

    private static void Fails(Action action, string reason = "")
    {
        try { action(); }
        catch (InvalidOperationException ex)
        {
            Check(ex.Message.Length > 0 && ex.Message.Contains(reason, StringComparison.OrdinalIgnoreCase), ex.Message);
            return;
        }
        throw new Exception($"Đường đỏ: không chặn dữ liệu sai ({reason}).");
    }

    internal static void Run()
    {
        Ground[] eg = [Eg(0), Eg(100), Eg(200)];
        GradePoint[] crest = [new(0, 0, 0), new(100, 4, 40), new(200, 0, 0)];
        var fixedSpec = new VerticalSpec
        {
            Profile = "Đỏ thử", Complete = true, Locked = [.. crest], MinGradePercent = -4, MaxGradePercent = 4
        };
        var points = Vertical.Solve(fixedSpec, eg, [new(100, 3.6, 3.6, "Đỉnh")]);
        Check(points.SequenceEqual(crest), "đã sửa PVI nhập đủ");
        foreach (var (s, z) in new[] { (0, 0d), (50, 2), (80, 3.2), (90, 3.5), (100, 3.6),
                                        (110, 3.5), (120, 3.2), (200, 0) })
            Check(Math.Abs(Vertical.Elevation(points, s) - z) < 1e-10, $"sai Z ở {s}");
        Fails(() => Vertical.Solve(fixedSpec, eg, [new(100, 3.8, null, "Cống A")]), "Cống A");
        Fails(() => Vertical.Solve(fixedSpec, eg, [new(90, 3.55, null, "Cống B")]), "90");
        Fails(() => Vertical.Solve(fixedSpec, eg, [new(110, 3.55, null, "Cống C")]), "110");
        var sag = fixedSpec with { Locked = [new(0, 4, 0), new(100, 0, 40), new(200, 4, 0)] };
        Fails(() => Vertical.Solve(sag, eg, [new(100, 0, 0.3, "Tĩnh không")]), "Tĩnh không");
        Fails(() => Vertical.Solve(fixedSpec with { MinGradePercent = -3 }, eg, []), "dốc");
        Fails(() => Vertical.Solve(fixedSpec with { MaxGradePercent = 3 }, eg, []), "dốc");
        GradePoint[] overlap = [crest[0], new(80, 1, 60), new(130, 0, 60), crest[^1]];
        Fails(() => Vertical.Solve(fixedSpec with { Locked = overlap }, eg, []), "chồng");
        Fails(() => Vertical.Solve(fixedSpec with { Locked = [crest[0], new(100, 1, 210), crest[^1]] }, eg, []));
        Search(eg, fixedSpec with
        {
            Complete = false, Locked = [crest[0], crest[^1]], MinGradePercent = -5, MaxGradePercent = 5,
            MinZ = 0, MaxZ = 5, ZStep = 1, StationStep = 100, CurveLength = 40
        });
        Touching(fixedSpec);
        Ingress(eg, fixedSpec);
    }

    private static void Touching(VerticalSpec spec)
    {
        Ground[] eg = [Eg(0), Eg(120.2, 1.5), Eg(250)];
        GradePoint[] p = [new(0, 0, 0), new(100.2, 2, 40), new(140.2, 1, 40), new(250, 0, 0)];
        Control[] atJoin = [new(120.2, 1.5, 1.5, "Tiếp giáp")];
        var kept = Vertical.Solve(spec with { Locked = p }, eg, atJoin);
        Check(kept.SequenceEqual(p) && Math.Abs(Vertical.Elevation(kept, 120.2) - 1.5) < 1e-10,
            "hai cong tiếp giáp bị coi là chồng lấn hoặc sai cao độ");
        var grid = spec with
        {
            Complete = false, Locked = [p[0], p[1], p[3]], StationStep = 140.2,
            MinZ = 1, MaxZ = 1, ZStep = 1, CurveLength = 40
        };
        Check(Vertical.Solve(grid, eg, atJoin).SequenceEqual(p), "lưới đã loại cong tiếp giáp");
        Fails(() => Vertical.Solve(grid with { CurveLength = 40.000002 }, eg, atJoin), "lưới");
        Fails(() => Vertical.Solve(spec with { Locked = [p[0], p[1], p[2] with { Station = 140.199999 }, p[3]] }, eg, []), "chồng");
    }

    private static void Search(Ground[] eg, VerticalSpec spec)
    {
        Check(Vertical.Solve(spec, eg, []).Length == 2, "không bỏ đỉnh thừa");
        Check(Vertical.Solve(spec, [Eg(0), Eg(200)], []).Length == 2, "không ưu tiên ít đỉnh khi bằng điểm");
        Control[] limits = [new(100, 3.7, null, "Cống"), new(90, 4.37, 4.38, "Biên")];
        var p = Vertical.Solve(spec, eg, limits);
        Check(p.Length == 3 && p[1] == new GradePoint(100, 5, 40), "tìm trên tiếp tuyến thay vì parabol");
        Fails(() => Vertical.Solve(spec with { MaxZ = 4 }, eg, limits), "lưới");
        Fails(() => Vertical.Solve(spec with { MinGradePercent = -4 }, eg, limits), "lưới");
        Fails(() => Vertical.Solve(spec with { Controls = [new(110, 0, 4, "Trần")] }, eg, limits), "lưới");
        Fails(() => Vertical.Solve(spec, eg, [new(200, 1, null, "Cuối")]), "Cuối");
        Fails(() => Vertical.Solve(spec, eg, [new(0, 1, null, "Đầu")]), "Đầu");

        // Mười một mẫu dày gần 50 m không được lấn át mẫu đại diện đoạn dài tại 100 m.
        Ground[] dense = [Eg(0), .. Enumerable.Range(45, 11).Select(s => Eg(s)), Eg(100, 4.5), Eg(200)];
        Check(Vertical.Solve(spec, dense, []).SequenceEqual(p), "chưa tính trọng số chiều dài hoặc sai Z trên cong");
        var middle = new GradePoint(150, 3, 20);
        var locked = spec with { Locked = [new(0, 0, 0), middle, new(300, 0, 0)], MinZ = 4, MaxZ = 4 };
        Ground[] flat = [Eg(0), Eg(300)];
        Control[] exact = [new(150, 3.1, 3.1, "Giữa")];
        var both = Vertical.Solve(locked, flat, exact);
        Check(both.Length == 5 && both[2] == middle && both[1].Station == 100 && both[3].Station == 200,
            "bỏ khóa ngoài lưới hoặc không xét đồng thời hai dốc kề");
        Fails(() => Vertical.Solve(locked with { CurveLength = 90 }, flat, exact), "lưới");
        var longFlat = spec with { Locked = [new(0, 0, 0), new(10_000, 0, 0)], StationStep = 10 };
        var samples = Enumerable.Range(0, 10_001).Select(i => Eg(i)).ToArray();
        Check(Vertical.Solve(longFlat, samples, []).Length == 2, "đường thẳng khớp EG không cần duyệt hết lưới");
        samples[9_999] = Eg(9_999, 0.01);
        Check(Vertical.Solve(longFlat, samples, []).SequenceEqual(longFlat.Locked),
            "quét lặp EG vượt ngân sách hoặc chọn sai đường gần phẳng 10 km");
        Fails(() => Vertical.Solve(spec with { StationStep = 0 }, eg, []));
        Fails(() => Vertical.Solve(spec with { ZStep = double.Epsilon }, eg, []));
        Fails(() => Vertical.Solve(spec with { MaxZ = double.PositiveInfinity }, eg, []));
        Fails(() => Vertical.Solve(spec with { CurveLength = null }, eg, []));
    }

    private static void Ingress(Ground[] eg, VerticalSpec spec)
    {
        Fails(() => Vertical.Solve(null!, eg, []));
        Fails(() => Vertical.Solve(spec, eg, null!));
        Fails(() => Vertical.Solve(spec, [], []));
        Fails(() => Vertical.Solve(spec, [Eg(0), null!, Eg(200)], []));
        Fails(() => Vertical.Solve(spec, [Eg(0), Eg(0), Eg(200)], []));
        Fails(() => Vertical.Solve(spec, [Eg(1), Eg(200)], []));
        Fails(() => Vertical.Solve(spec with { Profile = " " }, eg, []));
        Fails(() => Vertical.Solve(spec with { Complete = null }, eg, []));
        Fails(() => Vertical.Solve(spec with { MinGradePercent = null }, eg, []));
        Fails(() => Vertical.Solve(spec with { MaxZ = double.NaN }, eg, []));
        Fails(() => Vertical.Solve(spec with { Controls = [null!] }, eg, []));
        Fails(() => Vertical.Solve(spec, [Eg(0), new(200, 1, double.NaN, 3)], []));
        Fails(() => Vertical.Solve(spec with { Locked = [new(0, 1, 1), new(200, 0, 0)] }, eg, []));
        Fails(() => Vertical.Solve(spec with { Locked = [new(0, 1, 0), null!, new(200, 0, 0)] }, eg, []));
        Fails(() => Vertical.Solve(spec, eg, [new(100, 4, 3, "Ngược")]));
        Fails(() => Vertical.Solve(spec, eg, [new(201, 0, null, "Ngoài")]));
        Fails(() => Vertical.Elevation(spec.Locked, -1));
        Fails(() => Vertical.Elevation([], 0));
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Fails(() => Vertical.Elevation(spec.Locked, bad));
            Fails(() => Vertical.Elevation([new(0, 1, 0), new(200, bad, 0)], 100));
            Fails(() => Vertical.Solve(spec, [Eg(0), Eg(100, bad), Eg(200)], []));
            Fails(() => Vertical.Solve(spec, eg, [new(50, 0, bad, "Lỗi")]));
            Fails(() => Vertical.Solve(spec with { MaxGradePercent = bad }, eg, []));
            Fails(() => Vertical.Solve(spec with { Locked = [new(0, 0, 0), new(100, 2, bad), new(200, 0, 0)] }, eg, []));
        }
    }
}
