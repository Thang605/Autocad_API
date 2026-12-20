using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using C = Autodesk.Civil.DatabaseServices;

namespace MyFirstProject.Commands.CT.ThietKeTuyenTuDong;

internal static partial class ModelStage
{
    // Sai số số học để nhận diện cùng một lý trình Civil, không thay dung sai thiết kế.
    private const double StationEpsilon = 1e-6;
    private static bool Same(double a, double b) => Math.Abs(a - b) <= StationEpsilon;
    private static bool HasStation(double[] sorted, double s)
    {
        int k = Array.BinarySearch(sorted, s);
        if (k >= 0) return true;
        k = ~k;
        return (k > 0 && Same(sorted[k - 1], s)) || (k < sorted.Length && Same(sorted[k], s));
    }

    private static void CheckRegions(Transaction tr, C.Corridor road, ModelSpec m, C.Alignment axis, C.Profile profile,
        ObjectId assembly, ObjectId eg, BankPoint[][] runs, StyleIds styles, Segment[] exclusions)
    {
        if (road.IsOutOfDate || road.Baselines.Count != 1 || road.CodeSetStyleId != styles.Codes
            || ((C.Entity)road).StyleId != styles.Road || road.CorridorSurfaces.Count != 2)
            throw new InvalidOperationException("Corridor chưa cập nhật, sai style, số baseline hoặc số mặt.");
        var baseline = road.Baselines[0];
        if (baseline.AlignmentId != axis.ObjectId || baseline.ProfileId != profile.ObjectId
            || baseline.BaselineRegions.Count != runs.Length || baseline.NeedsProcessing)
            throw new InvalidOperationException("Sai liên kết tim, đường đỏ hoặc số vùng Corridor.");
        var top = CheckSurface(tr, road, m.TopSurface, m.TopCode, styles.Surface, C.OverhangCorrectionType.TopLinks);
        var datum = CheckSurface(tr, road, m.DatumSurface, m.DatumCode, styles.Surface, C.OverhangCorrectionType.BottomLinks);
        foreach (var gap in exclusions)
        {
            // Không chấp nhận tam giác tự nối hai vùng qua tim cầu hoặc phần do tuyến khác đảm nhận.
            int n = checked((int)Math.Ceiling((gap.End - gap.Start) / m.MaxSpacing));
            for (int k = 0; k < n; k++)
            {
                double station = gap.Start + (gap.End - gap.Start) * ((k + .5) / n);
                var center = XY(axis, station, 0);
                if (Covers(top, center) || Covers(datum, center))
                    throw new InvalidOperationException($"TIN nối qua ranh loại trừ tại {station} m.");
            }
        }
        for (int i = 0; i < runs.Length; i++)
        {
            var run = runs[i];
            var region = baseline.BaselineRegions[i];
            if (region.NeedsProcessing || region.AssemblyId != assembly || !Same(region.StartStation, run[0].Station)
                || !Same(region.EndStation, run[^1].Station) || region.GetOverriddenStations().Length != 0)
                throw new InvalidOperationException($"Sai ranh, Assembly hoặc có ghi đè vùng {region.Name}.");
            var ids = Bind(region, m, eg, ObjectId.Null, ObjectId.Null, false);
            CheckLine(tr, ids.Left, axis, profile, run, true, m);
            CheckLine(tr, ids.Right, axis, profile, run, false, m);
            AuditStations(m, axis, profile, baseline, region, run, top, datum);
        }
    }

    private static C.TinSurface CheckSurface(Transaction tr, C.Corridor road, string name, string code,
        ObjectId style, C.OverhangCorrectionType correction)
    {
        var s = road.CorridorSurfaces[name];
        if (!s.IsBuild || s.CorridorId != road.ObjectId || s.SurfaceStyleId != style || s.OverhangCorrection != correction
            || s.LinkCodes().Length != 1 || !s.LinkCodes().Contains(code) || !s.IsLinkCodeAsBreakLine(code)
            || s.Boundaries.Count != 1 || !s.Boundaries[0].IsCorridorExtents
            || s.Boundaries[0].BoundaryType != C.CorridorSurfaceBoundaryType.OutsideBoundary)
            throw new InvalidOperationException($"Sai mã, biên hoặc style mặt {name}.");
        var tin = Read<C.TinSurface>(tr, s.SurfaceId, name);
        using var triangles = tin.GetTriangles(false);
        if (tin.Name != name || tin.IsOutOfDate || triangles.Count == 0)
            throw new InvalidOperationException($"Mặt {name} chưa cập nhật hoặc thiếu tam giác.");
        return tin;
    }

    private static bool Covers(C.TinSurface surface, Point2d xy)
    {
        try { return double.IsFinite(surface.FindElevationAtXY(xy.X, xy.Y)); }
        catch (Autodesk.Civil.PointNotOnEntityException) { return false; }
    }

