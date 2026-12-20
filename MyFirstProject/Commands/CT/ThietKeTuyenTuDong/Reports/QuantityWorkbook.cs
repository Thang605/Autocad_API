using ClosedXML.Excel;
using System.IO.Compression;
using System.Xml.Linq;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

// Chỉ thay các phần XML liên quan trên bản sao. Giữ VBA, kiểu ô, thiết lập máy in và công thức tên bảng.
internal static class QuantityWorkbook
{
    private static readonly XNamespace X = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Book = "xl/workbook.xml", Links = "xl/_rels/workbook.xml.rels", Vba = "xl/vbaProject.bin";

    internal static MemoryStream Create(RouteSpec r, SectionArea[] areas, ItemTotal[] items)
    {
        var groups = Validate(r, areas, items, out var skip);
        var copy = new MemoryStream();
        using (var source = File.OpenRead(r.Template)) source.CopyTo(copy);
        using var zip = new ZipArchive(copy, ZipArchiveMode.Update, true);
        var book = Read(zip, Book);
        var links = Read(zip, Links);
        string Sheet(string name)
        {
            var sheet = book.Descendants(X + "sheet").SingleOrDefault(e => (string?)e.Attribute("name") == name)
                ?? throw new InvalidOperationException("Mẫu thiếu trang " + name);
            var id = (string?)sheet.Attribute(Rel + "id");
            var link = links.Elements().Single(e => (string?)e.Attribute("Id") == id);
            return "xl/" + link.Attribute("Target")!.Value;
        }
        if (book.Descendants(X + "sheet").Count() != 2 || zip.GetEntry(Vba) is not { Length: > 0 } ||
            !links.Elements().Any(e => (string?)e.Attribute("Target") == "vbaProject.bin" &&
                (string?)e.Attribute("Type") == "http://schemas.microsoft.com/office/2006/relationships/vbaProject"))
            throw new InvalidOperationException("Cần đúng mẫu THKL_Hai_ranh.xlsm có VBA và hai trang Data, THKL.");
        var dataPath = Sheet("Data");
        var tablePath = Sheet("THKL");
        var data = Read(zip, dataPath);
        var table = Read(zip, tablePath);
        CheckTemplate(table, Read(zip, "xl/styles.xml"));
        string[] labels = [$"Tuyến: {r.Code}", $"Tim: {r.Axis.Alignment} – Mặt tự nhiên: {r.Axis.Surface}", "Tính: …", "Soát: …"];
        int[] positions = [1, 2, 4, 5];
        data.Element(X + "sheetData")!.ReplaceNodes(positions.Select((n, i) =>
            Row(n, 18, Cell('A', n, i < 2 ? 63 : 64, labels[i]))));
        int end = Fill(table, groups, items, skip, labels);
        book.Descendants(X + "definedName").Single(e => (string?)e.Attribute("name") == "_xlnm.Print_Area").Value = $"THKL!$A$1:$K${end}";
        book.Element(X + "calcPr")!.SetAttributeValue("fullCalcOnLoad", 1);
        book.Element(X + "calcPr")!.SetAttributeValue("calcMode", "auto");
        book.Descendants().Where(e => e.Name.LocalName == "AlternateContent" && e.Descendants().Any(a => a.Name.LocalName == "absPath")).Remove();
        Write(zip, dataPath, data);
        Write(zip, tablePath, table);
        Write(zip, Book, book);
        RemoveExamples(zip, links);
        return copy;
    }

