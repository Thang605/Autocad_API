using System.Globalization;
using System.Text;
using System.Text.Json;
using MyFirstProject.Commands.CT.ChuyenNtd;

// Không tham số: bộ tổng hợp. Truyền thư mục f4.ntd, f5.ntd, f6.ntd để kiểm tra cả hồ sơ thật.
Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN");
if (args.Length > 0 && args[0] == "--cad-ntd")
{
    await CadBatchSmoke.Run(args);
    return;
}
if (args.Length > 0 && args[0] == "--civil")
{
    await CivilSmoke.Run(args);
    return;
}
if (args.Length > 0)
{
    Real(args[0], "f4.ntd", "TCQL1", 605853.624, 1405509.548, 281.9495712411425, 6001, 32, 790, 122, 2828);
    Real(args[0], "f5.ntd", "TNN", 600493.239, 1407806.473, 2.37914137073, 2402.82, 40, 205, 50, 812);
    Real(args[0], "f6.ntd", "TNB", 603497.884, 1409777.813, 347.215981007437, 1973.76, 47, 198, 41, 674);
}
Synthetic();
Console.WriteLine("Đạt toàn bộ phép thử đã chọn.");

static void Real(string root, string file, string name, double e, double n, double azimuth,
    double length, int vertices, int profile, int sections, int points)
{
    var path = Path.Combine(root, file);
    if (name == "TCQL1") Reject(() => NtdCore.Parse(path, name, e, n, azimuth, false), "0.002");
    var m = NtdCore.Parse(path, name, e, n, azimuth, name == "TCQL1");
    Check(m.Name == name && m.Axis.Length == vertices && m.Profile.Length == profile &&
        m.Sections.Length == sections && m.Points.Length == points, $"Thống kê {name}");
    Near(m.Profile[^1][0], length);
    Near(m.Axis[0][0], e);
    Near(m.Axis[0][1], n);
    if (name == "TCQL1")
    {
        foreach (double s in new[] { 1417.922, 1418.708 }) Near(m.Profile.Single(p => Math.Abs(p[0] - s) < 1e-8)[1], 2.78);
        foreach (string id in new[] { "C1", "C2" })
        {
            var cut = m.Sections.Single(c => c.Name == id);
            Near(Dist(cut.Points[^1], m.Centers[Array.FindIndex(m.Profile, p => p[0] == cut.Station)]), 15);
        }
    }
    if (name == "TNN")
    {
        Check(m.Warnings.Any(w => w.Contains("D32")), "Tên đỉnh D32");
        Near(m.Profile.Single(p => Math.Abs(p[0] - 276.18) < 1e-8)[1], 87.62);
        Check(!m.Sections.Any(c => Math.Abs(c.Station - 276.18) < 1e-8), "Cọc LT 0+276.18 chỉ có tim");
    }
    Geometry(m);
    Console.WriteLine($"{name}: {vertices} đỉnh, {profile} PVI, {sections} mặt cắt, {points} điểm, " +
        $"{m.Boundary.Length} đỉnh biên, cuối ({m.Axis[^1][0]:F4}; {m.Axis[^1][1]:F4}).");
    string json = Path.Combine(root, name + ".json");
    if (File.Exists(json)) CompareReference(m, json);
}

