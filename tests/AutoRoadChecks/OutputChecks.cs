using ClosedXML.Excel;
using System.IO.Compression;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class OutputChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("HoSoTuyen-");
        try
        {
            var steps = Enumerable.Range(1, 6).Select(i => root.CreateSubdirectory($"Buoc{i}").FullName).ToArray();
            foreach (var dir in steps[..5]) File.WriteAllText(Path.Combine(dir, "Bang.txt"), "Bảng kiểm");
            var route = new RouteSpec
            {
                Code = "T1", Template = Template(), Shared = [new("N1", "T2", 10, 20)],
                Pricing = new()
                {
                    Locality = "Tỉnh thử", Period = "12/2026", Source = "Thông báo thử",
                    Prices = [new("M1", "m³", 120.5m)]
                }
            };
            SectionArea[] areas = [new(20, "M1", 5), new(0, "M1", 2), new(10, "M1", 4)];
            ItemTotal[] items = [new("M1", "Móng thử", "m³", 30)];
            CheckQuantities(route, areas, items, steps[5]);
            CheckDelivery(route, items, steps, root.CreateSubdirectory("HoSo").FullName);
        }
        finally { root.Delete(true); }
    }

    private static void CheckQuantities(RouteSpec r, SectionArea[] areas, ItemTotal[] items, string dir)
    {
        var original = File.ReadAllBytes(r.Template);
        Reject(() => RoadReports.Quantities(r with { Shared = [] }, areas, items, dir));
        Reject(() => RoadReports.Quantities(r, areas[..2], items, dir));
        Assert(!Directory.EnumerateFiles(dir).Any(), "Xuất bảng khi sai ranh hoặc lệch tổng");
        RoadReports.Quantities(r, areas, items, dir);
        var result = Directory.GetFiles(dir, "*.xlsm").Single();
        Assert(original.SequenceEqual(File.ReadAllBytes(r.Template)), "Đã sửa mẫu");
        Assert(Macro(r.Template).SequenceEqual(Macro(result)), "Thay đổi VBA");
        Reject(() => RoadReports.Quantities(r, areas, items, dir));
        using var book = new XLWorkbook(result);
        var s = book.Worksheet("THKL");
        var formulas = s.CellsUsed().Where(c => c.HasFormula).Select(c => c.FormulaA1).ToArray();
        foreach (var a in new[] { "A1", "A2", "A4", "A5" })
            Assert(formulas.Contains("Data!" + a), "Mất liên kết Data!" + a);
        Assert(!formulas.Any(f => f.Contains("SQRT") || f.Contains("#REF!")), "Còn công thức mẫu hoặc lỗi tham chiếu");
        Assert(!book.Worksheets.SelectMany(w => w.CellsUsed()).Any(c => !c.HasFormula &&
            (c.GetString().Contains("rãnh", StringComparison.OrdinalIgnoreCase) || c.GetString().Contains("Vĩnh Hải"))), "Còn ví dụ");
        var total = s.Column(10).CellsUsed().Single(c => c.HasFormula && c.FormulaA1.StartsWith("SUM(", StringComparison.Ordinal));
        Assert(total.GetDouble() == 30, "Sai diện tích trung bình hoặc cộng trùng đoạn chung");
        Assert(s.Cell("E8").Style.Font.FontColor.Color.ToArgb() == System.Drawing.Color.Red.ToArgb(), "Đầu vào không đỏ");
        s.Cell("E8").Value = 0;
        Assert(total.GetDouble() == 20, "Đổi diện tích không cập nhật tổng");
        s.Cell("E9").Value = 0;
        Assert(total.GetDouble() == 0, "Vẫn tính đoạn của tuyến khác");
        Assert(s.Cell("E9").Style.Font.FontColor.Color.ToArgb() == System.Drawing.Color.Red.ToArgb(), "Mất màu ô nhập khi thay giá trị");
        var sub = Directory.CreateDirectory(Path.Combine(dir, "NhieuMa")).FullName;
        RoadReports.Quantities(r with { Code = "T2" }, [.. areas, new(0, "M2", 1), new(10, "M2", 1), new(20, "M2", 2)],
            [items[0] with { Amount = 75 }, new("M2", "Móng khác", "m³", 25)], sub);
        using var owner = new XLWorkbook(Directory.GetFiles(sub, "*.xlsm").Single());
        var tab = owner.Worksheet("THKL");
        var sums = tab.Column(10).CellsUsed().Where(c => c.HasFormula && c.FormulaA1.StartsWith("SUM(", StringComparison.Ordinal)).ToArray();
        Assert(sums.Length == 2 && sums[0].GetDouble() == 75 && sums[1].GetDouble() == 25, "Sai khối lượng tuyến chủ hoặc gộp sai công tác");
        tab.Cell("E11").Value = 0;
        Assert(sums[0].GetDouble() == 75 && sums[1].GetDouble() == 20, "Công thức hai mã ảnh hưởng lẫn nhau");
    }

    private static void CheckDelivery(RouteSpec r, ItemTotal[] items, string[] steps, string dir)
    {
        void Publish(PriceSpec p) => RoadReports.Deliver("Dự án thử", r with { Pricing = p }, items, steps, dir);
        Reject(() => Publish(r.Pricing with { Prices = [] }));
        Reject(() => Publish(r.Pricing with { Source = "" }));
        Reject(() => Publish(r.Pricing with { Locality = "" }));
        Reject(() => Publish(r.Pricing with { Period = "" }));
        Reject(() => Publish(r.Pricing with { Prices = [new("M1", "m³", -1)] }));
        Reject(() => Publish(r.Pricing with { Prices = [new("M1", "m²", 50)] }));
        Reject(() => Publish(r.Pricing with { Prices = [.. r.Pricing.Prices, .. r.Pricing.Prices] }));
        Reject(() => RoadReports.Deliver("Dự án thử", r, items, steps[..5], dir));
        Assert(!Directory.EnumerateFiles(dir).Any(), "Xuất dự toán khi thiếu căn cứ");
        Publish(r.Pricing);
        var path = Directory.GetFiles(dir, "*.xlsx").Single();
        var saved = File.ReadAllBytes(path);
        Reject(() => Publish(r.Pricing));
        Assert(saved.SequenceEqual(File.ReadAllBytes(path)), "Ghi đè dự toán");
        using var book = new XLWorkbook(path);
        var sheet = book.Worksheets.Single();
        Assert(sheet.Cell("F4").HasFormula && sheet.Cell("F4").GetDouble() == 3615 &&
            sheet.Cell("F5").GetDouble() == 3615, "Sai thành tiền");
        Assert(sheet.Cell("G4").GetString() == "Tỉnh thử" && sheet.Cell("H4").GetString() == "12/2026" &&
            sheet.Cell("I4").GetString() == "Thông báo thử", "Thiếu căn cứ giá");
        var list = File.ReadAllText(Path.Combine(dir, "DanhMuc.txt"));
        Assert(steps.All(step => list.Contains(Path.GetFileName(step))), "Thiếu mốc tham chiếu");
        Assert(File.ReadAllText(Path.Combine(dir, "ThuyetMinh.txt")).Contains("cầu/cống"), "Thiếu giới hạn dự toán");
    }

    private static string Template()
    {
        foreach (string root in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        for (var dir = new DirectoryInfo(root); dir != null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "output", "Khoi luong", "THKL_Hai_ranh.xlsm");
            if (File.Exists(path)) return path;
        }
        throw new Exception("Cần mẫu thật output/Khoi luong/THKL_Hai_ranh.xlsm để kiểm tra VBA.");
    }

    private static byte[] Macro(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        using var src = zip.GetEntry("xl/vbaProject.bin")!.Open();
        using var dst = new MemoryStream();
        src.CopyTo(dst);
        return dst.ToArray();
    }

    private static void Assert(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    private static void Reject(Action operation)
    {
        try { operation(); }
        catch (InvalidOperationException ex) when (!string.IsNullOrWhiteSpace(ex.Message)) { return; }
        throw new Exception("Phải từ chối đầu vào sai hoặc đích đã tồn tại.");
    }
}
