using System;
using System.Collections.Generic;
using System.Xml.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using OSGeo.MapGuide;

using AcadColor = Autodesk.AutoCAD.Colors.Color;
using AcadEntity = Autodesk.AutoCAD.DatabaseServices.Entity;
using DBObject = Autodesk.AutoCAD.DatabaseServices.DBObject;
using DrawColor = System.Drawing.Color;

namespace Civil3DCsharp
{
    public partial class AT_ExportKmlCustom_Commands
    {
        private const int MaxPatternSegmentsPerHatch = 20000;

        internal static string SafeGetHatchPatternName(Hatch hatch)
        {
            try { return hatch.PatternName ?? string.Empty; }
            catch { return string.Empty; }
        }

        internal static string SafeGetEntityLayer(AcadEntity ent)
        {
            try { return ent.Layer ?? string.Empty; }
            catch { return string.Empty; }
        }

        internal sealed class HatchStyleInfo
        {
            public bool IsSolidOrGradient { get; set; }
            public DrawColor ForegroundRgb { get; set; } = DrawColor.White;
            public DrawColor? BackgroundRgb { get; set; }
            public byte FillAlpha { get; set; } = 204;
        }

        internal sealed class HatchPolygon3d
        {
            public List<Point3d> OuterRing { get; } = new List<Point3d>();
            public List<List<Point3d>> InnerRings { get; } = new List<List<Point3d>>();
        }

        internal static HatchStyleInfo ResolveHatchStyleInfo(
            Hatch hatch, Transaction tr, BlockExportContext? blockCtx,
            int defaultOpacityPercent, bool respectCadTransparency)
        {
            bool isGradient = false;
            try { isGradient = hatch.HatchObjectType == HatchObjectType.GradientObject || hatch.IsGradient; } catch { }

            bool isSolid = false;
            try
            {
                isSolid = hatch.IsSolidFill ||
                          string.Equals(SafeGetHatchPatternName(hatch), "SOLID", StringComparison.OrdinalIgnoreCase);
            }
            catch { }

            ObjectId effectiveLayerId = ResolveEffectiveLayerId(hatch, tr, blockCtx);
            DrawColor fgRgb = ResolveEntityRgb(hatch, tr, blockCtx);

            if (isGradient)
            {
                try
                {
                    GradientColor[] gCols = hatch.GetGradientColors();
                    if (gCols != null && gCols.Length > 0)
                    {
                        DrawColor c0 = AcadColorToRgb(gCols[0].get_Color(), tr, effectiveLayerId, blockCtx);
                        if (gCols.Length >= 2 && !hatch.GradientOneColorMode)
                        {
                            DrawColor c1 = AcadColorToRgb(gCols[1].get_Color(), tr, effectiveLayerId, blockCtx);
                            fgRgb = DrawColor.FromArgb((c0.R + c1.R) / 2, (c0.G + c1.G) / 2, (c0.B + c1.B) / 2);
                        }
                        else fgRgb = c0;
                    }
                }
                catch { }
            }

            DrawColor? bgRgb = null;
            if (!isSolid && !isGradient)
            {
                try
                {
                    AcadColor bg = hatch.BackgroundColor;
                    if (bg != null && !bg.IsNone && bg.ColorMethod != ColorMethod.None)
                    {
                        bgRgb = AcadColorToRgb(bg, tr, effectiveLayerId, blockCtx);
                    }
                }
                catch { }
            }

            return new HatchStyleInfo
            {
                IsSolidOrGradient = isSolid || isGradient,
                ForegroundRgb = fgRgb,
                BackgroundRgb = bgRgb,
                FillAlpha = ResolveFillAlpha(hatch, tr, blockCtx, defaultOpacityPercent, respectCadTransparency)
            };
        }

        public static List<List<Point3d>> GetPointsFromHatch(Hatch hatch, Matrix3d? transform = null, Transaction? tr = null)
        {
            var allLoops = new List<List<Point3d>>();
            foreach (HatchPolygon3d poly in ExtractHatchPolygonHierarchy(hatch, tr, transform))
            {
                if (poly.OuterRing.Count >= 4) allLoops.Add(poly.OuterRing);
                foreach (List<Point3d> inner in poly.InnerRings)
                {
                    if (inner.Count >= 4) allLoops.Add(inner);
                }
            }
            return allLoops;
        }

