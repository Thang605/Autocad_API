using System.Globalization;
using System.Security.Cryptography;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class AxisRules
{
    public static void RequireCopy(RouteSpec r, string target, bool beforeBuild)
    {
        if (!Path.IsPathFullyQualified(target) || !File.Exists(target) ||
            !Path.GetExtension(target).Equals(".dwg", StringComparison.OrdinalIgnoreCase) ||
            (File.GetAttributes(target) & FileAttributes.ReparsePoint) != 0 ||
            r.References.Prepend(r.Drawing).Any(p => !Path.IsPathFullyQualified(p) ||
                Path.GetFullPath(p).Equals(Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Đích trùng nguồn, là liên kết hoặc chưa xác định được bản sao DWG riêng.");
        if (!beforeBuild) return;
        // DWG đích đã mở để ghi. Chỉ đọc byte trên đĩa trước khi tạo bất kỳ đối tượng nào.
        using var stream = File.Open(target, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (Convert.ToHexString(SHA256.HashData(stream)) != RouteRunner.FileHash(r.Drawing))
            throw new InvalidOperationException("DWG đích không phải bản sao nguyên trạng của nguồn đã chọn.");
    }

    public static void Validate(AxisSpec s)
    {
        static bool Empty(string value) => string.IsNullOrWhiteSpace(value) || value != value.Trim();
        static bool Positive(double value) => double.IsFinite(value) && value > 0;
        if (Empty(s.Alignment) || Empty(s.Surface)) throw new InvalidOperationException("Cần tên chính xác của tim và TIN.");
        if (Empty(s.Standard) || s.Speed <= 0) throw new InvalidOperationException("Thiếu tiêu chuẩn hoặc tốc độ thiết kế.");
        if (Empty(s.AlignmentStyle) || Empty(s.Layer) || Empty(s.SurfaceStyle))
            throw new InvalidOperationException("Thiếu lớp tim, kiểu tim hoặc kiểu TIN.");
        if (s.StartStation is not double start || !double.IsFinite(start) || !Positive(s.Step))
            throw new InvalidOperationException("Nhập lý trình đầu và bước lấy mẫu dương (m).");
        if (!Positive(s.XYTolerance) || !Positive(s.ZTolerance))
            throw new InvalidOperationException("Nhập dung sai tọa độ và cao độ dương (m).");
        if (Empty(s.Zone) || Empty(s.VerticalDatum) || s.Marks.Any(m => m is null) || !s.Marks.Any(m => m.Z.HasValue))
            throw new InvalidOperationException("Cần mã vùng, hệ cao độ và ít nhất một điểm kiểm chứng có Z địa hình.");
        foreach (var m in s.Marks)
            if (!double.IsFinite(m.Station) || !double.IsFinite(m.X) || !double.IsFinite(m.Y) ||
                m.Z is double z && !double.IsFinite(z))
                throw new InvalidOperationException($"Điểm giữ tại {m.Station} m thiếu tọa độ hoặc cao độ hợp lệ.");
        if (s.VertexHandle == "" && s.Vertices.Length == 0 && s.LabelSet == "") return;
        if (!long.TryParse(s.VertexHandle, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out long handle)
            || handle <= 0 || s.Vertices.Length < 2 || Empty(s.LabelSet))
            throw new InvalidOperationException("Khi dựng tim cần handle đường đỉnh, đủ PI và bộ nhãn; để trống cả ba nếu chỉ đọc.");
        for (int i = 0; i < s.Vertices.Length; i++)
        {
            var p = s.Vertices[i];
            if (p is null || !double.IsFinite(p.X) || !double.IsFinite(p.Y) || !double.IsFinite(p.Radius) ||
                !double.IsFinite(p.Ls) || p.Radius < 0 || p.Ls < 0 || (p.Radius == 0 && p.Ls != 0) ||
                ((i == 0 || i == s.Vertices.Length - 1) && p.Radius != 0))
                throw new InvalidOperationException($"PI {i + 1}: kiểm tra XY, R, Ls; đầu và cuối phải có R = Ls = 0.");
        }
    }

    public static double[] RequiredStations(RouteSpec r, double start, double end)
    {
        if (!double.IsFinite(start) || !double.IsFinite(end) || start >= end ||
            r.Axis.StartStation is not double expected || !(Math.Abs(start - expected) <= r.Axis.XYTolerance))
            throw new InvalidOperationException($"Sai lý trình đầu hoặc cuối tim: {start}–{end} m.");
        var required = new SortedSet<double>(r.Axis.Stations);
        foreach (var mark in r.Axis.Marks) required.Add(mark.Station);
        foreach (var span in r.Exclusions.Concat(r.Shared))
        {
            if (span is null || !(span.End > span.Start)) throw new InvalidOperationException("Sai ranh đoạn chung hoặc loại trừ.");
            required.Add(span.Start);
            required.Add(span.End);
        }
        foreach (var station in required)
            if (!double.IsFinite(station) || station < start || station > end)
                throw new InvalidOperationException($"Mốc {station} m ngoài phạm vi tim {start}–{end} m.");
        return required.ToArray();
    }

    public static void CheckMarks(AxisSpec s, Ground[] samples)
    {
        var byStation = samples.ToDictionary(g => g.Station);
        foreach (var mark in s.Marks)
        {
            if (!byStation.TryGetValue(mark.Station, out var p) ||
                !(double.Hypot(p.X - mark.X, p.Y - mark.Y) <= s.XYTolerance))
                throw new InvalidOperationException($"Thiếu mẫu hoặc sai tọa độ điểm giữ tại {mark.Station} m.");
            if (mark.Z is double z && !(Math.Abs(p.Z - z) <= s.ZTolerance))
                throw new InvalidOperationException($"Sai cao độ TIN tại {p.Station} m: {p.Z} khác {z} m ({s.VerticalDatum}).");
        }
    }

    public static void CheckGeometry(Bend[] bends, double start, double end, AxisLimits limits)
    {
        const double epsilon = 1e-6; // Sai số số học cùng mức RoadAudit, không thay dung sai dự án.
        var errors = new List<string>();
        double previous = start;
        void Straight(double to)
        {
            if (to - previous > limits.MaxStraight + epsilon)
                errors.Add($"Đoạn thẳng {previous}–{to} m dài hơn {limits.MaxStraight} m.");
        }
        foreach (var c in bends)
        {
            string at = $"Cong tại {c.Start} m";
            Straight(c.Start);
            if (!(c.Start >= previous - epsilon && c.End > c.Start && c.End <= end + epsilon))
                errors.Add($"{at}: chồng cong hoặc vượt phạm vi tuyến.");
            if (!double.IsFinite(c.Radius) || c.Radius <= 0 || c.Radius + epsilon < limits.MinRadius)
                errors.Add($"{at}: R = {c.Radius} m, yêu cầu tối thiểu {limits.MinRadius} m.");
            double ls = Math.Min(c.InLength, c.OutLength);
            if (!double.IsFinite(ls) || ls < 0 || ls + epsilon < limits.MinTransition)
                errors.Add($"{at}: chuyển tiếp {c.InLength}/{c.OutLength} m, tối thiểu {limits.MinTransition} m mỗi bên.");
            double arc = c.End - c.Start - c.InLength - c.OutLength;
            if (!double.IsFinite(arc) || arc <= 0 || arc + epsilon < limits.MinArc)
                errors.Add($"{at}: cung tròn {arc} m, tối thiểu {limits.MinArc} m.");
            previous = c.End;
        }
        Straight(end);
        if (errors.Count != 0) throw new InvalidOperationException(string.Join("; ", errors));
    }

    public static void Compare(AxisSpec s, AxisData saved, AxisData current)
    {
        if (saved.Ground.Length != current.Ground.Length || saved.Curves.Length != current.Curves.Length || current.Ground.Length < 2)
            throw new InvalidOperationException("Sai số lượng mẫu tim hoặc đường cong sau khi mở lại.");
        bool Near(double a, double b) => Math.Abs(a - b) <= s.XYTolerance;
        foreach (var (a, b) in saved.Ground.Zip(current.Ground))
            if (!Near(a.Station, b.Station) || !(double.Hypot(a.X - b.X, a.Y - b.Y) <= s.XYTolerance) ||
                !(Math.Abs(a.Z - b.Z) <= s.ZTolerance))
                throw new InvalidOperationException($"Mẫu tim/TIN thay đổi tại {a.Station} m.");
        foreach (var (a, b) in saved.Curves.Zip(current.Curves))
            if (a.Right != b.Right || !Near(a.Start, b.Start) || !Near(a.End, b.End) || !Near(a.Radius, b.Radius) ||
                !Near(a.InLength, b.InLength) || !Near(a.OutLength, b.OutLength))
                throw new InvalidOperationException($"Khác hướng, lý trình, R hoặc chuyển tiếp tại {a.Start} m.");
    }
}
