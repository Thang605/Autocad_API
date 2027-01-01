using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CTC.CorridorRePhaiV2;

internal static partial class CorridorRePhaiV2Service
{
    private static List<Point3d> RailPoints(Plan p)
    {
        var pts = new List<Point3d>();
        double Far(Leg leg)
        {
            double s = leg.Station + Math.Sign(leg.Station - leg.JoinStation) * (.5 + leg.Extra);
            return Math.Clamp(s, Math.Max(leg.Line.StartingStation, leg.Grade.StartingStation),
                Math.Min(leg.Line.EndingStation, leg.Grade.EndingStation));
        }
        void Segment(Leg leg, double from, double to)
        {
            foreach (var s in TurnRules.Samples(from, to, .25))
            {
                if (Math.Abs(s - leg.JoinStation) < 1e-7) continue;
                var xy = Location(leg.Line, s);
                pts.Add(new(xy.X, xy.Y, Elevation(leg.Grade, s)));
            }
        }
        Segment(p.In, Far(p.In), p.In.JoinStation);
        pts.Add(new(p.Junction.X, p.Junction.Y, p.JoinZ));
        Segment(p.Out, p.Out.JoinStation, Far(p.Out));
        return pts;
    }

    private static ObjectId Rail(Input ctx, Plan p, string stamp)
    {
        var tr = ctx.Tr;
        var pts = RailPoints(p);
        if (p.Previous != null)
        {
            // Chỉ cập nhật Z, bảo toàn ObjectId mà các target đang tham chiếu.
            var rail = (Polyline3d)tr.GetObject(p.Previous.Rail.ObjectId, OpenMode.ForWrite);
            var vertices = rail.Cast<ObjectId>().ToArray();
            if (vertices.Length != pts.Count || rail.Closed || rail.PolyType != Poly3dType.SimplePoly)
                throw new InvalidOperationException("Cấu trúc đường dẫn đã đổi. Không tự thay đường dẫn.");
            var old = vertices.Select(id => (PolylineVertex3d)tr.GetObject(id, OpenMode.ForWrite)).ToArray();
            if (!TurnRules.SameRail(old.Select(v => Flat(v.Position)).ToArray(), pts.Select(Flat).ToArray()))
                throw new InvalidOperationException("Hình học đường dẫn đã thay đổi. Không ghi đè.");
            for (int i = 0; i < pts.Count; i++)
            {
                var xy = old[i].Position;
                old[i].Position = new Point3d(xy.X, xy.Y, pts[i].Z);
            }
            return rail.ObjectId;
        }
        var layers = (LayerTable)tr.GetObject(ctx.Db.LayerTableId, OpenMode.ForRead);
        if (!layers.Has(GuideLayer))
        {
            layers = (LayerTable)tr.GetObject(ctx.Db.LayerTableId, OpenMode.ForWrite);
            using var layer = new LayerTableRecord { Name = GuideLayer, IsOff = true, IsPlottable = false };
            layers.Add(layer);
            tr.AddNewlyCreatedDBObject(layer, true);
        }
        var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(ctx.Db), OpenMode.ForWrite);
        using var poly = new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection(pts.ToArray()), false);
        ms.AppendEntity(poly);
        tr.AddNewlyCreatedDBObject(poly, true);
        poly.LayerId = layers[GuideLayer];
        Mark(tr, poly, stamp + "|" + poly.Handle);
        return poly.ObjectId;
    }

    private static void Bind(BaselineRegion region, CorridorRePhaiV2Options o, Plan p, ObjectId rail, bool verify)
    {
        var targets = region.GetTargets();
        var all = targets.Cast<SubassemblyTargetInfo>().ToArray();
        void Assign(SubassemblyTargetInfo t, params ObjectId[] expected)
        {
            if (!verify) t.TargetIds = new ObjectIdCollection(expected);
            else if (t.TargetIds.Count != expected.Length || expected.Except(t.TargetIds.Cast<ObjectId>()).Any())
                throw new InvalidOperationException($"Sai liên kết {t.LogicalName} sau Rebuild.");
        }
        SubassemblyTargetInfo Find(string name, SubassemblyLogicalNameType type) => TurnRules.Unique(all.Where(t =>
            t.TargetType == type && string.Equals(t.LogicalName, name, StringComparison.OrdinalIgnoreCase)), $"target {type} '{name}'");
        Assign(Find(o.WidthTarget, SubassemblyLogicalNameType.Offset), p.In.Line.ObjectId, p.Out.Line.ObjectId);
        Assign(Find(o.ElevationTarget, SubassemblyLogicalNameType.Elevation), rail);
        if (!p.Edge.IsNull) Assign(Find(o.EdgeTarget, SubassemblyLogicalNameType.Offset), p.Edge);
        foreach (var t in all.Where(t => t.TargetType == SubassemblyLogicalNameType.Surface))
        {
            if (o.SurfaceId.IsNull) throw new InvalidOperationException($"Assembly cần Surface cho {t.LogicalName}.");
            Assign(t, o.SurfaceId);
        }
        if (!verify) region.SetTargets(targets);
    }

    private static string Apply(Input ctx, Plan p)
    {
        var tr = ctx.Tr;
        var road = (Corridor)tr.GetObject(ctx.Road.ObjectId, OpenMode.ForWrite);
        var prev = p.Previous;
        var line = prev?.Line ?? Connect(ctx, p);
        var arc = ArcOf(line, p.Arc);
        double start = arc.StartStation - p.In.Extra, end = arc.EndStation + p.Out.Extra;
        if (start < line.StartingStation - 1e-6 || end > line.EndingStation + 1e-6)
            throw new InvalidOperationException("Connected Alignment không phủ mặt cắt chung.");
        double node = Project(line, p.Junction).Station;
        if (!(node > start && node < end)) throw new InvalidOperationException("Mặt cắt qua giao tim nằm ngoài cung.");
        string name = NameOf(p.Key);
        var pid = prev?.Grade.ObjectId ?? Profile.CreateByLayout("TK-" + name, line.ObjectId,
            p.In.Grade.LayerId, p.In.Grade.StyleId, ctx.Civil.Styles.LabelSetStyles.ProfileLabelSetStyles[0]);
        var profile = (Profile)tr.GetObject(pid, OpenMode.ForWrite);
        string stamp = Stamp(p.Key, road.ObjectId, line, profile, p.In, p.Out);
        if (prev == null)
        {
            if (p.In.Extra > 0) profile.PVIs.AddPVI(start, p.In.BoundaryZ);
            profile.PVIs.AddPVI(arc.StartStation, p.In.Z);
            profile.PVIs.AddPVI(arc.EndStation, p.Out.Z);
            if (p.Out.Extra > 0) profile.PVIs.AddPVI(end, p.Out.BoundaryZ);
            Mark(tr, line, stamp);
            Mark(tr, profile, stamp);
        }
        else
        {
            profile.PVIs[0].Elevation = p.In.Z;
            profile.PVIs[1].Elevation = p.Out.Z;
        }
        var rail = Rail(ctx, p, stamp);
        var bl = prev?.Baseline ?? road.Baselines.Add("BL-" + name, line.ObjectId, pid);
        var region = prev?.Region ?? bl.BaselineRegions.Add("RG-" + name, ctx.Options.AssemblyId, start, end);
        if (prev == null)
        {
            var settings = region.AppliedAssemblySetting;
            settings.CorridorAlongCurvesOption = Autodesk.Civil.CorridorAlongCurveOption.CurveAtIncrement;
            settings.FrequencyAlongCurves = 1;
            settings.AppliedAtOffsetTargetGeometryPoints = true;
        }
        Bind(region, ctx.Options, p, rail, false);
        road.Rebuild();
        var rebuilt = road.Baselines.Cast<Baseline>().Single(b => !b.IsFeatureLineBased() && b.AlignmentId == line.ObjectId).BaselineRegions[0];
        if (!rebuilt.SortedStations().Any(x => Math.Abs(x - node) < .00001))
        {
            rebuilt.AddStation(node, "Qua giao tim V2");
            road.Rebuild();
        }
        if (road.IsOutOfDate) throw new InvalidOperationException("Corridor vẫn yêu cầu Rebuild.");
        var current = TurnRules.Unique(road.Baselines.Cast<Baseline>().Where(b => !b.IsFeatureLineBased() && b.AlignmentId == line.ObjectId), "Baseline sau Rebuild");
        var result = current.BaselineRegions[0];
        Bind(result, ctx.Options, p, rail, true);
        VerifyNode(current, result, node, p);
        return $"{(prev == null ? "Đã tạo" : "Đã cập nhật")} {name}, Region {start:F3}–{end:F3}, {result.AppliedAssemblies.Count} mặt cắt.";
    }

    private static void VerifyNode(Baseline baseline, BaselineRegion region, double node, Plan p)
    {
        var stations = region.SortedStations();
        if (region.AppliedAssemblies.Count < 3 || !stations.Any(s => Math.Abs(s - node) < .00001))
            throw new InvalidOperationException("Không đủ mặt cắt hoặc thiếu mặt cắt giao tim.");
        foreach (AppliedAssembly section in region.AppliedAssemblies)
        {
            var subs = section.GetAppliedSubassemblies().Cast<AppliedSubassembly>().ToArray();
            if (subs.Length == 0 || subs.All(sub => sub.Points.Count == 0))
                throw new InvalidOperationException("Mặt cắt rỗng. Kiểm tra PKT của Assembly.");
        }
        var applied = baseline.GetAppliedAssemblyAtStation(stations.First(s => Math.Abs(s - node) < .00001));
        var points = applied.GetAppliedSubassemblies().Cast<AppliedSubassembly>()
            .SelectMany(sub => sub.Points.Cast<CalculatedPoint>()).Select(pt => pt.XYZ);
        if (!points.Any(pt => (Flat(pt) - p.Junction).Length <= .001 && Math.Abs(pt.Z - p.JoinZ) <= .001))
            throw new InvalidOperationException("Sau Rebuild không có điểm mặt cắt khớp XYZ giao tim trong 1 mm. Kiểm tra phía lắp và target PKT.");
    }
}
