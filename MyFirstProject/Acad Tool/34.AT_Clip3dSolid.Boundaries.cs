// (C) Copyright 2026 by T27
// Lệnh cắt / clip đối tượng 3D Solid, Body và Surface bằng Polyline / Region khép kín trên mặt bằng (Plan view)
//
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using MyFirstProject.Acad_Tool;
using MyFirstProject.Shared.Cad;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using AcDbSurface = Autodesk.AutoCAD.DatabaseServices.Surface;
using Body = Autodesk.AutoCAD.DatabaseServices.Body;
using Exception = System.Exception;
using Region = Autodesk.AutoCAD.DatabaseServices.Region;

namespace Civil3DCsharp
{
    public partial class AT_Clip3dSolidCmd
    {
        #region Boundary Region Builders
        private struct PolyVertex2d
        {
            public Point2d Point;
            public double Bulge;
        }

        private static Region CreateRegionFromEntity(Entity ent, Transaction tr, Editor ed)
        {
            if (ent == null) return null;

            ed.WriteMessage($"\n[Kiểm tra ranh giới]: Handle = {ent.Handle}, Loại = {ent.GetType().Name}, Layer = {ent.Layer}");

            // Chiến lược 0: Đối tượng là Region sẵn có
            if (ent is Region srcRegion)
            {
                Region reg = TryCreateRegionFromRegion(srcRegion, ed);
                if (reg != null) return reg;
            }

            // Chiến lược 1: Polyline chuẩn hóa & tự động làm sạch (khử đỉnh trùng, cung vi mô, đỉnh gập ngược)
            if (ent is Polyline pl)
            {
                Region reg = TryCreateRegionFromPolyline(pl, ed);
                if (reg != null) return reg;
            }

            // Chiến lược 2: Rã Curve thành Line & Arc phẳng tại Z = 0
            if (ent is Curve curve)
            {
                Region reg = TryCreateRegionFromCurveExplode(curve, ed);
                if (reg != null) return reg;
            }

            // Chiến lược 3: Tái tạo đa giác phẳng đã làm sạch / Circle / Ellipse trong WCS
            Region regWcs = TryCreateRegionFromWcsGeometry(ent, tr, ed);
            if (regWcs != null) return regWcs;

            // Chiến lược 4: Trực tiếp từ bản sao Curve
            if (ent is Curve directCurve)
            {
                return TryCreateRegionFromDirectClone(directCurve, ed);
            }

            return null;
        }

