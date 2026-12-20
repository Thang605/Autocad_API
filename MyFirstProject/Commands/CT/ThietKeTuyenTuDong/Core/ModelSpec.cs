namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal sealed record ModelSpec
{
    // Tên trong DWG đích. Chỉ bật sau khi kiểm tra Assembly và các PKT của lần chạy này.
    public string Assembly { get; init; } = "";
    public bool TrustedAssembly { get; init; }
    public string Corridor { get; init; } = "";
    public string TopSurface { get; init; } = "";
    public string DatumSurface { get; init; } = "";
    public string SampleGroup { get; init; } = "";

    // Khóa target chính xác: AssemblyGroupName|SubassemblyName|LogicalName. Không đoán theo tên hiển thị.
    public string LeftOffset { get; init; } = "";
    public string RightOffset { get; init; } = "";
    public string LeftElevation { get; init; } = "";
    public string RightElevation { get; init; } = "";
    public string[] GroundTargets { get; init; } = [];
    public string TopCode { get; init; } = "";
    public string DatumCode { get; init; } = "";
    public string LeftEdgeCode { get; init; } = "";
    public string RightEdgeCode { get; init; } = "";
    public string[] ShapeCodes { get; init; } = [];

    // Tên style của mẫu đã đối chiếu. Bảng ngang dùng nguồn 1 = EG, 2 = Top.
    public string CorridorStyle { get; init; } = "";
    public string CodeSetStyle { get; init; } = "";
    public string SurfaceStyle { get; init; } = "";
    public string SampleStyle { get; init; } = "";
    public string SampleLabelStyle { get; init; } = "";
    public string GroundSectionStyle { get; init; } = "";
    public string SectionStyle { get; init; } = "";
    public string DatumSectionStyle { get; init; } = "";
    public string SectionViewStyle { get; init; } = "";
    public string BandSetStyle { get; init; } = "";

    // Đơn vị m, riêng dung sai dốc tính theo điểm phần trăm. Khung xếp từ trên xuống.
    public double? ViewX { get; init; }
    public double? ViewY { get; init; }
    public double ViewSpacing { get; init; }
    public double MaxSpacing { get; init; }
    public double LeftSwath { get; init; }
    public double RightSwath { get; init; }
    public double XYTolerance { get; init; }
    public double WidthTolerance { get; init; }
    public double ElevationTolerance { get; init; }
    public double SlopeTolerance { get; init; }

    public static ModelSpec Example() => new()
    {
        Assembly = "Mẫu thử", TrustedAssembly = false, Corridor = "Đường thử", SampleGroup = "Cọc thử",
        TopSurface = "Mặt thử", DatumSurface = "Đáy thử", TopCode = "Top", DatumCode = "Datum",
        LeftOffset = "Trái|Làn|Rộng", LeftElevation = "Trái|Làn|Cao",
        RightOffset = "Phải|Làn|Rộng", RightElevation = "Phải|Làn|Cao",
        GroundTargets = ["Trái|Taluy|EG", "Phải|Taluy|EG"], LeftEdgeCode = "ETW", RightEdgeCode = "ETW",
        ShapeCodes = ["Pave1"], CorridorStyle = "Hành lang thử", CodeSetStyle = "Bộ mã thử",
        SurfaceStyle = "TIN thử", SampleStyle = "Cọc thử", SampleLabelStyle = "Nhãn thử",
        GroundSectionStyle = "Tự nhiên thử", SectionStyle = "Thiết kế thử", DatumSectionStyle = "Đáy thử",
        SectionViewStyle = "Khung thử", BandSetStyle = "Bảng ngang thử", ViewX = 100, ViewY = 500,
        ViewSpacing = 80, MaxSpacing = 5, LeftSwath = 25, RightSwath = 25,
        XYTolerance = .002, WidthTolerance = .005, ElevationTolerance = .002, SlopeTolerance = .01
    };
}

