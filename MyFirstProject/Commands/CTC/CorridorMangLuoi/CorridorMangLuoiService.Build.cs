using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using Autodesk.Civil.DatabaseServices;
using MyFirstProject.Commands.CTC.CorridorRePhaiV2;
using V2 = MyFirstProject.Commands.CTC.CorridorRePhaiV2.CorridorRePhaiV2Service;

namespace MyFirstProject.Commands.CTC.CorridorMangLuoi;

internal static partial class CorridorMangLuoiService
{
    private static ObjectId[] ResolveEdges(Transaction tr, Corner[] turns, CorridorMangLuoiOptions o)
    {
        var edges = o.Edges.Distinct().Select(id => (Polyline)tr.GetObject(id, OpenMode.ForRead)).ToArray();
        if (edges.Any(p => Math.Abs(p.Normal.Z) < .99999999))
            throw new InvalidOperationException("Mép ngoài hè phải là Polyline ngang.");
        var result = new ObjectId[turns.Length];
        for (int k = 0; k < turns.Length; k++)
        {
            var t = turns[k];
            var matches = edges.Where(pl => t.Arc.SupportsEdge(p =>
            {
                var q = pl.GetClosestPointTo(new Point3d(p.X,p.Y,0), Vector3d.ZAxis, false);
                return new XY(q.X,q.Y);
            }, t.Arc.Radius)).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException($"G{k+1}: có nhiều ranh hè phù hợp.");
            if (matches.Length == 0 && o.Sidewalk > 0 && (o.Sidewalk >= t.Arc.Radius - .01 || o.Sidewalk < .01))
                throw new InvalidOperationException($"G{k+1}: kiểm tra hè dự phòng so với bán kính.");
            result[k] = matches.Length == 1 ? matches[0].ObjectId : ObjectId.Null;
        }
        var unused = o.Edges.Except(result).ToArray();
        if (unused.Length > 0) throw new InvalidOperationException($"Ranh hè {unused[0].Handle} không khớp góc nào. Kiểm tra lại lựa chọn.");
        return result;
    }

