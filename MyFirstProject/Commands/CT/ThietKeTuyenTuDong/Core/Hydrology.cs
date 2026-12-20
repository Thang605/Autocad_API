using System.Globalization;
using System.Text;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

// C không thứ nguyên, i (mm/h) theo đúng thời gian tập trung, A (km²).
internal sealed record RationalFlow(double C, double IntensityMmH, double AreaKm2, double DurationMinutes,
    double ConcentrationMinutes, bool Applicable);

// Tiết diện ướt (m²), chu vi ướt (m), Manning n, dốc năng lượng (m/m), V (m/s).
// CrownZ là cao độ đỉnh ngoài tại tim; giới hạn phủ (m) do kỹ sư cấp, kiểm lại trên đường đỏ.
internal sealed record WaterCulvert(double WetArea, double WetPerimeter, double ManningN, double EnergySlope,
    double MinVelocity, double MaxVelocity, double CrownZ, double MinCover, double? MaxCover);

// Mã mặt cắt và diện tích ngập (m²) tại mực nước thiết kế, diện tích hữu hiệu sau thu hẹp (m²).
internal sealed record WaterBridge(string RiverSection, double RiverArea, double EffectiveArea, double MaxVelocity,
    double WaterZ, double Clearance, double StructureDepth);
internal sealed record WaterOption(string Code, WaterCulvert? Culvert, WaterBridge? Bridge);

// X,Y (m) điểm khảo sát; Start..End là khoảng tìm trên tim mới, không phải lý trình gán sẵn.
// Nhập đúng một trong Q (m³/s) và Rational. Selected là mã duy nhất được chỉ định trước.
internal sealed record WaterCrossing(string Code, double X, double Y, double Start, double End, string Source,
    double FrequencyPercent, double? Q, RationalFlow? Rational, string? Selected, WaterOption[] Options);

internal sealed record WaterSpec
{
    public bool SurveyConfirmed { get; init; }
    public bool NoCrossings { get; init; }
    public double? XYTolerance { get; init; } // m, bắt buộc khi có giao cắt
    public WaterCrossing[] Crossings { get; init; } = [];

    public static WaterSpec Example() => new()
    {
        SurveyConfirmed = false, NoCrossings = false, XYTolerance = .05,
        Crossings = [new("GC thử", 25, 5, 120, 130, "Nguồn mưa minh họa", 4, null,
            new(.5, 72, 1, 25, 25, false), "", [
                new("C1", new(6, 6, .02, .0025, 1, 3, 8, .7, 2), null),
                new("B1", null, new("Mặt cắt thử", 12, 5, 2, 8.5, 1, 1.5))])]
    };
}

internal static class Hydrology
{
    const string Header = "Giao cắt;Lý trình (m);Mã;Loại;Chỉ định;Nguồn;P (%);Q (m³/s);Q Manning (m³/s);" +
        "V (m/s);A cần (m²);A hữu hiệu (m²);Z tối thiểu (m);Z tối đa (m);Mặt cắt;Kết quả sơ bộ";

    public static Control[] Calculate(WaterSpec spec, AxisData axis, string folder)
    {
        if (spec is null || !spec.SurveyConfirmed)
            throw new InvalidOperationException("Chưa xác nhận danh sách giao cắt đã khảo sát theo tim mới.");
        if (spec.Crossings is null || spec.NoCrossings != (spec.Crossings.Length == 0))
            throw new InvalidOperationException("Danh sách giao cắt mâu thuẫn hoặc thiếu xác nhận tuyến không có giao cắt.");
        var rows = new List<string> { Header };
        var controls = new List<Control>();
        var errors = new List<string>();
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (spec.NoCrossings) rows.Add("Không có giao cắt đã khảo sát;;;;;;;;;;;;;;;Đã xác nhận");
        else
        {
            if (spec.XYTolerance is not double tolerance || !Positive(tolerance))
                throw new InvalidOperationException("Thiếu dung sai tọa độ giao cắt dương (m).");
            ValidateAxis(axis);
            foreach (var x in spec.Crossings)
            {
                double? station = null;
                try
                {
                    if (x is null || string.IsNullOrWhiteSpace(x.Code) || !codes.Add(x.Code.Trim()))
                        throw new InvalidOperationException("Thiếu hoặc trùng mã giao cắt.");
                    station = Locate(x, axis.Ground, tolerance);
                    controls.Add(Compare(x, station.Value, Flow(x), rows));
                }
                catch (InvalidOperationException ex)
                {
                    string where = station?.ToString("G", CultureInfo.InvariantCulture) ?? $"{x?.Start}–{x?.End}";
                    errors.Add($"Giao cắt {x?.Code} tại {where}: {ex.Message}");
                    rows.Add(Csv(x?.Code, where, null, null, x?.Selected, x?.Source, x?.FrequencyPercent,
                        null, null, null, null, null, null, null, null, ex.Message));
                }
            }
        }
        WriteReport(folder, rows);
        if (errors.Count > 0) throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
        return controls.OrderBy(c => c.Station).ToArray();
    }

