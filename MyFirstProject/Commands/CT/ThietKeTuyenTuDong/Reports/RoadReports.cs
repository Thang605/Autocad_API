using ClosedXML.Excel;
using System.Text;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

// Một nguồn chung cho cả bảng. Nhập đúng mã và đơn vị công tác, đơn giá trực tiếp bằng đồng/đơn vị.
internal sealed record RoadPrice(string Code, string Unit, decimal Rate);
internal sealed record PriceSpec
{
    public string Locality { get; init; } = "";
    public string Period { get; init; } = "";
    public string Source { get; init; } = "";
    public RoadPrice[] Prices { get; init; } = [];

    public static PriceSpec Example() => new()
    {
        Locality = "Tỉnh minh họa", Period = "12/2026", Source = "Bảng giá giả định – thay trước khi dùng",
        Prices = [new("DAO", "m³", 10000), new("DAP", "m³", 20000), new("AO", "m³", 30000)]
    };
}

internal static class RoadReports
{
    // Đầu vào bước 6: mẫu đã giải quyết đường dẫn, mặt cắt (m, m²) và tổng đã trừ các đoạn không thuộc tuyến.
    public static void Quantities(RouteSpec r, SectionArea[] areas, ItemTotal[] items, string folder)
    {
        try
        {
            CheckItems(items);
            if (!Path.IsPathFullyQualified(r.Template) || !File.Exists(r.Template) ||
                !Path.GetExtension(r.Template).Equals(".xlsm", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Cần đường dẫn tuyệt đối tới mẫu THKL_Hai_ranh.xlsm: " + r.Template);
            var path = Target(folder, "THKL.xlsm");
            using var copy = QuantityWorkbook.Create(r, areas, items);
            WriteNew(path, copy);
            QuantityWorkbook.Verify(path, r.Template, items);
        }
        catch (Exception e) { throw new InvalidOperationException($"Không lập được bảng khối lượng {r.Code}: {e.Message}", e); }
    }

    // folders: sáu mốc đã kiểm tra của đúng tuyến, theo thứ tự chạy; chỉ tham chiếu, không sao chép hay sửa.
    public static void Deliver(string project, RouteSpec r, ItemTotal[] items, string[] folders, string folder)
    {
        try
        {
            CheckItems(items);
            if (string.IsNullOrWhiteSpace(project) || string.IsNullOrWhiteSpace(r.Code))
                throw new InvalidOperationException("Thiếu tên công trình hoặc mã tuyến.");
            var rates = MatchPrices(r.Pricing, items);
            var estimate = Target(folder, "DuToanTrucTiep.xlsx");
            var notes = Target(folder, "ThuyetMinh.txt");
            var index = Target(folder, "DanhMuc.txt");
            string title = $"{project} – Tuyến {r.Code}";
            string list = Catalogue(title, folders);
            using var data = Estimate(title, r.Pricing, items, rates);
            WriteNew(estimate, data);
            decimal total = VerifyEstimate(estimate, items, rates);
            string narrative = Narrative(title, r, items, total, folders);
            WriteText(notes, narrative);
            WriteText(index, list);
        }
        catch (Exception e) { throw new InvalidOperationException($"Không lập được hồ sơ {r.Code}: {e.Message}", e); }
    }

    private static void CheckItems(ItemTotal[] items)
    {
        if (items is not { Length: > 0 }) throw new InvalidOperationException("Thiếu bảng khối lượng.");
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in items)
        {
            if (t == null || string.IsNullOrWhiteSpace(t.Code) || string.IsNullOrWhiteSpace(t.Name) ||
                string.IsNullOrWhiteSpace(t.Unit) || !double.IsFinite(t.Amount) || t.Amount < 0)
                throw new InvalidOperationException("Thiếu mã, tên, đơn vị hoặc khối lượng không hợp lệ: " + t?.Code);
            if (!codes.Add(t.Code)) throw new InvalidOperationException("Trùng mã khối lượng: " + t.Code);
        }
    }

    private static decimal[] MatchPrices(PriceSpec p, ItemTotal[] items)
    {
        if (string.IsNullOrWhiteSpace(p.Locality) || string.IsNullOrWhiteSpace(p.Period) || string.IsNullOrWhiteSpace(p.Source))
            throw new InvalidOperationException("Đơn giá phải có địa phương, thời điểm và nguồn.");
        var prices = new Dictionary<string, RoadPrice>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in p.Prices)
        {
            if (v == null || string.IsNullOrWhiteSpace(v.Code) || string.IsNullOrWhiteSpace(v.Unit) || v.Rate <= 0)
                throw new InvalidOperationException("Cần mã, đơn vị và đơn giá dương cho công tác: " + v?.Code);
            if (!prices.TryAdd(v.Code, v)) throw new InvalidOperationException("Trùng mã đơn giá: " + v.Code);
        }
        return items.Select(t =>
        {
            if (!prices.TryGetValue(t.Code, out var v)) throw new InvalidOperationException($"Thiếu đơn giá {t.Code} ({t.Unit}).");
            if (v.Unit != t.Unit) throw new InvalidOperationException($"Sai đơn vị {t.Code}: cần {t.Unit}, đã nhập {v.Unit}.");
            return v.Rate;
        }).ToArray();
    }