        internal static List<HatchPolygon3d> ExtractHatchPolygonHierarchy(Hatch hatch, Transaction? tr, Matrix3d? combinedTransform)
        {
            var result = new List<HatchPolygon3d>();
            if (hatch == null) return result;

            List<List<Point2d>> loops2d = ExtractLoopsFromHatch2d(hatch);
            if (loops2d.Count == 0)
            {
                try
                {
                    using Hatch? cloned = hatch.Clone() as Hatch;
                    if (cloned != null)
                    {
                        cloned.EvaluateHatch(true);
                        loops2d = ExtractLoopsFromHatch2d(cloned);
                    }
                }
                catch { }
            }
            if (loops2d.Count == 0 && tr != null) loops2d = ExtractLoopsFromAssociatedCurves2d(hatch, tr);
            if (loops2d.Count == 0) return result;

            var validLoops = new List<List<Point2d>>();
            var absAreas = new List<double>();
            foreach (List<Point2d> raw in loops2d)
            {
                List<Point2d> cleaned = NormalizeClosedLoop2d(raw);
                if (cleaned.Count < 4) continue;
                double area = Math.Abs(ComputeSignedArea2d(cleaned));
                if (area < 1e-8) continue;
                validLoops.Add(cleaned);
                absAreas.Add(area);
            }
            if (validLoops.Count == 0) return result;

            Plane plane = new Plane(Point3d.Origin, hatch.Normal);
            Matrix3d ocsToWcs = Matrix3d.PlaneToWorld(plane);
            if (combinedTransform.HasValue) ocsToWcs = combinedTransform.Value * ocsToWcs;

            HatchStyle hStyle = HatchStyle.Normal;
            try { hStyle = hatch.HatchStyle; } catch { }

            return BuildPolygonHierarchyFromLoops(validLoops, absAreas, hatch.Elevation, ocsToWcs, hStyle);
        }

        private static List<HatchPolygon3d> BuildPolygonHierarchyFromLoops(
            List<List<Point2d>> loops, List<double> absAreas, double elevation, Matrix3d ocsToWcs, HatchStyle hStyle)
        {
            int n = loops.Count;
            double[] minX = new double[n], maxX = new double[n], minY = new double[n], maxY = new double[n];
            for (int i = 0; i < n; i++)
            {
                minX[i] = minY[i] = double.MaxValue;
                maxX[i] = maxY[i] = double.MinValue;
                foreach (Point2d p in loops[i])
                {
                    if (p.X < minX[i]) minX[i] = p.X;
                    if (p.X > maxX[i]) maxX[i] = p.X;
                    if (p.Y < minY[i]) minY[i] = p.Y;
                    if (p.Y > maxY[i]) maxY[i] = p.Y;
                }
            }

            int[] depth = new int[n];
            int[] parent = new int[n];
            Array.Fill(parent, -1);
            for (int i = 0; i < n; i++)
            {
                double bestArea = double.MaxValue;
                Point2d probe = new Point2d((loops[i][0].X + loops[i][1].X) * 0.5, (loops[i][0].Y + loops[i][1].Y) * 0.5);
                for (int j = 0; j < n; j++)
                {
                    if (i == j || absAreas[j] <= absAreas[i] + 1e-6) continue;
                    if (minX[i] < minX[j] - 1e-4 || maxX[i] > maxX[j] + 1e-4 ||
                        minY[i] < minY[j] - 1e-4 || maxY[i] > maxY[j] + 1e-4) continue;
                    if (!IsPointInPolygon2d(probe, loops[j])) continue;
                    depth[i]++;
                    if (absAreas[j] < bestArea) { bestArea = absAreas[j]; parent[i] = j; }
                }
            }

            var result = new List<HatchPolygon3d>();
            var outerMap = new Dictionary<int, HatchPolygon3d>();
            for (int i = 0; i < n; i++)
            {
                bool isOuter = hStyle == HatchStyle.Normal ? (depth[i] % 2) == 0 : depth[i] == 0;
                if (!isOuter) continue;
                var poly = new HatchPolygon3d();
                poly.OuterRing.AddRange(ToWorldRing3d(loops[i], elevation, ocsToWcs, ccw: true));
                outerMap[i] = poly;
                result.Add(poly);
            }

            if (hStyle != HatchStyle.Ignore)
            {
                for (int i = 0; i < n; i++)
                {
                    bool isInner = hStyle == HatchStyle.Outer ? depth[i] == 1 : (depth[i] % 2) == 1;
                    if (!isInner || parent[i] < 0) continue;
                    if (outerMap.TryGetValue(parent[i], out HatchPolygon3d? outerPoly))
                    {
                        outerPoly.InnerRings.Add(ToWorldRing3d(loops[i], elevation, ocsToWcs, ccw: false));
                    }
                }
            }
            return result;
        }

