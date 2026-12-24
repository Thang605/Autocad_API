using System.Globalization;

namespace MyFirstProject.Shared.Cad;

/// <summary>Tính toán phẳng độc lập với AutoCAD. Độ dài theo đơn vị bản vẽ trừ khi ghi rõ.</summary>
internal static class QuickDraftMath
{
    public const double Eps = 1e-7;

    public static double[] Offsets(string input)
    {
        string[] steps = input.Split(';', StringSplitOptions.TrimEntries);
        if (steps.Length > 200) throw new ArgumentException("Tối đa 200 bước offset.");
        double[] result = new double[steps.Length];
        double sum = 0;
        for (int i = 0; i < steps.Length; ++i)
        {
            if (!double.TryParse(steps[i].Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out double d) || !double.IsFinite(d) || d <= Eps || sum + d > 1e9)
                throw new ArgumentException($"Bước {i + 1} không hợp lệ. Dùng số dương, cách nhau bởi ; (ví dụ 1;0,5;2).");
            result[i] = sum += d;
        }
        return result;
    }

    public static double[] Stations(IEnumerable<double> values)
    {
        List<double> sorted = [];
        foreach (double v in values.Order())
            if (sorted.Count == 0 || v - sorted[^1] > Eps) sorted.Add(v);
        return sorted.ToArray();
    }

    public static (double X, double Y) Slope(double run, double percent, bool left) =>
        (left ? -run : run, run * percent / 100);

    public static string Level(double datum, double y, double y0, double factor, int decimals)
    {
        double value = Math.Round(datum + (y - y0) * factor, decimals, MidpointRounding.AwayFromZero);
        return (value == 0 ? "±" : value < 0 ? "-" : "+") + Math.Abs(value).ToString("F" + decimals, CultureInfo.InvariantCulture);
    }

    public static (double X, double Y)[] Bars(double width, double height, double cover, double tie, double dia, int count)
    {
        double inset = cover + tie + dia / 2;
        if (count is < 2 or > 100 || width - 2 * inset <= (count - 1) * dia || height - 2 * inset <= dia)
            throw new ArgumentException("Không đủ chỗ cho hai hàng thép. Kiểm tra tiết diện, lớp bảo vệ, đường kính và số thanh.");
        return (from y in new[] {inset, height - inset} from i in Enumerable.Range(0, count)
                select (inset + (width - 2 * inset) * i / (count - 1), y)).ToArray();
    }

    public static int Ticks(double length, double step, bool closed)
    {
        double n = length / step;
        if (!double.IsFinite(n) || length <= Eps || step <= Eps || n >= 10000)
            throw new ArgumentException("Kiểm tra chiều dài và bước rải: tối đa 10.000 vạch.");
        return closed ? Math.Max(1, (int)Math.Ceiling(n - 1e-9)) : 1 + (int)Math.Floor(n + 1e-9);
    }

    public static double ScaleFromName(string style, double dimScale)
    {
        string name = style.StartsWith("T27_", StringComparison.OrdinalIgnoreCase) ? style[4..] : style;
        if (name.StartsWith("1-", StringComparison.Ordinal) && int.TryParse(name[2..], out int n) && n > 0) return n;
        return dimScale > 0 ? dimScale * 1000 : 1000;
    }

    public static bool InPlane(double z, double minZ, double maxZ) =>
        Math.Abs(z - minZ) <= Eps && Math.Abs(z - maxZ) <= Eps;

    public static double PresentationRatio(double sourceScale, double targetScale) => targetScale / sourceScale;

    public static double DetailFactor(double original, double zoom) => original / zoom;
}
