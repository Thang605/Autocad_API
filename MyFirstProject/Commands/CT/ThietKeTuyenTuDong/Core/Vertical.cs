namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal sealed record VerticalSpec
{
    public string Profile { get; init; } = "";
    // true: đủ PVI, chỉ kiểm. false: chèn đỉnh giữa các khóa. Bắt buộc khóa hai đầu EG.
    public bool? Complete { get; init; }
    // Tăng theo lý trình (m). Z tại giao hai tiếp tuyến, Length là toàn chiều dài cong (m), hai đầu = 0.
    public GradePoint[] Locked { get; init; } = [];
    public Control[] Controls { get; init; } = []; // Khống chế Z thực, bổ sung cho kết quả thủy văn.
    public double? MinGradePercent { get; init; } // Dốc có dấu (%) theo chiều tăng lý trình.
    public double? MaxGradePercent { get; init; }

    // Chỉ khi tìm: lưới từ đầu tuyến + i*StationStep, Z tuyệt đối từ MinZ + j*ZStep <= MaxZ (m).
    public double? StationStep { get; init; }
    public double? MinZ { get; init; }
    public double? MaxZ { get; init; }
    public double? ZStep { get; init; }
    public double? CurveLength { get; init; } // Chiều dài toàn cong đối xứng (m) cho từng đỉnh thêm.

    public static VerticalSpec Example() => new()
    {
        Profile = "Đường đỏ minh họa", Complete = false,
        Locked = [new(0, 10, 0), new(300, 11, 40), new(600, 10, 0)],
        Controls = [new(150, 10.6, 11.5, "Điểm thử")],
        MinGradePercent = -4, MaxGradePercent = 4, StationStep = 100,
        MinZ = 9, MaxZ = 12, ZStep = 0.25, CurveLength = 40
    };
}

internal static class Vertical
{
    // Chỉ bù sai số số học, không phải dung sai nghiệm thu công trình.
    private const double Eps = 1e-10;

    public static GradePoint[] Solve(VerticalSpec spec, Ground[] ground, Control[] controls)
    {
        if (spec is null || string.IsNullOrWhiteSpace(spec.Profile) || spec.Complete is null)
            throw new InvalidOperationException("Nhập tên đường đỏ (Profile) và xác nhận đã đủ PVI hay chưa (Complete).");
        if (!Finite(spec.MinGradePercent) || !Finite(spec.MaxGradePercent) || spec.MinGradePercent > spec.MaxGradePercent)
            throw new InvalidOperationException("Cần hai giới hạn dốc hữu hạn, đúng thứ tự và có dấu (%).");
        if (spec.StationStep is { } ds && !double.IsFinite(ds) || spec.ZStep is { } dz && !double.IsFinite(dz) ||
            spec.MinZ is { } min && !double.IsFinite(min) || spec.MaxZ is { } maxZ && !double.IsFinite(maxZ) ||
            spec.CurveLength is { } length && !double.IsFinite(length))
            throw new InvalidOperationException("Thông số lưới và cong đứng đã nhập phải hữu hạn.");
        CheckGround(ground);
        CheckPoints(spec.Locked, spec);
        var first = spec.Locked[0];
        var last = spec.Locked[^1];
        if (first.Station != ground[0].Station || last.Station != ground[^1].Station)
            throw new InvalidOperationException($"Khóa PVI đúng hai đầu EG: {ground[0].Station} và {ground[^1].Station} m.");
        if (controls is null || spec.Controls is null)
            throw new InvalidOperationException("Thiếu danh sách khống chế đường đỏ.");
        Control[] all = [.. spec.Controls, .. controls];
        foreach (var c in all)
        {
            if (c is null || string.IsNullOrWhiteSpace(c.Name))
                throw new InvalidOperationException("Thiếu điểm hoặc tên điểm khống chế đường đỏ.");
            if (!double.IsFinite(c.Station) || c.Station < first.Station || c.Station > last.Station ||
                !double.IsFinite(c.MinZ) || c.MaxZ is double max && (!double.IsFinite(max) || max < c.MinZ))
                throw new InvalidOperationException($"Khống chế {c.Name} tại {c.Station} m: sai phạm vi lý trình hoặc giới hạn Z.");
            if (c.Station == first.Station) CheckControl(c, first.Z);
            if (c.Station == last.Station) CheckControl(c, last.Z);
        }
        var points = spec.Complete.Value ? spec.Locked.ToArray() : VerticalGrid.Search(spec, ground, all);
        if (!spec.Complete.Value) CheckPoints(points, spec);
        foreach (var c in all) CheckControl(c, At(points, c.Station));
        return points;
    }

    public static double Elevation(GradePoint[] points, double station)
    {
        CheckPoints(points, null);
        if (!double.IsFinite(station) || station < points[0].Station || station > points[^1].Station)
            throw new InvalidOperationException($"Lý trình {station} m ngoài đường đỏ hoặc không hữu hạn; không ngoại suy.");
        return At(points, station);
    }

    private static bool Finite(double? x) => x is double v && double.IsFinite(v);