static void CompareReference(NtdModel m, string json)
{
    using var doc = JsonDocument.Parse(File.ReadAllBytes(json));
    var raw = doc.RootElement;
    var profile = raw.GetProperty("pl").Deserialize<double[][]>()!;
    var points = raw.GetProperty("points").Deserialize<double[][]>()!;
    Check(m.Profile.Length == profile.Length && m.Points.Length == points.Length, "Số lượng mẫu đối chiếu");
    foreach (var (p, q) in profile.Zip(m.Profile)) { Near(p[0], q[0]); Near(p[1], q[1]); }
    foreach (var (p, q) in points.Zip(m.Points)) Near(p[2], q[2]);
    var axis = raw.GetProperty("xy").Deserialize<double[][]>()!;
    Check(axis.Length == m.Axis.Length, "Thiếu đỉnh bình đồ");
    var centers = raw.GetProperty("zz").EnumerateArray().Select(row =>
        new[] { row[5].GetDouble(), row[6].GetDouble() }).ToArray();
    double maxCenter = m.Centers.Zip(centers, Dist).Max();
    double maxDelta = Math.Max(maxCenter, m.Axis.Zip(axis, Dist).Max());
    // JSON cũ lấy hướng từ dây cung ±1 cm. Khi đỉnh làm tròn lệch vài mm, hướng đó
    // không còn là phân giác. Đối chiếu cọc đỉnh bằng hai tiếp tuyến gốc và offset đo.
    var rows = raw.GetProperty("rows").EnumerateArray().ToArray();
    Check(rows.Length == m.Sections.Sum(s => s.Points.Length), "Thiếu điểm mặt cắt");
    int at = 0;
    foreach (var section in m.Sections)
    {
        var center = m.Centers[Array.FindIndex(m.Profile, p => p[0] == section.Station)];
        int i = Array.IndexOf(m.Axis, center);
        foreach (double[] p in section.Points)
        {
            var row = rows[at++];
            Check(row[1].GetString() == section.Name, "Tên mặt cắt sai");
            Near(section.Station, row[2].GetDouble());
            Near(p[2], row[5].GetDouble());
            double offset = row[4].GetDouble();
            Near(Dist(p, center), Math.Abs(offset));
            double[] expected = [row[6].GetDouble(), row[7].GetDouble()];
            if (i > 0 && i < axis.Length - 1)
            {
                var a = axis[i - 1]; var b = axis[i]; var c = axis[i + 1];
                double ux = (b[0] - a[0]) / Dist(a, b) + (c[0] - b[0]) / Dist(b, c);
                double uy = (b[1] - a[1]) / Dist(a, b) + (c[1] - b[1]) / Dist(b, c);
                double scale = offset / double.Hypot(ux, uy);
                expected = [b[0] + scale * uy, b[1] - scale * ux];
            }
            maxDelta = Math.Max(maxDelta, Dist(p, expected));
        }
    }
    Console.WriteLine($"  ΔXY lớn nhất: tim {maxCenter:F5} m, bình đồ theo phân giác {maxDelta:F5} m, " +
        $"so với dây cung cũ {m.Points.Zip(points, Dist).Max():F5} m.");
    Check(maxDelta < 0.05, "Sai lệch lớn hơn 5 cm so với bình đồ theo phân giác");
}

static void Geometry(NtdModel model)
{
    var ring = model.Boundary;
    Check(ring.Length >= 3 && Dist(ring[0], ring[^1]) > 1e-7, "Biên không lặp điểm đầu");
    Check(model.Centers.Length == model.Profile.Length, "Đủ tọa độ tim");
    Near(model.Profile[0][0], 0);
    Near(model.Axis.Zip(model.Axis.Skip(1), Dist).Sum(), model.Profile[^1][0]);
    for (int i = 1; i < model.Profile.Length; i++)
    {
        double ds = model.Profile[i][0] - model.Profile[i - 1][0];
        Check(ds > 0, "Lý trình phải tăng");
        Near(Dist(model.Centers[i], model.Centers[i - 1]), ds);
    }
    Check(model.Points.Length == model.Profile.Length + model.Sections.Sum(s => s.Points.Length - 1), "Không lặp tim");
    foreach (var point in model.Points) Check(Inside(point, ring), "Điểm ngoài biên");
    foreach (var cut in model.Sections)
    {
        int i = Array.FindIndex(model.Profile, p => p[0] == cut.Station);
        var center = model.Centers[i];
        Near(cut.Points.Single(pt => Dist(pt, center) < 1e-8)[2], model.Profile[i][1]);
        var left = cut.Points[0];
        var right = cut.Points[^1];
        Near(cut.Points.Zip(cut.Points.Skip(1), Dist).Sum(), Dist(left, right));
        double ux = 0, uy = 0;
        foreach (int j in new[] { i - 1, i + 1 })
        {
            if (j < 0 || j >= model.Profile.Length) continue;
            double delta = model.Profile[j][0] - model.Profile[i][0];
            ux += (model.Centers[j][0] - center[0]) / delta;
            uy += (model.Centers[j][1] - center[1]) / delta;
        }
        double dx = right[0] - left[0], dy = right[1] - left[1];
        Near((dx * ux + dy * uy) / Dist(left, right), 0);
        Check(dx * uy - dy * ux > 0, "Đảo trái/phải");
    }
}

