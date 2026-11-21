using System;
using System.Collections.Generic;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

namespace MyFirstProject.Civil_Tool_2
{
    public enum RegionSpatialRelation { FullyInside, Intersecting, Outside }

    public sealed class RegionAnalysisItem
    {
        public int BaselineIndex { get; init; }
        public int RegionIndex { get; init; }
        public string BaselineName { get; init; } = string.Empty;
        public string RegionName { get; init; } = string.Empty;
        public double StartStation { get; init; }
        public double EndStation { get; init; }
        public bool CurrentIsEnabled { get; init; }
        public RegionSpatialRelation Relation { get; init; }
        public bool ShouldEnable => Relation != RegionSpatialRelation.Outside;
    }

    public sealed class CorridorPolylineAnalysisSummary
    {
        public List<RegionAnalysisItem> Items { get; } = new();
        public bool IsBoundaryClosed { get; init; }
        public int BoundaryVertexCount { get; init; }
        public int TotalCount => Items.Count;
        public int FullyInsideCount => Items.Count(x => x.Relation == RegionSpatialRelation.FullyInside);
        public int IntersectingCount => Items.Count(x => x.Relation == RegionSpatialRelation.Intersecting);
        public int EnableCount => FullyInsideCount + IntersectingCount;
        public int OutsideCount => TotalCount - EnableCount;
    }

    /// <summary>Phân tích vị trí các Region của Corridor so với Polyline ranh giới (kể cả cắt qua biên/mặt cắt).</summary>
    public static class CorridorRegionPolylineAnalyzer
    {
        private const double Eps = 1e-4;

        public static CorridorPolylineAnalysisSummary Analyze(Transaction tr, Corridor corridor, Curve boundaryCurve)
        {
            var poly = ExtractBoundaryPolygon(tr, boundaryCurve, out bool isClosed);
            var summary = new CorridorPolylineAnalysisSummary { IsBoundaryClosed = isClosed, BoundaryVertexCount = poly.Vertices.Count };

            for (int bIdx = 0; bIdx < corridor.Baselines.Count; bIdx++)
            {
                var baseline = corridor.Baselines[bIdx];
                bool isFl = baseline.IsFeatureLineBased();
                Alignment? alignment = !isFl && PersistentState.IsAlive(baseline.AlignmentId)
                    ? tr.GetObject(baseline.AlignmentId, OpenMode.ForRead) as Alignment
                    : null;
                List<double> hits = alignment != null ? FindAlignmentIntersectionStations(alignment, boundaryCurve) : new();

                for (int rIdx = 0; rIdx < baseline.BaselineRegions.Count; rIdx++)
                {
                    var region = baseline.BaselineRegions[rIdx];
                    summary.Items.Add(new RegionAnalysisItem
                    {
                        BaselineIndex = bIdx,
                        RegionIndex = rIdx,
                        BaselineName = baseline.Name ?? string.Empty,
                        RegionName = region.Name ?? string.Empty,
                        StartStation = region.StartStation,
                        EndStation = region.EndStation,
                        CurrentIsEnabled = region.NeedsProcessing,
                        Relation = ClassifyRegion(tr, baseline, alignment, isFl, region, poly, hits)
                    });
                }
            }
            return summary;
        }

        private static RegionSpatialRelation ClassifyRegion(
            Transaction tr, Baseline baseline, Alignment? alignment, bool isFeatureLine,
            BaselineRegion region, BoundaryPolygon2D poly, List<double> alignmentHits)
        {
            if (poly.Vertices.Count < 2) return RegionSpatialRelation.Outside;

            var centerPts = SampleCenterlinePoints(tr, baseline, alignment, isFeatureLine, region);
            int insideCount = 0;
            bool anyEdgeCrossed = false;
            for (int i = 0; i < centerPts.Count; i++)
            {
                if (poly.ContainsOrOnBoundary(centerPts[i], Eps)) insideCount++;
                if (i > 0 && !anyEdgeCrossed && poly.IntersectsSegment(centerPts[i - 1], centerPts[i], Eps))
                    anyEdgeCrossed = true;
            }

            bool hasHit = alignmentHits.Any(st => st >= region.StartStation - 1e-3 && st <= region.EndStation + 1e-3);
            if (poly.CloseEdges && centerPts.Count > 0 && insideCount == centerPts.Count && !anyEdgeCrossed && !hasHit)
                return RegionSpatialRelation.FullyInside;
            if (insideCount > 0 || anyEdgeCrossed || hasHit)
                return RegionSpatialRelation.Intersecting;

            return ClassifyByFootprint(region, alignment, centerPts, poly);
        }

