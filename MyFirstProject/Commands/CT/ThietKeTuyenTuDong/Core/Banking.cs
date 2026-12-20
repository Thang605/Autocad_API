namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

// Bề rộng tổng từng bên (m), dốc (%) từ tim ra mép: dương khi mép cao hơn tim.
internal sealed record BankSection(double LeftWidth, double RightWidth, double LeftPercent, double RightPercent);

// Right = true: cong phải. Hai cờ biên R bắt buộc. Before/After (m) là phần vuốt
// ngoài Bend, không tính lại chiều dài chuyển tiếp đã nằm trong Bend.Start..End.
internal sealed record BankRow(string Standard, int Speed, double MinRadius, bool IncludeMin,
    double MaxRadius, bool IncludeMax, bool Right, double Before, double After, BankSection Full);

internal sealed record BankSpec
{
    public string Version { get; init; } = "";
    public string Pivot { get; init; } = "";
    public BankSection? Normal { get; init; }
    public BankRow[] Rows { get; init; } = [];

    public static BankSpec Example() => new()
    {
        Version = "Bảng thử 01", Pivot = "Tim", Normal = new(3, 3, -2, -2),
        Rows = [new("THỬ", 50, 100, true, 300, false, true, 10, 8, new(3, 3.5, 4, -4)),
                new("THỬ", 50, 100, true, 300, false, false, 10, 8, new(3.5, 3, -4, 4))]
    };
}

internal static class Banking
{
    public static BankPoint[] Calculate(BankSpec spec, AxisData axis, string standard, int speed)
    {
        if (spec is null || string.IsNullOrWhiteSpace(spec.Version) || string.IsNullOrWhiteSpace(standard) || speed <= 0)
            throw new InvalidOperationException("Thiếu phiên bản bảng, tiêu chuẩn hoặc tốc độ thiết kế.");
        if (spec.Pivot != "Tim") throw new InvalidOperationException("Phải khai báo trục quay siêu cao là Tim.");
        var normal = spec.Normal ?? throw new InvalidOperationException("Thiếu mặt cắt thông thường.");
        Validate(normal, "Mặt cắt thông thường");
        if (axis?.Ground is not { Length: >= 2 } g || axis.Curves is null || axis.Curves.Any(b => b is null))
            throw new InvalidOperationException("Thiếu mốc lý trình hoặc dữ liệu cong nằm.");
        for (int i = 0; i < g.Length; i++)
            if (g[i] is null || !double.IsFinite(g[i].Station) || i > 0 && g[i].Station <= g[i - 1].Station)
                throw new InvalidOperationException($"Mẫu tim thứ {i + 1}: lý trình không hợp lệ hoặc không tăng.");
        if (spec.Rows is null) throw new InvalidOperationException("Thiếu bảng siêu cao.");
        foreach (var row in spec.Rows) ValidateRow(row, normal);

        var result = new List<BankPoint> { At(g[0].Station, normal) };
        foreach (var bend in axis.Curves.OrderBy(b => b.Start))
        {
            var row = Lookup(spec.Rows, bend, standard, speed);
            double start = bend.Start - row.Before, end = bend.End + row.After;
            double fullIn = bend.Start + bend.InLength, fullOut = bend.End - bend.OutLength;
            if (start < g[0].Station || end > g[^1].Station)
                throw new InvalidOperationException($"Vuốt {start}–{end} ngoài phạm vi tuyến.");
            if (start < result[^1].Station)
                throw new InvalidOperationException($"Vuốt từ {start} chồng đoạn trước kết thúc tại {result[^1].Station}.");
            if (fullIn > fullOut || row.Full != normal && (fullIn <= start || end <= fullOut))
                throw new InvalidOperationException($"Tại {bend.Start}: chuyển tiếp chồng nhau hoặc thiếu chiều dài vuốt vào/ra.");

            Add(At(start, normal));
            if (start < bend.Start && bend.Start < fullIn)
                Add(Interpolate(bend.Start, start, fullIn, normal, row.Full));
            Add(At(fullIn, row.Full));
            Add(At(fullOut, row.Full));
            if (fullOut < bend.End && bend.End < end)
                Add(Interpolate(bend.End, fullOut, end, row.Full, normal));
            Add(At(end, normal));
        }
        Add(At(g[^1].Station, normal));
        return result.ToArray();

        void Add(BankPoint p)
        {
            if (p != result[^1]) result.Add(p);
        }
    }

