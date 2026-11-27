using System;
using System.Collections.Generic;
using System.Linq;

using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil;
using Autodesk.Civil.DatabaseServices;

using MyFirstProject.Shared.UI;

using CadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;

namespace MyFirstProject.Commands.CTC.BatTatCorridorRegionPolyline
{
    /// <summary>Phân tích hình học Region – Polyline (lọc Extents + mặt cắt tối ưu).</summary>
    internal static partial class BatTatCorridorRegionPolylineService
    {
        private const double Eps = 1e-4;

        public static CorridorPolylineAnalysisSummary Analyze(Transaction tr, Corridor corridor, Curve boundaryCurve)
        {
            var poly = ExtractBoundaryPolygon(tr, boundaryCurve, out bool isClosed);
            var summary = new CorridorPolylineAnalysisSummary { IsBoundaryClosed = isClosed, BoundaryVertexCount = poly.Vertices.Count };
            bool invalidPoly = poly.Vertices.Count < 2;

            for (int bIdx = 0; bIdx < corridor.Baselines.Count; bIdx++)
            {
                Baseline baseline = corridor.Baselines[bIdx];
                if (invalidPoly) { AddAllOutside(summary, baseline, bIdx); continue; }

                bool isFl = baseline.IsFeatureLineBased();
                Alignment? alignment = !isFl && PersistentState.IsAlive(baseline.AlignmentId) ? tr.GetObject(baseline.AlignmentId, OpenMode.ForRead) as Alignment : null;
                FeatureLine? featureLine = isFl && PersistentState.IsAlive(baseline.FeatureLineId) ? tr.GetObject(baseline.FeatureLineId, OpenMode.ForRead) as FeatureLine : null;

                Extents3d? baselineExt = TryGetExtents((CadEntity?)alignment ?? featureLine);
                double baseDist = baselineExt.HasValue
                    ? poly.DistanceToAabb(baselineExt.Value.MinPoint.X, baselineExt.Value.MinPoint.Y, baselineExt.Value.MaxPoint.X, baselineExt.Value.MaxPoint.Y)
                    : 0.0;
                if (baselineExt.HasValue && baseDist > 500.0) { AddAllOutside(summary, baseline, bIdx); continue; }

                bool intersectOk = true;
                List<double> hits = (alignment != null && (!baselineExt.HasValue || baseDist <= 1.0))
                    ? FindAlignmentIntersectionStations(alignment, boundaryCurve, out intersectOk)
                    : new List<double>();
                bool intersectReliable = alignment != null && isClosed && intersectOk;

                for (int rIdx = 0; rIdx < baseline.BaselineRegions.Count; rIdx++)
                {
                    BaselineRegion region = baseline.BaselineRegions[rIdx];
                    var relation = ClassifyRegion(baseline, alignment, featureLine, isFl, region, poly, hits, intersectReliable);
                    summary.Items.Add(CreateItem(bIdx, rIdx, baseline, region, relation));
                }
            }
            return summary;
        }

        private static RegionAnalysisItem CreateItem(int bIdx, int rIdx, Baseline baseline, BaselineRegion region, RegionSpatialRelation relation) => new()
        {
            BaselineIndex = bIdx,
            RegionIndex = rIdx,
            BaselineName = baseline.Name ?? string.Empty,
            RegionName = region.Name ?? string.Empty,
            StartStation = region.StartStation,
            EndStation = region.EndStation,
            CurrentIsEnabled = region.NeedsProcessing,
            Relation = relation
        };

        private static void AddAllOutside(CorridorPolylineAnalysisSummary summary, Baseline baseline, int bIdx)
        {
            for (int rIdx = 0; rIdx < baseline.BaselineRegions.Count; rIdx++)
                summary.Items.Add(CreateItem(bIdx, rIdx, baseline, baseline.BaselineRegions[rIdx], RegionSpatialRelation.Outside));
        }

        private static Extents3d? TryGetExtents(CadEntity? ent) { try { return ent?.GeometricExtents; } catch { return null; } }

