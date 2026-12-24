using System.Text.Json;
using System.Text.RegularExpressions;

namespace MyFirstProject.Shared.Cad.Rebar2D;

internal sealed record Bar(string Member, string Mark, string Kind, int Diameter, int Count, int Members, double LengthMm)
{
    public long TotalCount => (long)Count * Members;
    public double TotalM => TotalCount * LengthMm / 1000.0;
    public double KgPerM => Math.PI * Diameter * Diameter * 7850.0 / 4_000_000;
    public double WeightKg => TotalM * KgPerM;

    public void Validate()
    {
        static bool Valid(string text) => !string.IsNullOrWhiteSpace(text) && text.Length <= 24 &&
            Regex.IsMatch(text, @"\A[\p{L}\p{M}0-9 _./()+-]+\z");
        if (!Valid(Member) || !Valid(Mark) || !Valid(Kind))
            throw new ArgumentException("Nhập tên cấu kiện và số hiệu (tối đa 24 ký tự, không dùng mã định dạng CAD).");
        if (Diameter is < 1 or > 100 || Count is < 1 or > 5000 || Members is < 1 or > 100000 ||
            !double.IsFinite(LengthMm) || LengthMm is <= 0 or > 10_000_000)
            throw new ArgumentException("Kiểm tra đường kính, số lượng và chiều dài thanh (mm).");
    }
}

// Một bộ có nhiều hình chiếu nhưng chỉ một mã. Không suy diễn khối lượng từ số hình vẽ.
internal sealed record BarSet(Guid Id, Bar[] Bars)
{
    private static readonly JsonSerializerOptions Json = new() { IgnoreReadOnlyProperties = true };

    public void Validate()
    {
        if (Id == Guid.Empty || Bars is not { Length: 1 or 3 } || Bars.Any(x => x is null))
            throw new ArgumentException("Thiếu dữ liệu nhóm thép.");
        foreach (var bar in Bars) bar.Validate();
    }

    public string Encode()
    {
        Validate();
        return JsonSerializer.Serialize(this, Json);
    }

    public static BarSet Decode(string text)
    {
        try
        {
            var result = JsonSerializer.Deserialize<BarSet>(text, Json) ?? throw new JsonException();
            result.Validate();
            return result;
        }
        catch (JsonException e) { throw new ArgumentException("Dữ liệu cốt thép không đọc được.", e); }
    }
}

internal static class Schedule
{
    public static Bar[] Collect(IEnumerable<BarSet> sets)
    {
        var unique = new Dictionary<Guid, Bar[]>();
        foreach (var set in sets)
        {
            set.Validate();
            if (!unique.TryAdd(set.Id, set.Bars) && !unique[set.Id].SequenceEqual(set.Bars))
                throw new ArgumentException("Cùng mã nhóm nhưng khác thông số. Hãy kiểm tra lại các hình chiếu.");
        }
        // Tách hàng nếu cùng số hiệu nhưng khác chiều dài, đường kính hoặc SL/CK.
        return unique.Values.SelectMany(x => x)
            .GroupBy(b => b with { Members = 1 })
            .Select(g => g.Key with { Members = g.Sum(b => b.Members) })
            .OrderBy(b => b.Member).ThenBy(b => b.Mark).ThenBy(b => b.Diameter).ThenBy(b => b.LengthMm).ToArray();
    }
    public static List<string[]> TableRows(Bar[] bars, bool byDiameter)
    {
        var result = new List<string[]>
        {
            new[] { "BẢNG THỐNG KÊ CỐT THÉP" },
            new[] { "Cấu kiện", "Số hiệu", "Vị trí", "Ø (mm)", "L thanh (mm)", "SL/CK", "Số CK", "Tổng SL", "Dài (m)", "kg/m", "KL (kg)" }
        };
        foreach (var b in bars)
            result.Add([b.Member, b.Mark, b.Kind, $"{b.Diameter}", $"{b.LengthMm:0.###}", $"{b.Count}", $"{b.Members}",
                $"{b.TotalCount}", $"{b.TotalM:0.000}", $"{b.KgPerM:0.000}", $"{b.WeightKg:0.00}"]);
        static string[] Total(string title, IEnumerable<Bar> group) =>
            [title, "", "", "", "", "", "", $"{group.Sum(x => x.TotalCount)}", $"{group.Sum(x => x.TotalM):0.000}", "", $"{group.Sum(x => x.WeightKg):0.00}"];
        if (byDiameter)
            foreach (var g in bars.GroupBy(b => b.Diameter).OrderBy(g => g.Key)) result.Add(Total($"Tổng Ø{g.Key}", g));
        result.Add(Total("TỔNG CỘNG", bars));
        return result;
    }
}