internal static class ModelRules
{
    internal static void Validate(ModelSpec m)
    {
        if (!m.TrustedAssembly) throw new InvalidOperationException("Chưa xác nhận Assembly tin cậy cho lần chạy này.");
        string[] names = [m.Assembly, m.Corridor, m.TopSurface, m.DatumSurface, m.SampleGroup, m.TopCode, m.DatumCode,
            m.LeftEdgeCode, m.RightEdgeCode, m.CorridorStyle, m.CodeSetStyle, m.SurfaceStyle, m.SampleStyle,
            m.SampleLabelStyle, m.GroundSectionStyle, m.SectionStyle, m.DatumSectionStyle, m.SectionViewStyle, m.BandSetStyle];
        if (names.Any(string.IsNullOrWhiteSpace) || string.Equals(m.TopSurface, m.DatumSurface, StringComparison.OrdinalIgnoreCase)
            || m.TopCode == m.DatumCode)
            throw new InvalidOperationException("Thiếu tên đối tượng, style, mã mép hoặc Top và Datum trùng nhau.");
        if (m.ShapeCodes is not { Length: > 0 } || m.ShapeCodes.Any(string.IsNullOrWhiteSpace)
            || m.ShapeCodes.Distinct().Count() != m.ShapeCodes.Length)
            throw new InvalidOperationException("Cần danh sách mã vật liệu Shape không trùng.");
        if (m.GroundTargets is not { Length: > 0 }) throw new InvalidOperationException("Thiếu target EG.");
        string[] keys = [m.LeftOffset, m.RightOffset, m.LeftElevation, m.RightElevation, ..m.GroundTargets];
        if (keys.Distinct().Count() != keys.Length || keys.Any(k => string.IsNullOrWhiteSpace(k)
            || k.Split('|').Length != 3 || k.Split('|').Any(string.IsNullOrWhiteSpace)))
            throw new InvalidOperationException("Target trùng hoặc sai dạng Nhóm|Cấu kiện|Tên logic.");
        double[] positive = [m.MaxSpacing, m.LeftSwath, m.RightSwath, m.ViewSpacing, m.XYTolerance,
            m.WidthTolerance, m.ElevationTolerance, m.SlopeTolerance];
        if (positive.Any(v => !double.IsFinite(v) || v <= 0) || !double.IsFinite(m.ViewX ?? double.NaN)
            || !double.IsFinite(m.ViewY ?? double.NaN))
            throw new InvalidOperationException("Kiểm tra dung sai, tần suất, phạm vi lấy mẫu và vị trí khung ngang.");
    }

    // Mỗi dãy là một region độc lập. Giữ cả hai cọc biên, không nối qua đoạn loại trừ.
    internal static BankPoint[][] Runs(double start, double end, BankPoint[] banks, Segment[] excluded, ModelSpec m)
    {
        Validate(m);
        if (banks is not { Length: >= 2 } || banks.Any(b => b is null) || !(end > start)
            || banks[0].Station != start || banks[^1].Station != end)
            throw new InvalidOperationException($"Mốc siêu cao phải phủ đúng tim từ {start} đến {end} m.");
        double previous = double.NegativeInfinity;
        foreach (var p in banks)
        {
            if (!double.IsFinite(p.Station) || p.Station <= previous || !(p.LeftWidth > 0 && p.LeftWidth <= m.LeftSwath)
                || !(p.RightWidth > 0 && p.RightWidth <= m.RightSwath) || !double.IsFinite(p.LeftPercent)
                || !double.IsFinite(p.RightPercent))
                throw new InvalidOperationException($"Mốc {p.Station} m trùng, ngược chiều, sai dốc hoặc vượt phạm vi cọc.");
            previous = p.Station;
        }
        if (excluded is null || excluded.Any(x => x is null)) throw new InvalidOperationException("Thiếu dữ liệu loại trừ.");
        List<BankPoint[]> result = [];
        double from = start;
        foreach (var gap in excluded.OrderBy(g => g.Start))
        {
            if (!(gap.Start >= from && gap.End > gap.Start && gap.End <= end))
                throw new InvalidOperationException($"Ranh loại trừ {gap.Start}–{gap.End} m chồng lấn hoặc ngoài tim.");
            if (from < gap.Start) result.Add(Sample(banks, from, gap.Start, m.MaxSpacing));
            from = gap.End;
        }
        if (from < end) result.Add(Sample(banks, from, end, m.MaxSpacing));
        if (result.Count == 0) throw new InvalidOperationException("Không còn đoạn dựng Corridor sau loại trừ.");
        return result.ToArray();
    }

