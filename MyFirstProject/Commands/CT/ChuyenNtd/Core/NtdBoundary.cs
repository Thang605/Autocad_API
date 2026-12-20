using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MyFirstProject.Commands.CT.ChuyenNtd;

internal static class NtdBoundary
{
    private const double Margin = 0.05; // m ngoài điểm đo, kể cả hai đầu tuyến
    internal readonly record struct Knot(double X, double Y, double Station, double Heading, double Turn,
        double Left, double Right);

    public static double[][] Create(List<Knot> knots, List<double[]> points, CancellationToken token)
    {
        FillWidths(knots);
        List<double[]> ring = Side(knots, -1, token);
        List<double[]> right = Side(knots, 1, token);
        right.Reverse();
        ring.AddRange(right);
        Verify(ring, points, token);
        return ring.ToArray();
    }

    // Nội suy bề rộng tới từng đỉnh tim thay vì nối tắt giữa hai mặt cắt qua chỗ cong.
    private static void FillWidths(List<Knot> knots)
    {
        int first = knots.FindIndex(k => k.Left > 0);
        int last = knots.FindLastIndex(k => k.Left > 0);
        int a = first, b = first;
        for (int i = 0; i < knots.Count; i++)
        {
            Knot k = knots[i];
            if (k.Left > 0) continue;
            if (i > b && i < last)
            {
                a = i - 1;
                b = knots.FindIndex(i, n => n.Left > 0);
            }
            if (i > last) a = b = last;
            (Knot start, Knot end) = (knots[a], knots[b]);
            double t = a == b ? 0 : (k.Station - start.Station) / (end.Station - start.Station);
            knots[i] = k with
            {
                Left = start.Left + (end.Left - start.Left) * t,
                Right = start.Right + (end.Right - start.Right) * t
            };
        }
    }

    private static List<double[]> Side(List<Knot> knots, int sign, CancellationToken token)
    {
        List<double[]> edge = [];
        for (int i = 0; i < knots.Count; i++)
        {
            Knot k = knots[i];
            token.ThrowIfCancellationRequested();
            double d = sign * ((sign > 0 ? k.Right : k.Left) + Margin);
            double cap = i == 0 ? -Margin : i == knots.Count - 1 ? Margin : 0;
            // Bo góc ngoài, luôn lấy điểm trên phân giác để giữ mút cọc ngay đỉnh.
            int parts = sign * k.Turn > 0 ? 2 * (int)Math.Ceiling(Math.Abs(k.Turn) / (Math.PI / 6)) : 1;
            for (int j = 0; j <= (k.Turn == 0 ? 0 : parts); j++)
            {
                var (sin, cos) = Math.SinCos(k.Heading + k.Turn * j / parts);
                double[] p = [k.X + d * sin + cap * cos, k.Y - d * cos + cap * sin];
                if (!double.IsFinite(p[0]) || !double.IsFinite(p[1]))
                    throw new InvalidDataException("Tọa độ biên TIN vượt phạm vi số.");
                // Cắt vòng thừa khi các đoạn offset giao nhau phía bụng góc.
                for (int h = edge.Count - 3; h >= 0; h--)
                {
                    if (!Intersect(edge[h], edge[h + 1], edge[^1], p, out var cross)) continue;
                    edge.RemoveRange(h + 1, edge.Count - h - 1);
                    if (!Same(edge[^1], cross)) edge.Add(cross);
                }
                if (edge.Count == 0 || !Same(edge[^1], p)) edge.Add(p);
            }
        }
        return edge;
    }

    private static bool Same(double[] a, double[] b) =>
        Math.Abs(a[0] - b[0]) < 1e-8 && Math.Abs(a[1] - b[1]) < 1e-8;

    internal static bool Intersect(double[] a, double[] b, double[] c, double[] d, out double[] cross)
    {
        cross = [];
        // Hộp bao rời: không thể giao, kể cả khi định thức gần bằng 0.
        for (int k = 0; k < 2; k++)
            if (Math.Max(a[k], b[k]) < Math.Min(c[k], d[k]) || Math.Max(c[k], d[k]) < Math.Min(a[k], b[k]))
                return false;
        double ux = b[0] - a[0], uy = b[1] - a[1], vx = d[0] - c[0], vy = d[1] - c[1];
        double det = ux * vy - uy * vx;
        if (Math.Abs(det) < 1e-14) return false;
        double dx = c[0] - a[0], dy = c[1] - a[1];
        double t = (dx * vy - dy * vx) / det, u = (dx * uy - dy * ux) / det;
        if (t < 0 || t > 1 || u < 0 || u > 1) return false;
        cross = [a[0] + t * ux, a[1] + t * uy];
        return true;
    }

    private static void Verify(List<double[]> ring, List<double[]> points, CancellationToken token)
    {
        int n = ring.Count;
        for (int i = 0; i < n; i++)
        {
            token.ThrowIfCancellationRequested();
            for (int j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                if (Intersect(ring[i], ring[(i + 1) % n], ring[j], ring[(j + 1) % n], out _))
                    throw new InvalidDataException("Biên TIN tự cắt. Kiểm tra các góc ngoặt và bề rộng mặt cắt.");
            }
        }
        foreach (var p in points)
        {
            token.ThrowIfCancellationRequested();
            bool inside = false;
            var a = ring[^1];
            foreach (var b in ring)
            {
                if ((a[1] > p[1]) != (b[1] > p[1]) &&
                    p[0] < a[0] + (b[0] - a[0]) * (p[1] - a[1]) / (b[1] - a[1]))
                    inside = !inside;
                a = b;
            }
            if (!inside) throw new InvalidDataException($"Biên TIN không bao được điểm đo E={p[0]:F3}, N={p[1]:F3}.");
        }
    }
}