        private static RegionSpatialRelation ClassifyRegion(
            Baseline baseline, Alignment? alignment, FeatureLine? featureLine, bool isFeatureLine,
            BaselineRegion region, BoundaryPolygon2D poly, List<double> alignmentHits, bool intersectReliable)
        {
            if (alignmentHits.Any(st => st >= region.StartStation - 1e-3 && st <= region.EndStation + 1e-3))
                return RegionSpatialRelation.Intersecting;

            var centerPts = SampleCenterlinePoints(baseline, alignment, featureLine, isFeatureLine, region, 10.0, 3, 61);
            if (!intersectReliable && centerPts.Count >= 2)
            {
                BoundaryPolygon2D.ComputeBounds(centerPts, out double minX, out double minY, out double maxX, out double maxY);
                if (poly.DistanceToAabb(minX, minY, maxX, maxY) <= 50.0)
                    centerPts = SampleCenterlinePoints(baseline, alignment, featureLine, isFeatureLine, region, 2.0, 9, 501);
            }

            int insideCount = 0;
            bool anyEdgeCrossed = false;
            for (int i = 0; i < centerPts.Count; i++)
            {
                if (poly.ContainsOrOnBoundary(centerPts[i], Eps)) insideCount++;
                if (i > 0 && !anyEdgeCrossed && poly.IntersectsSegment(centerPts[i - 1], centerPts[i], Eps)) anyEdgeCrossed = true;
            }

            if (poly.CloseEdges && centerPts.Count > 0 && insideCount == centerPts.Count && !anyEdgeCrossed) return RegionSpatialRelation.FullyInside;
            if (insideCount > 0 || anyEdgeCrossed) return RegionSpatialRelation.Intersecting;
            return ClassifyByFootprint(region, centerPts, poly);
        }

        private static RegionSpatialRelation ClassifyByFootprint(BaselineRegion region, List<Point2d> centerPts, BoundaryPolygon2D poly)
        {
            double aabbDist = 0.0;
            if (centerPts.Count > 0)
            {
                BoundaryPolygon2D.ComputeBounds(centerPts, out double cMinX, out double cMinY, out double cMaxX, out double cMaxY);
                aabbDist = poly.DistanceToAabb(cMinX, cMinY, cMaxX, cMaxY);
                if (aabbDist > 500.0) return RegionSpatialRelation.Outside;
            }

            AppliedAssemblyCollection? applied;
            try { applied = region.AppliedAssemblies; } catch { return RegionSpatialRelation.Outside; }
            if (applied == null || applied.Count == 0) return RegionSpatialRelation.Outside;

            IReadOnlyList<double>? sortedStations = null;
            try { sortedStations = region.SortedStations(); } catch { }
            bool hasStations = sortedStations != null && sortedStations.Count == applied.Count;
            bool hasCenter = centerPts.Count > 0;

            double probedMaxHw = 0.0;
            int[] probeIdx = applied.Count <= 2 ? new[] { 0, applied.Count - 1 } : new[] { 0, applied.Count / 2, applied.Count - 1 };
            foreach (int idx in probeIdx.Distinct())
            {
                InterpolateCenterFrame(idx, applied.Count, sortedStations, hasStations, region, centerPts, out Point2d cPt, out Point2d norm);
                if (TryGetAssemblyBoundsFast(applied[idx], hasCenter, cPt, norm, poly, out Point2d pL, out Point2d pR, out double hw, out bool hit))
                {
                    if (poly.IntersectsSegment(pL, pR, Eps)) return RegionSpatialRelation.Intersecting;
                    if (hw > probedMaxHw) probedMaxHw = hw;
                }
                else if (hit) return RegionSpatialRelation.Intersecting;
            }

            double margin = Math.Max(probedMaxHw * 2.5, 40.0);
            if (hasCenter && aabbDist > margin) return RegionSpatialRelation.Outside;
            return SweepFootprintSections(applied, sortedStations, hasStations, region, centerPts, poly, margin);
        }

        private static RegionSpatialRelation SweepFootprintSections(
            AppliedAssemblyCollection applied, IReadOnlyList<double>? sortedStations, bool hasStations,
            BaselineRegion region, List<Point2d> centerPts, BoundaryPolygon2D poly, double margin)
        {
            bool hasCenter = centerPts.Count > 0, prevOk = false;
            double avgGap = applied.Count > 1 ? Math.Max(0.0, region.EndStation - region.StartStation) / (applied.Count - 1) : 0.0;
            Point2d prevL = default, prevR = default;
            var quad = new Point2d[4];

            for (int i = 0; i < applied.Count; i++)
            {
                InterpolateCenterFrame(i, applied.Count, sortedStations, hasStations, region, centerPts, out Point2d cPt, out Point2d norm);
                if (hasCenter)
                {
                    double localGap = hasStations
                        ? Math.Max(i > 0 ? Math.Abs(sortedStations![i] - sortedStations[i - 1]) : 0.0,
                                   i + 1 < applied.Count ? Math.Abs(sortedStations![i + 1] - sortedStations[i]) : 0.0)
                        : avgGap;
                    if (poly.DistanceToPoint(cPt) > margin + Math.Max(localGap, 25.0)) { prevOk = false; continue; }
                }

                bool ok = TryGetAssemblyBoundsFast(applied[i], hasCenter, cPt, norm, poly, out Point2d left, out Point2d right, out _, out bool hit);
                if (hit) return RegionSpatialRelation.Intersecting;
                if (!ok) { prevOk = false; continue; }

                if (poly.IntersectsSegment(left, right, Eps)) return RegionSpatialRelation.Intersecting;
                if (prevOk)
                {
                    if (poly.IntersectsSegment(prevL, left, Eps) || poly.IntersectsSegment(prevR, right, Eps)) return RegionSpatialRelation.Intersecting;
                    quad[0] = prevL; quad[1] = prevR; quad[2] = right; quad[3] = left;
                    if (BoundaryPolygon2D.IsPointInOrOnRing(poly.Vertices[0], quad, true, Eps)) return RegionSpatialRelation.Intersecting;
                }
                prevL = left; prevR = right; prevOk = true;
            }
            return RegionSpatialRelation.Outside;
        }