    static BankRow Lookup(BankRow[] rows, Bend b, string standard, int speed)
    {
        if (!double.IsFinite(b.Start) || !double.IsFinite(b.End) || b.End <= b.Start ||
            !double.IsFinite(b.Radius) || b.Radius <= 0 || !double.IsFinite(b.InLength) || b.InLength < 0 ||
            !double.IsFinite(b.OutLength) || b.OutLength < 0 || b.InLength + b.OutLength > b.End - b.Start)
            throw new InvalidOperationException($"Tại {b.Start}: kiểm tra lý trình, R và hai chuyển tiếp.");
        var hits = rows.Where(r => r.Standard == standard && r.Speed == speed && r.Right == b.Right &&
            (b.Radius > r.MinRadius || r.IncludeMin && b.Radius == r.MinRadius) &&
            (b.Radius < r.MaxRadius || r.IncludeMax && b.Radius == r.MaxRadius)).ToArray();
        if (hits.Length != 1)
            throw new InvalidOperationException($"Tại {b.Start}: {standard}, V={speed}, R={b.Radius}, " +
                $"cong {(b.Right ? "phải" : "trái")} khớp {hits.Length} dòng; cần đúng một dòng siêu cao.");
        return hits[0];
    }

    static void ValidateRow(BankRow r, BankSection normal)
    {
        if (r is null || string.IsNullOrWhiteSpace(r.Standard) || r.Speed <= 0 ||
            !double.IsFinite(r.MinRadius) || r.MinRadius < 0 || !double.IsFinite(r.MaxRadius) ||
            r.MaxRadius <= 0 || r.MaxRadius < r.MinRadius || r.MaxRadius == r.MinRadius && !(r.IncludeMin && r.IncludeMax) ||
            !double.IsFinite(r.Before) || !double.IsFinite(r.After) || r.Before < 0 || r.After < 0)
            throw new InvalidOperationException("Dòng siêu cao thiếu tiêu chuẩn, sai tốc độ, khoảng R hoặc chiều dài vuốt.");
        var label = $"{r.Standard}, V={r.Speed}, R={r.MinRadius}–{r.MaxRadius}";
        Validate(r.Full, label);
        if (r.Full.LeftWidth < normal.LeftWidth || r.Full.RightWidth < normal.RightWidth)
            throw new InvalidOperationException($"{label}: bề rộng mở rộng nhỏ hơn mặt cắt thông thường.");
        // Không đổi dốc vẫn có thể mở rộng. Khi đặt siêu cao, mép ngoài lên, mép trong xuống.
        if (r.Full.LeftPercent == normal.LeftPercent && r.Full.RightPercent == normal.RightPercent) return;
        double outside = r.Right ? r.Full.LeftPercent : r.Full.RightPercent;
        double inside = r.Right ? r.Full.RightPercent : r.Full.LeftPercent;
        if (outside <= 0 || inside >= 0)
            throw new InvalidOperationException($"{label}: dốc hai phía không phù hợp hướng cong {(r.Right ? "phải" : "trái")}.");
    }

    static void Validate(BankSection s, string label)
    {
        if (s is null || !double.IsFinite(s.LeftWidth) || !double.IsFinite(s.RightWidth) ||
            s.LeftWidth <= 0 || s.RightWidth <= 0 || !double.IsFinite(s.LeftPercent) || !double.IsFinite(s.RightPercent))
            throw new InvalidOperationException($"{label}: kiểm tra bề rộng và độ dốc cả hai bên.");
    }

    static BankPoint At(double station, BankSection s) =>
        new(station, s.LeftWidth, s.RightWidth, s.LeftPercent, s.RightPercent);

    static BankPoint Interpolate(double station, double from, double to, BankSection a, BankSection b)
    {
        double t = (station - from) / (to - from);
        double Mix(double x, double y) => x * (1 - t) + y * t;
        var s = new BankSection(Mix(a.LeftWidth, b.LeftWidth), Mix(a.RightWidth, b.RightWidth),
            Mix(a.LeftPercent, b.LeftPercent), Mix(a.RightPercent, b.RightPercent));
        Validate(s, $"Vuốt tại {station}");
        return At(station, s);
    }
}