    static void ValidateAxis(AxisData axis)
    {
        if (axis?.Ground is not { Length: >= 2 } points)
            throw new InvalidOperationException("Thiếu mẫu tọa độ tim để kiểm tra giao cắt.");
        for (int i = 0; i < points.Length; i++)
        {
            var p = points[i];
            if (p is null || !double.IsFinite(p.X) || !double.IsFinite(p.Y) || !double.IsFinite(p.Station) ||
                i > 0 && (p.Station <= points[i - 1].Station || p.X == points[i - 1].X && p.Y == points[i - 1].Y))
                throw new InvalidOperationException($"Mẫu tim thứ {i + 1}: sai tọa độ, trùng điểm hoặc lý trình không tăng.");
        }
    }

    // Chiếu lên từng dây cung mẫu, nội suy theo Station thực; không nối qua nhánh khác của tim.
    static double Locate(WaterCrossing x, Ground[] points, double tolerance)
    {
        if (!double.IsFinite(x.X) || !double.IsFinite(x.Y) || !double.IsFinite(x.Start) || !double.IsFinite(x.End) ||
            x.Start > x.End || x.Start < points[0].Station || x.End > points[^1].Station)
            throw new InvalidOperationException("Tọa độ hoặc phạm vi tìm giao cắt không hợp lệ.");
        double best = double.PositiveInfinity;
        double? station = null;
        int previous = -1;
        for (int i = 1; i < points.Length; i++)
        {
            var a = points[i - 1]; var b = points[i];
            if (a.Station > x.End) break;
            if (b.Station < x.Start) continue;
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double t = ((x.X - a.X) * dx + (x.Y - a.Y) * dy) / (dx * dx + dy * dy);
            if (i == 1 && t < 0 || i == points.Length - 1 && t > 1) continue;
            t = Math.Clamp(t, 0, 1);
            double s = t == 1 ? b.Station : a.Station + t * (b.Station - a.Station);
            double d = double.Hypot(x.X - a.X - t * dx, x.Y - a.Y - t * dy);
            if (!double.IsFinite(s) || !double.IsFinite(d) || s < x.Start || s > x.End || d > tolerance) continue;
            if (station.HasValue && (i > previous + 1 || d == best && s != station.Value))
                throw new InvalidOperationException("Tọa độ khớp nhiều vị trí; thu hẹp phạm vi tìm.");
            previous = i;
            if (d < best) { best = d; station = s; }
        }
        return station ?? throw new InvalidOperationException("Không khớp tọa độ tim trong phạm vi và dung sai đã nhập.");
    }

    static double Flow(WaterCrossing x)
    {
        if (string.IsNullOrWhiteSpace(x.Source) || !Positive(x.FrequencyPercent) || x.FrequencyPercent > 100)
            throw new InvalidOperationException("Cần nguồn và tần suất thiết kế hợp lệ (%).");
        if (x.Q.HasValue == (x.Rational is not null))
            throw new InvalidOperationException("Nhập một trong hai: Q thiết kế hoặc dữ liệu phương pháp hợp lý.");
        double q;
        if (x.Rational is { } r)
        {
            if (!r.Applicable) throw new InvalidOperationException("Chưa xác nhận miền áp dụng phương pháp hợp lý.");
            if (!Positive(r.ConcentrationMinutes) || r.DurationMinutes != r.ConcentrationMinutes)
                throw new InvalidOperationException("Thời đoạn mưa phải bằng thời gian tập trung, tính bằng phút.");
            if (!Positive(r.C) || r.C > 1 || !Positive(r.IntensityMmH) || !Positive(r.AreaKm2))
                throw new InvalidOperationException("Kiểm tra C, i (mm/h) và A (km²).");
            q = r.C * r.IntensityMmH * r.AreaKm2 / 3.6;
        }
        else q = x.Q!.Value;
        return Positive(q) ? q : throw new InvalidOperationException("Lưu lượng thiết kế phải hữu hạn và dương.");
    }

