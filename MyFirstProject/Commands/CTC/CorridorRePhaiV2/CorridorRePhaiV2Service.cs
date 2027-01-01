using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Shared.UI;
using Assembly = Autodesk.Civil.DatabaseServices.Assembly;
using Surface = Autodesk.Civil.DatabaseServices.Surface;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

internal static partial class CorridorRePhaiV2Service
{
    private sealed record Axis(Alignment Line, Profile[] Grades);
    private sealed record Leg(Alignment Line, Profile Grade, double Station, double Offset, double JoinStation, double Z,
        double Extra = 0, double BoundaryZ = 0);
    private sealed record Existing(Alignment Line, Profile Grade, Baseline Baseline, BaselineRegion Region, Polyline3d Rail);
    private sealed record Plan(string Key, Bend Arc, Leg In, Leg Out, XY Junction, double JoinZ, ObjectId Edge, Existing? Previous);
    private sealed record Input(Database Db, Transaction Tr, CivilDocument Civil, Corridor Road, Axis[] Axes,
        Alignment[] Lines, Polyline[] Edges, CorridorRePhaiV2Options Options);
    private sealed record Candidate(string Key, Bend? Arc, string? Error);

    internal static Catalog LoadCatalog(Database db)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var civil = CivilDocument.GetCivilDocument(db);
        Choice[] Sorted(IEnumerable<Choice> choices) => choices.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var corridors = civil.CorridorCollection.Cast<ObjectId>().Select(id => (Corridor)tr.GetObject(id, OpenMode.ForRead));
        var assemblies = civil.AssemblyCollection.Cast<ObjectId>().Select(id => (Assembly)tr.GetObject(id, OpenMode.ForRead));
        var surfaces = civil.GetSurfaceIds().Cast<ObjectId>().Select(id => (Surface)tr.GetObject(id, OpenMode.ForRead));
        var profiles = Axes(tr, Lines(tr, civil)).SelectMany(a => a.Grades.Select(p => new Choice(p.ObjectId, $"{a.Line.Name} / {p.Name}")));
        var result = new Catalog(Sorted(corridors.Where(c => !c.IsReferenceObject).Select(c => new Choice(c.ObjectId, c.Name))),
            Sorted(assemblies.Select(a => new Choice(a.ObjectId, a.Name))),
            Sorted(surfaces.Select(s => new Choice(s.ObjectId, s.Name))), Sorted(profiles));
        tr.Commit();
        return result;
    }

    private static Alignment[] Lines(Transaction tr, CivilDocument civil) => civil.GetAlignmentIds().Cast<ObjectId>()
        .Select(id => (Alignment)tr.GetObject(id, OpenMode.ForRead)).ToArray();

    private static Axis[] Axes(Transaction tr, Alignment[] lines) => lines
        .Where(a => !a.IsConnectedAlignment && a.AlignmentType == AlignmentType.Centerline)
        .Select(a => new Axis(a, a.GetProfileIds().Cast<ObjectId>().Select(id => (Profile)tr.GetObject(id, OpenMode.ForRead))
            .Where(p => p.ProfileType == ProfileType.FG).ToArray())).ToArray();

    private static Input ReadInput(Database db, Transaction tr, CorridorRePhaiV2Options o)
    {
        if (db.Insunits != UnitsValue.Meters) throw new InvalidOperationException("V2 yêu cầu bản vẽ theo mét (INSUNITS = 6).");
        var civil = CivilDocument.GetCivilDocument(db);
        var ids = o.Curbs.Concat(o.Edges).Concat(o.Profiles).Append(o.CorridorId).Append(o.AssemblyId);
        if (!o.SurfaceId.IsNull) ids = ids.Append(o.SurfaceId);
        if (ids.Any(id => !PersistentState.IsAlive(id, db)))
            throw new InvalidOperationException("Đối tượng đã bị xóa hoặc thuộc bản vẽ khác. Hãy chọn lại.");
        if (o.Curbs.Length == 0 || (o.EdgeTarget.Length > 0 && o.Edges.Length == 0))
            throw new InvalidOperationException("Chọn bó vỉa và ranh hè tương ứng với các target.");
        if (o.WidthTarget.Length == 0 || o.ElevationTarget.Length == 0 ||
            new[] { o.WidthTarget, o.ElevationTarget, o.EdgeTarget }.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
            throw new InvalidOperationException("Kiểm tra lại tên các target. Chỉ tên mép hè được bỏ trống.");
        var road = (Corridor)tr.GetObject(o.CorridorId, OpenMode.ForRead);
        if (road.IsReferenceObject) throw new InvalidOperationException("Không sửa Corridor tham chiếu.");
        if (tr.GetObject(o.AssemblyId, OpenMode.ForRead) is not Assembly) throw new InvalidOperationException("Assembly không hợp lệ.");
        if (!o.SurfaceId.IsNull && tr.GetObject(o.SurfaceId, OpenMode.ForRead) is not Surface)
            throw new InvalidOperationException("Surface không hợp lệ.");
        var lines = Lines(tr, civil);
        var edges = o.Edges.Distinct().Select(id => (Polyline)tr.GetObject(id, OpenMode.ForRead)).ToArray();
        if (edges.Any(p => Math.Abs(p.Normal.Z) < .99999999)) throw new InvalidOperationException("Ranh hè phải nằm trên mặt phẳng ngang.");
        return new(db, tr, civil, road, Axes(tr, lines), lines, edges, o);
    }

    internal static PreviewRow[] Preview(Database db, CorridorRePhaiV2Options options)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var ctx = ReadInput(db, tr, options);
        var rows = new List<PreviewRow>();
        var planned = new List<Bend>();
        foreach (var c in Curbs(ctx))
        {
            try
            {
                var p = Analyze(ctx, c);
                if (planned.Any(b => b.SameGeometry(p.Arc))) throw new InvalidOperationException("Trùng cung đã liệt kê.");
                planned.Add(p.Arc);
                string edge = p.Edge.IsNull ? "bỏ qua" : p.Edge.Handle.ToString();
                string action = p.Previous == null ? "Tạo" : "Cập nhật";
                rows.Add(new(c.Key, $"{action} {c.Key} | {p.In.Line.Name} ({p.In.Grade.Name}) → {p.Out.Line.Name} ({p.Out.Grade.Name})" +
                    $" | R={p.Arc.Radius:F2} | LT tim {p.In.Station:F2} → {p.Out.Station:F2} | Z nút={p.JoinZ:F3} | Hè: {edge}", true));
            }
            catch (System.Exception ex) { rows.Add(new(c.Key, $"Bỏ qua {c.Key}: {ex.Message}", false)); }
        }
        tr.Commit();
        return rows.ToArray();
    }

    // Mỗi góc có transaction riêng. Đọc lại cả các baseline vừa tạo, không dùng DBObject của form.
    internal static int Execute(Database db, Editor ed, CorridorRePhaiV2Options options, string[] keys)
    {
        int done = 0;
        foreach (string key in keys.Distinct())
        {
            try
            {
                using var tr = db.TransactionManager.StartTransaction();
                var ctx = ReadInput(db, tr, options);
                var candidate = TurnRules.Unique(Curbs(ctx, key).Where(c => c.Key == key), $"cung {key}");
                var plan = Analyze(ctx, candidate);
                var summary = Apply(ctx, plan);
                tr.Commit();
                done++;
                ed.WriteMessage($"\n[Rẽ phải V2] {key}: {summary}");
            }
            catch (System.Exception ex) { ed.WriteMessage($"\n[Rẽ phải V2] Không ghi {key}: {ex.Message}"); }
        }
        return done;
    }
}