    private static MemoryStream Estimate(string title, PriceSpec p, ItemTotal[] items, decimal[] rates)
    {
        using var book = new XLWorkbook();
        var s = book.Worksheets.Add("Dự toán trực tiếp");
        s.Range("A1:I1").Merge().FirstCell().Value = "DỰ THẢO CHI PHÍ TRỰC TIẾP – " + title;
        s.Range("A2:I2").Merge().FirstCell().Value = "Không gồm kết cấu cầu/cống, chi phí gián tiếp, dự phòng và thuế.";
        string[] headers = ["Mã", "Công tác", "Đơn vị", "Khối lượng", "Đơn giá (đ)", "Thành tiền (đ)", "Địa phương", "Thời điểm", "Nguồn giá"];
        int[] widths = [14, 35, 9, 16, 18, 22, 20, 15, 35];
        for (int col = 1; col <= headers.Length; col++)
        {
            s.Column(col).Width = widths[col - 1];
            s.Cell(3, col).Value = headers[col - 1];
        }
        int end = items.Length + 4;
        for (int i = 0; i < items.Length; i++)
        {
            int n = i + 4;
            var t = items[i];
            s.Cell(n, 1).Value = t.Code;
            s.Cell(n, 2).Value = t.Name;
            s.Cell(n, 3).Value = t.Unit;
            s.Cell(n, 4).Value = t.Amount;
            s.Cell(n, 5).Value = (double)rates[i];
            s.Cell(n, 6).FormulaA1 = $"D{n}*E{n}";
            s.Cell(n, 7).Value = p.Locality;
            s.Cell(n, 8).Value = p.Period;
            s.Cell(n, 9).Value = p.Source;
        }
        s.Cell(end, 2).Value = "Tổng chi phí trực tiếp";
        s.Cell(end, 6).FormulaA1 = $"SUM(F4:F{end - 1})";
        s.Range(4, 5, end - 1, 5).Style.Font.FontColor = XLColor.Red;
        s.Range(4, 4, end, 6).Style.NumberFormat.Format = "#,##0.00####";
        var table = s.Range(3, 1, end, 9);
        table.Style.Border.InsideBorder = table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        table.Style.Alignment.WrapText = true;
        s.Row(1).Style.Font.Bold = s.Row(3).Style.Font.Bold = s.Row(end).Style.Font.Bold = true;
        s.Row(3).Style.Fill.BackgroundColor = XLColor.LightBlue;
        s.SheetView.FreezeRows(3);
        s.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        s.PageSetup.FitToPages(1, 0);
        s.PageSetup.SetRowsToRepeatAtTop(1, 3);
        var data = new MemoryStream();
        book.SaveAs(data, false, true);
        return data;
    }

    private static decimal VerifyEstimate(string path, ItemTotal[] items, decimal[] rates)
    {
        using var book = new XLWorkbook(path);
        book.RecalculateAllFormulas();
        var s = book.Worksheet("Dự toán trực tiếp");
        decimal total = 0;
        for (int i = 0; i <= items.Length; i++)
        {
            bool last = i == items.Length;
            int n = i + 4;
            decimal expected = last ? total : (decimal)items[i].Amount * rates[i];
            var value = s.Cell(n, 6);
            if ((!last && (s.Cell(n, 1).GetString() != items[i].Code || s.Cell(n, 3).GetString() != items[i].Unit)) ||
                value.FormulaA1 != (last ? $"SUM(F4:F{n - 1})" : $"D{n}*E{n}") ||
                Math.Abs((decimal)value.GetDouble() - expected) > 0.000001m + expected * 0.000000000001m)
                throw new InvalidOperationException($"Sai công tác hoặc thành tiền tại dòng {n}.");
            if (!last) total += expected;
        }
        return total;
    }