    private static ObjectId MakeEdge(Database db, Transaction tr, Corner t, double width)
    {
        // Clockwise return: outside sidewalk is on the centre side of the curb arc.
        var arc = t.Arc;
        using var line = new Polyline();
        void Add(XY p, double bulge = 0) => line.AddVertexAt(line.NumberOfVertices, new Point2d(p.X,p.Y), bulge, 0, 0);
        var a = arc.Start + arc.Incoming.Clockwise * width;
        var b = arc.End + arc.Outgoing.Clockwise * width;
        Add(a - arc.Incoming * (t.In.Extra + .25));
        Add(a, -Math.Tan(arc.Sweep / 4));
        Add(b);
        Add(b + arc.Outgoing * (t.Out.Extra + .25));
        const string guide = "CTC-ML-HE";
        var layers = (LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);
        if (!layers.Has(guide))
        {
            layers = (LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForWrite);
            using var layer = new LayerTableRecord { Name = guide, IsPlottable = false };
            layers.Add(layer);
            tr.AddNewlyCreatedDBObject(layer,true);
        }
        var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db),OpenMode.ForWrite);
        var id = ms.AppendEntity(line);
        tr.AddNewlyCreatedDBObject(line,true);
        line.LayerId = layers[guide];
        return id;
    }

    private static void AddRoads(Corridor corridor, Network net, ObjectId surface)
    {
        int index = 0;
        foreach (var axis in net.Axes.Values)
        {
            var bl = corridor.Baselines.Add("BL-" + axis.Line.Name, axis.Line.ObjectId, axis.Grade.ObjectId);
            foreach (var s in net.Layout.Spans.Where(s => s.Road == axis.Road))
            {
                var region = bl.BaselineRegions.Add($"ML-{++index:D3}", AssemblyFor(s, axis.Option),s.Start,s.End);
                var targets = region.GetTargets();
                bool changed = false;
                foreach (SubassemblyTargetInfo target in targets)
                {
                    if (target.TargetType != SubassemblyLogicalNameType.Surface) continue;
                    if (surface.IsNull) throw new InvalidOperationException($"{axis.Line.Name}: thiếu Surface cho {target.LogicalName}.");
                    target.TargetIds = new ObjectIdCollection(new[] { surface });
                    changed = true;
                }
                if (changed) region.SetTargets(targets);
            }
        }
    }

    internal static string Execute(Database db, CorridorMangLuoiOptions o, string preview)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var civil = CivilDocument.GetCivilDocument(db);
        var net = Prepare(db,tr,civil,o);
        if (!string.Equals(net.Report, preview, StringComparison.Ordinal))
            throw new InvalidOperationException("Dữ liệu khác bản xem trước. Kiểm tra lại trước khi tạo.");
        var id = civil.CorridorCollection.Add(o.Name);
        var corridor = (Corridor)tr.GetObject(id,OpenMode.ForWrite);
        AddRoads(corridor,net,o.Surface);
        var options = new CorridorRePhaiV2Options(id,o.Turn,o.Surface,[],[],[],0,0,0,false,
            o.WidthTarget,o.ElevationTarget,o.EdgeTarget);
        V2.Tie Tie(Contact c)
        {
            var axis = net.Axes[c.Arm.Axis.Road];
            return new(axis.Line,axis.Grade,c.Station,c.Offset,c.Arm.Axis.Station,c.Boundary,axis.Option.SlopePercent);
        }
        for (int i=0; i<net.Layout.Turns.Length; i++)
        {
            var t = net.Layout.Turns[i];
            try
            {
                var edge = net.Edges[i];
                if (edge.IsNull && o.Sidewalk > 0) edge = MakeEdge(db,tr,t,o.Sidewalk);
                V2.AppendTurn(db,tr,civil,corridor,options,$"ML-{id.Handle}-{i+1}",t.Arc,
                    Tie(t.In),Tie(t.Out),t.Node.Position,edge);
            }
            catch (System.Exception e)
            {
                throw new InvalidOperationException($"{t.Node.Name} G{i+1}: {e.Message} Không ghi mạng.",e);
            }
        }
        corridor.Rebuild();
        var baselines = corridor.Baselines.Cast<Baseline>().ToArray();
        var regions = baselines.SelectMany(b => b.BaselineRegions.Cast<BaselineRegion>()).ToArray();
        if (corridor.IsOutOfDate || baselines.Length != net.Axes.Count + net.Layout.Turns.Length ||
            regions.Length != net.Layout.Spans.Length + net.Layout.Turns.Length ||
            regions.Any(r => r.AppliedAssemblies.Count < 2 || r.AppliedAssemblies.Cast<AppliedAssembly>().Any(a =>
                !a.GetAppliedSubassemblies().Cast<AppliedSubassembly>().Any(s => s.Points.Count != 0))))
            throw new InvalidOperationException("Sau Rebuild thiếu Baseline, Region hoặc mặt cắt. Kiểm tra PKT. Không ghi mạng.");
        VerifySeams(net,baselines,id);
        tr.Commit();
        return $"Đã tạo {o.Name}: {baselines.Length} Baseline, {regions.Length} Region. Cần đối chiếu mô hình trước khi lưu.";
    }

    private static void VerifySeams(Network net, Baseline[] baselines, ObjectId id)
    {
        var byLine = baselines.ToDictionary(b => b.AlignmentId);
        var named = baselines.ToDictionary(b => b.Name);
        for (int i=0; i<net.Layout.Turns.Length; ++i)
        {
            var corner = net.Layout.Turns[i];
            var turn = named[$"BL-RPV2-ML-{id.Handle}-{i+1}"];
            var region = turn.BaselineRegions[0];
            Check(corner.In,region,region.StartStation);
            Check(corner.Out,region,region.EndStation);
        }
        void Check(Contact c, BaselineRegion turn, double station)
        {
            var a = net.Axes[c.Arm.Axis.Road];
            var xy = At(a.Line,c.Boundary) + c.Arm.Axis.Forward.Clockwise * c.Offset;
            double z = TurnRules.CurbZ(a.Grade.ElevationAt(c.Boundary),c.Offset,a.Option.SlopePercent);
            bool HasPoint(BaselineRegion region, double s)
            {
                // At a T, inspecting the baseline alone may return the half section instead of the full one.
                var sections = region.AppliedAssemblies.Cast<AppliedAssembly>();
                var applied = Math.Abs(s-region.StartStation) <= 1e-5 ? sections.First() : sections.Last();
                return applied.GetAppliedSubassemblies().Cast<AppliedSubassembly>()
                    .SelectMany(sub => sub.Points.Cast<CalculatedPoint>()).Select(p => p.XYZ)
                    .Any(p => (new XY(p.X,p.Y)-xy).Length <= .01 && Math.Abs(p.Z-z) <= .01);
            }
            var adjacent = byLine[a.Line.ObjectId].BaselineRegions.Cast<BaselineRegion>().Where(r =>
                Math.Abs((c.Arm.Sign > 0 ? r.StartStation : r.EndStation)-c.Boundary) <= 1e-5);
            if (!HasPoint(turn,station) || !adjacent.Any(r => HasPoint(r,c.Boundary)))
                throw new InvalidOperationException($"{a.Road.Name} LT {c.Boundary:F3}, offset {c.Offset:F3}: không khớp mép trong 1 cm. Kiểm tra Assembly và dốc ngang.");
        }
    }
}