    private static BankPoint[] Sample(BankPoint[] banks, double start, double end, double step)
    {
        List<BankPoint> points = [];
        for (int i = 1; i < banks.Length; i++)
        {
            var a = banks[i - 1]; var b = banks[i];
            double x = Math.Max(start, a.Station), y = Math.Min(end, b.Station);
            if (x >= y) continue;
            double n = Math.Ceiling((y - x) / step);
            if (!(n >= 1 && n < Array.MaxLength - points.Count))
                throw new InvalidOperationException($"Bước cọc không khả thi tại {x} m.");
            for (int j = points.Count == 0 ? 0 : 1; j <= (int)n; j++)
            {
                double s = j == n ? y : x + (y - x) * (j / n);
                points.Add(Interpolate(a, b, s));
            }
        }
        return points.ToArray();
    }

    internal static BankPoint Interpolate(BankPoint a, BankPoint b, double station)
    {
        if (station == a.Station) return a;
        if (station == b.Station) return b;
        if (!(station > a.Station && station < b.Station))
            throw new InvalidOperationException($"Không có mốc kẹp tại {station} m.");
        double t = (station - a.Station) / (b.Station - a.Station);
        double Lerp(double x, double y) => x + (y - x) * t;
        return new(station, Lerp(a.LeftWidth, b.LeftWidth), Lerp(a.RightWidth, b.RightWidth),
            Lerp(a.LeftPercent, b.LeftPercent), Lerp(a.RightPercent, b.RightPercent));
    }

    internal static void CheckEdge(ModelSpec m, BankPoint b, bool left, double axisZ, double offset, double z)
    {
        double width = left ? b.LeftWidth : b.RightWidth, slope = left ? b.LeftPercent : b.RightPercent;
        double actual = 100 * (z - axisZ) / Math.Abs(offset);
        if (!(left ? offset < 0 : offset > 0) || !(Math.Abs(Math.Abs(offset) - width) <= m.WidthTolerance)
            || !(Math.Abs(z - (axisZ + width * slope / 100)) <= m.ElevationTolerance)
            || !(Math.Abs(actual - slope) <= m.SlopeTolerance))
            throw new InvalidOperationException($"Sai mép {(left ? "trái" : "phải")} tại {b.Station} m: lệch tim {offset} m, Z={z} m, dốc {actual}% (yêu cầu {width} m, {slope}%).");
    }

    internal static void CheckCodes(ModelSpec m, double station, IEnumerable<string> links, IEnumerable<string> shapes)
    {
        var missing = new[] { m.TopCode, m.DatumCode }.Except(links).Concat(m.ShapeCodes.Except(shapes)).ToArray();
        if (missing.Length > 0) throw new InvalidOperationException($"Thiếu mã tại {station} m: {string.Join(", ", missing)}.");
    }

    // Phải có chuỗi link khớp cả offset và Z, kể cả khi cấu kiện được dựng theo chiều ngược.
    internal static void CheckSpan(ModelSpec m, BankPoint p, string code,
        IEnumerable<(double X1, double Z1, double X2, double Z2)> links)
    {
        var segments = links.ToArray();
        var used = new bool[segments.Length];
        var queue = new Queue<(double X, double Z)>();
        foreach (var (x1, z1, x2, z2) in segments)
        {
            if (!double.IsFinite(x1) || !double.IsFinite(x2) || !double.IsFinite(z1) || !double.IsFinite(z2))
                throw new InvalidOperationException($"Tọa độ {code} không hợp lệ ở {p.Station} m.");
            if (x1 <= -p.LeftWidth + m.WidthTolerance) queue.Enqueue((x1, z1));
            if (x2 <= -p.LeftWidth + m.WidthTolerance) queue.Enqueue((x2, z2));
        }
        while (queue.TryDequeue(out var pt))
        {
            if (pt.X >= p.RightWidth - m.WidthTolerance) return;
            bool Near(double x, double z) => Math.Abs(x - pt.X) <= m.WidthTolerance && Math.Abs(z - pt.Z) <= m.ElevationTolerance;
            for (int i = 0; i < segments.Length; i++)
            {
                if (used[i]) continue;
                var (x1, z1, x2, z2) = segments[i];
                if (!Near(x1, z1) && !Near(x2, z2)) continue;
                used[i] = true;
                queue.Enqueue((x1, z1));
                queue.Enqueue((x2, z2));
            }
        }
        throw new InvalidOperationException($"Mã {code} không nối liên tục giữa hai mép tại cọc {p.Station} m.");
    }
}
