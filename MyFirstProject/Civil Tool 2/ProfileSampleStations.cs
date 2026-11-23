using System;
using System.Collections.Generic;

namespace Civil3DCsharp
{
    /// <summary>Giữ nguyên độ chính xác lý trình cọc khi lấy mẫu Profile.</summary>
    internal static class ProfileSampleStations
    {
        // Chỉ bù sai số số thực tại hai đầu Profile, không dùng độ chính xác hiển thị.
        private const double BoundaryTolerance = 1e-8;

        internal static List<double> WithinProfile(
            IEnumerable<double> stations, double startStation, double endStation)
        {
            var result = new SortedSet<double>();
            foreach (double station in stations)
            {
                if (!double.IsFinite(station)
                    || station < startStation - BoundaryTolerance
                    || station > endStation + BoundaryTolerance)
                    continue;

                // Không thêm đầu mút nếu không có cọc; chỉ đưa sai số ngoài biên về đúng biên.
                result.Add(Math.Clamp(station, startStation, endStation));
            }

            return new List<double>(result);
        }
    }
}
