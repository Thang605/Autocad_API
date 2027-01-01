using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Commands.CTC.CorridorRePhaiV2;
using MyFirstProject.Shared.UI;
using Assembly = Autodesk.Civil.DatabaseServices.Assembly;

using V2 = MyFirstProject.Commands.CTC.CorridorRePhaiV2.CorridorRePhaiV2Service;

namespace MyFirstProject.Commands.CTC.CorridorMangLuoi;

internal static partial class CorridorMangLuoiService
{
    private sealed record AxisData(RouteOption Option, Road Road, Alignment Line, Profile Grade);
    private sealed record Network(Dictionary<Road,AxisData> Axes, Layout Layout, ObjectId[] Edges, string Report);

    internal static Catalog Load(Database db)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var civil = CivilDocument.GetCivilDocument(db);
        T Read<T>(ObjectId id) where T : Autodesk.AutoCAD.DatabaseServices.DBObject => (T)tr.GetObject(id, OpenMode.ForRead);
        var lines = civil.GetAlignmentIds().Cast<ObjectId>().Select(Read<Alignment>)
            .Where(a => !a.IsConnectedAlignment && a.AlignmentType == AlignmentType.Centerline)
            .OrderBy(a => a.Name).Select(a => new AxisItem(new(a.ObjectId, a.Name),
                a.GetProfileIds().Cast<ObjectId>().Select(Read<Profile>).Where(p => p.ProfileType == ProfileType.FG)
                    .OrderBy(p => p.Name).Select(p => new PickItem(p.ObjectId, p.Name)).ToArray())).ToArray();
        var assemblies = civil.AssemblyCollection.Cast<ObjectId>().Select(Read<Assembly>)
            .Select(a => new PickItem(a.ObjectId, a.Name)).OrderBy(a => a.Name).ToArray();
        var surfaces = civil.GetSurfaceIds().Cast<ObjectId>().Select(Read<Autodesk.Civil.DatabaseServices.Surface>)
            .Select(s => new PickItem(s.ObjectId, s.Name)).OrderBy(s => s.Name).ToArray();
        tr.Commit();
        return new(lines, assemblies, surfaces);
    }

    internal static string Preview(Database db, CorridorMangLuoiOptions o)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var report = Prepare(db, tr, CivilDocument.GetCivilDocument(db), o).Report;
        tr.Commit();
        return report;
    }

    private static AxisData ReadAxis(Transaction tr, RouteOption r)
    {
        var a = (Alignment)tr.GetObject(r.Line, OpenMode.ForRead);
        var p = (Profile)tr.GetObject(r.Grade, OpenMode.ForRead);
        if (a.AlignmentType != AlignmentType.Centerline || a.IsConnectedAlignment ||
            !a.GetProfileIds().Cast<ObjectId>().Contains(r.Grade) || p.ProfileType != ProfileType.FG)
            throw new InvalidOperationException($"{a.Name}: chọn đúng FG thuộc tim.");
        if (a.IsReferenceObject && (!a.IsReferenceValid || a.IsReferenceStale) ||
            p.IsReferenceObject && (!p.IsReferenceValid || p.IsReferenceStale))
            throw new InvalidOperationException($"{a.Name}: tham chiếu lỗi hoặc chưa đồng bộ.");
        if (a.StationEquations.Count != 0) throw new InvalidOperationException($"{a.Name}: chưa hỗ trợ phương trình lý trình.");
        if (p.StartingStation > a.StartingStation + 1e-6 || p.EndingStation < a.EndingStation - 1e-6)
            throw new InvalidOperationException($"{a.Name}: FG {p.Name} chưa phủ toàn tuyến.");
        if (!double.IsFinite(r.SlopePercent) || !double.IsFinite(r.WidthLeft + r.WidthRight))
            throw new InvalidOperationException($"{a.Name}: sai thông số mặt cắt.");
        return new(r, new(a.Name, a.StartingStation, a.EndingStation, r.WidthLeft, r.WidthRight), a, p);
    }

    private static XY At(Alignment a, double s)
    {
        double x = 0, y = 0;
        a.PointLocation(s, 0, ref x, ref y);
        return new(x,y);
    }

    private static Crossing Locate(AxisData a, XY xy)
    {
        double s = 0, offset = 0;
        a.Line.StationOffset(xy.X, xy.Y, ref s, ref offset);
        if (Math.Abs(offset) > .001 || (At(a.Line,s) - xy).Length > .001)
            throw new InvalidOperationException($"{a.Road.Name}: hình chiếu giao tim không khớp.");
        var dir = At(a.Line, Math.Min(s + .01, a.Road.End)) - At(a.Line, Math.Max(s - .01, a.Road.Start));
        return new(a.Road, s, dir.Unit, a.Grade.ElevationAt(Math.Clamp(s, a.Grade.StartingStation, a.Grade.EndingStation)));
    }

    private static Node[] Intersections(AxisData[] lines)
    {
        using var plane = new Plane(Point3d.Origin, Vector3d.ZAxis);
        var nodes = new List<Node>();
        var boxes = lines.Select(a => a.Line.Bounds).ToArray();
        for (int i = 0; i < lines.Length; i++)
        for (int j = i+1; j < lines.Length; j++)
        {
            if (boxes[i] is Extents3d u && boxes[j] is Extents3d v &&
                (u.MaxPoint.X < v.MinPoint.X || u.MaxPoint.Y < v.MinPoint.Y ||
                 v.MaxPoint.X < u.MinPoint.X || v.MaxPoint.Y < u.MinPoint.Y)) continue;
            var a = lines[i]; var b = lines[j];
            using var pts = new Point3dCollection();
            a.Line.IntersectWith(b.Line, Intersect.OnBothOperands, plane, pts, IntPtr.Zero, IntPtr.Zero);
            var found = new List<XY>();
            foreach (Point3d p in pts)
            {
                var xy = new XY(p.X, p.Y);
                if (found.Any(prev => (xy-prev).Length < 1e-6)) continue;
                found.Add(xy);
                nodes.Add(new($"N{nodes.Count+1} {a.Road.Name}/{b.Road.Name}", xy, Locate(a,xy), Locate(b,xy)));
            }
        }
        return nodes.ToArray();
    }

    private static void CheckLeg(AxisData axis, Contact c)
    {
        var a = c.Arm.Axis;
        var q = At(axis.Line, a.Station);
        foreach (double d in TurnRules.Samples(0, c.Limit, .25))
        {
            var difference = At(axis.Line, c.Arm.At(d)) - (q + c.Arm.Along * d);
            if (!(difference.Length <= .001))
                throw new InvalidOperationException($"{axis.Road.Name} LT {a.Station:F3}: chỉ hỗ trợ tim thẳng trong phạm vi nút.");
        }
    }

    private static ObjectId AssemblyFor(Span span, RouteOption o) => span.Kind switch
    {
        Section.Left => o.Left, Section.Right => o.Right, _ => o.Full
    };

    private static Network Prepare(Database db, Transaction tr, CivilDocument civil, CorridorMangLuoiOptions o)
    {
        if (db.Insunits != UnitsValue.Meters) throw new InvalidOperationException("Yêu cầu bản vẽ đơn vị mét.");
        if (string.IsNullOrWhiteSpace(o.Name) || civil.CorridorCollection.Cast<ObjectId>().Any(id =>
            string.Equals(((Corridor)tr.GetObject(id, OpenMode.ForRead)).Name, o.Name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Tên Corridor trống hoặc đã có. Không ghi đè.");
        var ids = o.Routes.SelectMany(r => new[] { r.Line, r.Grade, r.Full }).Append(o.Turn).Concat(o.Curbs).Concat(o.Edges);
        if (!o.Surface.IsNull) ids = ids.Append(o.Surface);
        if (ids.Any(id => !PersistentState.IsAlive(id,db)) || o.Routes.Select(r => r.Line).Distinct().Count() != o.Routes.Length)
            throw new InvalidOperationException("Tim trùng, đối tượng đã xóa hoặc sai bản vẽ. Hãy chọn lại.");
        var targets = new[] {o.WidthTarget,o.ElevationTarget,o.EdgeTarget};
        if (o.WidthTarget.Length == 0 || o.ElevationTarget.Length == 0 || targets.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=3 ||
            o.EdgeTarget.Length == 0 && (o.Edges.Length > 0 || o.Sidewalk > 0))
            throw new InvalidOperationException("Kiểm tra tên target khác nhau. Khi bỏ target hè, bỏ chọn ranh và nhập hè = 0.");
        var chosen = o.Routes.Select(r => r.Line).ToHashSet();
        foreach (ObjectId cid in civil.CorridorCollection)
        {
            var existing = (Corridor)tr.GetObject(cid, OpenMode.ForRead);
            if (existing.Baselines.Cast<Baseline>().Any(bl => !bl.IsFeatureLineBased() && chosen.Contains(bl.AlignmentId)))
                throw new InvalidOperationException($"Đã có tim trong Corridor {existing.Name}. Không tạo chồng lên mạng cũ.");
        }
        var axes = o.Routes.Select(r => ReadAxis(tr,r)).ToArray();
        var map = axes.ToDictionary(a => a.Road);
        var nodes = Intersections(axes);
        var curbs = V2.SelectedArcs(tr,o.Curbs).Select(c => new Curb(c.Key,c.Arc)).ToArray();
        var layout = NetworkPlanner.Solve(map.Keys.ToArray(), nodes, curbs, o.Radius);
        var edges = ResolveEdges(tr,layout.Turns,o);
        var report = new System.Text.StringBuilder();
        report.AppendLine($"{o.Name}: {axes.Length} tuyến | {nodes.Length} nút cùng mức | {layout.Turns.Length} góc | {layout.Spans.Length} Region trên tim");
        report.AppendLine($"Assembly rẽ: {((Assembly)tr.GetObject(o.Turn,OpenMode.ForRead)).Name} | R dự phòng {o.Radius} m | Hè dự phòng {o.Sidewalk} m");
        foreach (var axis in axes)
            report.AppendLine($"{axis.Line.Name} / {axis.Grade.Name} | Trái {axis.Option.WidthLeft} m, phải {axis.Option.WidthRight} m | {axis.Option.SlopePercent}%");
        var order = layout.Turns.Select((t,i) => (t,i)).ToDictionary(x => x.t,x => x.i);
        foreach (var group in layout.Turns.GroupBy(t => t.Node))
        {
            var n = group.Key;
            report.AppendLine($"{n.Name} | ngã {(group.Count()==2 ? "ba" : "tư")} | XY {n.Position.X:F4}, {n.Position.Y:F4} | Z {n.A.Z:F4}/{n.B.Z:F4}");
            foreach (var t in group)
            {
                CheckLeg(map[t.In.Arm.Axis.Road],t.In);
                CheckLeg(map[t.Out.Arm.Axis.Road],t.Out);
                int k = order[t];
                string edge = !edges[k].IsNull ? edges[k].Handle.ToString() : o.Sidewalk > 0 ? "tự sinh" : "không gán";
                report.AppendLine($"  G{k+1} {t.Source ?? "tự sinh"} R={t.Arc.Radius:F3} | {Describe(t.In)} → {Describe(t.Out)} | hè {edge}");
            }
        }
        foreach (var s in layout.Spans)
        {
            var id = AssemblyFor(s,map[s.Road].Option);
            string label = s.Kind switch { Section.Left => "nửa trái", Section.Right => "nửa phải", _ => "toàn bộ" };
            if (!PersistentState.IsAlive(id,db) || tr.GetObject(id,OpenMode.ForRead) is not Assembly asm)
                throw new InvalidOperationException($"{s.Road.Name}: thiếu Assembly {label} tại {s.Start:F3}–{s.End:F3}.");
            report.AppendLine($"{s.Road.Name} {s.Start:F3}–{s.End:F3} | {label}: {asm.Name}");
        }
        report.AppendLine("Xác nhận tất cả giao điểm cùng mức, đúng phía Assembly, bề rộng và dốc. Không tự sửa FG hoặc kiểm tra thoát nước.");
        return new(map,layout,edges,report.ToString());
        static string Describe(Contact c) => $"{c.Arm.Axis.Road.Name} LT {c.Station:F4} (biên {c.Boundary:F4})";
    }
}
