using System;
using System.Collections.Generic;
using System.Linq;
using MyFirstProject.Commands.CTC.CorridorRePhaiV2;

namespace MyFirstProject.Commands.CTC.CorridorMangLuoi;

internal sealed record Road(string Name, double Start, double End, double Left, double Right);
internal sealed record Crossing(Road Road, double Station, XY Forward, double Z);
internal sealed record Node(string Name, XY Position, Crossing A, Crossing B);
internal sealed record Curb(string Key, Bend Arc);
internal enum Section { Full, Left, Right }
internal sealed record Span(Road Road, double Start, double End, Section Kind);
internal sealed record Arm(Crossing Axis, int Sign)
{
    internal XY Along => Axis.Forward * Sign;
    internal double At(double distance) => Axis.Station + Sign * distance;
    internal double Width(bool incoming) => incoming == (Sign > 0) ? Axis.Road.Left : Axis.Road.Right;
}
internal sealed record Contact(Arm Arm, double Distance, double Offset, double Limit)
{
    internal double Station => Arm.At(Distance);
    internal double Boundary => Arm.At(Limit);
    internal double Extra => Limit - Distance;
}
internal sealed record Corner(Node Node, double Z, Contact In, Contact Out, Bend Arc, string? Source);
internal sealed record Layout(Span[] Spans, Corner[] Turns);

// All distances here are raw stations in metres. No drawing objects or changes to source axes.
internal static class NetworkPlanner
{
    private sealed record Cut(Node Node, double Low, double High, Section? Keep);
    private const double Eps = 1e-6;

    internal static Layout Solve(Road[] roads, Node[] nodes, Curb[] existing, double radius)
    {
        if (nodes.Length == 0 || roads.Length < 2) throw new InvalidOperationException("Không có nút giao thật giữa các tim.");
        if (!(radius > .01 && double.IsFinite(radius))) throw new InvalidOperationException("Bán kính không hợp lệ.");
        var cuts = roads.ToDictionary(r => r, _ => new List<Cut>());
        var turns = new List<Corner>();
        var used = new HashSet<string>();
        var seen = new List<XY>();
        foreach (var node in nodes)
        {
            if (seen.Any(p => (p - node.Position).Length < .001))
                throw new InvalidOperationException($"{node.Name}: nhiều hơn hai tim tại một nút hoặc giao trùng.");
            seen.Add(node.Position);
            try
            {
                var corners = AtNode(node, existing, radius, used);
                turns.AddRange(corners);
                foreach (var axis in new[] { node.A, node.B })
                    cuts[axis.Road].Add(Reserve(node, axis, corners));
            }
            catch (InvalidOperationException ex) { throw new InvalidOperationException($"{node.Name}: {ex.Message}", ex); }
        }
        var orphan = existing.FirstOrDefault(c => !used.Contains(c.Key));
        if (orphan != null) throw new InvalidOperationException($"Cung {orphan.Key} không khớp tim, bề rộng hoặc góc. Không tự thay thế.");
        return new(roads.SelectMany(r => Split(r, cuts[r])).ToArray(), turns.ToArray());
    }

    private static IEnumerable<Arm> Arms(Crossing c)
    {
        var r = c.Road;
        if (!(r.Left > 0 && r.Right > 0 && c.Station >= r.Start - Eps && c.Station <= r.End + Eps &&
              r.End > r.Start && Math.Abs(c.Forward.Length - 1) < Eps))
            throw new InvalidOperationException($"{r.Name}: sai bề rộng, hướng hoặc phạm vi tim.");
        if (c.Station > r.Start + Eps) yield return new(c, -1);
        if (c.Station < r.End - Eps) yield return new(c, 1);
    }