// Kiểm tra độc lập theo chỉ số vòng thay cho đếm giao điểm tia trong lõi.
static bool Inside(double[] point, double[][] polygon)
{
    int winding = 0;
    var a = polygon[^1];
    foreach (var b in polygon)
    {
        var cross = (a[0] - point[0]) * (b[1] - point[1]) - (a[1] - point[1]) * (b[0] - point[0]);
        if (a[1] <= point[1] && b[1] > point[1] && cross > 0) winding++;
        if (a[1] > point[1] && b[1] <= point[1] && cross < 0) winding--;
        a = b;
    }
    return Math.Abs(winding) == 1;
}

static void Synthetic()
{
    // Hai đoạn gần song song, hộp bao rời. Làm tròn định thức từng cho t = u = 0.
    Check(!NtdBoundary.Intersect([0, 0], [34.09847458652643, 78.5349006842859],
        [52.81995684619127, 121.65383101046432], [79.13859772092307, 182.2703797653805], out _),
        "Không được báo tự cắt khi hai đoạn ở xa nhau");
    Check(NtdBoundary.Intersect([0, 0], [2, 2], [0, 2], [2, 0], out var crossing) &&
        crossing[0] == 1 && crossing[1] == 1, "Phải phát hiện giao thật");
    const string header = "TDN\tVersion 3.5\nTYPEINPUT\t0\n";
    const string targets = "TARGETR\t3\t42\nTARGETL\t-2.5\t38\n";
    const string start = "POLE\tĐầu tuyến\t0\t40\t0\t0\t3.141592653590\n" + targets;
    const string end = "POLE\tCuối tuyến\t200\t50\t0\t0\t3.141592653590\n" + targets;
    const string corner = "POLE\tLT 0+100\t100\t45\t0\t0\t1.570796326794897\n";
    const string duplicate = "POLE\tD9\t100\t45\t0\t0\t3.141592653590\n";
    const string step = "POLE\tA\t12\t9\t0\t0\t3.141592653590\nPOLE\tB\t12\t7\t0\t0\t3.141592653590\n";
    string tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ntd");
    NtdModel Parse(string data, bool split = false, double azimuth = 0)
    {
        File.WriteAllText(tmp, data, Encoding.UTF8);
        return NtdCore.Parse(tmp, "Tuyến thử", 10, 20, azimuth, split);
    }
    try
    {
        File.WriteAllText(tmp, header + start + end, Encoding.UTF8);
        try
        {
            NtdCore.Parse(tmp, "Thử hủy", 0, 0, 90, false, new CancellationToken(true));
            throw new Exception("Vẫn đọc hết dữ liệu khi đã hủy");
        }
        catch (OperationCanceledException) { }
        CadChecks.Run(tmp, header + start + corner + targets + end);
        var m = Parse(header + start + corner + duplicate + targets + end);
        Geometry(m);
        Near(m.Axis[^1][0], -90); Near(m.Axis[^1][1], 120);
        Near(m.Sections[0].Points[0][0], 7.5); Near(m.Sections[0].Points[^1][0], 13);
        Check(m.Sections[1].Name == "D9", "Tên đỉnh trùng LT");
        Near(m.Sections[1].Points[^1][0], 10 + 3 / Math.Sqrt(2));
        Near(m.Sections[1].Points[^1][1], 120 + 3 / Math.Sqrt(2));
        Check(!Inside([-40, 70], m.Boundary), "Nối tắt góc 90°");
        var single = Parse(header + start + corner + end);
        Check(single.Profile.Length == 3 && single.Centers.Length == 3 && single.Points.Length == 7,
            "Chế độ đơn giữ cao độ của đỉnh không có mặt cắt");
        const string extra = "POLE\tLT 0+025\t25\t87.62\t0\t0\t3.141592653590\n";
        var all = Parse(header + start + extra + corner + end);
        Check(all.Profile.Length == 4 && all.Centers.Length == 4 && all.Points.Length == 8,
            $"Phải giữ 4 cao độ tim kể cả cọc lẻ và đỉnh, thực tế {all.Profile.Length} PVI, {all.Points.Length} điểm TIN");
        Near(all.Profile[1][0], 25); Near(all.Profile[1][1], 87.62);
        Near(all.Points.Single(p => Dist(p, [10, 45]) < 1e-7)[2], 87.62);
        Near(all.Profile[2][0], 100); Near(all.Profile[2][1], 45);
        Near(all.Centers[^1][0], -90); Near(all.Centers[^1][1], 120);
        Check(all.Axis.Length == 3 && !Inside([-40, 70], all.Boundary), "Không nối tắt qua góc");
        Check(all.Sections.Select(c => c.Station).SequenceEqual(new double[] { 0, 200 }), "Không tạo mặt cắt giả");
        var ends = Parse(header + start.Replace(targets, "") + extra + targets + end.Replace(targets, ""));
        Check(ends.Profile.Length == 3 && ends.Points.Length == 5 && ends.Sections.Length == 1,
            "Giữ tim đầu và cuối tuyến dù chỉ cọc giữa có dữ liệu ngang");
        Near(ends.Profile[0][1], 40); Near(ends.Profile[^1][1], 50);
        Reject(() => Parse(header + start.Replace(targets, "") + end.Replace(targets, "")), "Không có mặt cắt ngang");
        Reject(() => Parse(header + start + corner + "TARGETR\t3\t42\n" + end), "thiếu điểm");
        var east = Parse(header + start + end, azimuth: 90);
        Near(east.Axis[^1][0], 210); Near(east.Axis[^1][1], 20);
        const string rise = "POLE\tC\t15\t7\t0\t0\t3.141592653590\nPOLE\tD\t15\t9\t0\t0\t3.141592653590\n";
        var steps = Parse(header + start + step + rise + end, true);
        Check(steps.Profile.Length == 6 && steps.Points.Length == 10 && steps.Sections.Length == 2 &&
            steps.Warnings.Any(w => w.Contains("0.002")), "Tách bậc giữ cao độ tim, không sinh mặt cắt");
        Near(steps.Profile[1][0], 12); Near(steps.Profile[2][0], 12.002);
        Near(steps.Profile[3][0], 14.998); Near(steps.Profile[4][0], 15);
        Geometry(steps);
        Reject(() => Parse(header + start + step + end), "0.002");
        Reject(() => Parse(header + start + step + end, true), "đối ứng");
        Reject(() => Parse(header + start + end, azimuth: double.NaN), "hữu hạn");
        Reject(() => Parse(header + start + corner + corner.Replace("1.570796326794897", "2") + end), "góc quay");
        Reject(() => Parse(header + start + corner + step + end), "giảm");
        Reject(() => Parse(header + start + targets + end), "độ lệch");
        Reject(() => Parse(header + start.Replace("-2.5", "2.5") + end), "phải âm");
        Reject(() => Parse(header + start.Replace("-2.5", "NaN") + end), "hữu hạn");
        Reject(() => Parse(header + start.Replace("-2.5", "1e400") + end), "hữu hạn");
        Reject(() => Parse(header + start.Replace("-2.5", "-2,5") + end), "hữu hạn");
        Reject(() => Parse(header + start.Replace("TARGETR\t3\t42\n", "") + end), "thiếu điểm");
        Reject(() => Parse(header.Replace("3.5", "4.0") + start + end), "3.5");
        Reject(() => Parse(header.Replace("0", "1") + start + end), "TYPEINPUT");
        Reject(() => Parse(header + targets + end), "thứ tự");
        Reject(() => Parse(header + start + start.Replace("\t0\t40", "\t50\t40") + end), "Trùng tên");
        File.WriteAllBytes(tmp, [0xc3, 0x28]);
        Reject(() => NtdCore.Parse(tmp, "Tuyến", 0, 0, 0, false), "UTF-8");
    }
    finally { File.Delete(tmp); }
}

static double Dist(double[] a, double[] b) => double.Hypot(a[0] - b[0], a[1] - b[1]);
static void Near(double a, double b) => Check(Math.Abs(a - b) < 1e-7, $"{a} khác {b}");
static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
static void Reject(Action action, string text)
{
    try { action(); }
    catch (InvalidDataException ex) when (ex.Message.Contains(text)) { return; }
    throw new Exception("Cần báo lỗi: " + text);
}