    private static void CheckLine(Transaction tr, ObjectId id, C.Alignment axis, C.Profile profile,
        BankPoint[] run, bool left, ModelSpec m)
    {
        var line = Read<Polyline3d>(tr, id, "Target mép");
        int index = 0;
        foreach (ObjectId vertex in line)
        {
            if (index >= run.Length) throw new InvalidOperationException($"Thừa đỉnh điều khiển từ {run[0].Station} m.");
            var p = run[index++];
            var actual = Read<PolylineVertex3d>(tr, vertex, "Đỉnh target").Position;
            var expected = Edge(axis, profile, p, left);
            CheckPosition(m, p.Station, expected, actual);
        }
        if (line.Closed || index != run.Length)
            throw new InvalidOperationException($"Sai đường điều khiển từ {run[0].Station} m.");
    }

    private static void CheckPosition(ModelSpec m, double station, Point3d expected, Point3d actual)
    {
        double delta = new Point2d(expected.X, expected.Y).GetDistanceTo(new Point2d(actual.X, actual.Y));
        if (!(delta <= m.XYTolerance && Math.Abs(expected.Z - actual.Z) <= m.ElevationTolerance))
            throw new InvalidOperationException($"Sai vị trí mép tại {station} m: lệch XY {delta} m, lệch Z {actual.Z - expected.Z} m.");
    }

    private static void AuditStations(ModelSpec m, C.Alignment axis, C.Profile profile, C.Baseline baseline,
        C.BaselineRegion region, BankPoint[] run, C.TinSurface top, C.TinSurface datum)
    {
        var stations = region.SortedStations();
        foreach (var p in run)
            if (!HasStation(stations, p.Station)) throw new InvalidOperationException($"Thiếu mặt cắt tại {p.Station} m.");
        int j = 1;
        foreach (double s in stations)
        {
            while (j < run.Length - 1 && s > run[j].Station) j++;
            var p = Same(s, run[j].Station) ? run[j] : Same(s, run[j - 1].Station) ? run[j - 1]
                : ModelRules.Interpolate(run[j - 1], run[j], s);
            try
            {
                var applied = baseline.GetAppliedAssemblyAtStation(s);
                if (applied == null || applied.AssemblyId != region.AssemblyId)
                    throw new InvalidOperationException("Không có Assembly thực của vùng.");
                CheckApplied(m, axis, profile, p, applied, top, datum);
            }
            catch (System.Exception ex) { throw new InvalidOperationException($"Mặt cắt {s} m: {ex.Message}", ex); }
        }
    }

    private static void CheckApplied(ModelSpec m, C.Alignment axis, C.Profile profile, BankPoint p,
        C.AppliedAssembly applied, C.TinSurface top, C.TinSurface datum)
    {
        double z = profile.ElevationAt(p.Station);
        var center = XY(axis, p.Station, 0);
        var links = applied.Links.Cast<C.CalculatedLink>().ToArray();
        ModelRules.CheckCodes(m, p.Station, links.SelectMany(l => l.CorridorCodes.Cast<string>()),
            applied.Shapes.Cast<C.CalculatedShape>().SelectMany(s => s.CorridorCodes.Cast<string>()));
        var surface = Points(m.TopCode);
        _ = Points(m.DatumCode);
        if (!surface.Any(q => Math.Abs(q.StationOffsetElevationToBaseline.Y) <= m.XYTolerance && Math.Abs(q.XYZ.Z - z) <= m.ElevationTolerance)
            || !(Math.Abs(top.FindElevationAtXY(center.X, center.Y) - z) <= m.ElevationTolerance)
            || !(datum.FindElevationAtXY(center.X, center.Y) <= z + m.ElevationTolerance))
            throw new InvalidOperationException("Tim Top không khớp đường đỏ hoặc Datum cao hơn Top.");
        Check(true, m.LeftEdgeCode);
        Check(false, m.RightEdgeCode);

        C.CalculatedPoint[] Points(string code)
        {
            var paths = links.Where(l => l.CorridorCodes.Cast<string>().Contains(code))
                .Select(l => l.CalculatedPoints.Cast<C.CalculatedPoint>().ToArray()).ToArray();
            ModelRules.CheckSpan(m, p, code, paths.SelectMany(path => path.Zip(path.Skip(1), (a, b) =>
                (a.StationOffsetElevationToBaseline.Y, a.XYZ.Z, b.StationOffsetElevationToBaseline.Y, b.XYZ.Z))));
            return paths.SelectMany(a => a).ToArray();
        }
        void Check(bool left, string code)
        {
            var edges = surface.Where(q => q.CorridorCodes.Cast<string>().Contains(code)
                && (left ? q.StationOffsetElevationToBaseline.Y < 0 : q.StationOffsetElevationToBaseline.Y > 0)).ToArray();
            if (edges.Length == 0) throw new InvalidOperationException($"Thiếu điểm {code} trên Top bên {(left ? "trái" : "phải")}.");
            var expected = Edge(axis, profile, p, left);
            foreach (var edge in edges)
            {
                var pt = edge.XYZ;
                ModelRules.CheckEdge(m, p, left, z, edge.StationOffsetElevationToBaseline.Y, pt.Z);
                CheckPosition(m, p.Station, expected, pt);
                if (!(Math.Abs(top.FindElevationAtXY(pt.X, pt.Y) - pt.Z) <= m.ElevationTolerance))
                    throw new InvalidOperationException($"Mép {code} không nằm trên TIN Top.");
            }
        }
    }
}
