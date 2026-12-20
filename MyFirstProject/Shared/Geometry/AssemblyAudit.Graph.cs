namespace MyFirstProject.Shared.Geometry;

public static partial class AssemblyAudit
{
    private static Dictionary<int, AssemblyPoint> CheckGraph(AssemblyPart p, Role role, double tol, Report report,
        CancellationToken cancellation)
    {
        var nodes = new Dictionary<int, AssemblyPoint>();
        foreach (var q in p.Points)
        {
            if (!double.IsFinite(q.X) || !double.IsFinite(q.Y) || q.Index < 0 || !nodes.TryAdd(q.Index, q))
                report.Error("Point", $"Điểm P{q.Index} trùng chỉ số hoặc tọa độ không hợp lệ.");
        }
        if (nodes.Count == 0 || p.Links.Length == 0) report.Error("EmptyGraph", "Thiếu điểm hoặc Link.");
        if (nodes.Count > 0)
        {
            report.Info("Extent", $"Phạm vi X: {nodes.Values.Min(q => q.X):G9} … {nodes.Values.Max(q => q.X):G9}; " +
                $"Y: {nodes.Values.Min(q => q.Y):G9} … {nodes.Values.Max(q => q.Y):G9}.");
            report.Info("Points", string.Join("; ", nodes.Values.Select(q =>
                $"P{q.Index} ({q.X:G9}; {q.Y:G9}) {string.Join(",", q.Codes)}")));
        }
        if (role != Role.Unknown && (!nodes.TryGetValue(0, out var origin) || !Near(origin.X, p.X, tol) || !Near(origin.Y, p.Y, tol)))
            report.Error("Origin", "P0 không trùng gốc cấu kiện.");
        var links = new Dictionary<int, AssemblyLink>();
        var graph = new Dictionary<int, List<int>>();
        foreach (var link in p.Links)
        {
            cancellation.ThrowIfCancellationRequested();
            if (link.Points.Length < 2 || link.Points.Any(i => !nodes.ContainsKey(i)) || !links.TryAdd(link.Index, link))
            {
                report.Error("Link", $"Link {link.Index} trùng chỉ số hoặc thiếu điểm tham chiếu.");
                continue;
            }
            CheckLink(p, role, link, nodes, graph, tol, report);
        }
        CheckConnected(nodes, graph, p, tol, report);
        var shapeIds = new HashSet<int>();
        var boundaries = new HashSet<string>(StringComparer.Ordinal);
        foreach (var shape in p.Shapes)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!shapeIds.Add(shape.Index)) report.Error("Shape", $"Trùng chỉ số Shape {shape.Index}.");
            if (!boundaries.Add(string.Join(",", shape.Links.Order())))
                report.Error("DuplicateShape", $"Shape {shape.Index} dùng lại toàn bộ biên của vùng khác.");
            CheckShape(shape, nodes, links, tol, report, cancellation);
        }
        return nodes;
    }

    private static void Join(Dictionary<int, List<int>> graph, int a, int b)
    {
        if (!graph.TryGetValue(a, out var row)) graph[a] = row = [];
        row.Add(b);
    }

    private static void CheckConnected(Dictionary<int, AssemblyPoint> nodes, Dictionary<int, List<int>> graph,
        AssemblyPart p, double tol, Report report)
    {
        if (graph.Count == 0) return;
        var seen = new HashSet<int>();
        var queue = new Queue<int>();
        foreach (var i in graph.Keys)
            if (Near(nodes[i].X, p.X, tol) && Near(nodes[i].Y, p.Y, tol)) queue.Enqueue(i);
        while (queue.TryDequeue(out int i))
            if (seen.Add(i)) foreach (int j in graph[i]) queue.Enqueue(j);
        if (seen.Count != graph.Count) report.Error("Disconnected", "Có chuỗi Link không nối với gốc.");
        foreach (var q in nodes.Values)
            if (!graph.ContainsKey(q.Index) && (!Near(q.X, p.X, tol) || !Near(q.Y, p.Y, tol)))
                report.Unchecked("Isolated", $"P{q.Index} không tham gia Link.");
    }

    private static void CheckLink(AssemblyPart p, Role role, AssemblyLink link, Dictionary<int, AssemblyPoint> nodes,
        Dictionary<int, List<int>> graph, double tol, Report report)
    {
        double length = 0;
        for (int i = 1; i < link.Points.Length; i++)
        {
            var a = nodes[link.Points[i - 1]];
            var b = nodes[link.Points[i]];
            Join(graph, a.Index, b.Index);
            Join(graph, b.Index, a.Index);
            double segment = double.Hypot(a.X - b.X, a.Y - b.Y);
            length += segment;
            if (segment > tol && double.IsFinite(segment)) continue;
            // Chỉ các cặp biên lớp đã định danh của mặt đường V15; không dùng B_ViaHe hay một số 0 bất kỳ.
            string? param = (Math.Min(a.Index, b.Index), Math.Max(a.Index, b.Index)) switch
            {
                (2, 4) => "B2_MR", (6, 7) => "B3_MR",
                (9, 10) => "B4_MR", (12, 13) => "B5_MR", _ => null
            };
            if (role == Role.Lane && param != null && link.Points.Length == 2 && p.Status == "UpToDate" &&
                p.Parameters.TryGetValue(param, out double value) && value == 0 && segment == 0 &&
                p.Shapes.Any(s => s.Links.Contains(link.Index)))
                report.Info("ZeroExpansion", $"Link {link.Index}: P{a.Index}–P{b.Index} trùng do {param}=0.");
            else report.Error("ZeroLink", $"Link {link.Index}: đoạn P{a.Index}–P{b.Index} suy biến, không đủ căn cứ mở rộng bằng 0.");
        }
        report.Info("LinkLength", $"Link {link.Index} {string.Join(",", link.Codes)} [{string.Join("–", link.Points)}]: dài {length:G9}.");
    }

    private static void CheckShape(AssemblyShape shape, Dictionary<int, AssemblyPoint> nodes,
        Dictionary<int, AssemblyLink> links, double tol, Report report, CancellationToken cancellation)
    {
        string title = $"Shape {shape.Index} {string.Join(",", shape.Codes)} [{string.Join(",", shape.Links)}]";
        var ring = Trace(shape, links);
        if (ring == null)
        {
            report.Error("OpenShape", $"{title}: biên hở, phân nhánh, rời hoặc thiếu Link.");
            return;
        }
        // Xét kín theo chỉ số trước. Chỉ rút gọn các đỉnh trùng liên tiếp khi tính diện tích.
        var polygon = new List<AssemblyPoint>();
        foreach (int index in ring)
        {
            var q = nodes[index];
            if (polygon.Count == 0 || !Same(q, polygon[^1])) polygon.Add(q);
        }
        if (polygon.Count > 1 && Same(polygon[0], polygon[^1])) polygon.RemoveAt(polygon.Count - 1);
        double area = 0;
        for (int i = 2; i < polygon.Count; i++) area += Cross(polygon[0], polygon[i - 1], polygon[i]);
        area = Math.Abs(area) / 2;
        if (!double.IsFinite(area) || area <= tol * tol)
            report.Error("ZeroArea", $"{title}: diện tích bằng 0, dưới ngưỡng hoặc không hữu hạn.");
        else if (Crosses(polygon, cancellation)) report.Error("Crossing", $"{title}: biên tự cắt.");
        else report.Info("ShapeArea", $"{title}: kín, diện tích {area:G9} đv².");
    }

    private static List<int>? Trace(AssemblyShape shape, Dictionary<int, AssemblyLink> links)
    {
        // Link có thể đảo chiều, không được giả sử thứ tự Civil trả về là thứ tự chu vi.
        var adjacent = new Dictionary<int, List<int>>();
        var used = new HashSet<int>();
        foreach (int id in shape.Links)
        {
            if (!used.Add(id) || !links.TryGetValue(id, out var link)) return null;
            var path = link.Points;
            for (int i = 1; i < path.Length; i++)
            {
                Join(adjacent, path[i - 1], path[i]);
                Join(adjacent, path[i], path[i - 1]);
            }
        }
        if (adjacent.Count < 3 || adjacent.Values.Any(n => n.Count != 2 || n[0] == n[1])) return null;
        int start = adjacent.Keys.First(), current = start, previous = -1;
        var ring = new List<int>();
        do
        {
            if (ring.Count >= adjacent.Count) return null;
            ring.Add(current);
            var ns = adjacent[current];
            (previous, current) = (current, ns[0] == previous ? ns[1] : ns[0]);
        } while (current != start);
        return ring.Count == adjacent.Count ? ring : null;
    }

    private static bool Same(AssemblyPoint a, AssemblyPoint b) => a.X == b.X && a.Y == b.Y;
    private static double Cross(AssemblyPoint a, AssemblyPoint b, AssemblyPoint c) =>
        (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

    private static bool Crosses(List<AssemblyPoint> ring, CancellationToken cancellation)
    {
        for (int i = 0; i < ring.Count; i++)
        {
            cancellation.ThrowIfCancellationRequested();
            var a = ring[i]; var b = ring[(i + 1) % ring.Count];
            for (int j = i + 2; j < ring.Count; j++)
            {
                if (i == 0 && j == ring.Count - 1) continue;
                var c = ring[j]; var d = ring[(j + 1) % ring.Count];
                if (Math.Max(a.X,b.X) < Math.Min(c.X,d.X) || Math.Max(c.X,d.X) < Math.Min(a.X,b.X) ||
                    Math.Max(a.Y,b.Y) < Math.Min(c.Y,d.Y) || Math.Max(c.Y,d.Y) < Math.Min(a.Y,b.Y)) continue;
                if (Cross(a,b,c) * Cross(a,b,d) <= 0 && Cross(c,d,a) * Cross(c,d,b) <= 0) return true;
            }
        }
        return false;
    }
}
