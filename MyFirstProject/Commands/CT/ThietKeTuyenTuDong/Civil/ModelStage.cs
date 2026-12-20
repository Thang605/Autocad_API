using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil.ApplicationServices;
using MyFirstProject.Shared.Civil;
using C = Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static partial class ModelStage
{
    // db: bản riêng đã khóa. banks theo chiều tăng lý trình, trục quay tại tim Profile.
    internal static void Build(Database db, RouteSpec r, BankPoint[] banks) => Process(db, r, banks, true);
    internal static void Verify(Database db, RouteSpec r, BankPoint[] banks) => Process(db, r, banks, false);

    private static void Process(Database db, RouteSpec r, BankPoint[] banks, bool create)
    {
        try
        {
            using var tr = db.TransactionManager.StartTransaction();
            var doc = CivilDocument.GetCivilDocument(db);
            var m = r.Model;
            ModelRules.Validate(m);
            var axis = Read<C.Alignment>(tr, SurfaceHelpers.FindAlignmentByName(db, tr, r.Axis.Alignment), r.Axis.Alignment);
            var eg = Read<C.TinSurface>(tr, SurfaceHelpers.FindSurfaceByName(db, tr, r.Axis.Surface), r.Axis.Surface);
            if (eg.IsOutOfDate || axis.StationEquations.Count != 0)
                throw new InvalidOperationException("EG chưa cập nhật hoặc tim có phương trình cọc.");
            var runs = ModelRules.Runs(axis.StartingStation, axis.EndingStation, banks, r.Exclusions, m);
            var profile = Read<C.Profile>(tr, Find<C.Profile>(tr, axis.GetProfileIds().Cast<ObjectId>(), r.Vertical.Profile), r.Vertical.Profile);
            var assembly = Read<C.Assembly>(tr, Find<C.Assembly>(tr, doc.AssemblyCollection.Cast<ObjectId>(), m.Assembly), m.Assembly);
            if (assembly.IsReferenceObject || profile.IsReferenceObject)
                throw new InvalidOperationException("Cần Assembly tin cậy và Profile thiết kế cục bộ.");
            var styles = Styles(doc, m);
            var corridorId = Find<C.Corridor>(tr, doc.CorridorCollection.Cast<ObjectId>(), m.Corridor);
            var groupId = Find<C.SampleLineGroup>(tr, axis.GetSampleLineGroupIds().Cast<ObjectId>(), m.SampleGroup);
            if (create)
            {
                if (!corridorId.IsNull || !groupId.IsNull || !SurfaceHelpers.FindSurfaceByName(db, tr, m.TopSurface).IsNull
                    || !SurfaceHelpers.FindSurfaceByName(db, tr, m.DatumSurface).IsNull)
                    throw new InvalidOperationException("Trùng tên Corridor, nhóm cọc hoặc mặt Top/Datum; không ghi đè.");
                corridorId = doc.CorridorCollection.Add(m.Corridor, m.Corridor, axis.ObjectId, profile.ObjectId);
            }
            var corridor = Read<C.Corridor>(tr, corridorId, m.Corridor, create);
            if (create) BuildRegions(db, tr, corridor, m, axis, profile, assembly.ObjectId, eg.ObjectId, runs, styles);
            CheckRegions(tr, corridor, m, axis, profile, assembly.ObjectId, eg.ObjectId, runs, styles, r.Exclusions);
            Sections(tr, m, groupId, axis, eg, profile, corridor, runs.SelectMany(x => x).ToArray(), styles, create);
            tr.Commit();
        }
        catch (System.Exception ex)
        {
            throw new InvalidOperationException($"{(create ? "Dựng" : "Kiểm tra")} mô hình {r.Code}: {ex.Message}", ex);
        }
    }

    private static T Read<T>(Transaction tr, ObjectId id, string name, bool write = false) where T : DBObject
    {
        if (id.IsNull || !id.IsValid || id.IsErased || tr.GetObject(id, write ? OpenMode.ForWrite : OpenMode.ForRead) is not T value)
            throw new InvalidOperationException($"Thiếu hoặc sai loại {typeof(T).Name}: {name}.");
        if (value is C.Entity obj && obj.IsReferenceObject && (!obj.IsReferenceValid || obj.IsReferenceStale))
            throw new InvalidOperationException($"Tham chiếu lỗi hoặc chưa đồng bộ: {name}.");
        return value;
    }

    private static ObjectId Find<T>(Transaction tr, IEnumerable<ObjectId> ids, string name) where T : C.Entity
    {
        var found = ObjectId.Null;
        foreach (var id in ids)
        {
            if (tr.GetObject(id, OpenMode.ForRead) is not T obj || !string.Equals(obj.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (!found.IsNull) throw new InvalidOperationException($"Tên không duy nhất: {name}.");
            found = id;
        }
        return found;
    }

    private sealed record StyleIds(ObjectId Road, ObjectId Codes, ObjectId Surface, ObjectId Line, ObjectId Label,
        ObjectId EG, ObjectId Top, ObjectId Datum, ObjectId View, ObjectId Bands);

    private static StyleIds Styles(CivilDocument doc, ModelSpec m)
    {
        var s = doc.Styles;
        ObjectId Need(C.TreeNodeCollectionBase items, string name) => items.Contains(name) ? items[name]
            : throw new InvalidOperationException($"Thiếu style {name} ({items.GetType().Name}) trong DWG đích.");
        return new(Need(s.CorridorStyles, m.CorridorStyle), Need(s.CodeSetStyles, m.CodeSetStyle),
            Need(s.SurfaceStyles, m.SurfaceStyle), Need(s.SampleLineStyles, m.SampleStyle),
            Need(s.LabelStyles.SampleLineLabelStyles.LabelStyles, m.SampleLabelStyle),
            Need(s.SectionStyles, m.GroundSectionStyle), Need(s.SectionStyles, m.SectionStyle),
            Need(s.SectionStyles, m.DatumSectionStyle), Need(s.SectionViewStyles, m.SectionViewStyle),
            Need(s.SectionViewBandSetStyles, m.BandSetStyle));
    }

    private static void BuildRegions(Database db, Transaction tr, C.Corridor road, ModelSpec m, C.Alignment axis,
        C.Profile profile, ObjectId assembly, ObjectId eg, BankPoint[][] runs, StyleIds styles)
    {
        road.RebuildAutomatic = false;
        road.StyleId = styles.Road;
        road.CodeSetStyleId = styles.Codes;
        var space = Read<BlockTableRecord>(tr, SymbolUtilityServices.GetBlockModelSpaceId(db), "Không gian mô hình", true);
        var regions = road.Baselines[0].BaselineRegions;
        for (int i = 0; i < runs.Length; i++)
        {
            var run = runs[i];
            var region = regions.Add($"{m.Corridor}-{i + 1}", assembly, run[0].Station, run[^1].Station);
            var settings = region.AppliedAssemblySetting;
            settings.CorridorAlongCurvesOption = Autodesk.Civil.CorridorAlongCurveOption.CurveAtIncrement;
            settings.FrequencyAlongTangents = settings.FrequencyAlongCurves = m.MaxSpacing;
            settings.FrequencyAlongSpirals = settings.FrequencyAlongProfileCurves = m.MaxSpacing;
            settings.AppliedAtHorizontalGeometryPoints = settings.AppliedAtProfileGeometryPoints = true;
            settings.AppliedAtOffsetTargetGeometryPoints = true;
            var left = TargetLine(tr, space, axis, profile, run, true);
            var right = TargetLine(tr, space, axis, profile, run, false);
            Bind(region, m, eg, left, right, true);
        }
        road.Rebuild();
        for (int i = 0; i < runs.Length; i++)
        {
            var region = road.Baselines[0].BaselineRegions[i];
            var stations = region.SortedStations();
            foreach (var p in runs[i])
                if (!HasStation(stations, p.Station)) region.AddStation(p.Station, "Mốc điều khiển ngang");
        }
        road.Rebuild();
        ModelRules.CheckCodes(m, runs[0][0].Station, road.GetLinkCodes(), road.GetShapeCodes());
        AddSurface(m.TopSurface, m.TopCode, C.OverhangCorrectionType.TopLinks);
        AddSurface(m.DatumSurface, m.DatumCode, C.OverhangCorrectionType.BottomLinks);
        road.Rebuild();

        void AddSurface(string name, string code, C.OverhangCorrectionType correction)
        {
            var surface = road.CorridorSurfaces.Add(name, styles.Surface);
            surface.AddLinkCode(code, true);
            surface.OverhangCorrection = correction;
            surface.IsBuild = true;
            surface.Boundaries.AddCorridorExtentsBoundary(name).BoundaryType = C.CorridorSurfaceBoundaryType.OutsideBoundary;
        }
    }

    private static Point2d XY(C.Alignment axis, double station, double offset)
    {
        double x = 0, y = 0;
        axis.PointLocation(station, offset, ref x, ref y);
        return new(x, y);
    }

    private static Point3d Edge(C.Alignment axis, C.Profile profile, BankPoint p, bool left)
    {
        double width = left ? p.LeftWidth : p.RightWidth;
        var xy = XY(axis, p.Station, left ? -width : width);
        double z = profile.ElevationAt(p.Station) + width * (left ? p.LeftPercent : p.RightPercent) / 100;
        if (!double.IsFinite(z)) throw new InvalidOperationException($"Cao độ mép không hợp lệ tại {p.Station} m.");
        return new(xy.X, xy.Y, z);
    }

    // Polyline3d là nguồn target Civil thật, dùng đồng thời cho offset và elevation, không nối qua cầu.
    private static ObjectId TargetLine(Transaction tr, BlockTableRecord space, C.Alignment axis, C.Profile profile,
        BankPoint[] run, bool left)
    {
        using var points = new Point3dCollection(run.Select(p => Edge(axis, profile, p, left)).ToArray());
        using var line = new Polyline3d(Poly3dType.SimplePoly, points, false);
        var id = space.AppendEntity(line);
        tr.AddNewlyCreatedDBObject(line, true);
        return id;
    }

    private static (ObjectId Left, ObjectId Right) Bind(C.BaselineRegion region, ModelSpec m, ObjectId eg,
        ObjectId left, ObjectId right, bool write)
    {
        var targets = region.GetTargets();
        var byKey = new Dictionary<string, C.SubassemblyTargetInfo>();
        foreach (C.SubassemblyTargetInfo t in targets)
        {
            string key = $"{t.AssemblyGroupName}|{t.SubassemblyName}|{t.LogicalName}";
            if (!byKey.TryAdd(key, t)) throw new InvalidOperationException($"Target không duy nhất: {key}.");
        }
        ObjectId Map(string key, C.SubassemblyLogicalNameType kind, ObjectId expected)
        {
            if (!byKey.Remove(key, out var t) || t.TargetType != kind)
                throw new InvalidOperationException($"Vùng {region.Name} thiếu target {kind} hoặc sai kiểu: {key}.");
            if (write) t.TargetIds = new ObjectIdCollection(new[] { expected });
            var ids = t.TargetIds;
            if (ids.Count != 1 || ids[0].IsNull || (!expected.IsNull && ids[0] != expected))
                throw new InvalidOperationException($"Vùng {region.Name} sai liên kết target {key}.");
            return ids[0];
        }
        left = Map(m.LeftOffset, C.SubassemblyLogicalNameType.Offset, left);
        right = Map(m.RightOffset, C.SubassemblyLogicalNameType.Offset, right);
        if (left == right) throw new InvalidOperationException("Hai mép cùng dùng một đường target.");
        Map(m.LeftElevation, C.SubassemblyLogicalNameType.Elevation, left);
        Map(m.RightElevation, C.SubassemblyLogicalNameType.Elevation, right);
        foreach (var key in m.GroundTargets) Map(key, C.SubassemblyLogicalNameType.Surface, eg);
        if (byKey.Count != 0) throw new InvalidOperationException($"Target chưa đối chiếu: {string.Join(", ", byKey.Keys)}.");
        if (write) region.SetTargets(targets);
        return (left, right);
    }
}
