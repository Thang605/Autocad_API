// (C) Copyright 2015 by  
//
using System;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Linq;
using System.Drawing;
using System.IO;

using Autodesk.AutoCAD.Runtime;
using Acad = Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;
using MyFirstProject.Extensions;
using WinFormsLabel = System.Windows.Forms.Label;
using AcadColor = Autodesk.AutoCAD.Colors.Color;
using AcadRegion = Autodesk.AutoCAD.DatabaseServices.Region;

namespace Civil3DCsharp
{
    public partial class AT_TextToSolid_Commands
    {
        /// <summary>
        /// Thông tin bao đóng của một Curve/Polyline phục vụ xử lý Solid/Hatch hàng loạt
        /// </summary>
        private class PolyBoundaryNode
        {
            public ObjectId Id { get; set; }
            public string Layer { get; set; } = "0";
            public AcadColor Color { get; set; } = AcadColor.FromColorIndex(ColorMethod.ByAci, 7);
            public Extents3d Extents { get; set; }
            public double Area { get; set; }
            public Point2d SamplePoint { get; set; }
            public List<Point2d> Polygon { get; set; } = new List<Point2d>();
            public Vector3d Normal { get; set; } = Vector3d.ZAxis;
            public double Elevation { get; set; } = 0.0;
            public int Depth { get; set; } = 0;
            public PolyBoundaryNode? Parent { get; set; }
            public List<PolyBoundaryNode> Holes { get; } = new List<PolyBoundaryNode>();
        }