    private static SectionArea[][] Validate(RouteSpec r, SectionArea[] areas, ItemTotal[] items, out bool[] skip)
    {
        if (areas.Length == 0 || areas.Any(a => a == null || !double.IsFinite(a.Station) || !double.IsFinite(a.Area) || a.Area < 0))
            throw new InvalidOperationException("Thiếu diện tích hoặc lý trình, diện tích không hợp lệ.");
        var byCode = areas.ToLookup(a => a.Code, StringComparer.OrdinalIgnoreCase);
        var groups = items.Select(t => byCode[t.Code].OrderBy(a => a.Station).ToArray()).ToArray();
        var stations = groups[0].Select(a => a.Station).ToArray();
        if (byCode.Count != items.Length || stations.Length < 2 || stations.Distinct().Count() != stations.Length)
            throw new InvalidOperationException("Sai mã, trùng hoặc thiếu mặt cắt đầu cuối.");
        if (2L * areas.Length + 11 > 1048576) throw new InvalidOperationException("Vượt số dòng của trang THKL.");
        skip = new bool[stations.Length - 1];
        foreach (var span in r.Exclusions.Concat(r.Shared))
        {
            int start = Array.BinarySearch(stations, span.Start), end = Array.BinarySearch(stations, span.End);
            if (start < 0 || end <= start) throw new InvalidOperationException($"Sai hoặc thiếu ranh {span.Start} – {span.End} m.");
            if (span is Joint j)
            {
                if (string.IsNullOrWhiteSpace(j.Owner)) throw new InvalidOperationException("Thiếu chủ đoạn chung " + j.Id);
                if (j.Owner == r.Code) continue;
            }
            Array.Fill(skip, true, start, end - start);
        }
        for (int i = 0; i < items.Length; i++)
        {
            var t = items[i];
            var g = groups[i];
            if (t.Unit is not ("m³" or "m3") || !stations.SequenceEqual(g.Select(a => a.Station)))
                throw new InvalidOperationException($"{t.Code}: cần đơn vị m³ và cùng bộ lý trình cho mọi công tác.");
            double sum = 0;
            for (int j = 0; j < skip.Length; j++)
                if (!skip[j]) sum += (g[j].Area + g[j + 1].Area) / 2 * (stations[j + 1] - stations[j]);
            CheckTotal(t, sum);
        }
        return groups;
    }

    private static void CheckTemplate(XElement table, XElement styles)
    {
        var cells = table.Descendants(X + "c").ToDictionary(c => c.Attribute("r")!.Value);
        string? Formula(string cell) => cells.GetValueOrDefault(cell)?.Element(X + "f")?.Value;
        var red = styles.Element(X + "cellXfs")!.Elements().ElementAt(62);
        var font = styles.Element(X + "fonts")!.Elements().ElementAt((int)red.Attribute("fontId")!);
        if (Formula("A1") != "Data!A1" || Formula("A2") != "Data!A2" || Formula("B22") != "Data!A4" ||
            Formula("B23") != "Data!A5" || Formula("K4") == null || Formula("J13") != "H13*I13" ||
            (string?)font.Element(X + "color")?.Attribute("rgb") != "FFFF0000")
            throw new InvalidOperationException("Sai cấu trúc, định dạng hoặc liên kết của mẫu THKL_Hai_ranh.xlsm.");
    }

