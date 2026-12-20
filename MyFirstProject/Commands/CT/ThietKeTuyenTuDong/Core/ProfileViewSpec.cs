namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

// Tên đối tượng mới; đường đỏ lấy tên từ Vertical.Profile. Layer và các kiểu phải có sẵn trong DWG.
internal sealed record ProfileViewSpec
{
    public string Name { get; init; } = "";
    public string GroundName { get; init; } = "";
    public string Layer { get; init; } = "";
    public string GroundStyle { get; init; } = "";
    public string GroundLabelSet { get; init; } = "";
    public string ProfileStyle { get; init; } = "";
    public string ProfileLabelSet { get; init; } = "";
    public string ViewStyle { get; init; } = "";
    public string BandSet { get; init; } = "";
    // Profile1/Profile2 từng hàng ProfileData theo thứ tự API: bảng trên rồi dưới. EG: tự nhiên, FG: thiết kế.
    public string[] DataBands { get; init; } = [];
    // Điểm chèn WCS (m), dung sai lý trình/chiều dài/vị trí và cao độ (m), dung sai dốc (điểm %).
    public double? X { get; init; }
    public double? Y { get; init; }
    public double PositionTolerance { get; init; }
    public double ElevationTolerance { get; init; }
    public double GradeTolerancePercent { get; init; }
    // Lý trình cần đối chiếu thêm trên DWG (m), ví dụ giao cắt không trùng PVI.
    public double[] CheckStations { get; init; } = [];

    public static ProfileViewSpec Example() => new()
    {
        Name = "Khung dọc thử", GroundName = "Tự nhiên thử", Layer = "TD-THU",
        GroundStyle = "Nét tự nhiên thử", GroundLabelSet = "Nhãn tự nhiên thử",
        ProfileStyle = "Nét đỏ thử", ProfileLabelSet = "Nhãn đỏ thử",
        ViewStyle = "Lưới thử", BandSet = "Bảng dọc thử", DataBands = ["EG/FG", "FG/EG"],
        X = 1000, Y = 2000, PositionTolerance = 0.001, ElevationTolerance = 0.002,
        GradeTolerancePercent = 0.001, CheckStations = [50]
    };
}