        private static List<List<Point2d>> ExtractLoopsFromHatch2d(Hatch hatch)
        {
            var loops = new List<List<Point2d>>();
            int loopCount = 0;
            try { loopCount = hatch.NumberOfLoops; } catch { return loops; }

            for (int i = 0; i < loopCount; i++)
            {
                try
                {
                    HatchLoop loop = hatch.GetLoopAt(i);
                    List<Point2d> pts = loop.IsPolyline ? ExtractPolylineLoop2d(loop.Polyline) : ExtractCurveLoop2d(loop.Curves);
                    if (pts.Count >= 3) loops.Add(pts);
                }
                catch { }
            }
            return loops;
        }

        private static List<Point2d> ExtractPolylineLoop2d(BulgeVertexCollection bvc)
        {
            var pts = new List<Point2d>();
            int count = bvc.Count;
            for (int j = 0; j < count; j++)
            {
                Point2d p1 = bvc[j].Vertex;
                double bulge = bvc[j].Bulge;
                Point2d p2 = bvc[(j + 1) % count].Vertex;
                if (p1.GetDistanceTo(p2) < 1e-6 && Math.Abs(bulge) < 1e-6) continue;
                SampleBulgeArc2d(p1, p2, bulge, pts);
            }
            return pts;
        }

        private static void SampleBulgeArc2d(Point2d p1, Point2d p2, double bulge, List<Point2d> output)
        {
            double dx = p2.X - p1.X, dy = p2.Y - p1.Y;
            double chord = Math.Sqrt(dx * dx + dy * dy);
            double theta = 4.0 * Math.Atan(bulge);
            double sinHalf = Math.Sin(Math.Abs(theta) * 0.5);
            if (chord < 1e-9 || Math.Abs(bulge) < 1e-6 || sinHalf < 1e-9)
            {
                output.Add(p1);
                return;
            }

            double radius = chord / (2.0 * sinHalf);
            double cotHalf = (1.0 - bulge * bulge) / (2.0 * bulge);
            double cx = (p1.X + p2.X) * 0.5 + cotHalf * (-dy * 0.5);
            double cy = (p1.Y + p2.Y) * 0.5 + cotHalf * (dx * 0.5);
            double startAngle = Math.Atan2(p1.Y - cy, p1.X - cx);
            int steps = Math.Clamp((int)Math.Ceiling(Math.Max(Math.Abs(theta) / (Math.PI / 18.0), (radius * Math.Abs(theta)) / 0.5)), 6, 96);

            for (int s = 0; s < steps; s++)
            {
                double ang = startAngle + theta * s / steps;
                output.Add(new Point2d(cx + radius * Math.Cos(ang), cy + radius * Math.Sin(ang)));
            }
        }

        private static List<Point2d> ExtractCurveLoop2d(Curve2dCollection curves)
        {
            var segments = new List<List<Point2d>>();
            foreach (Curve2d c in curves)
            {
                List<Point2d> seg = SampleCurve2dSegment(c);
                if (seg.Count >= 2) segments.Add(seg);
            }
            return ChainCurveSegments2d(segments);
        }

        private static List<Point2d> SampleCurve2dSegment(Curve2d c)
        {
            var pts = new List<Point2d>();
            if (c is LineSegment2d line) { pts.Add(line.StartPoint); pts.Add(line.EndPoint); return pts; }

            int n = c is CircularArc2d ? 24 : 32;
            try
            {
                Point2d[] samples = c.GetSamplePoints(n);
                if (samples != null && samples.Length >= 2) { pts.AddRange(samples); return pts; }
            }
            catch { }

            try
            {
                Interval iv = c.GetInterval();
                if (iv.IsBounded)
                {
                    for (int i = 0; i <= n; i++) pts.Add(c.EvaluatePoint(iv.LowerBound + (iv.UpperBound - iv.LowerBound) * i / n));
                    return pts;
                }
            }
            catch { }

            try { if (c.HasStartPoint) pts.Add(c.StartPoint); if (c.HasEndPoint) pts.Add(c.EndPoint); } catch { }
            return pts;
        }