        private static RegionSpatialRelation ClassifyByFootprint(
            BaselineRegion region, Alignment? alignment, List<Point2d> centerPts, BoundaryPolygon2D poly)
        {
            AppliedAssemblyCollection? applied;
            try { applied = region.AppliedAssemblies; } catch { return RegionSpatialRelation.Outside; }
            if (applied == null || applied.Count == 0) return RegionSpatialRelation.Outside;

            if (ProbeFootprintHitOrOutside(applied, alignment, centerPts, poly))
                return RegionSpatialRelation.Intersecting;
            if (centerPts.Count > 0 && !IsNearFootprintAabb(applied, alignment, centerPts, poly))
                return RegionSpatialRelation.Outside;

            bool prevOk = false;
            Point2d prevL = default, prevR = default;
            var quad = new Point2d[4];
            for (int i = 0; i < applied.Count; i++)
            {
                bool ok = TryGetAssemblyBounds(applied[i], alignment, poly, out Point2d left, out Point2d right, out _, out bool hit);
                if (hit) return RegionSpatialRelation.Intersecting;
                if (!ok) { prevOk = false; continue; }

                if (poly.ContainsOrOnBoundary(left, Eps) || poly.ContainsOrOnBoundary(right, Eps) ||
                    poly.IntersectsSegment(left, right, Eps))
                    return RegionSpatialRelation.Intersecting;

                if (prevOk)
                {
                    if (poly.IntersectsSegment(prevL, left, Eps) || poly.IntersectsSegment(prevR, right, Eps))
                        return RegionSpatialRelation.Intersecting;
                    quad[0] = prevL; quad[1] = prevR; quad[2] = right; quad[3] = left;
                    if (IsPointInOrOnRing(poly.Vertices[0], quad, true, Eps))
                        return RegionSpatialRelation.Intersecting;
                }
                prevL = left; prevR = right; prevOk = true;
            }
            return RegionSpatialRelation.Outside;
        }

        private static bool ProbeFootprintHitOrOutside(
            AppliedAssemblyCollection applied, Alignment? alignment, List<Point2d> centerPts, BoundaryPolygon2D poly)
        {
            int[] indices = applied.Count <= 2 ? new[] { 0, applied.Count - 1 } : new[] { 0, applied.Count / 2, applied.Count - 1 };
            foreach (int idx in indices.Distinct())
            {
                TryGetAssemblyBounds(applied[idx], alignment, poly, out _, out _, out _, out bool directHit);
                if (directHit) return true;
            }
            return false;
        }

        private static bool IsNearFootprintAabb(
            AppliedAssemblyCollection applied, Alignment? alignment, List<Point2d> centerPts, BoundaryPolygon2D poly)
        {
            double maxHw = 0.0;
            int[] indices = applied.Count <= 2 ? new[] { 0, applied.Count - 1 } : new[] { 0, applied.Count / 2, applied.Count - 1 };
            foreach (int idx in indices.Distinct())
            {
                if (TryGetAssemblyBounds(applied[idx], alignment, poly, out _, out _, out double hw, out _))
                    if (hw > maxHw) maxHw = hw;
            }
            ComputeBounds(centerPts, out double cMinX, out double cMinY, out double cMaxX, out double cMaxY);
            return poly.IntersectsAabb(cMinX, cMinY, cMaxX, cMaxY, Math.Max(maxHw * 2.0, 100.0));
        }