        private static Region TryCreateRegionFromRegion(Region srcRegion, Editor ed)
        {
            try
            {
                if (Math.Abs(srcRegion.Normal.Z) > 0.9999)
                {
                    return (Region)srcRegion.Clone();
                }

                DBObjectCollection exploded = new DBObjectCollection();
                try
                {
                    srcRegion.Explode(exploded);
                    if (exploded.Count > 0)
                    {
                        return CreateRegionFromExplodedCurves(exploded, null, ed);
                    }
                }
                finally
                {
                    DisposeCollection(exploded);
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 0 (Region): {ex.Message}");
            }
            return null;
        }

        private static Region TryCreateRegionFromPolyline(Polyline pl, Editor ed)
        {
            Polyline plClone = null;
            try
            {
                plClone = BuildSanitizedPolyline(pl, ed);
                if (plClone != null)
                {
                    return CreateSingleRegion(plClone);
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 1 (Polyline làm sạch): {ex.Message}");
            }
            finally
            {
                if (plClone != null && !plClone.IsDisposed) plClone.Dispose();
            }
            return null;
        }

        private static Polyline BuildSanitizedPolyline(Polyline pl, Editor ed)
        {
            if (pl == null || pl.NumberOfVertices < 3) return null;

            double bulgeSign;
            if (pl.Normal.IsEqualTo(Vector3d.ZAxis, new Tolerance(1e-6, 1e-6)))
                bulgeSign = 1.0;
            else if (pl.Normal.Z < -0.9999)
                bulgeSign = -1.0;
            else
                return null;

            var verts = new List<PolyVertex2d>(pl.NumberOfVertices);
            for (int i = 0; i < pl.NumberOfVertices; i++)
            {
                Point3d p = pl.GetPoint3dAt(i);
                verts.Add(new PolyVertex2d
                {
                    Point = new Point2d(p.X, p.Y),
                    Bulge = pl.GetBulgeAt(i) * bulgeSign
                });
            }

            List<PolyVertex2d> cleaned = SanitizeClosedVertices(verts, pl.Handle.ToString(), ed);
            if (cleaned.Count < 3) return null;

            var result = new Polyline { Elevation = 0.0, Normal = Vector3d.ZAxis, Closed = true };
            for (int i = 0; i < cleaned.Count; i++)
            {
                result.AddVertexAt(i, cleaned[i].Point, cleaned[i].Bulge, 0.0, 0.0);
            }
            return result;
        }

        private static List<PolyVertex2d> SanitizeClosedVertices(List<PolyVertex2d> source, string handleText, Editor ed)
        {
            var verts = new List<PolyVertex2d>(source);
            int removedDuplicates = 0;
            int removedSpikes = 0;
            int cleanedMicroBulges = 0;

            if (verts.Count > 2 && verts[0].Point.GetDistanceTo(verts[verts.Count - 1].Point) < 1e-4)
            {
                verts.RemoveAt(verts.Count - 1);
                removedDuplicates++;
            }

            // 1. Khử đỉnh trùng liền kề (chuyển bulge của đỉnh bị gộp sang đỉnh trước)
            int idx = 0;
            while (idx < verts.Count && verts.Count >= 3)
            {
                int next = (idx + 1) % verts.Count;
                if (verts[idx].Point.GetDistanceTo(verts[next].Point) < 1e-4)
                {
                    double nextBulge = verts[next].Bulge;
                    verts[idx] = new PolyVertex2d { Point = verts[idx].Point, Bulge = nextBulge };
                    verts.RemoveAt(next);
                    removedDuplicates++;
                    if (next <= idx && idx > 0) idx--;
                }
                else
                {
                    idx++;
                }
            }

            // 2. Khử cung tròn vi mô (< 1cm có độ võng < 0.1mm) dễ gây lỗi ACIS
            for (int i = 0; i < verts.Count; i++)
            {
                int next = (i + 1) % verts.Count;
                double chord = verts[i].Point.GetDistanceTo(verts[next].Point);
                double bulge = verts[i].Bulge;
                if (Math.Abs(bulge) > 1e-9 && chord < 0.01 && 0.5 * chord * Math.Abs(bulge) < 1e-4)
                {
                    verts[i] = new PolyVertex2d { Point = verts[i].Point, Bulge = 0.0 };
                    cleanedMicroBulges++;
                }
            }

            // 3. Khử đỉnh gập ngược / gai nhọn tự cắt (góc gập > ~174°, cos < -0.995) giữa 2 đoạn thẳng
            for (int pass = 0; pass < 10 && verts.Count >= 4; pass++)
            {
                bool removedInPass = false;
                for (int i = 0; i < verts.Count; i++)
                {
                    int prev = (i - 1 + verts.Count) % verts.Count;
                    int next = (i + 1) % verts.Count;

                    if (Math.Abs(verts[prev].Bulge) >= 1e-4 || Math.Abs(verts[i].Bulge) >= 1e-4)
                        continue;

                    Vector2d v1 = verts[i].Point - verts[prev].Point;
                    Vector2d v2 = verts[next].Point - verts[i].Point;
                    double l1 = v1.Length;
                    double l2 = v2.Length;

                    if (l1 > 1e-9 && l2 > 1e-9)
                    {
                        double cosAngle = (v1.X * v2.X + v1.Y * v2.Y) / (l1 * l2);
                        if (cosAngle < -0.995)
                        {
                            verts.RemoveAt(i);
                            removedSpikes++;
                            removedInPass = true;
                            break;
                        }
                    }
                }
                if (!removedInPass) break;
            }

            // 4. Rút gọn đỉnh thẳng hàng / thừa (dung sai 1 mm) giữ nguyên mọi cung tròn để tránh dao cắt quá nhiều mặt mảnh
            verts = SimplifyStraightRuns(verts, 0.001, out int removedCollinear);

            if (removedDuplicates > 0 || removedSpikes > 0 || cleanedMicroBulges > 0 || removedCollinear > 0)
            {
                ed.WriteMessage($"\n  • [Làm sạch ranh giới H={handleText}]: Loại bỏ {removedDuplicates} đỉnh trùng, {removedSpikes} đỉnh gập ngược, {cleanedMicroBulges} cung vi mô, {removedCollinear} đỉnh thẳng hàng/thừa (còn {verts.Count} đỉnh).");
            }

            return verts;
        }

        private static List<PolyVertex2d> SimplifyStraightRuns(
            List<PolyVertex2d> verts,
            double tolerance,
            out int removedCount)
        {
            removedCount = 0;
            if (verts == null || verts.Count < 4) return verts;

            int n = verts.Count;
            var isAnchor = new bool[n];
            int anchorCount = 0;

            for (int i = 0; i < n; i++)
            {
                if (Math.Abs(verts[i].Bulge) >= 1e-4)
                {
                    int next = (i + 1) % n;
                    if (!isAnchor[i]) { isAnchor[i] = true; anchorCount++; }
                    if (!isAnchor[next]) { isAnchor[next] = true; anchorCount++; }
                }
            }

            if (anchorCount == 0)
            {
                int farthestIdx = 0;
                double maxDist = -1.0;
                for (int i = 1; i < n; i++)
                {
                    double d = verts[0].Point.GetDistanceTo(verts[i].Point);
                    if (d > maxDist)
                    {
                        maxDist = d;
                        farthestIdx = i;
                    }
                }
                if (farthestIdx <= 0) return verts;
                isAnchor[0] = true;
                isAnchor[farthestIdx] = true;
            }

            var anchors = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (isAnchor[i]) anchors.Add(i);
            }

            var result = new List<PolyVertex2d>();
            for (int k = 0; k < anchors.Count; k++)
            {
                int start = anchors[k];
                int end = anchors[(k + 1) % anchors.Count];

                if (Math.Abs(verts[start].Bulge) >= 1e-4 && (start + 1) % n == end)
                {
                    result.Add(verts[start]);
                    continue;
                }

                var run = new List<PolyVertex2d>();
                int cur = start;
                while (true)
                {
                    run.Add(new PolyVertex2d { Point = verts[cur].Point, Bulge = 0.0 });
                    if (cur == end) break;
                    cur = (cur + 1) % n;
                }

                if (run.Count <= 2)
                {
                    result.Add(run[0]);
                }
                else
                {
                    var keep = new bool[run.Count];
                    keep[0] = true;
                    keep[run.Count - 1] = true;
                    DouglasPeucker2d(run, 0, run.Count - 1, tolerance, keep);

                    for (int r = 0; r < run.Count - 1; r++)
                    {
                        if (keep[r]) result.Add(run[r]);
                    }
                }
            }

            if (result.Count < 3) return verts;
            removedCount = n - result.Count;
            return result;
        }

        private static void DouglasPeucker2d(
            List<PolyVertex2d> pts,
            int firstIdx,
            int lastIdx,
            double tolerance,
            bool[] keep)
        {
            if (lastIdx <= firstIdx + 1) return;

            Point2d a = pts[firstIdx].Point;
            Point2d b = pts[lastIdx].Point;
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);

            double maxDist = -1.0;
            int maxIdx = -1;

            for (int i = firstIdx + 1; i < lastIdx; i++)
            {
                Point2d p = pts[i].Point;
                double dist = len > 1e-12
                    ? Math.Abs(dx * (a.Y - p.Y) - dy * (a.X - p.X)) / len
                    : a.GetDistanceTo(p);

                if (dist > maxDist)
                {
                    maxDist = dist;
                    maxIdx = i;
                }
            }

            if (maxDist > tolerance && maxIdx > firstIdx && maxIdx < lastIdx)
            {
                keep[maxIdx] = true;
                DouglasPeucker2d(pts, firstIdx, maxIdx, tolerance, keep);
                DouglasPeucker2d(pts, maxIdx, lastIdx, tolerance, keep);
            }
        }