        private static List<Point2d> ChainCurveSegments2d(List<List<Point2d>> segments)
        {
            var result = new List<Point2d>();
            if (segments.Count == 0) return result;

            var first = new List<Point2d>(segments[0]);
            if (segments.Count >= 2)
            {
                var second = segments[1];
                double endD = Math.Min(first[^1].GetDistanceTo(second[0]), first[^1].GetDistanceTo(second[^1]));
                double startD = Math.Min(first[0].GetDistanceTo(second[0]), first[0].GetDistanceTo(second[^1]));
                if (startD + 1e-6 < endD) first.Reverse();
            }

            result.AddRange(first);
            for (int i = 1; i < segments.Count; i++)
            {
                var seg = new List<Point2d>(segments[i]);
                Point2d curr = result[^1];
                if (curr.GetDistanceTo(seg[^1]) + 1e-6 < curr.GetDistanceTo(seg[0])) seg.Reverse();
                int startIdx = curr.GetDistanceTo(seg[0]) < 1e-4 ? 1 : 0;
                for (int k = startIdx; k < seg.Count; k++) result.Add(seg[k]);
            }
            return result;
        }

        private static List<List<Point2d>> ExtractLoopsFromAssociatedCurves2d(Hatch hatch, Transaction tr)
        {
            var loops = new List<List<Point2d>>();
            try
            {
                ObjectIdCollection assocIds = hatch.GetAssociatedObjectIds();
                if (assocIds == null || assocIds.Count == 0) return loops;

                Matrix3d wcsToOcs = Matrix3d.WorldToPlane(new Plane(Point3d.Origin, hatch.Normal));
                foreach (ObjectId id in assocIds)
                {
                    if (id.IsNull || !id.IsValid || id.IsErased) continue;
                    if (tr.GetObject(id, OpenMode.ForRead) is Curve c)
                    {
                        List<Point3d> pts3d = GetPointsFromCurve(c, tr);
                        if (pts3d.Count >= 3)
                        {
                            var pts2d = new List<Point2d>(pts3d.Count);
                            foreach (Point3d p in pts3d)
                            {
                                Point3d ocs = p.TransformBy(wcsToOcs);
                                pts2d.Add(new Point2d(ocs.X, ocs.Y));
                            }
                            loops.Add(pts2d);
                        }
                    }
                }
            }
            catch { }
            return loops;
        }

        private static List<Point2d> NormalizeClosedLoop2d(List<Point2d> raw)
        {
            var pts = new List<Point2d>(raw.Count + 1);
            foreach (Point2d p in raw)
            {
                if (pts.Count == 0 || pts[^1].GetDistanceTo(p) > 1e-5) pts.Add(p);
            }
            if (pts.Count >= 2 && pts[0].GetDistanceTo(pts[^1]) <= 1e-5) pts.RemoveAt(pts.Count - 1);
            if (pts.Count < 3) return new List<Point2d>();
            pts.Add(pts[0]);
            return pts;
        }

        private static double ComputeSignedArea2d(List<Point2d> ring)
        {
            double sum = 0;
            for (int i = 0; i < ring.Count - 1; i++)
                sum += ring[i].X * ring[i + 1].Y - ring[i + 1].X * ring[i].Y;
            return sum * 0.5;
        }

        private static bool IsPointInPolygon2d(Point2d pt, List<Point2d> ring)
        {
            bool inside = false;
            for (int i = 0; i < ring.Count - 1; i++)
            {
                Point2d a = ring[i], b = ring[i + 1];
                if (((a.Y > pt.Y) != (b.Y > pt.Y)) && (pt.X < (b.X - a.X) * (pt.Y - a.Y) / (b.Y - a.Y + 1e-18) + a.X))
                    inside = !inside;
            }
            return inside;
        }