    private static Corner[] AtNode(Node n, Curb[] existing, double radius, HashSet<string> used)
    {
        var z = TurnRules.JoinZ(n.A.Z, n.B.Z);
        var rays = Arms(n.A).Concat(Arms(n.B)).OrderBy(a => Math.Atan2(a.Along.Y, a.Along.X)).ToArray();
        if (rays.Length < 3 || n.A.Road == n.B.Road || Math.Abs(n.A.Forward.Cross(n.B.Forward)) < 1e-5)
            throw new InvalidOperationException("Cần ngã ba hoặc ngã tư, hai tim không tiếp tuyến.");
        var result = new List<Corner>();
        for (int i = 0; i < rays.Length; ++i)
        {
            var a = rays[i];
            var b = rays[(i + 1) % rays.Length];
            if (a.Axis == b.Axis) continue; // Opposite, unbroken side of a T.
            var matches = existing.Where(c => Fits(n.Position, a, b, c.Arc)).ToArray();
            if (matches.Length > 1 || matches.Length == 1 && !used.Add(matches[0].Key))
                throw new InvalidOperationException("Cung bình đồ trùng hoặc có nhiều nghiệm.");
            var selected = matches.SingleOrDefault();
            var arc = selected?.Arc ?? Fillet(n.Position, a, b, radius);
            if (!arc.FacesJunction(n.Position)) throw new InvalidOperationException("Tiếp điểm vượt giao tim. Kiểm tra R và góc xiên.");
            Contact Make(Arm arm, XY pt, bool incoming)
            {
                var d = (pt - n.Position).Dot(arm.Along);
                return new(arm, d, arm.Width(incoming) * arm.Sign * (incoming ? -1 : 1), d);
            }
            result.Add(new(n, z, Make(a, arc.Start, true), Make(b, arc.End, false), arc, selected?.Key));
        }
        // Extend both sides to the farther section along each outward ray, regardless of station direction.
        var far = result.SelectMany(t => new[] { t.In, t.Out }).GroupBy(c => c.Arm)
            .ToDictionary(g => g.Key, g => g.Max(c => c.Distance));
        Contact Extend(Contact c) => c with { Limit = far[c.Arm] };
        return result.Select(t => t with { In = Extend(t.In), Out = Extend(t.Out) }).ToArray();
    }

    private static bool Fits(XY q, Arm a, Arm b, Bend arc) =>
        arc.Incoming.Dot(a.Along) < -.999999 && arc.Outgoing.Dot(b.Along) > .999999 &&
        Math.Abs(a.Along.Cross(arc.Start - q) - a.Width(true)) < .001 &&
        Math.Abs(b.Along.Cross(arc.End - q) + b.Width(false)) < .001 && arc.FacesJunction(q);

    private static Bend Fillet(XY q, Arm a, Arm b, double r)
    {
        var u = a.Along;
        var v = b.Along;
        double h = a.Width(true) + r;
        double d = (b.Width(false) + r + h * u.Dot(v)) / u.Cross(v);
        var center = q + u * d - u.Clockwise * h;
        return Bend.Right(center, center + u.Clockwise * r, center - v.Clockwise * r, r);
    }

    private static Cut Reserve(Node n, Crossing axis, Corner[] corners)
    {
        var contacts = corners.SelectMany(c => new[] { c.In, c.Out }).Where(c => c.Arm.Axis == axis).ToArray();
        var stations = contacts.Select(c => c.Boundary).Append(axis.Station).ToArray();
        var low = stations.Min();
        var high = stations.Max();
        if (low < axis.Road.Start - Eps || high > axis.Road.End + Eps || contacts.Any(c => c.Distance < .02 ||
            (c.Arm.Sign > 0 ? axis.Road.End - c.Boundary : c.Boundary - axis.Road.Start) < .02))
            throw new InvalidOperationException($"{axis.Road.Name}: không đủ chiều dài tới tiếp điểm ({low:F3}–{high:F3}).");
        Section? keep = null;
        if (corners.Length == 2 && axis.Station > low && axis.Station < high)
            keep = contacts.All(c => c.Offset < 0) ? Section.Right : Section.Left;
        return new(n, low, high, keep);
    }

    private static IEnumerable<Span> Split(Road road, List<Cut> cuts)
    {
        if (cuts.Count == 0) throw new InvalidOperationException($"{road.Name}: tim rời mạng, không có giao điểm.");
        double start = road.Start;
        string previous = "đầu tuyến";
        int count = 0;
        foreach (var cut in cuts.OrderBy(c => c.Low))
        {
            if (cut.Low < start - Eps)
                throw new InvalidOperationException($"{road.Name}: {previous} và {cut.Node.Name} chồng {start - cut.Low:F3} m.");
            if (previous != "đầu tuyến" && cut.Low <= start + Eps)
                throw new InvalidOperationException($"{road.Name}: không còn đoạn nối giữa {previous} và {cut.Node.Name}.");
            if (cut.Low > start + Eps) { count++; yield return new(road, start, cut.Low, Section.Full); }
            if (cut.Keep is Section half) { count++; yield return new(road, cut.Low, cut.High, half); }
            start = cut.High;
            previous = cut.Node.Name;
        }
        if (road.End > start + Eps) { count++; yield return new(road, start, road.End, Section.Full); }
        if (count == 0) throw new InvalidOperationException($"{road.Name}: không còn đoạn tuyến ngoài nút.");
    }
}
