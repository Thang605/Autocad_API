using MyFirstProject.Commands.CT.ChuyenNtd;
using MyFirstProject.Shared.Geometry;

internal static class CadChecks
{
    public static void Run(string input, string data)
    {
        File.WriteAllText(input, data);
        RoadVertex a = new(10, 20);
        foreach (var (b, angle) in new (RoadVertex, double)[] { (new(10, 22), 0), (new(12, 20), 90),
            (new(10, 18), 180), (new(8, 20), 270), (new(8, 22), 315) })
            Near(new NtdCadAxis("1", "DO", 6, [a, b]).Azimuth, angle);
        NtdModel Build(RoadVertex[] vertices, bool full = true, int units = 6, bool verified = false) =>
            new NtdCadAxis("1", "DO", units, vertices).Bind(input, "TEST", false, full, verified, default);
        Invalid(() => Build([a, a], false));
        Invalid(() => Build([a, new(double.NaN, 2)], false));
        var ray = Build([a, new(12, 20)], false);
        Near(ray.Centers[^1][0], 110); Near(ray.Centers[^1][1], 120);
        Invalid(() => Build([a, new(12, 20)]));
        Invalid(() => Build([a, new(12, 20)], false, 1, true));
        RoadVertex[] cad = [a, new(110, 20), new(110, 120)];
        Invalid(() => Build(cad, true, 1));
        Invalid(() => Build([.. cad.Reverse()], true, 1, true));
        var exact = Build(cad, true, 1, true);
        Near(exact.Centers[^1][1], 120);
        Near(exact.Sections[1].Points[^1][0], 110 + 3 / Math.Sqrt(2));
        Near(exact.Sections[1].Points[^1][1], 20 - 3 / Math.Sqrt(2));
        Invalid(() => Build([a, new(110, 20), new(110, -80)]));
        foreach (double ls in new[] { 0d, 10d })
        {
            RoadVertex[] v = [a, new(110, 20, 30, ls), new(110, 120)];
            var plan = RoadCurves.Evaluate(v, new());
            var last = plan.Length.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            var half = (plan.Length / 2).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllText(input, data.Replace("\t100\t", "\t" + half + "\t").Replace("\t200\t", "\t" + last + "\t"));
            var curve = Build(v);
            var p = plan.PointAt(plan.Length / 2);
            Near(curve.Centers[1][0], p.X); Near(curve.Centers[1][1], p.Y);
            Near(curve.Sections[1].Points[^1][0], p.X + 3 / Math.Sqrt(2));
            Near(curve.Sections[1].Points[^1][1], p.Y - 3 / Math.Sqrt(2));
            Near(curve.CadVertices![1].Ls, ls);
        }
        Console.WriteLine("PASS: gốc / hướng, kiểm tra đơn vị, đỉnh gãy, cung và SCS.");
    }

    private static void Near(double a, double b)
    {
        if (!(Math.Abs(a - b) < 1e-7)) throw new Exception($"{a} khác {b}");
    }

    private static void Invalid(Action action)
    {
        try { action(); } catch (InvalidDataException) { return; }
        throw new Exception("Phải chặn hình học hoặc đơn vị sai.");
    }
}
