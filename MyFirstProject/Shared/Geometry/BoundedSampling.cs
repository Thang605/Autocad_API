using System;
using System.Collections.Generic;

namespace MyFirstProject.Shared.Geometry
{
    // Pure, bounded algorithms shared by section commands; no CAD database dependency.
    internal static class BoundedSampling
    {
        internal static IEnumerable<double> InteriorOffsets(double start, double end, double spacing)
        {
            if (!double.IsFinite(start) || !double.IsFinite(end) || !double.IsFinite(spacing) || spacing <= 0)
                throw new ArgumentOutOfRangeException(nameof(spacing), "Khoảng cách phải hữu hạn và lớn hơn 0.");
            double count = Math.Ceiling(Math.Abs(end - start) / spacing);
            if (!double.IsFinite(count) || count > 1000000)
                throw new InvalidOperationException("Quá nhiều điểm mia trên một đoạn; tăng khoảng cách lấy mẫu.");
            int segments = (int)count;
            for (int i = 1; i < segments; i++)
                yield return start + (end - start) * ((double)i / segments);
        }

        internal static double FindZero(double left, double right, Func<double, double> evaluate, double tolerance)
        {
            if (!double.IsFinite(left) || !double.IsFinite(right) || right < left ||
                !double.IsFinite(tolerance) || tolerance <= 0)
                throw new ArgumentException("Khoảng tìm giao điểm không hợp lệ.");
            double fl = evaluate(left), fr = evaluate(right);
            if (!double.IsFinite(fl) || !double.IsFinite(fr))
                throw new InvalidOperationException("Không đủ dữ liệu cao độ để tìm giao điểm.");
            if (Math.Abs(fl) <= tolerance) return left;
            if (Math.Abs(fr) <= tolerance) return right;
            if (Math.Sign(fl) == Math.Sign(fr))
                throw new InvalidOperationException("Không có khoảng đổi dấu để tìm giao điểm.");
            for (int i = 0; i < 80; i++)
            {
                double middle = left + (right - left) / 2;
                double fm = evaluate(middle);
                if (!double.IsFinite(fm))
                    throw new InvalidOperationException("Cao độ không hợp lệ trong khoảng tìm giao điểm.");
                if (Math.Abs(fm) <= tolerance) return middle;
                if (middle == left || middle == right) break;
                if (Math.Sign(fm) == Math.Sign(fl)) { left = middle; fl = fm; }
                else right = middle;
            }
            throw new InvalidOperationException("Không hội tụ giao điểm; đã dừng để bảo toàn dữ liệu.");
        }
    }
}