        private static List<Point3d> ToWorldRing3d(List<Point2d> ring2d, double elevation, Matrix3d ocsToWcs, bool ccw)
        {
            var oriented = new List<Point2d>(ring2d);
            double area = ComputeSignedArea2d(oriented);
            if ((ccw && area < 0) || (!ccw && area > 0)) oriented.Reverse();

            var result = new List<Point3d>(oriented.Count);
            foreach (Point2d p in oriented) result.Add(new Point3d(p.X, p.Y, elevation).TransformBy(ocsToWcs));
            return result;
        }

        internal static List<List<Point3d>> ExtractHatchPatternSegments(Hatch hatch, Matrix3d? combinedTransform, out bool exceededLimit)
        {
            exceededLimit = false;
            var segments = new List<List<Point3d>>();
            var exploded = new DBObjectCollection();
            Matrix3d? postTransform = null;
            Hatch? cloned = null;

            try
            {
                cloned = hatch.Clone() as Hatch;
                if (cloned != null && combinedTransform.HasValue)
                {
                    try { cloned.TransformBy(combinedTransform.Value); }
                    catch
                    {
                        // Block scale lệch trục (X != Y): nổ ở tọa độ cục bộ rồi biến đổi từng điểm
                        cloned.Dispose();
                        cloned = null;
                        postTransform = combinedTransform;
                    }
                }

                (cloned ?? hatch).Explode(exploded);
                foreach (DBObject obj in exploded)
                {
                    if (obj is Curve c)
                    {
                        List<Point3d> pts = GetPointsFromCurve(c, null);
                        if (pts.Count >= 2)
                        {
                            if (postTransform.HasValue)
                            {
                                for (int i = 0; i < pts.Count; i++) pts[i] = pts[i].TransformBy(postTransform.Value);
                            }
                            segments.Add(pts);
                        }
                    }
                    else if (obj is DBPoint dp)
                    {
                        Point3d p = postTransform.HasValue ? dp.Position.TransformBy(postTransform.Value) : dp.Position;
                        segments.Add(new List<Point3d> { p, new Point3d(p.X + 0.02, p.Y, p.Z) });
                    }

                    if (segments.Count >= MaxPatternSegmentsPerHatch) { exceededLimit = true; break; }
                }
            }
            catch { }
            finally
            {
                foreach (DBObject obj in exploded) { try { obj.Dispose(); } catch { } }
                if (cloned != null) { try { cloned.Dispose(); } catch { } }
            }
            return segments;
        }

        internal static bool ExportHatchEnhanced(
            Hatch hatch, string name, Transaction tr, BlockExportContext? blockCtx,
            KmlHatchExportMode hatchMode, int hatchOpacityPercent, bool respectCadTransparency,
            double hatchLineWidth, XNamespace ns, XElement documentNode,
            MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory,
            ref int successHatches, ref int successLines, ref int failed)
        {
            HatchStyleInfo style = ResolveHatchStyleInfo(hatch, tr, blockCtx, hatchOpacityPercent, respectCadTransparency);
            Matrix3d? combinedTransform = blockCtx?.Transform;
            List<HatchPolygon3d> polygons = ExtractHatchPolygonHierarchy(hatch, tr, combinedTransform);

            if (style.IsSolidOrGradient || hatchMode == KmlHatchExportMode.PolygonFillOnly)
            {
                List<XElement> kmlPolys = BuildKmlPolygons(polygons, ns, transform, geoFactory);
                if (kmlPolys.Count > 0)
                {
                    documentNode.Add(BuildHatchPolygonPlacemark(hatch, name, style.ForegroundRgb, style.ForegroundRgb,
                        style.FillAlpha, hatchLineWidth, kmlPolys, ns));
                    successHatches++;
                    return true;
                }
            }

            List<List<Point3d>> patternSegs = ExtractHatchPatternSegments(hatch, combinedTransform, out bool exceededLimit);
            var geomElements = new List<XElement>();
            if (!exceededLimit)
            {
                foreach (List<Point3d> seg in patternSegs)
                {
                    XElement? ls = BuildKmlLineString(seg, ns, transform, geoFactory);
                    if (ls != null) geomElements.Add(ls);
                }
            }

            bool needBgPoly = style.BackgroundRgb.HasValue || hatchMode == KmlHatchExportMode.PatternAndPolygonFill || geomElements.Count == 0;
            if (needBgPoly)
            {
                List<XElement> kmlPolys = BuildKmlPolygons(polygons, ns, transform, geoFactory);
                if (kmlPolys.Count > 0 && (geomElements.Count == 0 || exceededLimit))
                {
                    documentNode.Add(BuildHatchPolygonPlacemark(hatch, name, style.ForegroundRgb, style.ForegroundRgb,
                        style.FillAlpha, hatchLineWidth, kmlPolys, ns));
                    successHatches++;
                    return true;
                }
                geomElements.AddRange(kmlPolys);
            }

            if (geomElements.Count == 0) { failed++; return false; }

            DrawColor polyRgb = style.BackgroundRgb ?? style.ForegroundRgb;
            byte polyAlpha = style.BackgroundRgb.HasValue ? style.FillAlpha : (byte)Math.Clamp(style.FillAlpha / 3, 25, 100);
            XElement styleEl = needBgPoly
                ? BuildPolygonStyle(ns, style.ForegroundRgb, polyRgb, polyAlpha, hatchLineWidth)
                : new XElement(ns + "Style", new XElement(ns + "LineStyle",
                    new XElement(ns + "color", FormatKmlColor(style.ForegroundRgb, 255)),
                    new XElement(ns + "width", hatchLineWidth.ToString("F1"))));

            documentNode.Add(new XElement(ns + "Placemark",
                new XElement(ns + "name", name),
                new XElement(ns + "description", $"Hatch: Layer={SafeGetEntityLayer(hatch)}, Pattern={SafeGetHatchPatternName(hatch)}"),
                styleEl,
                geomElements.Count == 1 ? geomElements[0] : new XElement(ns + "MultiGeometry", geomElements)));
            successHatches++;
            successLines += patternSegs.Count;
            return true;
        }