    private static int Fill(XElement table, SectionArea[][] groups, ItemTotal[] items, bool[] skip, string[] labels)
    {
        var body = table.Element(X + "sheetData")!;
        var nameFormula = new XElement(body.Descendants(X + "c").Single(c => (string?)c.Attribute("r") == "K4"));
        body.RemoveNodes();
        body.Add(Row(1, 17, Formula('A', 1, 17, "Data!A1", labels[0])), Row(2, 17, Formula('A', 2, 17, "Data!A2", labels[1])),
            Row(3, 22, Cell('A', 3, 66, "BẢNG ĐO BÓC KHỐI LƯỢNG PHẦN ĐƯỜNG – DỰ THẢO")),
            Row(4, 16, Cell('J', 4, 19, "Bảng"), nameFormula));
        string[] titles = ["STT", "Mã – Nội dung công việc", "Đơn vị", "Diễn giải theo mặt cắt", "", "", "", "S cuối (m²)", "S TB (m²)", "Khối lượng", "Ghi chú"];
        string[] inputs = ["Từ (m)", "Đến (m)", "Dài (m)", "S đầu (m²)"];
        body.Add(Line(5, titles, [68, 70, 70, 67, 67, 67, 67, 67, 73, 67, 75]),
            Line(6, ["", "", "", .. inputs, "", "", "", ""], [69, 71, 71, 26, 26, 26, 26, 72, 74, 72, 76]));
        body.Add(Heading(7, "I", "Đầu vào: D – lý trình (m); E – diện tích (m²)"));
        int n = 8;
        foreach (var g in groups)
            foreach (var a in g)
            {
                body.Add(Row(n, 18, [Formula('A', n, 35, "ROW()-7"), Cell('B', n, 37, a.Code), Cell('C', n, 45, "m²"),
                    Cell('D', n, 62, a.Station), Cell('E', n, 62, a.Area), .. Blank(n, 'F', 'K')]));
                n++;
            }
        body.Add(Heading(n++, "II", "Diễn giải: chiều dài × diện tích trung bình"));
        int first = n;
        for (int i = 0; i < groups.Length; i++)
            for (int j = 0; j < skip.Length; j++)
            {
                int source = 8 + i * groups[i].Length + j;
                body.Add(Detail(n, source, first, items[i], skip[j]));
                n++;
            }
        int summary = n;
        body.Add(Heading(n++, "III", "Tổng hợp theo công tác"));
        foreach (var t in items)
        {
            body.Add(Row(n, 30, [Formula('A', n, 35, $"ROW()-{summary}"),
                Cell('B', n, 6, $"{t.Code} – {t.Name}"), Cell('C', n, 45, t.Unit),
                .. Blank(n, 'D', 'I'), Formula('J', n, 46, $"SUM(J{first}:J{first + skip.Length - 1})"), Cell('K', n, 47, "")]));
            first += skip.Length;
            n++;
        }
        body.Add(Row(n, 20, Formula('B', n, 65, "Data!A4", labels[2])), Row(n + 1, 20, Formula('B', n + 1, 65, "Data!A5", labels[3])));
        table.Element(X + "dataValidations")?.Remove();
        table.Element(X + "dimension")!.SetAttributeValue("ref", $"A1:K{n + 1}");
        table.Element(X + "sheetPr")!.Add(new XElement(X + "pageSetUpPr", new XAttribute("fitToPage", 1)));
        table.Element(X + "pageSetup")!.SetAttributeValue("fitToHeight", 0);
        foreach (var col in table.Descendants(X + "col").Where(c => (int)c.Attribute("min")! >= 4))
            col.SetAttributeValue("width", (int)col.Attribute("min")! == 10 ? 16 : 12);
        return n + 1;
    }

    private static XElement Detail(int n, int a, int first, ItemTotal t, bool skip) => Row(n, 22,
        Formula('A', n, 35, $"ROW()-{first - 1}"), Cell('B', n, 37, t.Code), Cell('C', n, 45, t.Unit),
        Formula('D', n, 33, $"D{a}"), Formula('E', n, 33, $"D{a + 1}"), Formula('F', n, 33, $"E{n}-D{n}"),
        Formula('G', n, 33, $"E{a}"), Formula('H', n, 33, $"E{a + 1}"), Formula('I', n, 33, $"(G{n}+H{n})/2"),
        skip ? Cell('J', n, 46, "") : Formula('J', n, 46, $"F{n}*I{n}"), Cell('K', n, 47, skip ? "Loại trừ" : ""));

    private static XElement Heading(int n, string title, string text) =>
        Line(n, [title, text, "", "", "", "", "", "", "", "", ""], [32, 7, 8, 33, 33, 33, 33, 33, 36, 33, 39]);
    private static XElement Line(int n, string[] values, int[] styles) => Row(n, 30,
        values.Select((v, i) => Cell((char)('A' + i), n, styles[i], v)).ToArray());
    private static IEnumerable<XElement> Blank(int n, char start, char end) =>
        Enumerable.Range(start, end - start + 1).Select(c => Cell((char)c, n, 33, ""));
    private static XElement Row(int n, int height, params XElement[] cells) => new(X + "row", new XAttribute("r", n),
        new XAttribute("ht", height), new XAttribute("customHeight", 1), cells);
    private static XElement Cell(char col, int n, int style, object value) => new(X + "c", new XAttribute("r", $"{col}{n}"),
        new XAttribute("s", style), value is string text ? text.Length == 0 ? null :
            new object[] { new XAttribute("t", "inlineStr"), new XElement(X + "is", new XElement(X + "t", text)) } : new XElement(X + "v", value));
    private static XElement Formula(char col, int n, int style, string formula, string? cache = null) => new(X + "c",
        new XAttribute("r", $"{col}{n}"), new XAttribute("s", style), cache == null ? null : new XAttribute("t", "str"),
        new XElement(X + "f", formula), cache == null ? null : new XElement(X + "v", cache));

