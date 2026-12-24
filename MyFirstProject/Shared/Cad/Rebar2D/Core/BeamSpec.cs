namespace MyFirstProject.Shared.Cad.Rebar2D;

// Tất cả số đo hình học trong lõi đều bằng mm. Hai đầu luôn có thanh.
internal readonly record struct Distribution(int Count, double Pitch)
{
    public double At(int index) => index * Pitch;

    public static Distribution ByStep(double span, double maximum, int diameter)
    {
        if (!double.IsFinite(maximum) || maximum <= 0 || !double.IsFinite(span) || span <= 0)
            throw new ArgumentException("Phạm vi rải và bước lớn nhất phải dương.");
        // Bỏ nhiễu dưới 1 phần triệu mm do trừ hai tọa độ lớn.
        double gaps = Math.Max(1, Math.Ceiling((span - 1e-6) / maximum));
        if (gaps >= 5000) throw new ArgumentException("Vượt giới hạn 5.000 thanh mỗi dãy.");
        return ByCount(span, (int)gaps + 1, diameter);
    }

    public static Distribution ByCount(double span, int count, int diameter)
    {
        if (count is < 2 or > 5000 || diameter <= 0 || !double.IsFinite(span) || span <= 0)
            throw new ArgumentException("Kiểm tra phạm vi, đường kính và số thanh (2–5.000).");
        double pitch = span / (count - 1);
        if (pitch + 1e-6 < diameter) throw new ArgumentException("Các thanh chồng nhau. Giảm số thanh hoặc tăng phạm vi rải.");
        return new(count, pitch);
    }
}

internal sealed record BarRow(double Offset, Distribution Along);
internal sealed record BeamLayout(BarRow Top, BarRow Bottom, double StirrupOffset, Distribution Stirrups, Bar[] Bars);

internal sealed record BeamSpec(int Width = 300, int Height = 500, int Length = 6000, int Cover = 25,
    int TopCount = 2, int TopDia = 16, int BottomCount = 3, int BottomDia = 20,
    int TieDia = 8, int MaxStep = 150, int TieExtra = 0, int TopExtra = 0, int BottomExtra = 0)
{
    public BeamLayout Layout(string name, int members)
    {
        if (Cover <= 0 || Width <= 0 || Height <= 0 || Length <= 0 || TieDia <= 0 ||
            Width > 100000 || Height > 100000 || Length > 1000000 || Cover > 10000 ||
            TopDia is < 1 or > 100 || BottomDia is < 1 or > 100 || TieDia > 100)
            throw new ArgumentException("Kiểm tra kích thước, đường kính và lớp bảo vệ.");
        if (TopExtra < 0 || BottomExtra < 0 || TieExtra < 0)
            throw new ArgumentException("Chiều dài cộng thêm phải không âm.");
        double t = Cover + TieDia / 2.0;
        int inside = Cover + TieDia;
        if (Height < 2 * inside + TopDia + BottomDia || Length <= 2 * inside || Width <= 2 * inside)
            throw new ArgumentException("Không đủ chỗ cho lớp bảo vệ, đai và hai lớp thép chủ.");
        BarRow Row(int count, int diameter)
        {
            double offset = inside + diameter / 2.0;
            return new(offset, Distribution.ByCount(Width - 2 * offset, count, diameter));
        }
        var top = Row(TopCount, TopDia);
        var bottom = Row(BottomCount, BottomDia);
        var ties = Distribution.ByStep(Length - 2 * t, MaxStep, TieDia);
        double straight = Length - 2.0 * Cover;
        Bar[] bars = [
            new(name, "01", "Trên", TopDia, TopCount, members, straight + TopExtra),
            new(name, "02", "Dưới", BottomDia, BottomCount, members, straight + BottomExtra),
            new(name, "03", "Đai", TieDia, ties.Count, members, 2 * (Width + Height - 4 * t) + TieExtra)
        ];
        foreach (var bar in bars) bar.Validate();
        return new(top, bottom, t, ties, bars);
    }
}