        private static void InterpolateCenterFrame(
            int idx, int appliedCount, IReadOnlyList<double>? sortedStations, bool hasStations,
            BaselineRegion region, List<Point2d> centerPts, out Point2d centerPt, out Point2d rightNormal)
        {
            if (centerPts.Count <= 1) { centerPt = centerPts.Count == 1 ? centerPts[0] : default; rightNormal = new Point2d(0.0, -1.0); return; }

            double t = appliedCount <= 1 ? 0.0 : idx / (double)(appliedCount - 1);
            if (appliedCount > 1 && hasStations)
            {
                double span = region.EndStation - region.StartStation;
                if (span > 1e-6) t = Math.Clamp((sortedStations![idx] - region.StartStation) / span, 0.0, 1.0);
            }

            double pos = t * (centerPts.Count - 1);
            int k = Math.Min((int)Math.Floor(pos), centerPts.Count - 2);
            double frac = pos - k;
            Point2d p0 = centerPts[k], p1 = centerPts[k + 1];
            centerPt = new Point2d(p0.X + (p1.X - p0.X) * frac, p0.Y + (p1.Y - p0.Y) * frac);

            double tx = p1.X - p0.X, ty = p1.Y - p0.Y;
            for (int step = 1; tx * tx + ty * ty < 1e-12 && step < centerPts.Count; step++)
            {
                int a = Math.Max(0, k - step), b = Math.Min(centerPts.Count - 1, k + 1 + step);
                tx = centerPts[b].X - centerPts[a].X; ty = centerPts[b].Y - centerPts[a].Y;
            }
            double len = Math.Sqrt(tx * tx + ty * ty);
            rightNormal = len >= 1e-6 ? new Point2d(ty / len, -tx / len) : new Point2d(0.0, -1.0);
        }

        private static bool TryGetAssemblyBoundsFast(
            AppliedAssembly aa, bool hasCenterPt, Point2d centerPt, Point2d rightNormal, BoundaryPolygon2D poly,
            out Point2d left, out Point2d right, out double halfWidth, out bool directHit)
        {
            left = default; right = default; halfWidth = 0.0; directHit = false;
            double nx = rightNormal.X, ny = rightNormal.Y, minProj = double.MaxValue, maxProj = double.MinValue;
            bool found = false;

            foreach (AppliedSubassembly sub in aa.GetAppliedSubassemblies())
            {
                var pts = sub.Points;
                if (pts == null || pts.Count == 0) continue;
                foreach (CalculatedPoint cp in pts)
                {
                    Point3d wPt = cp.XYZ;
                    var pt2d = new Point2d(wPt.X, wPt.Y);
                    if (poly.ContainsOrOnBoundary(pt2d, Eps)) { directHit = true; return false; }
                    double proj = wPt.X * nx + wPt.Y * ny;
                    found = true;
                    if (proj < minProj) { minProj = proj; left = pt2d; }
                    if (proj > maxProj) { maxProj = proj; right = pt2d; }
                }
            }
            if (!found) return false;

            double cProj = hasCenterPt ? (centerPt.X * nx + centerPt.Y * ny) : 0.5 * (minProj + maxProj);
            halfWidth = Math.Max(Math.Abs(maxProj - cProj), Math.Abs(minProj - cProj));
            return true;
        }