        private static Region TryCreateRegionFromCurveExplode(Curve curve, Editor ed)
        {
            DBObjectCollection exploded = new DBObjectCollection();
            try
            {
                curve.Explode(exploded);
                if (exploded.Count > 0)
                {
                    return CreateRegionFromExplodedCurves(exploded, curve, ed);
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 2 (Explode phân đoạn 2D): {ex.Message}");
            }
            finally
            {
                DisposeCollection(exploded);
            }
            return null;
        }

        private static Region CreateRegionFromExplodedCurves(DBObjectCollection exploded, Curve sourceCurve, Editor ed)
        {
            DBObjectCollection flatCurves = new DBObjectCollection();
            try
            {
                foreach (DBObject obj in exploded)
                {
                    if (obj is Line line)
                    {
                        Line flatLine = new Line(
                            new Point3d(line.StartPoint.X, line.StartPoint.Y, 0.0),
                            new Point3d(line.EndPoint.X, line.EndPoint.Y, 0.0));
                        if (flatLine.Length > 1e-5) flatCurves.Add(flatLine);
                        else flatLine.Dispose();
                    }
                    else if (obj is Arc arc)
                    {
                        if (Math.Abs(arc.Normal.Z) > 0.9999)
                        {
                            Point3d center = new Point3d(arc.Center.X, arc.Center.Y, 0.0);
                            double startAng = arc.StartAngle;
                            double endAng = arc.EndAngle;
                            if (arc.Normal.Z < 0)
                            {
                                startAng = Math.Atan2(arc.EndPoint.Y - arc.Center.Y, arc.EndPoint.X - arc.Center.X);
                                endAng = Math.Atan2(arc.StartPoint.Y - arc.Center.Y, arc.StartPoint.X - arc.Center.X);
                            }
                            flatCurves.Add(new Arc(center, Vector3d.ZAxis, arc.Radius, startAng, endAng));
                        }
                    }
                    else if (obj is Curve otherCurve)
                    {
                        flatCurves.Add((Curve)otherCurve.Clone());
                    }
                }

                if (sourceCurve != null)
                {
                    Point3d flatStart = new Point3d(sourceCurve.StartPoint.X, sourceCurve.StartPoint.Y, 0.0);
                    Point3d flatEnd = new Point3d(sourceCurve.EndPoint.X, sourceCurve.EndPoint.Y, 0.0);
                    if (flatStart.DistanceTo(flatEnd) > 1e-4)
                    {
                        flatCurves.Add(new Line(flatEnd, flatStart));
                    }
                }

                if (flatCurves.Count == 0) return null;

                Vector3d shiftToOrigin = GetOriginShift2d(flatCurves[0] as Entity);
                if (shiftToOrigin.Length > 1e-6)
                {
                    Matrix3d disp = Matrix3d.Displacement(shiftToOrigin);
                    foreach (DBObject c in flatCurves)
                    {
                        if (c is Entity ent) ent.TransformBy(disp);
                    }
                }

                using (DBObjectCollection regions = Region.CreateFromCurves(flatCurves))
                {
                    if (regions != null && regions.Count > 0)
                    {
                        Region reg = (Region)regions[0];
                        for (int i = 1; i < regions.Count; i++) regions[i].Dispose();
                        if (shiftToOrigin.Length > 1e-6)
                            reg.TransformBy(Matrix3d.Displacement(-shiftToOrigin));
                        return reg;
                    }
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 2b (Region từ phân đoạn): {ex.Message}");
            }
            finally
            {
                DisposeCollection(flatCurves);
            }
            return null;
        }

        private static Region TryCreateRegionFromWcsGeometry(Entity ent, Transaction tr, Editor ed)
        {
            try
            {
                if (ent is Circle c)
                {
                    using (Circle flatC = new Circle(new Point3d(c.Center.X, c.Center.Y, 0.0), Vector3d.ZAxis, c.Radius))
                        return CreateSingleRegion(flatC);
                }

                if (ent is Ellipse el && el.Closed)
                {
                    Vector3d major2d = new Vector3d(el.MajorAxis.X, el.MajorAxis.Y, 0.0);
                    if (major2d.Length > 1e-6)
                    {
                        using (Ellipse flatEl = new Ellipse(
                            new Point3d(el.Center.X, el.Center.Y, 0.0),
                            Vector3d.ZAxis, major2d, el.RadiusRatio, 0.0, 2.0 * Math.PI))
                        {
                            return CreateSingleRegion(flatEl);
                        }
                    }
                }

                List<Point2d> wcsPoints = ExtractWcsPoints2d(ent, tr);
                var rawVerts = new List<PolyVertex2d>(wcsPoints.Count);
                foreach (Point2d pt in wcsPoints)
                    rawVerts.Add(new PolyVertex2d { Point = pt, Bulge = 0.0 });

                List<PolyVertex2d> cleaned = SanitizeClosedVertices(rawVerts, ent.Handle.ToString(), ed);
                if (cleaned.Count >= 3)
                {
                    using (Polyline polyWcs = new Polyline { Closed = true, Elevation = 0.0, Normal = Vector3d.ZAxis })
                    {
                        for (int i = 0; i < cleaned.Count; i++)
                            polyWcs.AddVertexAt(i, cleaned[i].Point, 0.0, 0.0, 0.0);
                        return CreateSingleRegion(polyWcs);
                    }
                }
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 3 (Tái tạo đa giác WCS): {ex.Message}");
            }
            return null;
        }

        private static Region TryCreateRegionFromDirectClone(Curve directCurve, Editor ed)
        {
            Curve cloned = null;
            try
            {
                cloned = (Curve)directCurve.Clone();
                if (cloned is Polyline cPl && !cPl.Closed) cPl.Closed = true;
                return CreateSingleRegion(cloned);
            }
            catch (Exception ex)
            {
                ed.WriteMessage($"\n  • Chiến lược 4 (Trực tiếp từ clone): {ex.Message}");
                return null;
            }
            finally
            {
                if (cloned != null && !cloned.IsDisposed) cloned.Dispose();
            }
        }

        private static Region CreateSingleRegion(DBObject curve)
        {
            Vector3d shiftToOrigin = GetOriginShift2d(curve as Entity);
            if (shiftToOrigin.Length > 1e-6 && curve is Entity ent)
            {
                ent.TransformBy(Matrix3d.Displacement(shiftToOrigin));
            }

            using (DBObjectCollection curves = new DBObjectCollection())
            {
                curves.Add(curve);
                using (DBObjectCollection regions = Region.CreateFromCurves(curves))
                {
                    if (regions != null && regions.Count > 0)
                    {
                        Region reg = (Region)regions[0];
                        for (int i = 1; i < regions.Count; i++) regions[i].Dispose();
                        if (shiftToOrigin.Length > 1e-6)
                            reg.TransformBy(Matrix3d.Displacement(-shiftToOrigin));
                        return reg;
                    }
                }
            }
            return null;
        }
        #endregion
    }
}