        private static bool TryGetAssemblyBounds(
            AppliedAssembly aa, Alignment? alignment, BoundaryPolygon2D poly,
            out Point2d left, out Point2d right, out double maxHalfWidth, out bool directHit)
        {
            left = default; right = default; maxHalfWidth = 0.0; directHit = false;
            double minOff = double.MaxValue, maxOff = double.MinValue;
            bool found = false;

            foreach (AppliedSubassembly sub in aa.GetAppliedSubassemblies())
            {
                var pts = sub.Points;
                if (pts == null || pts.Count == 0) continue;
                foreach (CalculatedPoint cp in pts)
                {
                    Point3d wPt = cp.XYZ;
                    if (!TryGetPointOffset(cp, wPt, alignment, out double off))
                    {
                        if (poly.ContainsOrOnBoundary(new Point2d(wPt.X, wPt.Y), Eps)) { directHit = true; return false; }
                        continue;
                    }
                    found = true;
                    maxHalfWidth = Math.Max(maxHalfWidth, Math.Abs(off));
                    if (off < minOff) { minOff = off; left = new Point2d(wPt.X, wPt.Y); }
                    if (off > maxOff) { maxOff = off; right = new Point2d(wPt.X, wPt.Y); }
                }
            }
            return found;
        }

        private static bool TryGetPointOffset(CalculatedPoint cp, Point3d wPt, Alignment? alignment, out double offset)
        {
            try { offset = cp.StationOffsetElevationToBaseline.Y; return true; } catch { }
            if (alignment != null)
            {
                try
                {
                    double st = 0.0, off = 0.0;
                    alignment.StationOffset(wPt.X, wPt.Y, ref st, ref off);
                    offset = off;
                    return true;
                }
                catch { }
            }
            offset = 0.0;
            return false;
        }

        private static List<Point2d> SampleCenterlinePoints(
            Transaction tr, Baseline baseline, Alignment? alignment, bool isFeatureLine, BaselineRegion region)
        {
            var pts = new List<Point2d>();
            double len = Math.Max(0.0, region.EndStation - region.StartStation);
            int count = len <= 1e-6 ? 1 : Math.Clamp((int)Math.Ceiling(len / 1.0) + 1, 9, 2001);
            double step = count > 1 ? len / (count - 1) : 0.0;

            for (int i = 0; i < count; i++)
            {
                double st = i == count - 1 ? region.EndStation : region.StartStation + i * step;
                if (alignment != null)
                {
                    try { double x = 0.0, y = 0.0; alignment.PointLocation(st, 0.0, ref x, ref y); pts.Add(new Point2d(x, y)); }
                    catch { }
                }
                else if (isFeatureLine)
                {
                    try { Point3d p = baseline.StationOffsetElevationToXYZ(new Point3d(st, 0.0, 0.0)); pts.Add(new Point2d(p.X, p.Y)); }
                    catch { }
                }
            }

            if (pts.Count == 0 && isFeatureLine && PersistentState.IsAlive(baseline.FeatureLineId) &&
                tr.GetObject(baseline.FeatureLineId, OpenMode.ForRead) is Autodesk.Civil.DatabaseServices.FeatureLine fl)
            {
                try
                {
                    foreach (Point3d p in fl.GetPoints(FeatureLinePointType.AllPoints)) pts.Add(new Point2d(p.X, p.Y));
                }
                catch { }
            }
            return pts;
        }

        private static List<double> FindAlignmentIntersectionStations(Alignment alignment, Curve boundaryCurve)
        {
            var result = new List<double>();
            try
            {
                using var xyPlane = new Plane(Point3d.Origin, Vector3d.ZAxis);
                using var pts = new Point3dCollection();
                alignment.IntersectWith(boundaryCurve, Intersect.OnBothOperands, xyPlane, pts, IntPtr.Zero, IntPtr.Zero);
                foreach (Point3d pt in pts)
                {
                    try
                    {
                        double st = 0.0, off = 0.0;
                        alignment.StationOffset(pt.X, pt.Y, ref st, ref off);
                        if (Math.Abs(off) < 0.1) result.Add(st);
                    }
                    catch { }
                }
            }
            catch { }
            return result;
        }