        private static XElement BuildHatchPolygonPlacemark(
            Hatch hatch, string name, DrawColor lineRgb, DrawColor fillRgb, byte fillAlpha,
            double lineWidth, List<XElement> kmlPolys, XNamespace ns) =>
            new XElement(ns + "Placemark",
                new XElement(ns + "name", name),
                new XElement(ns + "description", $"Hatch: Layer={SafeGetEntityLayer(hatch)}, Pattern={SafeGetHatchPatternName(hatch)}"),
                BuildPolygonStyle(ns, lineRgb, fillRgb, fillAlpha, lineWidth),
                kmlPolys.Count == 1 ? kmlPolys[0] : new XElement(ns + "MultiGeometry", kmlPolys));

        internal static XElement BuildPolygonStyle(XNamespace ns, DrawColor lineRgb, DrawColor fillRgb, byte fillAlpha, double lineWidth) =>
            new XElement(ns + "Style",
                new XElement(ns + "LineStyle",
                    new XElement(ns + "color", FormatKmlColor(lineRgb, 255)),
                    new XElement(ns + "width", lineWidth.ToString("F1"))),
                new XElement(ns + "PolyStyle",
                    new XElement(ns + "color", FormatKmlColor(fillRgb, fillAlpha)),
                    new XElement(ns + "fill", "1"),
                    new XElement(ns + "outline", "1")));

        private static List<XElement> BuildKmlPolygons(
            List<HatchPolygon3d> polygons, XNamespace ns, MgCoordinateSystemTransform transform, MgGeometryFactory geoFactory)
        {
            var result = new List<XElement>();
            foreach (HatchPolygon3d poly in polygons)
            {
                string? outerCoords = BuildWgsCoordString(poly.OuterRing, transform, geoFactory, minPoints: 3);
                if (outerCoords == null) continue;

                var polyEl = new XElement(ns + "Polygon",
                    new XElement(ns + "tessellate", "1"),
                    new XElement(ns + "outerBoundaryIs", new XElement(ns + "LinearRing", new XElement(ns + "coordinates", outerCoords))));
                foreach (List<Point3d> inner in poly.InnerRings)
                {
                    string? innerCoords = BuildWgsCoordString(inner, transform, geoFactory, minPoints: 3);
                    if (innerCoords != null)
                        polyEl.Add(new XElement(ns + "innerBoundaryIs", new XElement(ns + "LinearRing", new XElement(ns + "coordinates", innerCoords))));
                }
                result.Add(polyEl);
            }
            return result;
        }
    }
}
