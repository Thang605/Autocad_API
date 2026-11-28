using System;
using System.Collections.Generic;

namespace MyFirstProject.Commands.CTS.DichChuyenCoc;

/// <summary>Các cách dịch cọc, không phụ thuộc CAD hoặc UI.</summary>
public enum MoveMode { RelativeValue, RelativeTwoPoints, RelativeReferenceDistance, Anchor20, Anchor40 }

/// <summary>Tính lý trình và kiểm tra tính hợp lệ mà không truy cập bản vẽ.</summary>
internal static class DichChuyenCocCore
{
    /// <summary>Tính toàn bộ kết quả, từ chối số không hữu hạn và vượt miền tuyến.</summary>
    public static double[] Calculate(MoveMode mode, IReadOnlyList<double> stations,
        double value, double first, double second, double start, double end)
    {
        RequireFinite(start, end);
        if (start > end || stations.Count == 0) throw new ArgumentException("Chưa chọn cọc hoặc miền tuyến không hợp lệ.");
        bool anchor = mode is MoveMode.Anchor20 or MoveMode.Anchor40;
        if (anchor && stations.Count != 1) throw new ArgumentException("Chế độ cọc mốc cần đúng một cọc đích.");
        double delta;
        switch (mode)
        {
            case MoveMode.RelativeValue: RequireFinite(value); delta = value; break;
            case MoveMode.RelativeTwoPoints: RequireFinite(first, second); delta = second - first; break;
            case MoveMode.RelativeReferenceDistance:
                RequireFinite(value, first, second);
                if (value < 0) throw new ArgumentException("Khoảng cách yêu cầu phải không âm.");
                double distance = Math.Abs(second - first);
                RequireFinite(distance);
                delta = value - distance;
                if (second < first) delta = -delta;
                break;
            case MoveMode.Anchor20: RequireFinite(first); delta = first + 20; break;
            case MoveMode.Anchor40: RequireFinite(first); delta = first + 40; break;
            default: throw new ArgumentException("Chế độ không hợp lệ.");
        }
        RequireFinite(delta);
        var result = new double[stations.Count];
        for (int i = 0; i < result.Length; i++)
        {
            RequireFinite(stations[i]);
            result[i] = anchor ? delta : stations[i] + delta;
            RequireFinite(result[i]);
            if (stations[i] < start || stations[i] > end || result[i] < start || result[i] > end)
                throw new ArgumentException($"Cọc thứ {i + 1} nằm ngoài miền lý trình tuyến.");
        }
        return result;
    }

    /// <summary>So sánh lý trình với dung sai dành cho kiểm tra preview cũ.</summary>
    public static bool Same(double first, double second) =>
        double.IsFinite(first) && double.IsFinite(second) && Math.Abs(first - second) <= 1e-8;

    /// <summary>Từ chối NaN và vô cực trước phép tính.</summary>
    private static void RequireFinite(params double[] values)
    {
        foreach (double value in values)
            if (!double.IsFinite(value)) throw new ArgumentException("Giá trị phải là số hữu hạn.");
    }
}