    static Control Compare(WaterCrossing x, double station, double q, List<string> rows)
    {
        if (x.Options is not { Length: > 0 }) throw new InvalidOperationException("Thiếu phương án cầu/cống.");
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Control? selected = null;
        string? error = null;
        bool badCode = false;
        foreach (var o in x.Options)
        {
            if (o is null || string.IsNullOrWhiteSpace(o.Code) || !codes.Add(o.Code.Trim()))
            {
                badCode = true;
                if (o is null) continue;
            }
            var result = Evaluate(o, q);
            bool chosen = !string.IsNullOrWhiteSpace(x.Selected) && o.Code == x.Selected;
            rows.Add(Csv(x.Code, station, o.Code, o.Culvert is null ? "Cầu" : "Cống", chosen ? "Có" : "Không",
                x.Source, x.FrequencyPercent, q, result.Capacity, result.Velocity, result.RequiredArea,
                o.Bridge?.EffectiveArea, result.MinZ, result.MaxZ, o.Bridge?.RiverSection, result.Error ?? "Đạt"));
            if (!chosen) continue;
            if (result.Error is not null) error = $"{o.Code}: {result.Error}";
            else selected = new(station, result.MinZ!.Value, result.MaxZ, $"{x.Code}/{o.Code}");
        }
        if (badCode) throw new InvalidOperationException("Thiếu hoặc trùng mã phương án cầu/cống.");
        return selected ?? throw new InvalidOperationException(error ?? $"Thiếu hoặc sai mã chỉ định '{x.Selected}'.");
    }

    sealed record Result(string? Error, double? MinZ = null, double? MaxZ = null, double? Capacity = null,
        double? Velocity = null, double? RequiredArea = null);

    static Result Evaluate(WaterOption o, double q)
    {
        if ((o.Culvert is null) == (o.Bridge is null)) return new("Khai báo đúng một loại cầu hoặc cống.");
        if (o.Culvert is { } c)
        {
            if (!Positive(c.WetArea) || !Positive(c.WetPerimeter) || !Positive(c.ManningN) || !Positive(c.EnergySlope))
                return new("Kiểm tra diện tích, chu vi ướt, nhám và dốc năng lượng.");
            if (!Nonnegative(c.MinVelocity) || !Positive(c.MaxVelocity) || c.MinVelocity > c.MaxVelocity)
                return new("Giới hạn vận tốc không hợp lệ.");
            if (!double.IsFinite(c.CrownZ) || !Nonnegative(c.MinCover) ||
                c.MaxCover is double max && (!Nonnegative(max) || max < c.MinCover))
                return new("Cao độ đỉnh cống hoặc khoảng chiều dày phủ không hợp lệ.");
            double v = Math.Pow(c.WetArea / c.WetPerimeter, 2.0 / 3) * Math.Sqrt(c.EnergySlope) / c.ManningN;
            double capacity = v * c.WetArea, minZ = c.CrownZ + c.MinCover;
            double? maxZ = c.CrownZ + c.MaxCover;
            if (!Positive(v) || !Positive(capacity) || !double.IsFinite(minZ) || maxZ.HasValue && !double.IsFinite(maxZ.Value))
                return new("Kết quả Manning hoặc cao độ cống không hợp lệ.");
            string? error = capacity < q ? "Không đủ lưu lượng." :
                v < c.MinVelocity || v > c.MaxVelocity ? "Vận tốc Manning ngoài giới hạn." : null;
            return new(error, minZ, maxZ, capacity, v);
        }
        var b = o.Bridge!;
        if (string.IsNullOrWhiteSpace(b.RiverSection) || !Positive(b.RiverArea) || !Positive(b.EffectiveArea) ||
            b.EffectiveArea > b.RiverArea || !Positive(b.MaxVelocity))
            return new("Kiểm tra mặt cắt sông, diện tích hữu hiệu và vận tốc cho phép.");
        if (!double.IsFinite(b.WaterZ) || !Nonnegative(b.Clearance) || !Positive(b.StructureDepth))
            return new("Kiểm tra mực nước, tĩnh không và chiều cao kết cấu cầu.");
        double required = q / b.MaxVelocity, velocity = q / b.EffectiveArea;
        double z = b.WaterZ + b.Clearance + b.StructureDepth;
        if (!Positive(required) || !Positive(velocity) || !double.IsFinite(z)) return new("Kết quả cầu không hợp lệ.");
        return new(b.EffectiveArea < required ? "Thiếu diện tích thoát nước." : null, z,
            Velocity: velocity, RequiredArea: required);
    }

    static bool Positive(double x) => double.IsFinite(x) && x > 0;
    static bool Nonnegative(double x) => double.IsFinite(x) && x >= 0;

    static string Csv(params object?[] fields) => string.Join(";", fields.Select(field =>
    {
        if (field is not string s) return Convert.ToString(field, CultureInfo.InvariantCulture);
        s = s.Trim();
        if (s.Length > 0 && "=+-@".Contains(s[0])) s = "'" + s;
        return s.IndexOfAny([';', '"', '\r', '\n']) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
    }));

    static void WriteReport(string folder, List<string> rows)
    {
        try
        {
            Directory.CreateDirectory(folder);
            using var file = new FileStream(Path.Combine(folder, "SoSanhThuyVan.csv"), FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(file, new UTF8Encoding(true));
            foreach (var row in rows) writer.WriteLine(row);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InvalidOperationException($"Không ghi được bảng thủy văn mới trong {folder}: {ex.Message}", ex);
        }
    }
}
