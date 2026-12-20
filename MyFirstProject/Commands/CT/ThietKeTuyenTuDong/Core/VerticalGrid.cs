using static MyFirstProject.Commands.CT.ThietKeTuyenTuDong.Vertical;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static class VerticalGrid
{
    // Chặn lưới quá lớn thay vì cắt bỏ phương án rồi trả kết quả chưa tối ưu.
    private const int MaxNodes = 100_000, MaxStates = 1_000_000;
    private const long MaxWork = 100_000_000;
    private const double Tie = 1e-10;
    private sealed record Path(GradePoint Point, double Incoming, double Cost, int Count, Path? Previous);
    private readonly record struct Index(int Ground, int Control);
    private sealed record Node(GradePoint Point, Index Start, Index Finish)
    {
        public Dictionary<double, Path> Arrivals { get; } = [];
    }

    // Một trạng thái kết thúc ngay trước đầu cong đứng. Giữ dốc vào qua cả đỉnh khóa:
    // chỉ khi biết dốc ra mới xác định được Z thực trên cả hai nửa parabol.
    internal static GradePoint[] Search(VerticalSpec spec, Ground[] ground, Control[] controls)
    {
        if (spec.StationStep is not double ds || !Positive(ds) || spec.ZStep is not double dz || !Positive(dz) ||
            spec.MinZ is not double min || !double.IsFinite(min) || spec.MaxZ is not double max || !double.IsFinite(max) ||
            min > max || spec.CurveLength is not double length || !Positive(length))
            throw new InvalidOperationException("Cần dải MinZ ≤ MaxZ hữu hạn, bước StationStep, ZStep và CurveLength dương hữu hạn (m).");
        double origin = spec.Locked[0].Station;
        double span = spec.Locked[^1].Station - origin;
        if (span / ds > MaxNodes || (max - min) / dz > MaxNodes) throw TooLarge();
        Array.Sort(controls, (a, b) => a.Station.CompareTo(b.Station));
        var data = new Samples(ground, controls);
        var current = data.MakeNode(spec.Locked[0]);
        // Nếu nối thẳng hai khóa đạt mọi khống chế và chi phí 0 thì không thể cải thiện.
        if (spec.Locked.Length == 2)
        {
            double g = Slope(current.Point, spec.Locked[^1]);
            if (data.Cost(current.Finish, data.MakeNode(spec.Locked[^1]).Start, current.Point, g, g) == 0)
                return spec.Locked.ToArray();
        }
        current.Arrivals.Add(0, new(current.Point, 0, 0, 1, null));
        int k = 1;
        for (int i = 1; i < spec.Locked.Length; i++)
        {
            var stop = spec.Locked[i];
            data.Rejection = "";
            var nodes = new List<Node> { current };
            for (; k * ds < span && origin + k * ds < stop.Station; k++)
            {
                double station = origin + k * ds;
                if (station <= origin + (k - 1) * ds || station - length / 2 >= station || station + length / 2 <= station)
                    throw new InvalidOperationException($"Bước lưới hoặc chiều dài cong quá nhỏ tại {station} m.");
                if (Overlaps(End(current.Point), station - length / 2) || Overlaps(station + length / 2, Begin(stop))) continue;
                AddColumn(spec, data, nodes, station, stop, length, min, max, dz);
            }
            nodes.Add(data.MakeNode(stop));
            Advance(spec, data, nodes, i == spec.Locked.Length - 1);
            if (nodes[^1].Arrivals.Count == 0)
                throw new InvalidOperationException($"Không tìm được đường đỏ trên lưới đến khóa {stop.Station} m. " +
                    $"Kiểm tra dải Z, bước xét, dốc, cong đứng và khống chế.{data.Rejection}");
            current = nodes[^1];
        }
        Path? winner = null;
        foreach (var path in current.Arrivals.Values)
            if (Better(path.Cost, path.Count, winner)) winner = path;
        var result = new GradePoint[winner!.Count];
        for (var p = winner; p is not null; p = p.Previous) result[p.Count - 1] = p.Point;
        return result;
    }

    private static bool Positive(double x) => x > 0 && double.IsFinite(x);
    private static InvalidOperationException TooLarge() => new(
        "Lưới đường đỏ vượt giới hạn tính toán. Tăng bước xét, thu hẹp dải Z hoặc bổ sung PVI khóa.");

    private static void AddColumn(VerticalSpec spec, Samples data, List<Node> nodes, double s,
        GradePoint stop, double length, double min, double max, double dz)
    {
        // Loại sớm các cao độ không thể nối tới cả hai khóa ngay cả theo dốc trung bình.
        int steps = (int)Math.Floor((max - min) / dz + 1e-10);
        for (int j = 0; j <= steps; j++)
        {
            data.Spend();
            double z = min + j * dz;
            if (!double.IsFinite(z) || j > 0 && z <= min + (j - 1) * dz)
                throw new InvalidOperationException($"Bước Z mất độ chính xác tại {s} m.");
            if (z > max + 1e-10) break;
            var p = new GradePoint(s, Math.Min(z, max), length);
            if (Allowed(spec, 100 * Slope(nodes[0].Point, p)) && Allowed(spec, 100 * Slope(p, stop)))
                nodes.Add(data.MakeNode(p));
            if (nodes.Count > MaxNodes) throw TooLarge();
        }
    }

    private static void Advance(VerticalSpec spec, Samples data, List<Node> nodes, bool final)
    {
        double upper = double.PositiveInfinity;
        for (int i = 0; i < nodes.Count - 1; ++i)
        {
            var from = nodes[i];
            if (from.Arrivals.Count == 0) continue;
            // Xét chi phí thấp trước để dừng khi cận dưới vượt phương án đã tìm.
            var arrivals = from.Arrivals.Values.OrderBy(a => a.Cost).ThenBy(a => a.Count).ToArray();
            from.Arrivals.Clear();
            if (arrivals[0].Cost > upper + Tie) continue;
            int minCount = arrivals.Min(a => a.Count) + 1;
            for (int j = nodes.Count - 1; j > i; --j)
            {
                data.Spend();
                var to = nodes[j];
                if (Overlaps(End(from.Point), Begin(to.Point))) continue;
                double grade = Slope(from.Point, to.Point);
                if (!Allowed(spec, grade * 100)) continue;
                // Cùng điểm và dốc vào: chi phí bổ sung không âm. Loại cạnh bị trội trước khi đọc EG.
                to.Arrivals.TryGetValue(grade, out var best);
                if (!Better(arrivals[0].Cost, minCount, best)) continue;
                // Biên lệch do làm tròn: giao cho cong phải, không tính mẫu hoặc khống chế hai lần.
                var finish = End(from.Point) > Begin(to.Point) ? to.Start : from.Finish;
                double line = data.Cost(finish, to.Start, from.Point, grade, grade, upper - arrivals[0].Cost + Tie);
                if (!double.IsFinite(line)) continue;
                Path? previous = null;
                double bestCost = best?.Cost ?? double.PositiveInfinity;
                int bestCount = best?.Count ?? int.MaxValue;
                foreach (var path in arrivals)
                {
                    if (path.Cost + line > Math.Min(bestCost, upper) + Tie) break;
                    data.Spend();
                    double curve = data.Cost(from.Start, finish, from.Point, path.Incoming, grade);
                    if (!double.IsFinite(curve)) continue;
                    double cost = path.Cost + line + curve;
                    if (!double.IsFinite(cost)) throw new InvalidOperationException("Tràn tổng sai lệch EG trên lưới đường đỏ.");
                    if (cost < bestCost - Tie || Math.Abs(cost - bestCost) <= Tie && path.Count + 1 < bestCount)
                    {
                        previous = path;
                        bestCost = cost;
                        bestCount = path.Count + 1;
                    }
                }
                if (previous is null || bestCost > upper + Tie) continue;
                if (final && j == nodes.Count - 1) upper = Math.Min(upper, bestCost);
                if (best is null && ++data.States > MaxStates) throw TooLarge();
                to.Arrivals[grade] = new(to.Point, grade, bestCost, bestCount, previous);
            }
        }
    }

    private static bool Better(double cost, int count, Path? best) => best is null ||
        cost < best.Cost - Tie || Math.Abs(cost - best.Cost) <= Tie && count < best.Count;

    private sealed class Samples(Ground[] ground, Control[] controls)
    {
        private long _work;
        private readonly int[] _runEnd = EqualHeightEnds(ground);

        // Mỗi dải EG cùng Z chỉ cần xét một lần nếu đường thiết kế ngang trùng dải.
        private static int[] EqualHeightEnds(Ground[] samples)
        {
            var end = new int[samples.Length];
            for (int i = end.Length - 1; i >= 0; --i)
                end[i] = i + 1 < end.Length && samples[i + 1].Z == samples[i].Z ? end[i + 1] : i + 1;
            return end;
        }

        internal int States;
        internal string Rejection { get; set; } = "";

        internal void Spend(int amount = 1)
        {
            _work += amount;
            if (_work > MaxWork) throw TooLarge();
        }

        internal Node MakeNode(GradePoint point) => new(point, Locate(Begin(point)), Locate(End(point)));

        private Index Locate(double station) => new(
            LowerBound(ground, station, static g => g.Station), LowerBound(controls, station, static c => c.Station));

        private static int LowerBound<T>(T[] items, double s, Func<T, double> station)
        {
            int lo = 0, hi = items.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (station(items[mid]) < s) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        // Phân hoạch [đầu, cuối) để không tính trùng. Z hai đầu đã kiểm và là hằng số khi so phương án.
        internal double Cost(Index start, Index end, GradePoint p, double incoming, double outgoing,
            double limit = double.PositiveInfinity)
        {
            Spend(end.Control - start.Control);
            for (int i = start.Control; i < end.Control; i++)
            {
                var c = controls[i];
                if (Meets(c, Height(p, incoming, outgoing, c.Station))) continue;
                if (Rejection.Length == 0) Rejection = $" Có phương án bị loại tại {c.Name}, lý trình {c.Station} m.";
                return double.PositiveInfinity;
            }
            double total = 0;
            for (int i = Math.Max(1, start.Ground); i < end.Ground; i++)
            {
                Spend();
                var g = ground[i];
                if (incoming == 0 && outgoing == 0 && g.Z == p.Z)
                {
                    i = _runEnd[i] - 1;
                    continue;
                }
                double weight = (ground[i + 1].Station - ground[i - 1].Station) / 2;
                total += weight * Math.Abs(Height(p, incoming, outgoing, g.Station) - g.Z);
                if (total > limit) return double.PositiveInfinity;
            }
            if (!double.IsFinite(total)) throw new InvalidOperationException($"Tràn sai lệch EG tại PVI {p.Station} m.");
            return total;
        }
    }
}