        private static BoundaryPolygon2D ExtractBoundaryPolygon(Transaction tr, Curve curve, out bool isExplicitlyClosed)
        {
            var raw = new List<Point2d>();
            if (curve is Polyline pl) ExtractLwPolylineWcs(pl, raw);
            else if (curve is Polyline3d pl3d) ExtractPolyline3dWcs(tr, pl3d, raw);
            else SampleCurveByDistance(curve, raw);

            var clean = new List<Point2d>(raw.Count);
            foreach (Point2d p in raw)
                if (clean.Count == 0 || clean[^1].GetDistanceTo(p) > 1e-5) clean.Add(p);

            isExplicitlyClosed = curve.Closed || (clean.Count >= 3 && clean[0].GetDistanceTo(clean[^1]) < 1e-3);
            if (clean.Count > 2 && clean[0].GetDistanceTo(clean[^1]) < 1e-4) clean.RemoveAt(clean.Count - 1);
            return new BoundaryPolygon2D(clean, clean.Count >= 3);
        }

        private static void ExtractLwPolylineWcs(Polyline pl, List<Point2d> output)
        {
            int n = pl.NumberOfVertices;
            for (int i = 0; i < n; i++)
            {
                Point3d p3 = pl.GetPoint3dAt(i);
                output.Add(new Point2d(p3.X, p3.Y));
                double bulge = pl.GetBulgeAt(i);
                if (Math.Abs(bulge) <= 1e-6 || (i == n - 1 && !pl.Closed)) continue;

                try
                {
                    double arcLen = Math.Abs(pl.GetDistanceAtParameter(Math.Min(i + 1.0, pl.EndParam)) - pl.GetDistanceAtParameter(i));
                    double sweep = 4.0 * Math.Atan(Math.Abs(bulge));
                    int steps = Math.Clamp(Math.Max((int)Math.Ceiling(sweep / (Math.PI / 36.0)), (int)Math.Ceiling(arcLen / 0.5)), 4, 128);
                    for (int s = 1; s < steps; s++)
                    {
                        double param = i + (double)s / steps;
                        if (param <= pl.EndParam)
                        {
                            Point3d arcPt = pl.GetPointAtParameter(param);
                            output.Add(new Point2d(arcPt.X, arcPt.Y));
                        }
                    }
                }
                catch { }
            }
        }

        private static void ExtractPolyline3dWcs(Transaction tr, Polyline3d pl3d, List<Point2d> output)
        {
            foreach (ObjectId vId in pl3d)
                if (PersistentState.IsAlive(vId) && tr.GetObject(vId, OpenMode.ForRead) is PolylineVertex3d vx)
                    output.Add(new Point2d(vx.Position.X, vx.Position.Y));

            if (output.Count < 2) { output.Clear(); SampleCurveByDistance(pl3d, output); }
        }

        private static void SampleCurveByDistance(Curve curve, List<Point2d> output)
        {
            try
            {
                double startDist = curve.GetDistanceAtParameter(curve.StartParam);
                double len = Math.Max(0.0, curve.GetDistanceAtParameter(curve.EndParam) - startDist);
                int steps = len <= 1e-6 ? 1 : Math.Clamp((int)Math.Ceiling(len / 0.5), 16, 20000);
                double step = len / steps;
                for (int i = 0; i <= steps; i++)
                {
                    Point3d p = curve.GetPointAtDist(i == steps ? startDist + len : startDist + i * step);
                    output.Add(new Point2d(p.X, p.Y));
                }
            }
            catch { }
        }

        private static void ComputeBounds(IReadOnlyList<Point2d> pts, out double minX, out double minY, out double maxX, out double maxY)
        {
            minX = double.MaxValue; minY = double.MaxValue; maxX = double.MinValue; maxY = double.MinValue;
            for (int i = 0; i < pts.Count; i++)
            {
                Point2d p = pts[i];
                if (p.X < minX) minX = p.X; if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X; if (p.Y > maxY) maxY = p.Y;
            }
        }