internal static class ProfileAudit
{
    internal static void Validate(ProfileViewSpec v, string name, GradePoint[] points, double start, double end)
    {
        static void Need(string value, string field)
        {
            if (string.IsNullOrWhiteSpace(value) || value != value.Trim())
                throw new InvalidOperationException($"Thiếu tên hoặc thừa khoảng trắng: {field}.");
        }
        if (v is null) throw new InvalidOperationException("Thiếu cấu hình View.");
        Need(name, "Vertical.Profile");
        Need(v.Name, "View.Name"); Need(v.GroundName, "View.GroundName"); Need(v.Layer, "View.Layer");
        Need(v.GroundStyle, "View.GroundStyle"); Need(v.GroundLabelSet, "View.GroundLabelSet");
        Need(v.ProfileStyle, "View.ProfileStyle"); Need(v.ProfileLabelSet, "View.ProfileLabelSet");
        Need(v.ViewStyle, "View.ViewStyle"); Need(v.BandSet, "View.BandSet");
        if (name.Equals(v.GroundName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Tên đường đỏ trùng đường tự nhiên.");
        if (v.X is not double x || v.Y is not double y || !double.IsFinite(x) || !double.IsFinite(y))
            throw new InvalidOperationException("Nhập X, Y hữu hạn cho điểm chèn khung trắc dọc.");
        static bool Positive(double d) => double.IsFinite(d) && d > 0;
        if (!Positive(v.PositionTolerance) || !Positive(v.ElevationTolerance) || !Positive(v.GradeTolerancePercent))
            throw new InvalidOperationException("Nhập dung sai vị trí, cao độ và dốc hữu hạn, lớn hơn 0.");
        if (v.DataBands is null || v.DataBands.Any(b => b is not ("EG/EG" or "EG/FG" or "FG/EG" or "FG/FG")))
            throw new InvalidOperationException("View.DataBands cần cặp nguồn EG/EG, EG/FG, FG/EG hoặc FG/FG.");
        if (!double.IsFinite(start) || !double.IsFinite(end) || end <= start)
            throw new InvalidOperationException("Phạm vi tim không hợp lệ.");
        if (points is not { Length: >= 2 } || points.Any(p => p is null))
            throw new InvalidOperationException("Đường đỏ cần ít nhất hai PVI và không có PVI rỗng.");
        if (points[0].Length != 0 || points[^1].Length != 0)
            throw new InvalidOperationException("PVI đầu và cuối phải có chiều dài cong đứng bằng 0.");
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            if (!double.IsFinite(p.Station) || !double.IsFinite(p.Z) || !double.IsFinite(p.Length) || p.Length < 0)
                throw new InvalidOperationException($"PVI {i + 1} tại {p.Station} m: sai lý trình, cao độ hoặc chiều dài cong.");
            if (p.Station < start || p.Station > end)
                throw new InvalidOperationException($"PVI {p.Station} m ngoài tim [{start}; {end}] m.");
            if (i == 0) continue;
            var a = points[i - 1];
            if (a.Station >= p.Station) throw new InvalidOperationException($"Lý trình PVI không tăng tại {p.Station} m.");
            if (a.Station + a.Length / 2 > p.Station - p.Length / 2)
                throw new InvalidOperationException($"Cong đứng chồng lấn hoặc vượt biên giữa {a.Station} và {p.Station} m.");
        }
        // Dùng cùng điều kiện hình học với bộ tính trước khi ghi DWG (kể cả L và độ chính xác số).
        _ = Vertical.Elevation(points, points[0].Station);
        if (v.CheckStations is null) throw new InvalidOperationException("View.CheckStations không được để null.");
        foreach (double s in v.CheckStations)
            if (!double.IsFinite(s) || s < points[0].Station || s > points[^1].Station)
                throw new InvalidOperationException($"Mốc kiểm tra {s} m không thuộc phạm vi đường đỏ.");
    }

    internal static double[] Stations(GradePoint[] points, double[] extra)
    {
        var stations = new SortedSet<double>(extra);
        double previous = points[0].Station;
        foreach (var p in points)
        {
            double begin = p.Station - p.Length / 2;
            stations.Add(previous + (begin - previous) / 2);
            for (int j = -2; j <= 2; j++) stations.Add(p.Station + j * (p.Length / 4));
            previous = p.Station + p.Length / 2;
        }
        return [.. stations];
    }

    internal static void Near(double actual, double expected, double tolerance, string field)
    {
        if (!double.IsFinite(actual) || !double.IsFinite(expected) || Math.Abs(actual - expected) > tolerance)
            throw new InvalidOperationException($"{field}: nhận {actual}, cần {expected}, dung sai {tolerance}.");
    }

    internal static void CheckElevation(GradePoint[] points, double station, double actual, double tolerance) =>
        Near(actual, Vertical.Elevation(points, station), tolerance, $"Cao độ đường đỏ tại {station} m");

    internal static void CheckControl(GradePoint[] points, Control c, double actual, double tolerance)
    {
        CheckElevation(points, c.Station, actual, tolerance);
        if (!Vertical.Meets(c, actual))
            throw new InvalidOperationException($"Khống chế '{c.Name}' tại {c.Station} m: Z thực {actual} m, cần Z ≥ {c.MinZ} m" +
                (c.MaxZ is double max ? $" và Z ≤ {max} m." : "."));
    }

    // Civil GradeAt trả tỷ lệ m/m, còn cấu hình dùng %.
    internal static void CheckGrade(GradePoint a, GradePoint b, double actual, double tolerance) =>
        Near(100 * actual, 100 * (b.Z - a.Z) / (b.Station - a.Station), tolerance,
            $"Độ dốc (%) giữa PVI {a.Station} và {b.Station} m");
}