    private static void RemoveExamples(ZipArchive zip, XElement links)
    {
        // Dùng chuỗi nội tuyến, bỏ bảng chuỗi và chuỗi tính toán cũ để không giữ ví dụ.
        var types = Read(zip, "[Content_Types].xml");
        foreach (string part in new[] { "sharedStrings.xml", "calcChain.xml" })
        {
            zip.GetEntry("xl/" + part)?.Delete();
            links.Elements().Where(e => (string?)e.Attribute("Target") == part).Remove();
            types.Elements().Where(e => (string?)e.Attribute("PartName") == "/xl/" + part).Remove();
        }
        Write(zip, "[Content_Types].xml", types);
        Write(zip, Links, links);
    }

    private static XElement Read(ZipArchive zip, string path)
    {
        using var stream = (zip.GetEntry(path) ?? throw new InvalidOperationException("Mẫu thiếu " + path)).Open();
        return XElement.Load(stream);
    }

    private static void Write(ZipArchive zip, string path, XElement xml)
    {
        using var stream = zip.GetEntry(path)!.Open();
        stream.SetLength(0);
        xml.Save(stream, System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    internal static void Verify(string path, string template, ItemTotal[] items)
    {
        using (var src = ZipFile.OpenRead(template))
        using (var dst = ZipFile.OpenRead(path))
        using (var before = src.GetEntry(Vba)!.Open())
        using (var after = dst.GetEntry(Vba)!.Open())
        {
            using var bytes = new MemoryStream();
            before.CopyTo(bytes);
            using var copy = new MemoryStream();
            after.CopyTo(copy);
            if (!bytes.ToArray().SequenceEqual(copy.ToArray())) throw new InvalidOperationException("VBA khác mẫu.");
        }
        using var book = new XLWorkbook(path);
        var s = book.Worksheet("THKL");
        var sums = s.Column(10).CellsUsed().Where(c => c.HasFormula && c.FormulaA1.StartsWith("SUM(", StringComparison.Ordinal)).ToArray();
        var footer = s.Column(2).CellsUsed().Where(c => c.HasFormula).Select(c => c.FormulaA1);
        if (sums.Length != items.Length || s.Cell("A1").FormulaA1 != "Data!A1" || s.Cell("A2").FormulaA1 != "Data!A2" ||
            !footer.SequenceEqual(new[] { "Data!A4", "Data!A5" }) || !s.Cell("K4").HasFormula ||
            s.Cell("E8").Style.Font.FontColor.Color.ToArgb() != System.Drawing.Color.Red.ToArgb())
            throw new InvalidOperationException("Sai số công tác, liên kết Data hoặc màu ô nhập trên THKL.");
        for (int i = 0; i < items.Length; i++)
        {
            int row = sums[i].Address.RowNumber;
            if (s.Cell(row, 2).GetString() != $"{items[i].Code} – {items[i].Name}" || s.Cell(row, 3).GetString() != items[i].Unit)
                throw new InvalidOperationException($"Sai công tác hoặc đơn vị tại THKL dòng {row}.");
            CheckTotal(items[i], sums[i].GetDouble());
        }
    }

    private static void CheckTotal(ItemTotal t, double amount)
    {
        if (!double.IsFinite(amount) || Math.Abs(amount - t.Amount) > 1e-9 * Math.Max(t.Amount, 1))
            throw new InvalidOperationException($"Lệch khối lượng {t.Code}: bảng {amount}, dữ liệu {t.Amount} {t.Unit}.");
    }
}