    private static string Catalogue(string title, string[] folders)
    {
        if (folders.Length != 6 || folders.Any(f => !Directory.Exists(f)) ||
            folders.Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f))).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 6)
            throw new InvalidOperationException("Cần đủ sáu thư mục kết quả khác nhau từ bước 1 đến bước 6.");
        var text = new StringBuilder($"DANH MỤC DỰ THẢO – {title}\nPhiên bản mô-đun: {typeof(RoadReports).Module.ModuleVersionId}\n");
        for (int i = 0; i < folders.Length; i++)
        {
            var dir = Path.GetFullPath(folders[i]);
            var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
            if (!files.Any(f => Path.GetFileName(f) != "checkpoint.json"))
                throw new InvalidOperationException($"Bước {i + 1} không có sản phẩm: {dir}");
            text.AppendLine($"\n{i + 1}. {RouteRunner.Labels[i]}: {dir}");
            foreach (string file in files.Order(StringComparer.Ordinal)) text.AppendLine("  - " + Path.GetRelativePath(dir, file));
        }
        return text.AppendLine("\n7. Hồ sơ: DuToanTrucTiep.xlsx, ThuyetMinh.txt, DanhMuc.txt")
            .AppendLine("Cảnh báo: Chưa phát hành. Kiểm tra phiên bản nguồn, ranh chung, công thức và bản in Excel trước khi ký.").ToString();
    }

    private static string Narrative(string title, RouteSpec r, ItemTotal[] items, decimal total, string[] folders)
    {
        var p = r.Pricing;
        var text = new StringBuilder().AppendLine($"THUYẾT MINH DỰ THẢO – {title}")
            .AppendLine($"Bản vẽ nguồn: {r.Drawing}. Tim: {r.Axis.Alignment}. Mặt tự nhiên: {r.Axis.Surface}.")
            .AppendLine($"Tiêu chuẩn khai báo: {r.Axis.Standard}. Tốc độ: {r.Axis.Speed} km/h.")
            .AppendLine($"Đường đỏ: {r.Vertical.Profile}. Mô hình hành lang: {r.Model.Corridor}.");
        string axisPath = Path.Combine(folders[0], "Axis.json");
        if (File.Exists(axisPath))
        {
            var axis = RoadJson.Read<AxisData>(axisPath);
            var start = axis.Ground.Min(g => g.Station);
            var end = axis.Ground.Max(g => g.Station);
            text.AppendLine($"Phạm vi tim: {start} – {end} m, dài {end - start} m. Số cong nằm: {axis.Curves.Length}.");
        }
        string pviPath = Path.Combine(folders[2], "PVI.json");
        if (File.Exists(pviPath))
        {
            var points = RoadJson.Read<GradePoint[]>(pviPath);
            text.AppendLine($"Đường đỏ có {points.Length} điểm PVI, trong đó {points.Count(pvi => pvi.Length > 0)} đỉnh có cong đứng.");
        }
        text.AppendLine("Khối lượng theo diện tích trung bình hai mặt cắt liên tiếp nhân khoảng cách lý trình, không cộng thêm QTO.");
        foreach (var segment in r.Exclusions) text.AppendLine($"Loại trừ: {segment.Start} – {segment.End} m.");
        foreach (var joint in r.Shared) text.AppendLine($"Đoạn chung {joint.Id}: {joint.Start} – {joint.End} m do tuyến {joint.Owner} tính.");
        foreach (var item in items) text.AppendLine($"- {item.Code} – {item.Name}: {item.Amount:G15} {item.Unit}.");
        return text.AppendLine($"Nguồn giá: {p.Source}; địa phương: {p.Locality}; thời điểm: {p.Period}.")
            .AppendLine($"Chi phí trực tiếp phần đường (khối lượng × đơn giá): {total:#,##0.00####} đồng.")
            .AppendLine("Không gồm chi phí gián tiếp, thuế, dự phòng. Kết cấu cầu/cống ngoài phạm vi, không coi là bằng 0.")
            .AppendLine("Tính thủy văn và khẩu độ chỉ sơ bộ, không thay kiểm tra nước dềnh, xói, nền móng hoặc chịu lực.")
            .AppendLine("Chỉ xét tuyến này. Đối chiếu sáu mốc trong DanhMuc.txt, bản vẽ và bản in Excel trước khi duyệt.").ToString();
    }

    private static string Target(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        if (Path.Exists(path)) throw new InvalidOperationException("Không ghi đè: " + path);
        return path;
    }

    private static void WriteNew(string path, MemoryStream data)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        data.WriteTo(file);
        file.Flush(true);
    }

    private static void WriteText(string path, string text)
    {
        using var buffer = new MemoryStream(Encoding.UTF8.GetBytes(text));
        WriteNew(path, buffer);
        if (File.ReadAllText(path) != text) throw new InvalidOperationException("Sai nội dung sau khi lưu: " + path);
    }
}