        private static bool IsPointInOrOnRing(Point2d pt, IReadOnlyList<Point2d> ring, bool closeEdges, double eps)
        {
            int n = ring.Count;
            if (n < 2) return false;
            if (!closeEdges) return IsPointOnSegment(pt, ring[0], ring[1], eps);
            for (int i = 0; i < n; i++)
                if (IsPointOnSegment(pt, ring[i], ring[(i + 1) % n], eps)) return true;

            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double yi = ring[i].Y, yj = ring[j].Y;
                if ((yi > pt.Y) != (yj > pt.Y) &&
                    pt.X < (ring[j].X - ring[i].X) * (pt.Y - yi) / (yj - yi) + ring[i].X)
                    inside = !inside;
            }
            return inside;
        }

        private static bool IsPointOnSegment(Point2d p, Point2d a, Point2d b, double eps)
        {
            if (p.X < Math.Min(a.X, b.X) - eps || p.X > Math.Max(a.X, b.X) + eps ||
                p.Y < Math.Min(a.Y, b.Y) - eps || p.Y > Math.Max(a.Y, b.Y) + eps)
                return false;

            double dx = b.X - a.X, dy = b.Y - a.Y, lenSq = dx * dx + dy * dy;
            if (lenSq <= eps * eps)
                return (p.X - a.X) * (p.X - a.X) + (p.Y - a.Y) * (p.Y - a.Y) <= eps * eps;

            double len = Math.Sqrt(lenSq);
            if (Math.Abs(dx * (p.Y - a.Y) - dy * (p.X - a.X)) / len > eps) return false;
            double proj = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len;
            return proj >= -eps && proj <= len + eps;
        }

        private static bool SegmentsIntersect(Point2d a, Point2d b, Point2d c, Point2d d, double eps)
        {
            if (Math.Max(a.X, b.X) < Math.Min(c.X, d.X) - eps || Math.Min(a.X, b.X) > Math.Max(c.X, d.X) + eps ||
                Math.Max(a.Y, b.Y) < Math.Min(c.Y, d.Y) - eps || Math.Min(a.Y, b.Y) > Math.Max(c.Y, d.Y) + eps)
                return false;

            if (IsPointOnSegment(a, c, d, eps) || IsPointOnSegment(b, c, d, eps) ||
                IsPointOnSegment(c, a, b, eps) || IsPointOnSegment(d, a, b, eps))
                return true;

            double d1 = Cross(a, b, c), d2 = Cross(a, b, d), d3 = Cross(c, d, a), d4 = Cross(c, d, b);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        private static double Cross(Point2d o, Point2d a, Point2d b) =>
            (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        private sealed class BoundaryPolygon2D
        {
            public IReadOnlyList<Point2d> Vertices { get; }
            public bool CloseEdges { get; }
            private readonly double _minX, _minY, _maxX, _maxY;

            public BoundaryPolygon2D(IReadOnlyList<Point2d> vertices, bool closeEdges)
            {
                Vertices = vertices;
                CloseEdges = closeEdges;
                if (vertices.Count > 0) ComputeBounds(vertices, out _minX, out _minY, out _maxX, out _maxY);
            }

            public bool ContainsOrOnBoundary(Point2d pt, double eps) =>
                Vertices.Count >= 2 &&
                pt.X >= _minX - eps && pt.X <= _maxX + eps && pt.Y >= _minY - eps && pt.Y <= _maxY + eps &&
                IsPointInOrOnRing(pt, Vertices, CloseEdges, eps);

            public bool IntersectsSegment(Point2d p1, Point2d p2, double eps)
            {
                if (Vertices.Count < 2) return false;
                if (Math.Max(p1.X, p2.X) < _minX - eps || Math.Min(p1.X, p2.X) > _maxX + eps ||
                    Math.Max(p1.Y, p2.Y) < _minY - eps || Math.Min(p1.Y, p2.Y) > _maxY + eps)
                    return false;

                int edgeCount = CloseEdges ? Vertices.Count : 1;
                for (int i = 0; i < edgeCount; i++)
                    if (SegmentsIntersect(p1, p2, Vertices[i], Vertices[(i + 1) % Vertices.Count], eps)) return true;
                return false;
            }

            public bool IntersectsAabb(double minX, double minY, double maxX, double maxY, double padding) =>
                Vertices.Count >= 2 &&
                !(maxX + padding < _minX || minX - padding > _maxX || maxY + padding < _minY || minY - padding > _maxY);
        }
    }
}