    private static void CheckGround(Ground[] ground)
    {
        if (ground is not { Length: >= 2 })
            throw new InvalidOperationException("Cần ít nhất hai mẫu địa hình EG.");
        for (int i = 0; i < ground.Length; ++i)
        {
            var g = ground[i];
            if (g is null || !double.IsFinite(g.Station) || !double.IsFinite(g.Z) ||
                !double.IsFinite(g.X) || !double.IsFinite(g.Y) || i > 0 && g.Station <= ground[i - 1].Station)
                throw new InvalidOperationException($"Mẫu EG thứ {i + 1}: cần lý trình tăng, tọa độ và cao độ hữu hạn.");
        }
    }

    private static void CheckPoints(GradePoint[] points, VerticalSpec? spec)
    {
        if (points is not { Length: >= 2 })
            throw new InvalidOperationException("Cần PVI khóa ở đầu và cuối tuyến.");
        for (int i = 0; i < points.Length; ++i)
        {
            var b = points[i];
            if (b is null || !double.IsFinite(b.Station) || !double.IsFinite(b.Z) || !double.IsFinite(b.Length))
                throw new InvalidOperationException($"PVI thứ {i + 1}: cần lý trình, Z và chiều dài cong hữu hạn.");
            if (i == 0 || i == points.Length - 1)
            {
                if (b.Length != 0) throw new InvalidOperationException($"PVI đầu/cuối tại {b.Station} m phải có Length = 0.");
            }
            else if (b.Length <= 0 || !(Begin(b) < b.Station && End(b) > b.Station))
                throw new InvalidOperationException($"Chiều dài cong đứng tại {b.Station} m phải dương và đủ độ chính xác.");
            if (i == 0) continue;
            var a = points[i - 1];
            if (b.Station <= a.Station || !double.IsFinite(b.Station - points[0].Station))
                throw new InvalidOperationException($"Lý trình PVI phải tăng, phạm vi hữu hạn tại {b.Station} m.");
            if (Overlaps(End(a), Begin(b)))
                throw new InvalidOperationException($"Cong đứng chồng lấn hoặc vượt phạm vi giữa {a.Station} và {b.Station} m.");
            double percent = Slope(a, b) * 100;
            // Mọi tổ hợp dốc hợp lệ đều có dốc trung bình giữa hai khóa nằm trong cùng giới hạn.
            if (!double.IsFinite(percent) || spec is not null && !Allowed(spec, percent))
                throw new InvalidOperationException($"Dốc {percent}% từ {a.Station} đến {b.Station} m không hợp lệ; kiểm tra khóa và giới hạn dốc.");
        }
    }

    internal static bool Allowed(VerticalSpec spec, double percent) => double.IsFinite(percent) &&
        percent >= spec.MinGradePercent - Eps && percent <= spec.MaxGradePercent + Eps;

    internal static bool Meets(Control c, double z) => z >= c.MinZ - Eps && (c.MaxZ is null || z <= c.MaxZ + Eps);

    private static void CheckControl(Control c, double z)
    {
        if (!Meets(c, z))
            throw new InvalidOperationException($"{c.Name} tại {c.Station} m: Z thực {z} m, cần Z ≥ {c.MinZ} m" +
                (c.MaxZ is double max ? $" và Z ≤ {max} m." : "."));
    }

    // Hai biên tính độc lập có thể lệch vài đơn vị biểu diễn cuối (ULP).
    // Không làm tròn lý trình, không dịch PVI hoặc áp dung sai thi công.
    internal static bool Overlaps(double end, double begin) => end > begin &&
        (!double.IsFinite(end) || !double.IsFinite(begin) || Math.BitDecrement(Math.BitDecrement(end)) > begin);

    internal static double Begin(GradePoint p) => p.Station - p.Length / 2;
    internal static double End(GradePoint p) => p.Station + p.Length / 2;
    internal static double Slope(GradePoint a, GradePoint b) => (b.Z - a.Z) / (b.Station - a.Station);

    private static double At(GradePoint[] p, double s)
    {
        if (s == p[0].Station) return p[0].Z;
        if (s == p[^1].Station) return p[^1].Z;
        int lo = 0, hi = p.Length - 1;
        while (hi - lo > 1)
        {
            int mid = lo + (hi - lo) / 2;
            if (p[mid].Station <= s) lo = mid; else hi = mid;
        }
        var a = p[lo];
        var b = p[hi];
        double grade = Slope(a, b);
        // Cùng quy ước với lưới: nếu biên tiếp giáp lệch do làm tròn, cong bên phải nhận điểm chung.
        if (s >= Begin(b)) return Height(b, grade, Slope(b, p[hi + 1]), s);
        if (s < End(a)) return Height(a, Slope(p[lo - 1], a), grade, s);
        return Height(a, grade, grade, s);
    }

    // Trên cong: Z tiếp tuyến vào + (i_ra - i_vào) * x² / (2L), x tính từ đầu cong.
    internal static double Height(GradePoint p, double incoming, double outgoing, double station)
    {
        double z = p.Z + incoming * (station - p.Station);
        if (incoming != outgoing)
        {
            double x = station - Begin(p);
            z += (outgoing - incoming) * (x / p.Length) * (x / 2);
        }
        return double.IsFinite(z) ? z : throw new InvalidOperationException($"Tràn số khi tính cao độ tại {station} m.");
    }
}
