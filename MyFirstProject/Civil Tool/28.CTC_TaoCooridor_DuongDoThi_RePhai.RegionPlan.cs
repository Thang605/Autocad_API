using System;
using System.Collections.Generic;
using System.Linq;

namespace Civil3DCsharp;

internal readonly record struct TurnInterval(double Start, double End)
{
    private const double Epsilon = 1e-6;

    public bool Overlaps(TurnInterval other) => Start < other.End - Epsilon && other.Start < End - Epsilon;
    public bool SameLimits(TurnInterval other) =>
        Math.Abs(Start - other.Start) <= Epsilon && Math.Abs(End - other.End) <= Epsilon;

    // null: phần tử này không có cung tròn. Không dùng cung sau thay cho cung đầu bị lỗi.
    public static TurnInterval FirstArc(int count, Func<int, TurnInterval?> readArc, string alignmentName)
    {
        for (int i = 0; i < count; i++)
        {
            if (readArc(i) is not TurnInterval arc) continue;
            if (!double.IsFinite(arc.Start) || !double.IsFinite(arc.End) || arc.End <= arc.Start)
                throw new InvalidOperationException($"Lý trình cung tròn đầu tiên của '{alignmentName}' không hợp lệ.");
            return arc;
        }
        throw new InvalidOperationException($"Tuyến '{alignmentName}' không có cung tròn để tạo Region rẽ phải.");
    }
}

internal static class RegionTargetPlan
{
    public const int PolylineGroup = 3;

    // Các dòng khác được cấu hình chung chỉ khi tạo mới, không ghi đè Region cũ.
    public static IEnumerable<int> Rows(IReadOnlyList<int> groups, bool existing) =>
        Enumerable.Range(0, groups.Count).Where(i => groups[i] == PolylineGroup || (!existing && groups[i] >= 0));

    public static bool Matches<T>(IReadOnlyList<T> ids, T expected) =>
        ids.Count == 1 && EqualityComparer<T>.Default.Equals(ids[0], expected);
}