        private static List<Point2d> SampleCenterlinePoints(
            Baseline baseline, Alignment? alignment, FeatureLine? featureLine, bool isFeatureLine,
            BaselineRegion region, double stepMeters, int minSamples, int maxSamples)
        {
            var pts = new List<Point2d>();
            double len = Math.Max(0.0, region.EndStation - region.StartStation);
            int count = len <= 1e-6 ? 1 : Math.Clamp((int)Math.Ceiling(len / stepMeters) + 1, minSamples, maxSamples);
            double step = count > 1 ? len / (count - 1) : 0.0;

            for (int i = 0; i < count; i++)
            {
                double st = i == count - 1 ? region.EndStation : region.StartStation + i * step;
                if (alignment != null)
                {
                    try { double x = 0.0, y = 0.0; alignment.PointLocation(st, 0.0, ref x, ref y); pts.Add(new Point2d(x, y)); } catch { }
                }
                else if (isFeatureLine)
                {
                    try { Point3d p = baseline.StationOffsetElevationToXYZ(new Point3d(st, 0.0, 0.0)); pts.Add(new Point2d(p.X, p.Y)); } catch { }
                }
            }

            if (pts.Count == 0 && featureLine != null)
                try { foreach (Point3d p in featureLine.GetPoints(FeatureLinePointType.AllPoints)) pts.Add(new Point2d(p.X, p.Y)); } catch { }
            return pts;
        }

        private static List<double> FindAlignmentIntersectionStations(Alignment alignment, Curve boundaryCurve, out bool succeeded)
        {
            var result = new List<double>();
            succeeded = false;
            try
            {
                using var xyPlane = new Plane(Point3d.Origin, Vector3d.ZAxis);
                using var pts = new Point3dCollection();
                alignment.IntersectWith(boundaryCurve, Intersect.OnBothOperands, xyPlane, pts, IntPtr.Zero, IntPtr.Zero);
                succeeded = true;
                foreach (Point3d pt in pts)
                    try
                    {
                        double st = 0.0, off = 0.0;
                        alignment.StationOffset(pt.X, pt.Y, ref st, ref off);
                        if (Math.Abs(off) < 0.1) result.Add(st);
                    }
                    catch { }
            }
            catch { }
            return result;
        }

        private static BoundaryPolygon2D ExtractBoundaryPolygon(Transaction tr, Curve curve, out bool isExplicitlyClosed)
        {
            var raw = new List<Point2d>();
            if (curve is Polyline pl) ExtractLwPolylineWcs(pl, raw);
            else if (curve is Polyline3d pl3d) ExtractPolyline3dWcs(tr, pl3d, raw);
            else if (curve is Polyline2d pl2d) ExtractPolyline2dWcs(tr, pl2d, raw);
            else SampleCurveByDistance(curve, raw);

            var clean = new List<Point2d>(raw.Count);
            foreach (Point2d p in raw) if (clean.Count == 0 || clean[^1].GetDistanceTo(p) > 1e-5) clean.Add(p);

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
                    int steps = Math.Clamp(Math.Max((int)Math.Ceiling(sweep / (Math.PI / 18.0)), (int)Math.Ceiling(arcLen / 2.0)), 4, 32);
                    for (int s = 1; s < steps; s++)
                    {
                        double param = i + (double)s / steps;
                        if (param <= pl.EndParam) { Point3d arcPt = pl.GetPointAtParameter(param); output.Add(new Point2d(arcPt.X, arcPt.Y)); }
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

        private static void ExtractPolyline2dWcs(Transaction tr, Polyline2d pl2d, List<Point2d> output)
        {
            if (pl2d.PolyType == Poly2dType.SimplePoly)
            {
                foreach (ObjectId vId in pl2d)
                {
                    if (!PersistentState.IsAlive(vId) || tr.GetObject(vId, OpenMode.ForRead) is not Vertex2d v2) continue;
                    if (Math.Abs(v2.Bulge) > 1e-6) { output.Clear(); break; }
                    Point3d p3 = pl2d.VertexPosition(v2);
                    output.Add(new Point2d(p3.X, p3.Y));
                }
                if (output.Count >= 2) return;
            }
            SampleCurveByDistance(pl2d, output);
        }

        private static void SampleCurveByDistance(Curve curve, List<Point2d> output)
        {
            try
            {
                double startDist = curve.GetDistanceAtParameter(curve.StartParam);
                double len = Math.Max(0.0, curve.GetDistanceAtParameter(curve.EndParam) - startDist);
                int steps = len <= 1e-6 ? 1 : Math.Clamp((int)Math.Ceiling(len / 2.0), 16, 2000);
                double step = len / steps;
                for (int i = 0; i <= steps; i++)
                {
                    Point3d p = curve.GetPointAtDist(i == steps ? startDist + len : startDist + i * step);
                    output.Add(new Point2d(p.X, p.Y));
                }
            }
            catch { }
        }
    }
}
