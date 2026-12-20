namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class AxisChecks
{
    internal static void Run()
    {
        var spec = AxisSpec.Example() with
        {
            VertexHandle = "", Vertices = [], LabelSet = "", StartStation = 100,
            Marks = [new(100, 10, 20, 3)], Stations = [105], Step = 10,
            XYTolerance = .01, ZTolerance = .005
        };
        var r = new RouteSpec { Code = "A", Axis = spec, Shared = [new("J", "A", 101, 110)] };
        CheckSources(r);
        AxisRules.Validate(spec);
        Reject(() => AxisRules.Validate(spec with { Step = double.NaN }), "bước");
        Reject(() => AxisRules.Validate(spec with { Marks = [new(100, 10, 20, null)] }), "cao độ");
        Reject(() => AxisRules.Validate(spec with { VertexHandle = "B" }), "PI");
        Reject(() => AxisRules.Validate(spec with { Standard = "" }), "tiêu chuẩn");
        Reject(() => AxisRules.Validate(spec with { ZTolerance = 0 }), "dung sai");
        double[] stations = AxisRules.RequiredStations(r, 100, 120);
        if (!stations.Order().SequenceEqual([100d, 101, 105, 110])) throw new Exception("Thiếu mốc lấy mẫu.");
        Reject(() => AxisRules.RequiredStations(r with { Exclusions = [new(101, 121)] }, 100, 120), "phạm vi");
        Reject(() => AxisRules.RequiredStations(r, 99, 120), "đầu");

        Ground p = new(100, 3, 10, 20), q = new(120, 3.1, 29, 22);
        Bend bend = new(102, 119, 120, true, 4, 3);
        AxisRules.Validate(AxisSpec.Example());
        var limits = new AxisLimits(120, 10, 3, 40);
        AxisRules.CheckGeometry([bend], 100, 120, limits);
        void Bad(Bend b, string message) => Reject(() => AxisRules.CheckGeometry([b], 100, 120, limits), message);
        Bad(bend with { Radius = 119 }, "R = 119");
        Bad(bend with { InLength = 2 }, "chuyển tiếp");
        Bad(bend with { End = 117 }, "tròn");
        Bad(bend with { OutLength = double.NaN }, "102");
        Bad(bend with { End = 121 }, "102");
        var circle = bend with { InLength = 0, OutLength = 0 };
        Bad(circle, "chuyển tiếp");
        AxisRules.CheckGeometry([circle], 100, 120, limits with { MinTransition = 0 });
        Reject(() => AxisRules.CheckGeometry([], 100, 150, limits), "thẳng");
        AxisData original = new([p, q], [bend]);
        AxisRules.CheckMarks(spec, original.Ground);
        Reject(() => AxisRules.CheckMarks(spec, [p with { Z = 3.02 }, q]), "cao độ");
        Reject(() => AxisRules.CheckMarks(spec, [p with { X = 10.01, Y = 20.01 }, q]), "tọa độ");
        void Compare(AxisData current) => AxisRules.Compare(spec, original, current);
        Compare(new([p, q with { X = 29.001 }], [bend]));
        Reject(() => Compare(new([p, q with { Y = double.NaN }], [bend])), "120");
        Reject(() => Compare(new([p, q with { Z = 3.2 }], [bend])), "120");
        Reject(() => Compare(new([p, q], [bend with { Right = false }])), "102");
        Reject(() => Compare(new([p, q], [bend with { OutLength = 4 }])), "102");
        Reject(() => Compare(new([p, q], [])), "số");
    }

    private static void CheckSources(RouteSpec route)
    {
        string root = Directory.CreateTempSubdirectory("AxisTest-").FullName;
        try
        {
            var r = route with { Drawing = Path.Combine(root, "nguon.dwg") };
            string target = Path.Combine(root, "ban-sao.dwg");
            File.WriteAllText(r.Drawing, "nội dung nguồn");
            string hash = RouteRunner.FileHash(r.Drawing);
            File.WriteAllText(target, "bản khác");
            Reject(() => AxisRules.RequireCopy(r, target, true), "bản sao");
            Reject(() => AxisRules.RequireCopy(r, r.Drawing, false), "nguồn");
            File.Copy(r.Drawing, target, true);
            AxisRules.RequireCopy(r, target, true);
            if (hash != RouteRunner.FileHash(r.Drawing)) throw new Exception("Đã thay đổi nguồn.");

            var missing = r with { Axis = r.Axis with { Surface = "" } };
            Reject(() => RouteRunner.Run(root, "Thử", missing, false,
                (_, _, _) => AxisRules.Validate(missing.Axis), _ => { }, CancellationToken.None), "TIN");
            if (Directory.EnumerateDirectories(Path.Combine(root, r.Code), "01-*").Any())
                throw new Exception("Công bố mốc khi chưa có TIN.");
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Reject(Action action, string reason)
    {
        try { action(); }
        catch (InvalidOperationException ex) when (ex.Message.Contains(reason, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new Exception("Chưa chặn lỗi: " + reason);
    }
}
