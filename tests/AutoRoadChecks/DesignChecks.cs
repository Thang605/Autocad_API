namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class DesignChecks
{
    static readonly AxisData Line = new([new(100, 0, 0, 5), new(150, 1, 50, 5), new(300, 0, 200, 5)], []);

    internal static void Run()
    {
        CheckBanking();
        var root = Directory.CreateTempSubdirectory("KiemThuyVan-");
        try { CheckWater(root.FullName); }
        finally { root.Delete(true); }
    }

    static void CheckWater(string root)
    {
        var rain = new RationalFlow(.5, 72, 1, 25, 25, true);
        var pipe = new WaterOption("C1", new(6, 6, .02, .0025, 1, 3, 8, .7, 2), null);
        var span = new WaterOption("B1", null, new("MC thử", 12, 5, 2, 8.5, 1, 1.5));
        var cross = new WaterCrossing("X", 25, 5.01, 120, 130, "Số liệu thử", 4, null, rain, "C1", [pipe, span]);
        var spec = new WaterSpec { SurveyConfirmed = true, XYTolerance = .02, Crossings = [cross] };
        Control[] Calc(string name, WaterCrossing x) => Hydrology.Calculate(spec with { Crossings = [x] }, Line, Path.Combine(root, name));
        string Report(string name) => File.ReadAllText(Path.Combine(root, name, "SoSanhThuyVan.csv"));

        var c = Calc("cong", cross).Single();
        Near(c.Station, 125); Near(c.MinZ, 8.7); Near(c.MaxZ!.Value, 10);
        // Q = 10; Manning V = 2,5 và Qtk thông qua được (Qmax = 15); cầu cần 5 m².
        var table = Report("cong");
        string[] pipeRow = table.Split('\n').Single(row => row.Contains(";C1;")).Split(';');
        double Value(int i) => double.Parse(pipeRow[i], System.Globalization.CultureInfo.InvariantCulture);
        Near(Value(7), 10); Near(Value(8), 15); Near(Value(9), 2.5);
        Check(table.Contains(";B1;") && table.Contains(";5;5;"), "Sai diện tích cầu");
        Blocks(() => Calc("cong", cross), "ghi");
        Check(table == Report("cong"), "Đã ghi đè bảng");
        var bridge = Calc("cau", cross with { Selected = "B1", Q = 10, Rational = null }).Single();
        Near(bridge.MinZ, 11); Check(bridge.MaxZ is null, "Không tự đặt trần cao độ cầu");
        Blocks(() => Calc("thieu", cross with { Selected = "" }), "chỉ định");
        Check(Report("thieu").Contains(";C1;") && Report("thieu").Contains(";B1;"), "Mất bảng khi chưa chỉ định");
        Blocks(() => Calc("trung", cross with { Options = [pipe, pipe, span] }), "trùng");
        Check(Report("trung").Contains(";B1;"), "Mã trùng làm mất phương án sau");
        Blocks(() => Calc("haiQ", cross with { Q = 9 }), "một trong hai");
        Blocks(() => Calc("chuvi", cross with { Options = [pipe with { Culvert = pipe.Culvert! with { WetPerimeter = 12 } }] }), "lưu lượng");
        Blocks(() => Calc("nho", cross with { Q = 16, Rational = null }), "lưu lượng");
        Check(Report("nho").Contains(";B1;"), "Mất phương án còn lại");
        Blocks(() => Calc("toc", cross with { Options = [pipe with { Culvert = pipe.Culvert! with { MaxVelocity = 2 } }] }), "vận tốc");
        Blocks(() => Calc("phu", cross with { Options = [pipe with { Culvert = pipe.Culvert! with { MaxCover = .3 } }] }), "phủ");
        Blocks(() => Calc("hep", cross with { Selected = "B1", Q = 11, Rational = null }), "diện tích");
        Blocks(() => Calc("mua", cross with { Rational = rain with { DurationMinutes = 30 } }), "thời đoạn");
        Blocks(() => Calc("mien", cross with { Rational = rain with { Applicable = false } }), "miền");
        Blocks(() => Calc("nguon", cross with { Source = "" }), "nguồn");
        Blocks(() => Calc("sai", cross with { Y = 6 }), "tọa độ");
        Blocks(() => Calc("le", cross with { End = 123 }), "phạm vi");
        Blocks(() => Hydrology.Calculate(new(), Line, root), "khảo sát");
        var none = new WaterSpec { SurveyConfirmed = true, NoCrossings = true };
        Check(Hydrology.Calculate(none, Line, Path.Combine(root, "trong")).Length == 0, "Tự thêm giao cắt");
    }

    static void CheckBanking()
    {
        var normal = new BankSection(3, 4, -2, -2);
        var right = new BankRow("THỬ", 55, 100, true, 200, false, true, 10, 5, new(4, 6, 4, -4));
        var left = right with { Right = false, Full = new(5, 4, -5, 5) };
        var spec = new BankSpec { Version = "v1", Pivot = "Tim", Normal = normal, Rows = [left, right] };
        var curve = new Bend(150, 200, 100, true, 10, 15);
        BankPoint[] Calc(BankSpec s, params Bend[] bends) => Banking.Calculate(s, Line with { Curves = bends }, "THỬ", 55);
        var other = new Bend(230, 270, 150, false, 10, 10);
        var data = Calc(spec, other, curve);
        Check(data.Select(p => p.Station).SequenceEqual(new double[] { 100, 140, 150, 160, 185, 200, 205, 220, 230, 240, 260, 270, 275, 300 }), "Thiếu mốc vuốt hoặc sai thứ tự");
        Check(data[0] == new BankPoint(100, 3, 4, -2, -2) && data[^1] == (data[0] with { Station = 300 }), "Sai hai đầu tuyến");
        Check(data[2] == new BankPoint(150, 3.5, 5, 1, -3), "Nội suy vào sai phía");
        Check(data[5] == new BankPoint(200, 3.25, 4.5, -.5, -2.5), "Nội suy ra sai phía");
        Check(data[9] == new BankPoint(240, 5, 4, -5, 5), "Tra sai hướng cong");
        Blocks(() => Calc(spec, curve with { Radius = 200 }), "0 dòng");
        Blocks(() => Calc(spec with { Rows = [left] }, curve), "0 dòng");
        Blocks(() => Calc(spec with { Rows = [right with { Speed = 56 }] }, curve), "0 dòng");
        Blocks(() => Calc(spec with { Rows = [right with { Standard = "Khác" }] }, curve), "0 dòng");
        Blocks(() => Calc(spec with { Rows = [right, right] }, curve), "2 dòng");
        Blocks(() => Calc(spec with { Rows = [right with { Full = left.Full }] }, curve), "hướng");
        Blocks(() => Calc(spec with { Rows = [right with { Full = right.Full with { RightWidth = 0 } }] }, curve), "rộng");
        var touching = Calc(spec, curve, other with { Start = 215 });
        Check(touching.Count(p => p.Station == 205) == 1, "Trùng mốc vuốt tiếp giáp");
        Blocks(() => Calc(spec, curve, other with { Start = 210 }), "chồng");
        Blocks(() => Calc(spec, curve with { Start = 105 }), "phạm vi");
        Blocks(() => Calc(spec, curve with { OutLength = 45 }), "chuyển tiếp");
        Check(Calc(spec).All(p => p.LeftWidth == 3 && p.RightPercent == -2), "Sai mặt cắt đoạn thẳng");
    }

    static void Near(double actual, double expected) => Check(Math.Abs(actual - expected) < 1e-8, $"{actual} khác {expected}");
    static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
    static void Blocks(Action act, string reason)
    {
        try { act(); }
        catch (InvalidOperationException e) when (e.Message.Contains(reason, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new Exception($"Không chặn lỗi: {reason}");
    }
}
