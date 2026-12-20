using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace MyFirstProject.Commands.CT.TongHopDataShortcuts;

internal readonly record struct ShortcutVertex(double X, double Y, double Z);

// Một bộ tích lũy cho mỗi nhóm cọc hoặc mặt TIN, không giữ lưới hay đối tượng Civil.
internal sealed class ShortcutGeometry
{
    private readonly uint[] _sum = new uint[SHA256.HashSizeInBytes / sizeof(uint)];
    private int _count;

    private static long Snap(double metres)
    {
        // Lưới 1e-5 m của đối soát DREF. Hai phía ranh giới làm tròn có thể khác ô.
        double ticks = Math.Round(metres * 100_000, MidpointRounding.AwayFromZero);
        if (!double.IsFinite(ticks) || Math.Abs(ticks) >= long.MaxValue)
            throw new InvalidDataException("Tọa độ hoặc lý trình không hợp lệ khi đối soát hình học.");
        return (long)ticks;
    }

    private static (long X, long Y, long Z) Snap(ShortcutVertex point) =>
        (Snap(point.X), Snap(point.Y), Snap(point.Z));

    internal void AddSampleLine(double station, IReadOnlyList<ShortcutVertex> vertices)
    {
        if (vertices.Count < 2) throw new InvalidDataException("Cọc thiếu đỉnh khi đối soát hình học.");
        var points = vertices.Select(Snap).ToArray();
        // Chỉ đảo chiều toàn cọc; không sắp xếp tùy ý làm mất liên kết giữa các đỉnh gãy.
        if (points[0].CompareTo(points[^1]) > 0) Array.Reverse(points);
        var data = new long[1 + 3 * points.Length];
        data[0] = Snap(station);
        for (int i = 0; i < points.Length; i++)
            (data[3 * i + 1], data[3 * i + 2], data[3 * i + 3]) = points[i];
        Add(data);
    }

    internal void AddTriangle(ShortcutVertex a, ShortcutVertex b, ShortcutVertex c)
    {
        // Băm cả bộ ba XYZ để giữ thông tin cạnh, không băm các đỉnh rời.
        Span<(long X, long Y, long Z)> points = [Snap(a), Snap(b), Snap(c)];
        points.Sort();
        var (p, q, r) = (points[0], points[1], points[2]);
        Add([p.X, p.Y, p.Z, q.X, q.Y, q.Z, r.X, r.Y, r.Z]);
    }

    private void Add(ReadOnlySpan<long> data)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(MemoryMarshal.AsBytes(data), digest);
        var words = MemoryMarshal.Cast<byte, uint>(digest);
        // Cộng theo modulo 2^32: bất biến thứ tự, không triệt tiêu cặp trùng như XOR.
        for (int i = 0; i < _sum.Length; i++) _sum[i] = unchecked(_sum[i] + words[i]);
        _count++;
    }

    internal double[] Signature()
    {
        if (_count == 0) throw new InvalidDataException("Thiếu hình học cọc hoặc tam giác TIN hiển thị.");
        // Mỗi uint biểu diễn chính xác trong double và truyền được qua JSON.
        return [_count, .. _sum.Select(word => (double)word)];
    }
}