        /// <summary>
        /// Lấy mẫu tọa độ 2D của đường cong để phục vụ thuật toán Point-in-Polygon
        /// </summary>
        private static List<Point2d> SampleCurveToPolygon(Curve curve)
        {
            List<Point2d> pts = new List<Point2d>();
            if (curve == null) return pts;

            try
            {
                if (curve is Polyline pline)
                {
                    int n = pline.NumberOfVertices;
                    for (int i = 0; i < n; i++)
                    {
                        Point2d p0 = pline.GetPoint2dAt(i);
                        pts.Add(p0);

                        double bulge = pline.GetBulgeAt(i);
                        if (Math.Abs(bulge) > 1e-4)
                        {
                            int nextIdx = (i + 1) % n;
                            double d = pline.GetDistanceAtParameter(i);
                            double dNext = (nextIdx == 0 && !pline.Closed) ? pline.Length : pline.GetDistanceAtParameter(i + 1);
                            double step = (dNext - d) / 5.0;
                            for (int s = 1; s <= 4; s++)
                            {
                                try
                                {
                                    Point3d mid3d = pline.GetPointAtDist(d + s * step);
                                    pts.Add(new Point2d(mid3d.X, mid3d.Y));
                                }
                                catch { }
                            }
                        }
                    }
                }
                else if (curve is Circle circle)
                {
                    Point3d center = circle.Center;
                    double r = circle.Radius;
                    int numSegments = 32;
                    for (int i = 0; i < numSegments; i++)
                    {
                        double angle = i * 2.0 * Math.PI / numSegments;
                        pts.Add(new Point2d(center.X + r * Math.Cos(angle), center.Y + r * Math.Sin(angle)));
                    }
                }
                else if (curve is Ellipse ellipse)
                {
                    double length = ellipse.GetDistanceAtParameter(ellipse.EndParam);
                    int numSegments = 32;
                    double step = length / numSegments;
                    for (int i = 0; i < numSegments; i++)
                    {
                        try
                        {
                            Point3d p = ellipse.GetPointAtDist(i * step);
                            pts.Add(new Point2d(p.X, p.Y));
                        }
                        catch { }
                    }
                }
                else
                {
                    double length = curve.GetDistanceAtParameter(curve.EndParam);
                    if (length > 1e-6)
                    {
                        int numSegments = Math.Min(64, Math.Max(16, (int)(length / 2.0)));
                        double step = length / numSegments;
                        for (int i = 0; i < numSegments; i++)
                        {
                            try
                            {
                                Point3d p = curve.GetPointAtDist(i * step);
                                pts.Add(new Point2d(p.X, p.Y));
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            return pts;
        }

        /// <summary>
        /// Tính diện tích hình 2D theo công thức Shoelace
        /// </summary>
        private static double CalculatePolygonArea(List<Point2d> polygon)
        {
            if (polygon == null || polygon.Count < 3) return 0.0;
            double area = 0.0;
            int count = polygon.Count;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                area += (polygon[j].X + polygon[i].X) * (polygon[j].Y - polygon[i].Y);
            }
            return Math.Abs(area * 0.5);
        }

        /// <summary>
        /// Thuật toán Ray-Casting kiểm tra 1 điểm có nằm trong đa giác 2D hay không
        /// </summary>
        private static bool IsPointInPolygon(Point2d pt, List<Point2d> polygon)
        {
            if (polygon == null || polygon.Count < 3) return false;
            bool inside = false;
            int count = polygon.Count;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                if (((polygon[i].Y > pt.Y) != (polygon[j].Y > pt.Y)) &&
                    (pt.X < (polygon[j].X - polygon[i].X) * (pt.Y - polygon[i].Y) / (polygon[j].Y - polygon[i].Y) + polygon[i].X))
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        /// <summary>
        /// Kiểm tra hình inner có thực sự nằm lọt bên trong hình outer hay không
        /// </summary>
        private static bool IsNodeInside(PolyBoundaryNode inner, PolyBoundaryNode outer)
        {
            // 1. Lọc thô bằng Bounding Box
            if (!IsExtentsInside(inner.Extents, outer.Extents))
                return false;

            // 2. Lọc thô bằng diện tích
            if (inner.Area >= outer.Area)
                return false;

            // 3. Lọc tinh bằng thuật toán Point-in-Polygon
            if (outer.Polygon.Count < 3)
                return false;

            if (IsPointInPolygon(inner.SamplePoint, outer.Polygon))
                return true;

            if (inner.Polygon.Count > 0 && IsPointInPolygon(inner.Polygon[0], outer.Polygon))
                return true;

            return false;
        }

        /// <summary>
        /// Kiểm tra đường cong/polyline có khép kín hay không
        /// </summary>
        private static bool IsCurveClosed(Curve curve)
        {
            if (curve == null) return false;
            try
            {
                if (curve.Closed) return true;

                if (curve is Polyline pline)
                {
                    return pline.Closed || (pline.NumberOfVertices >= 3 && pline.StartPoint.DistanceTo(pline.EndPoint) < 1e-4);
                }
                if (curve is Polyline2d pline2d)
                {
                    return pline2d.Closed || pline2d.StartPoint.DistanceTo(pline2d.EndPoint) < 1e-4;
                }
                if (curve is Polyline3d pline3d)
                {
                    return pline3d.Closed || pline3d.StartPoint.DistanceTo(pline3d.EndPoint) < 1e-4;
                }
                if (curve is Circle) return true;
                if (curve is Ellipse ellipse) return ellipse.Closed;
                if (curve is Spline spline)
                {
                    return spline.Closed || spline.StartPoint.DistanceTo(spline.EndPoint) < 1e-4;
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// Xây dựng cây phân cấp Outer/Inner (Holes) chuẩn hình học Even-Odd kết hợp Spatial Grid Index
        /// </summary>
        private static List<PolyBoundaryNode> BuildBoundaryHierarchy(List<PolyBoundaryNode> closedNodes)
        {
            if (closedNodes == null || closedNodes.Count == 0)
                return new List<PolyBoundaryNode>();

            if (closedNodes.Count == 1)
            {
                closedNodes[0].Depth = 0;
                return new List<PolyBoundaryNode>(closedNodes);
            }

            // Sắp xếp các boundary theo diện tích giảm dần (lớn nhất trước)
            List<PolyBoundaryNode> sorted = closedNodes.OrderByDescending(n => n.Area).ToList();

            // Tính toán bounds toàn cục cho spatial grid
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;

            foreach (var node in sorted)
            {
                if (node.Extents.MinPoint.X < minX) minX = node.Extents.MinPoint.X;
                if (node.Extents.MinPoint.Y < minY) minY = node.Extents.MinPoint.Y;
                if (node.Extents.MaxPoint.X > maxX) maxX = node.Extents.MaxPoint.X;
                if (node.Extents.MaxPoint.Y > maxY) maxY = node.Extents.MaxPoint.Y;
            }

            double width = Math.Max(1.0, maxX - minX);
            double height = Math.Max(1.0, maxY - minY);
            int gridResolution = Math.Min(64, Math.Max(8, (int)Math.Sqrt(sorted.Count * 2)));
            double cellSizeX = width / gridResolution;
            double cellSizeY = height / gridResolution;

            Dictionary<int, List<PolyBoundaryNode>> grid = new Dictionary<int, List<PolyBoundaryNode>>();
            int GetCellKey(int cx, int cy) => (cx << 16) ^ cy;

            List<int> GetOverlappingCellKeys(Extents3d ext)
            {
                int minCx = Math.Max(0, Math.Min(gridResolution - 1, (int)((ext.MinPoint.X - minX) / cellSizeX)));
                int maxCx = Math.Max(0, Math.Min(gridResolution - 1, (int)((ext.MaxPoint.X - minX) / cellSizeX)));
                int minCy = Math.Max(0, Math.Min(gridResolution - 1, (int)((ext.MinPoint.Y - minY) / cellSizeY)));
                int maxCy = Math.Max(0, Math.Min(gridResolution - 1, (int)((ext.MaxPoint.Y - minY) / cellSizeY)));

                List<int> keys = new List<int>((maxCx - minCx + 1) * (maxCy - minCy + 1));
                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    for (int cy = minCy; cy <= maxCy; cy++)
                    {
                        keys.Add(GetCellKey(cx, cy));
                    }
                }
                return keys;
            }

            void InsertIntoGrid(PolyBoundaryNode node)
            {
                var cellKeys = GetOverlappingCellKeys(node.Extents);
                foreach (int key in cellKeys)
                {
                    if (!grid.TryGetValue(key, out var list))
                    {
                        list = new List<PolyBoundaryNode>();
                        grid[key] = list;
                    }
                    list.Add(node);
                }
            }

            List<PolyBoundaryNode> outerRoots = new List<PolyBoundaryNode>();

            for (int i = 0; i < sorted.Count; i++)
            {
                PolyBoundaryNode current = sorted[i];
                var cellKeys = GetOverlappingCellKeys(current.Extents);

                // Tìm tập hợp ứng viên duy nhất từ các ô lưới đã duyệt
                HashSet<PolyBoundaryNode> candidates = new HashSet<PolyBoundaryNode>();
                foreach (int key in cellKeys)
                {
                    if (grid.TryGetValue(key, out var list))
                    {
                        foreach (var cand in list)
                        {
                            candidates.Add(cand);
                        }
                    }
                }

                // Tìm container trực tiếp nhỏ nhất (diện tích nhỏ nhất trong các container chứa current)
                PolyBoundaryNode? bestParent = null;
                double minParentArea = double.MaxValue;

                foreach (var cand in candidates)
                {
                    if (cand.Area > current.Area && cand.Area < minParentArea)
                    {
                        if (IsNodeInside(current, cand))
                        {
                            bestParent = cand;
                            minParentArea = cand.Area;
                        }
                    }
                }

                if (bestParent != null)
                {
                    current.Parent = bestParent;
                    current.Depth = bestParent.Depth + 1;

                    if (current.Depth % 2 == 1)
                    {
                        // Cấp lẻ = Lỗ rỗng của bestParent
                        bestParent.Holes.Add(current);
                    }
                    else
                    {
                        // Cấp chẵn = Đảo nổi độc lập (New Outer Root)
                        outerRoots.Add(current);
                    }
                }
                else
                {
                    // Không nằm trong đối tượng nào = Outer Root cấp 0
                    current.Depth = 0;
                    outerRoots.Add(current);
                }

                // Thêm current vào grid để làm ứng viên cho các đối tượng nhỏ hơn sau đó
                InsertIntoGrid(current);
            }

            return outerRoots;
        }

        /// <summary>
        /// Xử lý tạo 3D Solid hàng loạt cho danh sách Curves/Polylines bằng extrude Region
        /// </summary>
        private static int ProcessPolylinesTo3DSolidBatch(List<ObjectId> curveIds, Database db, Editor ed,
            double extrusionHeight, bool useCustomColor, AcadColor? customColor, List<ObjectId> processedCurveIds)
        {
            int totalCreated = 0;
            List<PolyBoundaryNode> closedNodes = new List<PolyBoundaryNode>();
            List<ObjectId> unclosedCurveIds = new List<ObjectId>();

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in curveIds)
                {
                    try
                    {
                        Entity ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        if (ent is Curve curve)
                        {
                            if (curve is Polyline pline)
                            {
                                if (!pline.Closed && pline.NumberOfVertices >= 3 && pline.StartPoint.DistanceTo(pline.EndPoint) < 1e-4)
                                {
                                    pline.UpgradeOpen();
                                    pline.Closed = true;
                                }
                            }

                            if (IsCurveClosed(curve))
                            {
                                Extents3d ext = curve.GeometricExtents;
                                List<Point2d> poly = SampleCurveToPolygon(curve);
                                double area = CalculatePolygonArea(poly);
                                if (area <= 1e-6)
                                {
                                    area = Math.Abs((ext.MaxPoint.X - ext.MinPoint.X) * (ext.MaxPoint.Y - ext.MinPoint.Y));
                                }

                                Point2d samplePt = poly.Count > 0 ? poly[0] : new Point2d(ext.MinPoint.X, ext.MinPoint.Y);
                                if (poly.Count >= 3)
                                {
                                    double cx = 0, cy = 0;
                                    foreach (var p in poly) { cx += p.X; cy += p.Y; }
                                    Point2d centroid = new Point2d(cx / poly.Count, cy / poly.Count);
                                    if (IsPointInPolygon(centroid, poly))
                                        samplePt = centroid;
                                }

                                Vector3d normal = Vector3d.ZAxis;
                                double elev = 0.0;
                                try
                                {
                                    if (curve is Polyline pl) { normal = pl.Normal; elev = pl.Elevation; }
                                    else if (curve is Polyline2d p2) { normal = p2.Normal; elev = p2.Elevation; }
                                    else if (curve is Circle c) { normal = c.Normal; }
                                }
                                catch { }

                                closedNodes.Add(new PolyBoundaryNode
                                {
                                    Id = id,
                                    Layer = ent.Layer,
                                    Color = ent.Color,
                                    Extents = ext,
                                    Area = area,
                                    Polygon = poly,
                                    SamplePoint = samplePt,
                                    Normal = normal,
                                    Elevation = elev,
                                    Depth = 0
                                });
                            }
                            else
                            {
                                unclosedCurveIds.Add(id);
                            }
                        }
                    }
                    catch { }
                }
                tr.Commit();
            }

            List<PolyBoundaryNode> rootNodes = BuildBoundaryHierarchy(closedNodes);

            ProgressMeter? pm = null;
            try
            {
                pm = new ProgressMeter();
                pm.Start("Đang tạo 3D Solid...");
                pm.SetLimit(rootNodes.Count);
            }
            catch { pm = null; }

            int batchSize = 100;
            for (int i = 0; i < rootNodes.Count; i += batchSize)
            {
                int currentBatchCount = Math.Min(batchSize, rootNodes.Count - i);
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTableRecord btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                    for (int j = i; j < i + currentBatchCount; j++)
                    {
                        pm?.MeterProgress();
                        PolyBoundaryNode root = rootNodes[j];
                        try
                        {
                            Entity rootEnt = (Entity)tr.GetObject(root.Id, OpenMode.ForRead);
                            DBObjectCollection rootCurveColl = new DBObjectCollection { rootEnt };
                            DBObjectCollection rootRegColl = AcadRegion.CreateFromCurves(rootCurveColl);

                            if (rootRegColl.Count > 0 && rootRegColl[0] is AcadRegion rootRegion)
                            {
                                // Xử lý trừ các lỗ con
                                foreach (var hole in root.Holes)
                                {
                                    try
                                    {
                                        Entity holeEnt = (Entity)tr.GetObject(hole.Id, OpenMode.ForRead);
                                        DBObjectCollection holeCurveColl = new DBObjectCollection { holeEnt };
                                        DBObjectCollection holeRegColl = AcadRegion.CreateFromCurves(holeCurveColl);
                                        if (holeRegColl.Count != 1 || holeRegColl[0] is not AcadRegion holeRegion)
                                            throw new System.InvalidOperationException("Không tạo được lỗ; giữ nguyên toàn bộ nhóm nguồn.");
                                        using (holeRegion)
                                            rootRegion.BooleanOperation(BooleanOperationType.BoolSubtract, holeRegion);
                                    }
                                    catch { throw; }
                                }

                                Solid3d solid = new Solid3d();
                                solid.SetDatabaseDefaults();
                                solid.Layer = root.Layer;
                                solid.Color = (useCustomColor && customColor != null) ? customColor : root.Color;

                                solid.Extrude(rootRegion, extrusionHeight, 0.0);
                                btr.AppendEntity(solid);
                                tr.AddNewlyCreatedDBObject(solid, true);

                                rootRegion.Dispose();
                                totalCreated++;
                                processedCurveIds.Add(root.Id);
                                processedCurveIds.AddRange(root.Holes.Select(hole => hole.Id));
                            }
                        }
                        catch { }
                    }

                    tr.Commit();
                }
            }

            try { pm?.Stop(); } catch { }

            // Xử lý các đường unclosed thành 3D Solid nếu có
            if (unclosedCurveIds.Count > 0)
            {
                int unclosedCreated = ProcessUnclosedCurvesTo3DSolid(unclosedCurveIds, db, ed, extrusionHeight, useCustomColor, customColor, processedCurveIds);
                totalCreated += unclosedCreated;
            }

            return totalCreated;
        }
    }
}
